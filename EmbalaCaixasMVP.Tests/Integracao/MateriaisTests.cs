using System.Net;
using EmbalaCaixasMVP.Application.Cadastros;
using EmbalaCaixasMVP.Application.Comum;
using EmbalaCaixasMVP.Application.Estoque;
using EmbalaCaixasMVP.Application.Pedidos;
using EmbalaCaixasMVP.Application.Producao;
using EmbalaCaixasMVP.Domain.Comum;
using EmbalaCaixasMVP.Domain.Producao;

namespace EmbalaCaixasMVP.Tests.Integracao;

/// <summary>Etiquetas, composição, previsão de material, tintas, facas, aparas e sequência sugerida. Usa a demonstração em um banco próprio.</summary>
public sealed class MateriaisTests : IAsyncLifetime
{
    private static readonly HttpMethod Post = HttpMethod.Post, Put = HttpMethod.Put, Delete = HttpMethod.Delete;
    private static readonly DateOnly Dia = new(2026, 6, 1);
    private readonly ApiFixture _api = new();
    private HttpClient Http => _api.Admin;
    public ValueTask InitializeAsync() => _api.InitializeAsync();
    public ValueTask DisposeAsync() => _api.DisposeAsync();

    private Task<long> IdAsync(string tabela, string codigo) => _api.SqlAsync<long>($"select id from {tabela} where codigo = '{codigo}'");
    private async Task<long> PedidoAsync(long caixa, int fardos, DateOnly? prazo = null, bool urgente = false) =>
        await Http.EnviarAsync<long>(Post, "pedidos", new SalvarPedido(null, await _api.SqlAsync<long>("select min(id) from cliente"), prazo, null, [new(caixa, fardos)], Guid.NewGuid(), urgente));
    private async Task<long> NaFilaAsync(long caixa, int fardos, DateOnly? prazo = null, bool urgente = false)
    {
        var id = await PedidoAsync(caixa, fardos, prazo, urgente);
        await Http.EnviarAsync<Nada>(Post, $"pedidos/{id}/produzir");
        return id;
    }
    /// <summary>Papel próprio do teste: a fila da demonstração não mexe nele.</summary>
    private Task<long> PapelAsync(string codigo, UsoPapel uso, int largura = 2200) => Http.EnviarAsync<long>(Post, "papeis", new PapelDto { Codigo = codigo, Descricao = "Papel de teste", Uso = uso, Gramatura = uso == UsoPapel.CAPA ? 200 : 110, Largura = largura, ReposicaoDias = 10, Ativo = true });
    private static ComposicaoDto Chapa(string codigo, TipoOnda onda, params long[] papeis) => new() { Codigo = codigo, Descricao = "Chapa de teste", Onda = onda, Papeis = papeis };

    [Fact]
    public async Task Etiqueta_lida_leva_ao_cadastro_certo()
    {
        var lote = await _api.SqlAsync<long>("select min(id) from lote");
        var numero = await _api.SqlAsync<string>($"select numero from lote where id = {lote}");
        async Task<List<ItemEtiquetado>> Ler(string codigo) => await Http.ObterAsync<List<ItemEtiquetado>>($"etiquetas?codigo={Uri.EscapeDataString(codigo)}");
        foreach (var lido in new[] { $"L{lote}", $"l{lote}", $"http://192.168.0.10:5390/e/L{lote}", numero.ToLowerInvariant() })
            Assert.Equal((TipoEtiqueta.LOTE, lote), (await Ler(lido))[0] is var i ? (i.Tipo, i.Id) : default);
        Assert.Equal(TipoEtiqueta.FERRAMENTA, Assert.Single(await Ler("fc-08")).Tipo);
        Assert.Equal(TipoEtiqueta.TINTA, Assert.Single(await Ler("Preto")).Tipo);
        Assert.Equal(TipoEtiqueta.PRODUTO, Assert.Single(await Ler("cx 04")).Tipo);
        Assert.Empty(await Ler("L999999"));
        Assert.Empty(await Ler("' or 1=1 --"));
        // O mesmo código em dois cadastros mostra os dois.
        await Http.EnviarAsync<long>(Post, "tintas", new TintaDto { Codigo = "FC-08", Nome = "Tinta com código repetido" });
        Assert.Equal(2, (await Ler("FC-08")).Count);
    }

