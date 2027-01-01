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
        Assert.Equal((id, AcoesEtapa.CONCLUIR | AcoesEtapa.DESFAZER | AcoesEtapa.PAUSAR), (onduladeira[0].PedidoId, onduladeira[0].Acoes));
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
        Assert.Equal(AcoesEtapa.CONCLUIR | AcoesEtapa.PAUSAR, (await Http.ObterAsync<CargaDasMaquinas>("producao/maquinas")).Maquinas.Single(m => m.Id == linha.Id).Tarefas[0].Acoes);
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

    [Fact]
    public async Task Pausa_sai_do_tempo_real_e_so_outro_pedido_libera_a_maquina()
    {
        var caixa = await _api.SqlAsync<long>("select id from caixa where codigo = 'CX 24'");
        var (id, outro) = (await NaFilaAsync(caixa, 40), await NaFilaAsync(caixa, 20));
        var x = await ProcessoAsync(id);
        Task Registrar(long pedido, AcoesEtapa acao, MotivoPausa? motivo = null, string? obs = null) => Http.EnviarAsync<Nada>(Post, $"pedidos/{pedido}/processo/etapa", Registro(pedido, x, 1, acao) with { Motivo = motivo, Observacao = obs });
        async Task<string?> Recusar(long pedido, AcoesEtapa acao, MotivoPausa? motivo = null) => await Http.FalharAsync(Post, $"pedidos/{pedido}/processo/etapa", Registro(pedido, x, 1, acao) with { Motivo = motivo });
        async Task<EtapaDto> EtapaAsync(long pedido) => (await ProcessoAsync(pedido)).Etapas[0];
        // Recua os registros, para haver tempo a contar.
        Task Passar(int minutos) => _api.SqlAsync<long>($"with p as (update etapa_pausa set iniciada_em = iniciada_em - interval '{minutos} min', encerrada_em = encerrada_em - interval '{minutos} min' where pedido_id = {id} returning 1), e as (update pedido_etapa set iniciada_em = iniciada_em - interval '{minutos} min' where pedido_id = {id} and iniciada_em is not null returning 1) select (select count(*) from p) + (select count(*) from e)");

        Assert.Equal("registro_invalido", await Recusar(id, AcoesEtapa.PAUSAR, MotivoPausa.QUEBRA));
        await Registrar(id, AcoesEtapa.INICIAR);
        Assert.Equal("validacao", await Recusar(id, AcoesEtapa.PAUSAR));
        Assert.Equal("validacao", await Recusar(id, AcoesEtapa.PAUSAR, MotivoPausa.OUTRO));
        Assert.Equal("registro_invalido", await Recusar(id, AcoesEtapa.RETOMAR));
        await Passar(30);
        await Registrar(id, AcoesEtapa.PAUSAR, MotivoPausa.FALTA_MATERIAL, " bobina ");
        await Passar(60);

        // Parada, continua ocupando a máquina e não conta tempo.
        var parada = await EtapaAsync(id);
        Assert.Equal(AcoesEtapa.RETOMAR | AcoesEtapa.DESFAZER, parada.Acoes);
        Assert.Equal((MotivoPausa.FALTA_MATERIAL, "bobina"), (parada.Registro!.Pausa!.Motivo, parada.Registro.Pausa.Observacao));
        Assert.Equal("registro_invalido", await Recusar(id, AcoesEtapa.CONCLUIR));
        Assert.Equal("registro_invalido", await Recusar(id, AcoesEtapa.PAUSAR, MotivoPausa.QUEBRA));
        Assert.Equal("maquina_ocupada", await Recusar(outro, AcoesEtapa.INICIAR));
        Assert.Contains("CX 24 em Onduladeira, em pausa", (await Http.ObterAsync<FilaDto>("producao/fila")).Pedidos.Single(p => p.Id == id).Agora);
        var linha = (await Http.ObterAsync<CargaDasMaquinas>("producao/maquinas")).Maquinas.Single(m => m.Nome == "Onduladeira");
        Assert.InRange(linha.Tarefas[0].DecorridoMinutos, 30, 32);
        Assert.Equal((MotivoPausa.FALTA_MATERIAL, 1), (linha.Paradas.Single().Motivo, linha.Paradas.Single().Vezes));
        Assert.InRange(linha.Paradas.Single().Minutos, 60, 62);
        await Registrar(id, AcoesEtapa.RETOMAR);

        // Outro pedido na frente: a máquina fica livre, e quem parou só volta quando ela desocupar.
        await Registrar(id, AcoesEtapa.PAUSAR, MotivoPausa.OUTRO_PEDIDO);
        await Registrar(outro, AcoesEtapa.INICIAR);
        Assert.Equal("maquina_ocupada", await Recusar(id, AcoesEtapa.RETOMAR));
        Assert.Equal("maquina_ocupada", await Recusar(id, AcoesEtapa.DESFAZER));
        linha = (await Http.ObterAsync<CargaDasMaquinas>("producao/maquinas")).Maquinas.Single(m => m.Nome == "Onduladeira");
        Assert.Equal([outro, id], linha.Tarefas.Take(2).Select(t => t.PedidoId));
        Assert.Equal(AcoesEtapa.NENHUMA, linha.Tarefas[1].Acoes);
        Assert.Single(linha.Paradas);
        await Registrar(outro, AcoesEtapa.CONCLUIR);
        await Passar(20);
        await Registrar(id, AcoesEtapa.RETOMAR);
        Assert.Equal("maquina_ocupada", await Recusar(outro, AcoesEtapa.DESFAZER));

        // Pausa registrada por engano é apagada, como se não tivesse parado.
        await Registrar(id, AcoesEtapa.PAUSAR, MotivoPausa.REFEICAO);
        await Passar(10);
        await Registrar(id, AcoesEtapa.DESFAZER);
        await Registrar(id, AcoesEtapa.CONCLUIR);
        var fim = (await EtapaAsync(id)).Registro!;
        Assert.Equal(2, fim.Pausas.Count);
        Assert.InRange(fim.Minutos!.Value, 40, 42);
        var historico = (await Http.ObterAsync<CargaDasMaquinas>("producao/maquinas")).Maquinas.Single(m => m.Nome == "Onduladeira").Historico!;
        Assert.InRange(historico.RealMinutos, 40, 43);

        // Desfazer o início leva as pausas.
        await Registrar(id, AcoesEtapa.DESFAZER);
        await Registrar(id, AcoesEtapa.DESFAZER);
        Assert.Null((await EtapaAsync(id)).Registro);
        Assert.Equal(0, await _api.SqlAsync<long>("select count(*) from etapa_pausa"));
    }

    [Fact]
    public async Task Administrador_corrige_horarios_sem_furar_a_ordem_nem_a_maquina()
    {
        var caixa = await _api.SqlAsync<long>("select id from caixa where codigo = 'CX 24'");
        var (id, outro) = (await NaFilaAsync(caixa, 40), await NaFilaAsync(caixa, 20));
        var x = await ProcessoAsync(id);
        Task Registrar(long pedido, int ordem, AcoesEtapa acao, MotivoPausa? motivo = null) => Http.EnviarAsync<Nada>(Post, $"pedidos/{pedido}/processo/etapa", Registro(pedido, x, ordem, acao) with { Motivo = motivo });
        Task<HorariosEtapa> HorasAsync(long pedido, int ordem) => Http.ObterAsync<HorariosEtapa>($"pedidos/{pedido}/processo/horarios?caixa={caixa}&ordem={ordem}");
        CorrigirHorarios Iguais(HorariosEtapa h) => new(h.PedidoId, caixa, h.Ordem, h.Registro.IniciadaEm, h.Registro.ConcluidaEm, [.. h.Registro.Pausas.Select(p => new HorasPausa(p.Id, p.IniciadaEm, p.EncerradaEm))], "Esqueci de registrar");
        Task Corrigir(CorrigirHorarios c) => Http.EnviarAsync<Nada>(Put, $"pedidos/{c.PedidoId}/processo/horarios", c);
        async Task<string?> Recusar(CorrigirHorarios c) => await Http.FalharAsync(Put, $"pedidos/{c.PedidoId}/processo/horarios", c);
        Task Hora(string tabela, string campo, long pedido, int ordem, int minutosAtras) => _api.SqlAsync<long>($"with u as (update {tabela} set {campo} = now() - interval '{minutosAtras} min' where pedido_id = {pedido} and ordem = {ordem} returning 1) select count(*) from u");

        Assert.Equal("nao_encontrado", await Http.FalharAsync(HttpMethod.Get, $"pedidos/{id}/processo/horarios?caixa={caixa}&ordem=1"));
        // O outro pedido usou a onduladeira de 300 a 240 minutos atrás; este, de 200 a 20, com uma pausa de 150 a 30.
        await Registrar(outro, 1, AcoesEtapa.INICIAR);
        await Registrar(outro, 1, AcoesEtapa.CONCLUIR);
        await Hora("pedido_etapa", "iniciada_em", outro, 1, 300);
        await Hora("pedido_etapa", "concluida_em", outro, 1, 240);
        await Registrar(id, 1, AcoesEtapa.INICIAR);
        await Registrar(id, 1, AcoesEtapa.PAUSAR, MotivoPausa.REFEICAO);
        await Registrar(id, 1, AcoesEtapa.RETOMAR);
        await Registrar(id, 1, AcoesEtapa.CONCLUIR);
        await Registrar(id, 2, AcoesEtapa.INICIAR);
        await Hora("pedido_etapa", "iniciada_em", id, 1, 200);
        await Hora("etapa_pausa", "iniciada_em", id, 1, 150);
        await Hora("etapa_pausa", "encerrada_em", id, 1, 30);
        await Hora("pedido_etapa", "concluida_em", id, 1, 20);
        await Hora("pedido_etapa", "iniciada_em", id, 2, 100);

        var h = await HorasAsync(id, 1);
        Assert.False(h.Registro.Corrigida);
        Assert.InRange(h.Registro.Minutos!.Value, 59, 61);
        var c = Iguais(h);
        var (inicio, fim, pausa) = (c.Inicio, c.Fim!.Value, c.Pausas[0]);
        Assert.Equal("nada_mudou", await Recusar(c));
        Assert.Equal("validacao", await Recusar(c with { Motivo = " " }));
        Assert.Equal("validacao", await Recusar(c with { Inicio = default }));
        foreach (var errada in new[]
        {
            c with { Fim = DateTime.UtcNow.AddMinutes(10) },                                   // ainda não chegou
            c with { Inicio = inicio.AddDays(-40) },                                           // data trocada
            c with { Inicio = inicio.AddMinutes(80) },                                         // começa no meio da pausa
            c with { Pausas = [pausa with { Volta = pausa.Inicio.AddMinutes(-5) }] },          // volta antes de parar
            c with { Inicio = inicio.AddMinutes(-60) },                                        // a máquina estava com o outro
            c with { Inicio = inicio.AddMinutes(110), Pausas = [pausa with { Inicio = pausa.Inicio.AddMinutes(65) }] } // depois da etapa 2
        }) Assert.Equal("horario_invalido", await Recusar(errada));
        Assert.Equal("registro_mudou", await Recusar(c with { Fim = null }));
        Assert.Equal("registro_mudou", await Recusar(c with { Pausas = [] }));
        Assert.Equal("registro_mudou", await Recusar(c with { Pausas = [pausa with { Volta = null }] }));
        Assert.Empty((await HorasAsync(id, 1)).Correcoes);

        // Esqueceu de retomar: a pausa foi de 30 minutos, e não de 120. A hora vai sem fuso, como na tela.
        var volta = TimeZoneInfo.ConvertTimeFromUtc(pausa.Inicio.AddMinutes(30), TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo"));
        await Corrigir(c with { Pausas = [pausa with { Volta = volta }] });
        h = await HorasAsync(id, 1);
        Assert.True(h.Registro.Corrigida);
        Assert.InRange(h.Registro.Minutos!.Value, 149, 151);
        Assert.Equal((inicio, fim, pausa.Inicio), (h.Registro.IniciadaEm, h.Registro.ConcluidaEm, h.Registro.Pausas[0].IniciadaEm));
        var feita = Assert.Single(h.Correcoes);
        Assert.Equal((RegistroCorrigido.VOLTA, (MotivoPausa?)MotivoPausa.REFEICAO, pausa.Volta!.Value, "Esqueci de registrar", "admin"), (feita.Registro, feita.Pausa, feita.Antes, feita.Motivo, feita.CorrigidaPor));
        var maquina = (await Http.ObterAsync<CargaDasMaquinas>("producao/maquinas")).Maquinas.Single(m => m.Nome == "Onduladeira");
        Assert.InRange(maquina.Historico!.RealMinutos, 208, 212);
        Assert.InRange(maquina.Paradas.Single().Minutos, 29, 31);

        // Uma etapa aberta também se corrige, e continua aberta.
        var segunda = Iguais(await HorasAsync(id, 2));
        Assert.Equal("horario_invalido", await Recusar(segunda with { Inicio = inicio.AddMinutes(-5) }));
        await Corrigir(segunda with { Inicio = segunda.Inicio.AddMinutes(-20) });
        Assert.Null((await HorasAsync(id, 2)).Registro.ConcluidaEm);

        // O operador não corrige; desfazer o início apaga as correções.
        var operador = await _api.CriarUsuarioAsync(NivelAcesso.OPERADOR);
        using var r = await operador.ChamarAsync(Put, $"pedidos/{id}/processo/horarios", segunda);
        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
        await Registrar(id, 2, AcoesEtapa.DESFAZER);
        Assert.Equal(0, await _api.SqlAsync<long>($"select count(*) from etapa_correcao where pedido_id = {id} and ordem = 2"));
    }
}
