using System.Net;
using EmbalaCaixasMVP.Application.Cadastros;
using EmbalaCaixasMVP.Application.Comum;
using EmbalaCaixasMVP.Application.Estoque;
using EmbalaCaixasMVP.Application.Pedidos;
using EmbalaCaixasMVP.Application.Privacidade;
using EmbalaCaixasMVP.Application.Seguranca;
using EmbalaCaixasMVP.Domain.Cadastros;
using EmbalaCaixasMVP.Domain.Comum;

namespace EmbalaCaixasMVP.Tests.Integracao;

/// <summary>Direitos do titular de dados pessoais: saber, copiar, corrigir e eliminar, com registro do que foi feito.</summary>
[Collection("api")]
public sealed class PrivacidadeTests(ApiFixture api)
{
    private static readonly HttpMethod Post = HttpMethod.Post, Put = HttpMethod.Put;
    private HttpClient Http => api.Admin;

    private static string Cpf()
    {
        var d = Enumerable.Range(0, 9).Select(_ => Random.Shared.Next(10)).ToList();
        for (var k = 0; k < 2; k++) d.Add(d.Select((x, i) => x * (d.Count + 1 - i)).Sum() * 10 % 11 % 10);
        return string.Concat(d);
    }

    private static ClienteDados Pessoa(string nome, string cpf) => new()
    {
        Nome = nome, Documento = cpf, Contato = "Contato Secreto", Telefone = "18999990000", Email = "pessoa@exemplo.com", Cep = "19010000", Logradouro = "Rua Secreta", Numero = "77", Complemento = "Casa", Bairro = "Centro",
        Cidade = "Presidente Prudente", Uf = "SP", Observacao = "Portão secreto", Recebimento = new(new(8, 0), new(12, 0))
    };

    private async Task<long> PedidoAsync(long cliente) => await Http.EnviarAsync<long>(Post, "pedidos",
        new SalvarPedido(null, cliente, null, "Recado secreto", [new(await api.SqlAsync<long>("select min(id) from caixa"), 1)], Guid.NewGuid()));

    private Task<long> RegistrosAsync(string tipo, long id) => api.SqlAsync<long>($"select count(*) from privacidade_registro where tipo = '{tipo}' and referencia = {id}");

    [Fact]
    public async Task Cliente_recebe_copia_completa_e_a_entrega_fica_registrada_uma_vez()
    {
        var cpf = Cpf();
        var id = await Http.EnviarAsync<long>(Post, "clientes", Pessoa("Titular Copiado", cpf));
        var pedido = await PedidoAsync(id);
        var copia = await Http.EnviarAsync<CopiaDados>(Post, $"privacidade/clientes/{id}/copia");
        await Http.EnviarAsync<CopiaDados>(Post, $"privacidade/clientes/{id}/copia");
        Assert.Equal((cpf, "pessoa@exemplo.com", "Portão secreto"), (copia.Cadastro.Documento, copia.Cadastro.Email, copia.Cadastro.Observacao));
        Assert.NotNull(copia.Latitude);
        var p = Assert.Single(copia.Pedidos);
        Assert.Equal((pedido, "Recado secreto", 1), (p.Id, p.Observacao, p.Itens.Single().Fardos));
        Assert.Equal(1, await RegistrosAsync("COPIA", id));
        Assert.Equal("nao_encontrado", await Http.FalharAsync(Post, "privacidade/clientes/999999/copia"));
    }

    [Fact]
    public async Task Cadastro_sem_pedido_e_excluido()
    {
        var id = await Http.EnviarAsync<long>(Post, "clientes", Pessoa("Titular Excluído", Cpf()));
        Assert.Equal(TipoRegistroPrivacidade.EXCLUSAO, await Http.EnviarAsync<TipoRegistroPrivacidade>(Post, $"privacidade/clientes/{id}/eliminar"));
        Assert.Equal(0, await api.SqlAsync<long>($"select count(*) from cliente where id = {id}"));
        Assert.Equal(1, await RegistrosAsync("EXCLUSAO", id));
    }