    [Fact]
    public async Task Composicao_confere_os_papeis_e_segura_a_onda()
    {
        long capa = await PapelAsync("TC", UsoPapel.CAPA), miolo = await PapelAsync("TM", UsoPapel.MIOLO), estreito = await PapelAsync("TE", UsoPapel.MIOLO, 1800);
        var id = await Http.EnviarAsync<long>(Post, "composicoes", Chapa("t-c", TipoOnda.C, capa, miolo, capa));
        var c = await Http.ObterAsync<ComposicaoDto>($"composicoes/{id}");
        Assert.Equal(("T-C", 557, 2200), (c.Codigo, c.Gramatura, c.Largura));
        Assert.Equal([capa, miolo, capa], c.Papeis);
        Assert.Equal("codigo_em_uso", await Http.FalharAsync(Post, "composicoes", Chapa("T-C", TipoOnda.C, capa, miolo, capa)));
        foreach (var errada in new[] { Chapa("X1", TipoOnda.C, capa, miolo), Chapa("X2", TipoOnda.C, miolo, miolo, capa), Chapa("X3", TipoOnda.C, capa, estreito, capa), Chapa("X4", TipoOnda.BC, capa, miolo, capa) })
            Assert.Equal("composicao_invalida", await Http.FalharAsync(Post, "composicoes", errada));

        // O produto só aceita composição da própria onda, e depois disso ela não muda de onda.
        var produto = await Http.ObterAsync<CaixaDto>($"caixas/{await IdAsync("caixa", "CX 14")}");
        await Http.EnviarAsync<long>(Put, $"caixas/{produto.Id}", produto with { ComposicaoId = id });
        Assert.Equal("T-C", (await Http.ObterAsync<CaixaDto>($"caixas/{produto.Id}")).Composicao);
        await Http.FalharAsync(Put, $"caixas/{await IdAsync("caixa", "CX 04")}", await Http.ObterAsync<CaixaDto>($"caixas/{await IdAsync("caixa", "CX 04")}") with { ComposicaoId = id });
        Assert.Equal("onda_em_uso", await Http.FalharAsync(Put, $"composicoes/{id}", Chapa("T-C", TipoOnda.B, capa, miolo, capa)));

        using var operador = await _api.CriarUsuarioAsync(NivelAcesso.OPERADOR);
        Assert.NotEmpty(await operador.ObterAsync<List<ComposicaoDto>>("composicoes"));
        using var r = await operador.ChamarAsync(Post, "composicoes", Chapa("OP", TipoOnda.C, capa, miolo, capa));
        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
    }

    [Fact]
    public async Task Papel_do_pedido_desconta_quem_esta_na_frente()
    {
        long capa = await PapelAsync("FC", UsoPapel.CAPA), miolo = await PapelAsync("FM", UsoPapel.MIOLO), caixa = await IdAsync("caixa", "CX 05A");
        var chapa = await Http.EnviarAsync<long>(Post, "composicoes", Chapa("FILA", TipoOnda.B, capa, miolo, capa));
        await _api.SqlAsync<object>($"update caixa set composicao_id = {chapa} where id = {caixa} returning id");
        await Http.EnviarAsync<long>(Post, "bobinas", new ReceberBobina(capa, "FC-1", null, Dia, 1500, null));

        async Task<MaterialDoPedido> De(long pedido, long papel) => (await Http.ObterAsync<MateriaisDoPedido>($"pedidos/{pedido}/materiais")).Papeis.Single(p => p.Id == papel);
        // A demonstração já tem dois pedidos deste produto na fila.
        var fila = (await Http.ObterAsync<MateriaisDaFila>("producao/materiais")).Papeis.Single(p => p.Id == capa);
        Assert.Equal(2, fila.Pedidos.Count);
        var novo = await PedidoAsync(caixa, 100);
        var rascunho = await De(novo, capa);
        Assert.Equal((Math.Max(0, 1500 - fila.Precisa), 0), (rascunho.Disponivel, rascunho.Usado));
        Assert.True(rascunho.Precisa > 0);

        // Urgente passa na frente: fica com o papel e a falta vai para trás.
        var urgente = await NaFilaAsync(caixa, 100, urgente: true);
        Assert.Equal((1500, 0), await De(urgente, capa) is var u ? (u.Disponivel, u.Falta) : default);
        fila = (await Http.ObterAsync<MateriaisDaFila>("producao/materiais")).Papeis.Single(p => p.Id == capa);
        Assert.Equal(urgente, fila.Pedidos[0].PedidoId);
        Assert.Equal(fila.Falta, fila.Pedidos.Sum(p => p.Falta));
        // O dobro de fardos usa o dobro de papel, a menos do arredondamento.
        Assert.InRange((await De(await PedidoAsync(caixa, 200), capa)).Precisa, rascunho.Precisa * 2 - 3, rascunho.Precisa * 2 + 3);

        // Uso pesado da bobina aparece no pedido, e a compra de reposição conta a fila.
        await Http.EnviarAsync<Nada>(Post, $"bobinas/{await _api.SqlAsync<long>("select id from bobina where codigo = 'FC-1'")}/consumo", new ConsumirBobina(await _api.SqlAsync<long>("select id from bobina where codigo = 'FC-1'"), 1300, urgente));
        Assert.Equal(200, (await De(urgente, capa)).Usado);
        Assert.True((await Http.ObterAsync<AnaliseEstoque>("estoque/analise")).Papeis.Single(p => p.Id == miolo).Falta > 0);

        // Sem composição, diz por quê em vez de inventar.
        await _api.SqlAsync<object>($"update caixa set composicao_id = null where id = {caixa} returning id");
        Assert.Contains("composição", (await Http.ObterAsync<MateriaisDoPedido>($"pedidos/{urgente}/materiais")).Produtos.Single().Problema);
        Assert.Contains((await Http.ObterAsync<MateriaisDaFila>("producao/materiais")).SemPrevisao, x => x.PedidoId == urgente);
    }

