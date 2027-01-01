using System.Net;
using EmbalaCaixasMVP.Application.Cadastros;
using EmbalaCaixasMVP.Application.Estoque;
using EmbalaCaixasMVP.Application.Pedidos;
using EmbalaCaixasMVP.Application.Producao;
using EmbalaCaixasMVP.Domain.Comum;
using EmbalaCaixasMVP.Domain.Producao;

namespace EmbalaCaixasMVP.Tests.Integracao;

/// <summary>Cadastro de máquinas e o processo de fabricação de um pedido, da fila até o lote. Usa a fábrica de demonstração em um banco próprio.</summary>
public sealed class MaquinaTests : IAsyncLifetime
{
    private static readonly HttpMethod Post = HttpMethod.Post, Put = HttpMethod.Put;
    private readonly ApiFixture _api = new();
    private HttpClient Http => _api.Admin;
    public ValueTask InitializeAsync() => _api.InitializeAsync();
    public ValueTask DisposeAsync() => _api.DisposeAsync();

    private static MaquinaDto Flexo(string codigo) => new() { Codigo = codigo, Nome = "Flexo nova", Tipo = TipoMaquina.IMPRESSORA_FLEXO, Operacoes = Operacao.IMPRIMIR, LarguraMax = 2400, ComprimentoMax = 1200, Ondas = OndasAceitas.TODAS, Cores = 4, Velocidade = 100,
        PreparoMinutos = 10, CustoHora = 99.5m, Fabricante = "Marca", Ano = 2020, Ficha = new() { ["anilox_linhas_cm"] = 120.5m } };

    [Fact]
    public async Task Cadastro_guarda_tudo_e_recusa_o_que_nao_combina()
    {
        var id = await Http.EnviarAsync<long>(Post, "maquinas", Flexo("fx-9"));
        var m = await Http.ObterAsync<MaquinaDto>($"maquinas/{id}");
        Assert.Equal(("FX-9", Operacao.IMPRIMIR, OndasAceitas.TODAS, 120.5m, 99.5m, 2400), (m.Codigo, m.Operacoes, m.Ondas, m.Ficha["anilox_linhas_cm"], m.CustoHora, m.LarguraMax));
        await Http.EnviarAsync<long>(Put, $"maquinas/{id}", m with { Situacao = SituacaoMaquina.MANUTENCAO, Operacoes = Operacao.IMPRIMIR | Operacao.ENTALHAR });
        Assert.Equal(SituacaoMaquina.MANUTENCAO, (await Http.ObterAsync<MaquinaDto>($"maquinas/{id}")).Situacao);

        Assert.Equal("codigo_em_uso", await Http.FalharAsync(Post, "maquinas", Flexo("FX-9")));
        Assert.Equal("tipo_fixo", await Http.FalharAsync(Put, $"maquinas/{id}", m with { Tipo = TipoMaquina.SLOTTER, Operacoes = Operacao.ENTALHAR, Ficha = [] }));
        foreach (var errada in new[] { Flexo("E1") with { Operacoes = Operacao.COLAR }, Flexo("E2") with { Cores = 0 }, Flexo("E3") with { LarguraMin = 3000 }, Flexo("E4") with { Velocidade = null }, Flexo("E5") with { Ficha = new() { ["bobina_peso_kg"] = 1 } }, Flexo("E6") with { LinhaId = 1 } })
            Assert.Equal("validacao", await Http.FalharAsync(Post, "maquinas", errada));
        Assert.Equal("linha_invalida", await Http.FalharAsync(Post, "maquinas", new MaquinaDto { Codigo = "C1", Nome = "Forno", Tipo = TipoMaquina.COLADEIRA_DUPLA, LinhaId = id }));

        var operador = await _api.CriarUsuarioAsync(NivelAcesso.OPERADOR);
        Assert.NotEmpty(await operador.ObterAsync<List<MaquinaDto>>("maquinas"));
        using var r = await operador.ChamarAsync(Post, "maquinas", Flexo("OP"));
        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
    }