    [Fact]
    public async Task Cadastro_com_pedidos_perde_tudo_o_que_identifica_e_o_historico_fica()
    {
        var cpf = Cpf();
        var id = await Http.EnviarAsync<long>(Post, "clientes", Pessoa("Titular Anônimo", cpf));
        var pedido = await PedidoAsync(id);
        Assert.Equal("pedidos_abertos", await Http.FalharAsync(Post, $"privacidade/clientes/{id}/eliminar"));
        await Http.EnviarAsync<Nada>(Post, $"pedidos/{pedido}/cancelar");
        Assert.Equal(TipoRegistroPrivacidade.ANONIMIZACAO, await Http.EnviarAsync<TipoRegistroPrivacidade>(Post, $"privacidade/clientes/{id}/eliminar"));

        // Procura em todas as colunas de texto do banco: nenhuma pode ter sobrado com o dado.
        var tudo = await api.SqlAsync<string>($"select (select to_jsonb(c)::text from cliente c where id = {id}) || (select to_jsonb(p)::text from pedido p where id = {pedido}) || coalesce((select string_agg(to_jsonb(r)::text, '') from privacidade_registro r where referencia = {id}), '')");
        foreach (var dado in new[] { "Titular", "ecret", cpf, "18999990000", "pessoa@", "19010000", "\"77\"", "Casa", "Centro", "08:00" }) Assert.DoesNotContain(dado, tudo);
        var c = await Http.ObterAsync<ClienteDto>($"clientes/{id}");
        Assert.True(c.Anonimizado);
        Assert.Equal((null, null, "Presidente Prudente", false), (c.Latitude, c.Longitude, c.Dados.Cidade, c.Dados.Ativo));
        Assert.Single((await Http.ObterAsync<PedidoDto>($"pedidos/{pedido}")).Itens);

        // Não volta: nem copiar, nem eliminar de novo, nem editar por cima.
        Assert.Equal("cliente_anonimizado", await Http.FalharAsync(Post, $"privacidade/clientes/{id}/copia"));
        Assert.Equal("cliente_anonimizado", await Http.FalharAsync(Post, $"privacidade/clientes/{id}/eliminar"));
        Assert.Equal("cliente_anonimizado", await Http.FalharAsync(Put, $"clientes/{id}", Pessoa("De volta", cpf)));
        // O CPF fica livre para um cadastro novo.
        await Http.EnviarAsync<long>(Post, "clientes", Pessoa("Titular Novo", cpf));
    }

    [Fact]
    public async Task Lista_de_clientes_esconde_o_cpf_e_ainda_acha_por_ele()
    {
        var cpf = Cpf();
        var id = await Http.EnviarAsync<long>(Post, "clientes", Pessoa("Titular Oculto", cpf));
        var achado = Assert.Single((await Http.ObterAsync<Pagina<ClienteResumo>>($"clientes?busca={cpf}")).Itens);
        Assert.Equal((id, $"***{cpf[3..9]}**"), (achado.Id, achado.Documento));
        Assert.Equal(cpf, (await Http.ObterAsync<ClienteDto>($"clientes/{id}")).Dados.Documento);
        Assert.Equal("11222333000181", Documento.Ocultar("11222333000181"));
    }

    [Fact]
    public async Task Prazo_de_guarda_aponta_so_quem_esta_parado_e_sem_pedido_aberto()
    {
        long parado = await Http.EnviarAsync<long>(Post, "clientes", Pessoa("Titular Parado", Cpf())), aberto = await Http.EnviarAsync<long>(Post, "clientes", Pessoa("Titular Aberto", Cpf())), recente = await Http.EnviarAsync<long>(Post, "clientes", Pessoa("Titular Recente", Cpf()));
        await PedidoAsync(aberto);
        await api.SqlAsync<long>($"with c as (update cliente set criado_em = now() - interval '61 months' where id in ({parado}, {aberto}) returning id), p as (update pedido set criado_em = now() - interval '61 months' where cliente_id = {aberto} returning id) select count(*) from c");
        await Http.EnviarAsync<Nada>(Put, "privacidade", new SalvarPrivacidade("Pessoa Encarregada", "dados@exemplo.com", null, 60));
        var p = await Http.ObterAsync<PrivacidadeDto>("privacidade");
        Assert.Contains(p.Vencidos, v => v.Id == parado);
        Assert.DoesNotContain(p.Vencidos, v => v.Id == aberto || v.Id == recente);
        Assert.Equal("validacao", await Http.FalharAsync(Put, "privacidade", new SalvarPrivacidade(null, " ", null, 0)));
    }