    [Fact]
    public async Task Tinta_entra_por_peso_e_sai_pela_sobra()
    {
        var id = await Http.EnviarAsync<long>(Post, "tintas", new TintaDto { Codigo = "ROSA", Nome = "Rosa", Tom = 4, GastoGM2 = 7.5m });
        var pedido = await _api.SqlAsync<long>("select min(id) from pedido");
        Task Mover(HttpClient http, TipoMovimentoPapel tipo, int gramas, long? p = null, string? motivo = null) => http.EnviarAsync<Nada>(Post, $"tintas/{id}/movimento", new MovimentarTinta(id, tipo, gramas, p, motivo));
        using var operador = await _api.CriarUsuarioAsync(NivelAcesso.OPERADOR);
        await Mover(operador, TipoMovimentoPapel.ENTRADA, 20000);
        await Mover(operador, TipoMovimentoPapel.CONSUMO, 17400, pedido);
        Assert.Equal("sobra_invalida", await operador.FalharAsync(Post, $"tintas/{id}/movimento", new MovimentarTinta(id, TipoMovimentoPapel.CONSUMO, 18000, null, null)));
        Assert.Equal("so_administrador", await operador.FalharAsync(Post, $"tintas/{id}/movimento", new MovimentarTinta(id, TipoMovimentoPapel.AJUSTE, 1000, null, "Balança")));
        Assert.Equal("validacao", await Http.FalharAsync(Post, $"tintas/{id}/movimento", new MovimentarTinta(id, TipoMovimentoPapel.AJUSTE, 1000, null, null)));
        await Mover(Http, TipoMovimentoPapel.AJUSTE, 17000, motivo: "Derramou");
        var d = await Http.ObterAsync<TintaDetalhe>($"tintas/{id}");
        Assert.Equal(17000, d.Tinta.SaldoG);
        Assert.Equal([-400, -2600, 20000], d.Movimentos.Select(m => m.Gramas));
        Assert.Equal(2600, (await Http.ObterAsync<MateriaisDoPedido>($"pedidos/{pedido}/materiais")).Tintas.Single(t => t.Id == id).Usado);
    }