    [Fact]
    public async Task Pedido_mostra_por_quais_maquinas_passa_e_guarda_o_processo_na_fila()
    {
        var caixa = await _api.SqlAsync<long>("select id from caixa where codigo = 'CX 04'");
        var maquinas = (await Http.ObterAsync<List<MaquinaDto>>("maquinas")).ToDictionary(m => m.Codigo);
        var id = await Http.EnviarAsync<long>(Post, "pedidos", new SalvarPedido(null, await _api.SqlAsync<long>("select min(id) from cliente"), null, null, [new(caixa, 3000)], Guid.NewGuid()));

        var previa = await Http.ObterAsync<ProcessoPedido>($"pedidos/{id}/processo");
        Assert.False(previa.Gravado);
        Assert.Equal(["Onduladeira", "Linha FFG", "Amarradeira 1"], previa.Produtos.Single().Etapas.Select(e => e.Maquina));
        Assert.Equal("pedido_fora_da_fila", await Http.FalharAsync(Post, $"pedidos/{id}/processo/refazer"));

        await Http.EnviarAsync<Nada>(Post, $"pedidos/{id}/produzir");
        var produto = (await Http.ObterAsync<ProcessoPedido>($"pedidos/{id}/processo")).Produtos.Single();
        Assert.InRange(produto.Produzir, 1, 2999);

        // Trocar a FFG pela flexo refaz o entalhe e a colagem em volta dela.
        await Http.EnviarAsync<Nada>(Post, $"pedidos/{id}/processo/maquina", new TrocarMaquina(id, caixa, Operacao.IMPRIMIR, maquinas["FLX-01"].Id));
        var trocado = await Http.ObterAsync<ProcessoPedido>($"pedidos/{id}/processo");
        Assert.True(trocado.Gravado);
        Assert.True(trocado.Produtos.Single().Completo);
        Assert.Equal("Flexo 1", trocado.Produtos.Single().Etapas.Single(e => e.Escolhida).Maquina);
        Assert.Equal("maquina_nao_serve", await Http.FalharAsync(Post, $"pedidos/{id}/processo/maquina", new TrocarMaquina(id, caixa, Operacao.IMPRIMIR, maquinas["SLT-01"].Id)));

        // A FFG serve para colar quando também entalha, e uma escolha antiga não impede a nova.
        await Http.EnviarAsync<Nada>(Post, $"pedidos/{id}/processo/maquina", new TrocarMaquina(id, caixa, Operacao.ENTALHAR, maquinas["SLT-01"].Id));
        await Http.EnviarAsync<Nada>(Post, $"pedidos/{id}/processo/maquina", new TrocarMaquina(id, caixa, Operacao.COLAR, maquinas["FFG-01"].Id));
        var comFfg = (await Http.ObterAsync<ProcessoPedido>($"pedidos/{id}/processo")).Produtos.Single();
        Assert.True(comFfg.Completo);
        Assert.True(comFfg.Etapas.Single(e => e.Maquina == "Linha FFG").Operacoes.HasFlag(Operacao.ENTALHAR | Operacao.COLAR));
        await Http.EnviarAsync<Nada>(Post, $"pedidos/{id}/processo/maquina", new TrocarMaquina(id, caixa, Operacao.IMPRIMIR, maquinas["FLX-01"].Id));

        // Máquina que para depois vira aviso; refazer desvia dela.
        await Http.EnviarAsync<long>(Put, $"maquinas/{maquinas["FLX-01"].Id}", maquinas["FLX-01"] with { Situacao = SituacaoMaquina.MANUTENCAO });
        Assert.Contains((await Http.ObterAsync<CargaDasMaquinas>("producao/maquinas")).Pendencias, p => p.PedidoId == id);
        await Http.EnviarAsync<Nada>(Post, $"pedidos/{id}/processo/refazer");
        var carga = await Http.ObterAsync<CargaDasMaquinas>("producao/maquinas");
        Assert.DoesNotContain(carga.Pendencias, p => p.PedidoId == id);
        Assert.Contains(carga.Maquinas.Single(m => m.Nome == "Linha FFG").Tarefas, t => t.PedidoId == id && t.Minutos > 0);
        Assert.Contains("Linha FFG", (await Http.ObterAsync<FilaDto>("producao/fila")).Produzir.Single(p => p.CaixaId == caixa).Passagem);

        // Lote completo tira o pedido das máquinas, e o processo usado fica guardado.
        await Http.EnviarAsync<long>(Post, "estoque/lotes", new RegistrarLote(caixa, "PROC-1", new DateOnly(2026, 6, 1), 3000, null));
        Assert.DoesNotContain((await Http.ObterAsync<CargaDasMaquinas>("producao/maquinas")).Maquinas.SelectMany(m => m.Tarefas), t => t.PedidoId == id);
        Assert.True((await Http.ObterAsync<ProcessoPedido>($"pedidos/{id}/processo")).Gravado);
    }

    [Fact]
    public async Task Voltar_a_rascunho_apaga_o_processo()
    {
        var caixa = await _api.SqlAsync<long>("select id from caixa where codigo = 'CX 24'");
        var id = await Http.EnviarAsync<long>(Post, "pedidos", new SalvarPedido(null, await _api.SqlAsync<long>("select min(id) from cliente"), null, null, [new(caixa, 10)], Guid.NewGuid()));
        await Http.EnviarAsync<Nada>(Post, $"pedidos/{id}/produzir");
        Assert.True(await _api.SqlAsync<long>($"select count(*) from pedido_etapa where pedido_id = {id}") > 3);
        await Http.EnviarAsync<Nada>(Post, $"pedidos/{id}/rascunho");
        Assert.Equal(0, await _api.SqlAsync<long>($"select count(*) from pedido_etapa where pedido_id = {id}"));
    }