    [Fact]
    public async Task Aviso_e_publico_e_o_resto_e_so_do_administrador()
    {
        Assert.NotEqual("", (await api.Anonimo().ObterAsync<AvisoPrivacidade>("privacidade/aviso")).Empresa);
        using var operador = await api.CriarUsuarioAsync(NivelAcesso.OPERADOR);
        var cliente = await api.SqlAsync<long>("select min(id) from cliente");
        foreach (var (metodo, caminho) in new[] { (HttpMethod.Get, "privacidade"), (Post, $"privacidade/clientes/{cliente}/copia"), (Post, $"privacidade/clientes/{cliente}/eliminar"), (Post, "privacidade/usuarios/1/anonimizar") })
        {
            using var negado = await operador.ChamarAsync(metodo, caminho);
            Assert.Equal(HttpStatusCode.Forbidden, negado.StatusCode);
            using var anonimo = await api.Anonimo().ChamarAsync(metodo, caminho);
            Assert.Equal(HttpStatusCode.Unauthorized, anonimo.StatusCode);
        }
    }

    [Fact]
    public async Task Trocar_a_senha_encerra_as_outras_sessoes()
    {
        var login = $"t{Guid.NewGuid():N}"[..12];
        await Http.EnviarAsync<long>(Post, "usuarios", new SalvarUsuario(null, login, "senha-antiga-1", NivelAcesso.OPERADOR));
        using var celular = await api.EntrarAsync(login, "senha-antiga-1");
        using var mesa = await api.EntrarAsync(login, "senha-antiga-1");
        Assert.Equal("senha_atual_incorreta", await mesa.FalharAsync(Post, "auth/senha", new TrocarSenha("errada-errada", "senha-nova-123")));
        // O token guarda a hora em segundos.
        await Task.Delay(1100, TestContext.Current.CancellationToken);
        var nova = await mesa.EnviarAsync<SessaoDto>(Post, "auth/senha", new TrocarSenha("senha-antiga-1", "senha-nova-123"));
        foreach (var velha in new[] { celular, mesa })
        {
            using var r = await velha.ChamarAsync(HttpMethod.Get, "painel");
            Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
        }
        mesa.DefaultRequestHeaders.Authorization = new("Bearer", nova.Token);
        using (var r = await mesa.ChamarAsync(HttpMethod.Get, "painel")) Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        using var deNovo = await api.EntrarAsync(login, "senha-nova-123");
    }

    [Fact]
    public async Task Usuario_que_saiu_vira_numero_no_historico_e_nao_volta()
    {
        var login = $"s{Guid.NewGuid():N}"[..12];
        var id = await Http.EnviarAsync<long>(Post, "usuarios", new SalvarUsuario(null, login, "senha-de-saida", NivelAcesso.OPERADOR));
        using (var pessoa = await api.EntrarAsync(login, "senha-de-saida"))
            await pessoa.EnviarAsync<long>(Post, "estoque/lotes", new RegistrarLote(await api.SqlAsync<long>("select min(id) from caixa"), login, new DateOnly(2026, 6, 1), 1, null));
        Assert.Equal("usuario_em_uso", await Http.FalharAsync(Post, $"privacidade/usuarios/{id}/anonimizar"));
        await Http.EnviarAsync<long>(Put, $"usuarios/{id}", new SalvarUsuario(id, login, null, NivelAcesso.OPERADOR, false));
        await Http.EnviarAsync<Nada>(Post, $"privacidade/usuarios/{id}/anonimizar");
        Assert.Contains((await Http.ObterAsync<Pagina<MovimentoDto>>("estoque/movimentos?tamanho=200")).Itens, m => m.Usuario == $"usuario-{id}");
        Assert.Equal("nao_encontrado", await Http.FalharAsync(Put, $"usuarios/{id}", new SalvarUsuario(id, login, "senha-de-volta", NivelAcesso.OPERADOR, true)));
        Assert.Equal("credenciais_invalidas", await api.Anonimo().FalharAsync(Post, "auth/login", new Entrar($"usuario-{id}", "-")));
    }
}