    [Fact]
    public async Task Faca_conta_as_batidas_das_etapas_e_em_manutencao_para_o_produto()
    {
        long produto = await IdAsync("caixa", "CV 08"), outro = await IdAsync("caixa", "CX 04");
        var faca = await Http.EnviarAsync<long>(Post, "ferramentas", new FerramentaDto { Codigo = "fc-t", Descricao = "Faca de teste", Tipo = TipoFerramenta.FACA, BatidasAntes = 10, VidaBatidas = 100, Produtos = [produto] });
        Assert.Equal("produto_sem_faca", await Http.FalharAsync(Put, $"ferramentas/{faca}", new FerramentaDto { Codigo = "FC-T", Descricao = "x", Tipo = TipoFerramenta.FACA, Produtos = [outro] }));
        // 40 fardos de 25 peças, quatro por chapa.
        var porFardo = await _api.SqlAsync<int>($"select caixas_por_fardo from caixa where id = {produto}");
        await _api.SqlAsync<object>($"""
            insert into pedido_etapa (pedido_id, caixa_id, ordem, operacoes, maquina_id, rodada, fardos, preparo_minutos, producao_minutos, iniciada_em, iniciada_por, concluida_em, concluida_por)
            values ({await _api.SqlAsync<long>("select min(id) from pedido")}, {produto}, 1, 8, {await IdAsync("maquina", "CVP-01")}, 1, 40, 2, 10, now(), 1, now() + interval '1 minute', 1) returning pedido_id
            """);
        var f = await Http.ObterAsync<FerramentaDto>($"ferramentas/{faca}");
        Assert.Equal((10 + (40 * porFardo + 3) / 4, true), (f.Batidas, f.RevisaoVencida));

        // Com a única outra faca também parada, o produto sai da sequência.
        var pedido = await NaFilaAsync(produto, 900);
        Assert.DoesNotContain((await Http.ObterAsync<ProgramacaoDto>("producao/programacao")).Parados, p => p.PedidoId == pedido && p.Motivo.Contains("faca"));
        foreach (var x in new[] { faca, await IdAsync("ferramenta", "FC-08") }) await Http.EnviarAsync<Nada>(Put, $"ferramentas/{x}/situacao", new MudarSituacaoFerramenta(x, SituacaoFerramenta.MANUTENCAO));
        Assert.Contains((await Http.ObterAsync<ProgramacaoDto>("producao/programacao")).Parados, p => p.PedidoId == pedido && p.Motivo.Contains("faca"));
        await Http.EnviarAsync<Nada>(Post, $"ferramentas/{faca}/revisao");
        f = await Http.ObterAsync<FerramentaDto>($"ferramentas/{faca}");
        Assert.Equal((SituacaoFerramenta.DISPONIVEL, 0), (f.Situacao, f.BatidasAntes));
    }

    [Fact]
    public async Task Apara_soma_por_origem_e_a_retirada_nao_passa_do_patio()
    {
        var antes = (await Http.ObterAsync<PainelAparas>("aparas")).Resumo;
        var hoje = await _api.SqlAsync<DateOnly>("select (now() at time zone 'America/Sao_Paulo')::date");
        var id = await Http.EnviarAsync<long>(Post, "aparas", new RegistrarApara(TipoApara.GERADA, hoje, 70, OrigemApara.OUTRA, await IdAsync("maquina", "OND-01"), null, "Teste"));
        var r = (await Http.ObterAsync<PainelAparas>("aparas")).Resumo;
        Assert.Equal((antes.Kg + 70, antes.NoPatioKg + 70, 70), (r.Kg, r.NoPatioKg, r.Origens.Single(o => o.Origem == OrigemApara.OUTRA).Kg));
        Assert.True(r.EvitavelPct < r.Pct);
        Assert.Equal("sem_aparas", await Http.FalharAsync(Post, "aparas", new RegistrarApara(TipoApara.RETIRADA, hoje, r.NoPatioKg + 1, null, null, null, null)));
        Assert.Equal("validacao", await Http.FalharAsync(Post, "aparas", new RegistrarApara(TipoApara.GERADA, hoje, 5, null, null, null, null)));
        await Http.EnviarAsync<long>(Post, "aparas", new RegistrarApara(TipoApara.RETIRADA, hoje, r.NoPatioKg, null, null, null, null));
        Assert.Equal("sem_aparas", await Http.FalharAsync(Delete, $"aparas/{id}"));
        using var operador = await _api.CriarUsuarioAsync(NivelAcesso.OPERADOR);
        using var negado = await operador.ChamarAsync(Delete, $"aparas/{id}");
        Assert.Equal(HttpStatusCode.Forbidden, negado.StatusCode);
    }