    private async Task<long> NaFilaAsync(long caixa, int fardos)
    {
        var id = await Http.EnviarAsync<long>(Post, "pedidos", new SalvarPedido(null, await _api.SqlAsync<long>("select min(id) from cliente"), null, null, [new(caixa, fardos)], Guid.NewGuid()));
        await Http.EnviarAsync<Nada>(Post, $"pedidos/{id}/produzir");
        return id;
    }

    private async Task<ProcessoProduto> ProcessoAsync(long id) => (await Http.ObterAsync<ProcessoPedido>($"pedidos/{id}/processo")).Produtos.Single();

    private static RegistrarEtapa Registro(long id, ProcessoProduto x, int ordem, AcoesEtapa acao) => new(id, x.CaixaId, ordem, x.Etapas[ordem - 1].MaquinaId!.Value, acao);

    [Fact]
    public async Task Etapas_sao_registradas_na_ordem_ate_o_lote()
    {
        var caixa = await _api.SqlAsync<long>("select id from caixa where codigo = 'CX 24'");
        var (id, outro) = (await NaFilaAsync(caixa, 40), await NaFilaAsync(caixa, 20));
        var x = await ProcessoAsync(id);
        Assert.Equal(5, x.Etapas.Count);
        Assert.Equal(AcoesEtapa.INICIAR, x.Etapas[0].Acoes);
        Assert.All(x.Etapas.Skip(1), e => Assert.Equal(AcoesEtapa.NENHUMA, e.Acoes));
        Task Registrar(int ordem, AcoesEtapa acao) => Http.EnviarAsync<Nada>(Post, $"pedidos/{id}/processo/etapa", Registro(id, x, ordem, acao));
        Task<string?> Recusar(long pedido, int ordem, AcoesEtapa acao) => Http.FalharAsync(Post, $"pedidos/{pedido}/processo/etapa", Registro(pedido, x, ordem, acao))!;

        Assert.Equal("registro_invalido", await Recusar(id, 2, AcoesEtapa.INICIAR));
        Assert.Equal("registro_invalido", await Recusar(id, 1, AcoesEtapa.CONCLUIR));
        Assert.Equal("validacao", await Recusar(id, 1, AcoesEtapa.INICIAR | AcoesEtapa.CONCLUIR));
        await Registrar(1, AcoesEtapa.INICIAR);
        Assert.Equal("registro_invalido", await Recusar(id, 1, AcoesEtapa.INICIAR));
        Assert.Equal("maquina_ocupada", await Recusar(outro, 1, AcoesEtapa.INICIAR));
        Assert.Equal("producao_iniciada", await Http.FalharAsync(Post, $"pedidos/{id}/rascunho"));
        Assert.Equal("etapa_em_andamento", await Http.FalharAsync(Post, $"pedidos/{id}/cancelar"));
        Assert.Equal("etapa_iniciada", await Http.FalharAsync(Post, $"pedidos/{id}/processo/maquina", new TrocarMaquina(id, caixa, Operacao.ONDULAR, x.Etapas[0].MaquinaId!.Value)));
        Assert.Equal("processo_mudou", await Http.FalharAsync(Post, $"pedidos/{id}/processo/etapa", Registro(id, x, 1, AcoesEtapa.CONCLUIR) with { MaquinaId = x.Etapas[1].MaquinaId!.Value }));

        // A segunda pode começar com a primeira andando, mas não terminar antes dela.
        await Registrar(2, AcoesEtapa.INICIAR);
        Assert.Equal("registro_invalido", await Recusar(id, 2, AcoesEtapa.CONCLUIR));
        Assert.Equal("registro_invalido", await Recusar(id, 1, AcoesEtapa.DESFAZER));
        await Registrar(2, AcoesEtapa.DESFAZER);
        await _api.SqlAsync<long>($"with u as (update pedido_etapa set iniciada_em = iniciada_em - interval '90 minutes' where pedido_id = {id} and ordem = 1 returning 1) select count(*) from u");
        var carga = await Http.ObterAsync<CargaDasMaquinas>("producao/maquinas");
        var onduladeira = carga.Maquinas.Single(m => m.Nome == "Onduladeira").Tarefas;
        Assert.Equal((id, AcoesEtapa.CONCLUIR | AcoesEtapa.DESFAZER), (onduladeira[0].PedidoId, onduladeira[0].Acoes));
        Assert.InRange(onduladeira[0].DecorridoMinutos, 90, 95);
        Assert.Equal(0, onduladeira.Single(t => t.PedidoId == outro).PreparoMinutos);
        Assert.All(onduladeira.Skip(1), t => Assert.Equal(AcoesEtapa.NENHUMA, t.Acoes));
        Assert.Contains("CX 24 em Onduladeira", (await Http.ObterAsync<FilaDto>("producao/fila")).Pedidos.Single(p => p.Id == id).Agora);

        await Registrar(1, AcoesEtapa.CONCLUIR);
        // Mudar o cadastro depois não muda o que foi previsto, e refazer não mexe no que foi feito.
        var previsto = (await ProcessoAsync(id)).Etapas[0].Minutos;
        var linha = await Http.ObterAsync<MaquinaDto>($"maquinas/{x.Etapas[0].MaquinaId}");
        await Http.EnviarAsync<long>(Put, $"maquinas/{linha.Id}", linha with { Velocidade = 10, PreparoMinutos = 300 });
        await Http.EnviarAsync<Nada>(Post, $"pedidos/{id}/processo/refazer");
        x = await ProcessoAsync(id);
        Assert.Equal(previsto, x.Etapas[0].Minutos);
        Assert.InRange(x.Etapas[0].Registro!.Minutos!.Value, 90, 95);
        Assert.Equal("admin", x.Etapas[0].Registro!.ConcluidaPor);
        var historico = (await Http.ObterAsync<CargaDasMaquinas>("producao/maquinas")).Maquinas.Single(m => m.Id == linha.Id).Historico!;
        Assert.Equal((1, previsto), (historico.Etapas, historico.PrevistoMinutos));
        Assert.InRange(historico.RealMinutos, 90, 95);

        for (var i = 2; i <= 5; i++) { await Registrar(i, AcoesEtapa.INICIAR); await Registrar(i, AcoesEtapa.CONCLUIR); }
        Assert.True((await ProcessoAsync(id)).Concluido);

        // O lote veio menor: uma passada nova recomeça só o que falta e guarda a anterior.
        await Http.EnviarAsync<long>(Post, "estoque/lotes", new RegistrarLote(caixa, "ETP-1", new DateOnly(2026, 6, 1), 30, null));
        var falta = (await ProcessoAsync(id)).Produzir;
        if (falta > 0)
        {
            await Http.EnviarAsync<Nada>(Post, $"pedidos/{id}/processo/nova-passada", new NovaPassada(id, caixa));
            x = await ProcessoAsync(id);
            Assert.Equal((2, falta), (x.Rodada, x.Produzir));
            Assert.All(x.Etapas, e => Assert.Null(e.Registro));
            Assert.Equal("passada_em_andamento", await Http.FalharAsync(Post, $"pedidos/{id}/processo/nova-passada", new NovaPassada(id, caixa)));
            Assert.Equal(5, await _api.SqlAsync<long>($"select count(*) from pedido_etapa where pedido_id = {id} and rodada = 1 and concluida_em is not null"));
            await Registrar(1, AcoesEtapa.INICIAR);
        }
        Assert.True(falta > 0);

        // O pedido sai da fila com a etapa aberta: ela continua na máquina e ainda pode ser concluída.
        await Http.EnviarAsync<long>(Post, "estoque/lotes", new RegistrarLote(caixa, "ETP-2", new DateOnly(2026, 6, 2), 500, null));
        Assert.NotEqual(StatusPedido.NA_FILA, (await Http.ObterAsync<PedidoDto>($"pedidos/{id}")).Status);
        Assert.Equal(AcoesEtapa.CONCLUIR, (await Http.ObterAsync<CargaDasMaquinas>("producao/maquinas")).Maquinas.Single(m => m.Id == linha.Id).Tarefas[0].Acoes);
        await Registrar(1, AcoesEtapa.CONCLUIR);
        Assert.Equal("registro_invalido", await Recusar(id, 1, AcoesEtapa.DESFAZER));
    }

    [Fact]
    public async Task Dois_inicios_ao_mesmo_tempo_na_mesma_maquina_so_um_vale()
    {
        var caixa = await _api.SqlAsync<long>("select id from caixa where codigo = 'CX 24'");
        long[] ids = [await NaFilaAsync(caixa, 5), await NaFilaAsync(caixa, 6), await NaFilaAsync(caixa, 7)];
        var x = await ProcessoAsync(ids[0]);
        var respostas = await Task.WhenAll(ids.Select(id => Http.ChamarAsync(Post, $"pedidos/{id}/processo/etapa", Registro(id, x, 1, AcoesEtapa.INICIAR))));
        Assert.Single(respostas, r => r.IsSuccessStatusCode);
        Assert.DoesNotContain(respostas, r => (int)r.StatusCode >= 500);
        Assert.Equal(1, await _api.SqlAsync<long>("select count(*) from pedido_etapa where iniciada_em is not null"));
    }
}