    [Fact]
    public async Task Sequencia_adotada_muda_as_maquinas_sem_mudar_a_fila()
    {
        var fila = (await Http.ObterAsync<FilaDto>("producao/fila")).Pedidos.Select(p => p.Id).ToList();
        var plano = await Http.ObterAsync<ProgramacaoDto>("producao/programacao");
        Assert.Null(plano.SequenciaEm);
        Assert.NotEmpty(plano.Maquinas);
        Assert.True(plano.Sugerida.PreparoMinutos < plano.Fila.PreparoMinutos, "Na demonstração, juntar os parecidos tem de economizar preparo.");
        Assert.True(plano.Sugerida.AtrasoMinutos <= plano.Fila.AtrasoMinutos);

        await Http.EnviarAsync<Nada>(Post, "producao/programacao");
        var carga = await Http.ObterAsync<CargaDasMaquinas>("producao/maquinas");
        Assert.NotNull(carga.SequenciaEm);
        foreach (var m in plano.Maquinas)
            Assert.Equal(m.Tarefas.Select(t => (t.PedidoId, t.CaixaId, t.Ordem)), carga.Maquinas.Single(x => x.Id == m.Id).Tarefas.Where(t => plano.Parados.All(p => (p.PedidoId, p.Codigo) != (t.PedidoId, t.Codigo))).Select(t => (t.PedidoId, t.CaixaId, t.Ordem)));
        Assert.Equal(fila, (await Http.ObterAsync<FilaDto>("producao/fila")).Pedidos.Select(p => p.Id));

        // Pedido novo entra no fim; urgente novo, na frente.
        var caixa = await IdAsync("caixa", "CX 05P");
        long comum = await NaFilaAsync(caixa, 30), urgente = await NaFilaAsync(caixa, 30, urgente: true);
        var onduladeira = (await Http.ObterAsync<CargaDasMaquinas>("producao/maquinas")).Maquinas.Single(m => m.Nome == "Onduladeira").Tarefas.Select(t => t.PedidoId).ToList();
        Assert.Equal((urgente, comum), (onduladeira[0], onduladeira[^1]));

        // Etapa iniciada fica onde está quando a sequência é adotada de novo.
        var primeira = (await Http.ObterAsync<ProcessoPedido>($"pedidos/{urgente}/processo")).Produtos.Single().Etapas[0];
        await Http.EnviarAsync<Nada>(Post, $"pedidos/{urgente}/processo/etapa", new RegistrarEtapa(urgente, caixa, primeira.Ordem, primeira.MaquinaId!.Value, AcoesEtapa.INICIAR));
        await Http.EnviarAsync<Nada>(Post, "producao/programacao");
        plano = await Http.ObterAsync<ProgramacaoDto>("producao/programacao");
        Assert.True(plano.Maquinas.Single(m => m.Nome == "Onduladeira").Tarefas[0] is { EmAndamento: true } t0 && t0.PedidoId == urgente);

        await Http.EnviarAsync<Nada>(Delete, "producao/programacao");
        Assert.Null((await Http.ObterAsync<CargaDasMaquinas>("producao/maquinas")).SequenciaEm);
        Assert.Equal(0L, await _api.SqlAsync<long>("select count(*) from pedido_etapa where sequencia is not null"));
    }

    [Fact]
    public async Task Falta_de_papel_tira_o_pedido_da_sequencia()
    {
        long capa = await PapelAsync("SC", UsoPapel.CAPA), miolo = await PapelAsync("SM", UsoPapel.MIOLO), caixa = await IdAsync("caixa", "CX 13");
        var chapa = await Http.EnviarAsync<long>(Post, "composicoes", Chapa("SEM", TipoOnda.C, capa, miolo, capa));
        await _api.SqlAsync<object>($"update caixa set composicao_id = {chapa} where id = {caixa} returning id");
        var pedido = await NaFilaAsync(caixa, 50);
        var plano = await Http.ObterAsync<ProgramacaoDto>("producao/programacao");
        Assert.Contains(plano.Parados, p => p.PedidoId == pedido && p.Motivo.Contains("do papel S"));
        Assert.DoesNotContain(plano.Pedidos, p => p.PedidoId == pedido);
        foreach (var (papel, codigo) in new[] { (capa, "SC-1"), (miolo, "SM-1") }) await Http.EnviarAsync<long>(Post, "bobinas", new ReceberBobina(papel, codigo, null, Dia, 9000, null));
        Assert.Contains((await Http.ObterAsync<ProgramacaoDto>("producao/programacao")).Pedidos, p => p.PedidoId == pedido);
    }
}
