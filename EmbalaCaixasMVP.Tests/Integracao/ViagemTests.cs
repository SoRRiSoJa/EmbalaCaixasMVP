using System.Net;
using System.Text;
using EmbalaCaixasMVP.Application.Cadastros;
using EmbalaCaixasMVP.Application.Cargas;
using EmbalaCaixasMVP.Application.Comum;
using EmbalaCaixasMVP.Application.Estoque;
using EmbalaCaixasMVP.Application.Pedidos;
using EmbalaCaixasMVP.Application.Producao;
using EmbalaCaixasMVP.Application.Viagens;
using EmbalaCaixasMVP.Domain.Cadastros;
using EmbalaCaixasMVP.Domain.Comum;
using EmbalaCaixasMVP.Infrastructure.Rotas;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace EmbalaCaixasMVP.Tests.Integracao;

/// <summary>Fila de produção, preço e viagens com vários clientes, com banco e mensageria reais.</summary>
[Collection("api")]
public sealed class ViagemTests(ApiFixture api)
{
    private static readonly HttpMethod Post = HttpMethod.Post, Put = HttpMethod.Put, Delete = HttpMethod.Delete;
    private HttpClient Http => api.Admin;
    private static string Unico(string p) => $"{p}{Guid.NewGuid():N}"[..10].ToUpperInvariant();

    private Task<long> CaixaAsync(decimal? preco = null) => Http.EnviarAsync<long>(Post, "caixas", new CaixaDto { Codigo = Unico("V"), Descricao = "Caixa de teste", Onda = TipoOnda.B, Comprimento = 400, Largura = 300, Altura = 200, Gramatura = 400, CaixasPorFardo = 25,
        FardoComprimento = 700, FardoLargura = 500, FardoAltura = 150, FardoPeso = 7200, EmpilhamentoMaximo = 10, Ativo = true, Preco = preco });
    private Task<long> LoteAsync(long caixa, int fardos) => Http.EnviarAsync<long>(Post, "estoque/lotes", new RegistrarLote(caixa, Unico("L"), new DateOnly(2026, 6, 1), fardos, null));
    private async Task<long> ClienteAsync(decimal? latitude, decimal? longitude)
    {
        var id = await Http.EnviarAsync<long>(Post, "clientes", new ClienteDados { Nome = Unico("Cliente "), Cidade = "Cidade", Uf = "SP" });
        if (latitude is not null) await api.SqlAsync<long>(FormattableString.Invariant($"update cliente set latitude = {latitude}, longitude = {longitude} where id = {id} returning id"));
        return id;
    }
    private Task<long> VeiculoAsync(bool eixos = false, int capacidade = 6000) => Http.EnviarAsync<long>(Post, "veiculos", new VeiculoDto
    {
        Placa = $"VGM{Random.Shared.Next(1000, 9999)}", Descricao = "Toco de teste", Tipo = TipoVeiculo.TOCO, Comprimento = 6500, Largura = 2400, Altura = 2400, CapacidadeKg = capacidade, CustoSaida = 200, CustoKm = 3, CustoHora = 40, Ativo = true,
        EixoDianteiro = eixos ? -900 : null, EixoTraseiro = eixos ? 4300 : null, TaraDianteiraKg = eixos ? 2900 : null, TaraTraseiraKg = eixos ? 2800 : null, LimiteDianteiroKg = eixos ? 6000 : null, LimiteTraseiroKg = eixos ? 10000 : null
    });
    private Task<long> RascunhoAsync(long cliente, long caixa, int fardos, bool urgente = false) => Http.EnviarAsync<long>(Post, "pedidos", new SalvarPedido(null, cliente, null, null, [new(caixa, fardos)], Guid.NewGuid(), urgente));
    private async Task<long> ConfirmadoAsync(long cliente, long caixa, int fardos)
    {
        var id = await RascunhoAsync(cliente, caixa, fardos);
        await Http.EnviarAsync<Nada>(Post, $"pedidos/{id}/confirmar");
        return id;
    }
    private Task<PedidoDto> PedidoAsync(long id) => Http.ObterAsync<PedidoDto>($"pedidos/{id}");

    [Fact]
    public async Task Varios_clientes_na_mesma_viagem_do_plano_a_ultima_entrega()
    {
        var caixa = await CaixaAsync(preco: 3.5m);
        await LoteAsync(caixa, 200);
        var veiculo = await VeiculoAsync(eixos: true);
        // Dois clientes para o mesmo lado e um pedido a mais para o primeiro.
        var (perto, longe) = (await ClienteAsync(-22.20m, -51.20m), await ClienteAsync(-22.35m, -50.90m));
        long[] pedidos = [await ConfirmadoAsync(perto, caixa, 40), await ConfirmadoAsync(longe, caixa, 50), await ConfirmadoAsync(perto, caixa, 20)];

        var comando = new PlanejarViagens(pedidos, [veiculo], ChaveIdempotencia: Guid.NewGuid());
        var plano = await Http.EnviarAsync<PlanoDeViagens>(Post, "viagens/planejar", comando);
        Assert.Empty(plano.DeFora);
        Assert.Equal(OrigemDistancias.ESTIMADAS, plano.Distancias);
        Assert.True(plano.Comprovado);
        var id = Assert.Single(plano.Viagens);
        Assert.Equal("operacao_repetida", await Http.FalharAsync(Post, "viagens/planejar", comando));

        var viagem = await Http.ObterAsync<ViagemDto>($"viagens/{id}");
        Assert.Equal(3, viagem.Entregas.Count);
        Assert.Equal(2, viagem.Entregas.Select(e => e.Parada).Distinct().Count());
        Assert.Equal(viagem.Custo, viagem.Entregas.Sum(e => e.Custo));
        Assert.Equal(40 * 25 * 3.5m, viagem.Entregas.Single(e => e.PedidoId == pedidos[0]).Receita);
        Assert.Equal(id, (await Http.ObterAsync<VeiculoDto>($"veiculos/{veiculo}")).ViagemId);

        // Quem desce antes está mais perto da porta ou por cima, e nenhum eixo passa do limite em nenhum trecho.
        var carga = await Http.ObterAsync<CargaDto>($"viagens/{id}/carga");
        var v = Assert.Single(carga.Veiculos);
        Assert.Equal((110, 2, id), (v.Fardos.Count, carga.Paradas.Count, carga.ViagemId));
        Assert.Equal(pedidos.Order(), v.Fardos.Select(f => f.PedidoId).Distinct().Order());
        Assert.Equal(3, v.Eixos!.Trechos.Count);
        Assert.All(v.Eixos.Trechos, t => Assert.True(t.DianteiroKg <= 6000 && t.TraseiroKg <= 10000));

        // O pedido passa a ser da viagem.
        foreach (var acao in new[] { "expedir", "entregar", "cancelar" }) Assert.Equal("pedido_na_viagem", await Http.FalharAsync(Post, $"pedidos/{pedidos[0]}/{acao}"));
        Assert.Equal("pedido_na_viagem", await Http.FalharAsync(Post, "viagens/planejar", new PlanejarViagens([pedidos[0]])));

        Assert.Equal("viagem_nao_entregue", await Http.FalharAsync(Post, $"viagens/{id}/entregas/{pedidos[0]}"));
        await Http.EnviarAsync<Nada>(Post, $"viagens/{id}/sair");
        Assert.Equal((90, 0), (await Http.ObterAsync<List<SaldoCaixa>>("estoque/saldos")).Single(s => s.CaixaId == caixa) is var s ? (s.Saldo, s.Reservado) : default);
        Assert.Equal("viagem_nao_desfeita", await Http.FalharAsync(Delete, $"viagens/{id}"));
        foreach (var p in pedidos)
        {
            Assert.Equal(SituacaoVeiculo.EM_VIAGEM, (await Http.ObterAsync<VeiculoDto>($"veiculos/{veiculo}")).Situacao);
            await Http.EnviarAsync<Nada>(Post, $"viagens/{id}/entregas/{p}");
        }
        Assert.Equal(StatusViagem.CONCLUIDA, (await Http.ObterAsync<ViagemDto>($"viagens/{id}")).Status);
        Assert.Equal((SituacaoVeiculo.DISPONIVEL, null), await Http.ObterAsync<VeiculoDto>($"veiculos/{veiculo}") is var livre ? (livre.Situacao, livre.ViagemId) : default);
        Assert.Contains((await Http.ObterAsync<Pagina<ViagemResumo>>("viagens?status=CONCLUIDA")).Itens, x => x.Id == id && x.Entregues == 3);
    }

    [Fact]
    public async Task Viagem_chega_no_horario_de_recebimento_e_avisa_quando_ele_muda()
    {
        var caixa = await CaixaAsync();
        await LoteAsync(caixa, 60);
        var veiculo = await VeiculoAsync();
        var (tarde, manha, fechado) = (await ClienteAsync(-22.20m, -51.20m), await ClienteAsync(-22.35m, -50.90m), await ClienteAsync(-22.30m, -51.00m));
        var dia = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(3);
        var so = (DiasSemana)(1 << (int)dia.DayOfWeek);
        // O que recebe à tarde é o mais perto: sem horário, seria o primeiro ou o último conforme o custo.
        foreach (var (id, r) in new[] { (tarde, new Recebimento(new(14, 0), new(17, 0), Dias: so)), (manha, new Recebimento(new(7, 0), new(9, 0), new(10, 0), new(11, 0), so)), (fechado, new Recebimento(new(7, 0), new(17, 0), Dias: DiasSemana.TODOS & ~so)) })
        {
            var atual = await Http.ObterAsync<ClienteDto>($"clientes/{id}");
            await api.SqlAsync<long>($"update cliente set cep = '19000000' where id = {id} returning id");
            await Http.EnviarAsync<long>(Put, $"clientes/{id}", atual.Dados with { Cep = "19000000", Recebimento = r });
            Assert.Equal(r, (await Http.ObterAsync<ClienteDto>($"clientes/{id}")).Dados.Recebimento);
        }
        long[] pedidos = [await ConfirmadoAsync(tarde, caixa, 10), await ConfirmadoAsync(manha, caixa, 10), await ConfirmadoAsync(fechado, caixa, 10)];
        Assert.Equal("validacao", await Http.FalharAsync(Post, "viagens/planejar", new PlanejarViagens(pedidos, [veiculo], Dia: new(2020, 1, 1))));
        var plano = await Http.EnviarAsync<PlanoDeViagens>(Post, "viagens/planejar", new PlanejarViagens(pedidos, [veiculo], Dia: dia, SaidaDe: new(6, 0)));
        Assert.Equal((pedidos[2], MotivoSemViagem.FORA_DO_HORARIO), Assert.Single(plano.DeFora) is var f ? (f.PedidoId, f.Motivo) : default);
        Assert.True(plano.Comprovado);

        var fuso = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
        DateTime Local(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc.ToUniversalTime(), DateTimeKind.Utc), fuso);
        var viagem = await Http.ObterAsync<ViagemDto>($"viagens/{Assert.Single(plano.Viagens)}");
        Assert.Equal([pedidos[1], pedidos[0]], viagem.Entregas.Select(e => e.PedidoId));
        var previsoes = viagem.Previsoes(Local);
        Assert.Equal(dia, DateOnly.FromDateTime(Local(viagem.SaidaPrevista!.Value)));
        Assert.DoesNotContain(previsoes.Values, p => p.ForaDoHorario);
        // Sai o mais tarde que dá: chega ao primeiro no fim do horário dele e espera o outro abrir.
        Assert.Equal(new TimeSpan(11, 0, 0), previsoes[1].Chegada.TimeOfDay);
        Assert.Equal(new TimeSpan(14, 0, 0), (previsoes[2].Chegada + previsoes[2].Espera).TimeOfDay);
        Assert.Equal(viagem.Entregas[1].EsperaSegundos, (int)previsoes[2].Espera.TotalSeconds);

        var carga = await Http.ObterAsync<CargaDto>($"viagens/{viagem.Id}/carga");
        Assert.Equal((previsoes[1].Chegada, "das 7h às 9h e das 10h às 11h"), (Local(carga.Paradas[0].Chegada!.Value), carga.Paradas[0].Horario() is var h ? (h with { Dias = DiasSemana.TODOS }).Texto() : ""));

        // Saiu duas horas depois: o primeiro já fechou. Saiu antes: só espera mais.
        Assert.True((viagem with { SaidaEm = viagem.SaidaPrevista.Value.AddHours(2) }).Previsoes(Local)[1].ForaDoHorario);
        Assert.DoesNotContain((viagem with { SaidaEm = viagem.SaidaPrevista.Value.AddHours(-3) }).Previsoes(Local).Values, p => p.ForaDoHorario);
        await api.SqlAsync<long>($"update cliente set recebe_de = '18:00', recebe_ate = '19:00' where id = {tarde} returning id");
        Assert.True((await Http.ObterAsync<ViagemDto>($"viagens/{viagem.Id}")).Previsoes(Local)[2].ForaDoHorario);
        await Http.EnviarAsync<Nada>(Delete, $"viagens/{viagem.Id}");
        foreach (var p in pedidos) await Http.EnviarAsync<Nada>(Post, $"pedidos/{p}/cancelar");
    }

    [Fact]
    public async Task Desfazer_a_viagem_devolve_os_pedidos_e_recalcula_a_carga_de_cada_um()
    {
        var caixa = await CaixaAsync();
        await LoteAsync(caixa, 40);
        var veiculo = await VeiculoAsync();
        var id = await ConfirmadoAsync(await ClienteAsync(-22.20m, -51.20m), caixa, 10);
        var semMapa = await ConfirmadoAsync(await ClienteAsync(null, null), caixa, 10);
        var plano = await Http.EnviarAsync<PlanoDeViagens>(Post, "viagens/planejar", new PlanejarViagens([id, semMapa], [veiculo]));
        Assert.Equal((semMapa, MotivoSemViagem.SEM_LOCALIZACAO), Assert.Single(plano.DeFora) is var f ? (f.PedidoId, f.Motivo) : default);

        await Http.EnviarAsync<Nada>(Delete, $"viagens/{plano.Viagens[0]}");
        for (var i = 0; i < 150 && await PedidoAsync(id) is { TemCarga: false, AvisoCarga: null }; i++) await Task.Delay(100);
        var pedido = await PedidoAsync(id);
        Assert.Equal((StatusPedido.CONFIRMADO, null, true), (pedido.Status, pedido.ViagemId, pedido.TemCarga || pedido.AvisoCarga is not null));
        await Http.EnviarAsync<Nada>(Post, $"pedidos/{id}/cancelar");
    }

    [Fact]
    public async Task Fila_atende_o_urgente_primeiro_e_confirma_quem_completou()
    {
        var (caixa, cliente) = (await CaixaAsync(), await ClienteAsync(-22.20m, -51.20m));
        await LoteAsync(caixa, 10);
        var (normal, urgente) = (await RascunhoAsync(cliente, caixa, 30), await RascunhoAsync(cliente, caixa, 15, urgente: true));
        Assert.Equal("estoque_insuficiente", await Http.FalharAsync(Post, $"pedidos/{normal}/confirmar"));
        await Http.EnviarAsync<Nada>(Post, $"pedidos/{normal}/produzir");
        Assert.Equal(10, (await PedidoAsync(normal)).Itens[0].Reservado);

        // O urgente chega depois e passa na frente.
        await Http.EnviarAsync<Nada>(Post, $"pedidos/{urgente}/produzir");
        Assert.Equal((0, 10), ((await PedidoAsync(normal)).Itens[0].Reservado, (await PedidoAsync(urgente)).Itens[0].Reservado));
        var fila = await Http.ObterAsync<FilaDto>("producao/fila");
        Assert.True(fila.Pedidos.ToList().FindIndex(p => p.Id == urgente) < fila.Pedidos.ToList().FindIndex(p => p.Id == normal));
        var falta = fila.Produzir.Single(p => p.CaixaId == caixa);
        Assert.Equal((35, 35 * 25, true), (falta.Falta, falta.Pecas, falta.Urgente));

        await LoteAsync(caixa, 6);
        Assert.Equal((StatusPedido.CONFIRMADO, StatusPedido.NA_FILA), ((await PedidoAsync(urgente)).Status, (await PedidoAsync(normal)).Status));
        Assert.Equal(1, (await PedidoAsync(normal)).Itens[0].Reservado);

        // Cancelar o confirmado devolve os fardos para quem espera.
        await Http.EnviarAsync<Nada>(Post, $"pedidos/{urgente}/cancelar");
        Assert.Equal(16, (await PedidoAsync(normal)).Itens[0].Reservado);
        await Http.EnviarAsync<Nada>(Post, $"pedidos/{normal}/rascunho");
        Assert.Equal((16, 0), (await Http.ObterAsync<List<SaldoCaixa>>("estoque/saldos")).Single(s => s.CaixaId == caixa) is var s ? (s.Saldo, s.Reservado) : default);
    }

    [Fact]
    public async Task Preco_vem_do_produto_ou_da_tabela_e_nao_muda_depois_de_salvo()
    {
        var parametros = await Http.ObterAsync<ParametrosDto>("parametros");
        await Http.EnviarAsync<Nada>(Put, "parametros", parametros with { IpiPct = 10, Precos = [.. parametros.Precos.Select(p => p.Onda == TipoOnda.B ? p with { PrecoM2 = 4 } : p)] });
        var (daTabela, proprio, cliente) = (await CaixaAsync(), await CaixaAsync(preco: 2), await ClienteAsync(-22.20m, -51.20m));
        var id = await Http.EnviarAsync<long>(Post, "pedidos", new SalvarPedido(null, cliente, null, null, [new(daTabela, 1), new(proprio, 2), new(await CaixaAsync(), 1, 5m)], Guid.NewGuid(), DescontoPct: 10, FreteCobrado: 50));
        await Http.EnviarAsync<Nada>(Put, "parametros", parametros);

        // Maleta 400 × 300 × 200: (2 × 700 + 35) × 500 mm = 0,7175 m², a R$ 4,00 o metro.
        var p = await PedidoAsync(id);
        Assert.Equal([2.87m, 2m, 5m], p.Itens.OrderBy(i => i.CaixaId).Select(i => i.PrecoUnitario!.Value));
        Assert.Equal((71.75m + 100 + 125, 29.68m, 50m, 26.71m), (p.Valores!.Produtos, p.Valores.Desconto, p.Valores.Frete, p.Valores.Ipi));
        Assert.Equal(p.Valores.Total, (await Http.ObterAsync<Pagina<PedidoResumo>>($"pedidos?busca={id}")).Itens.Single(x => x.Id == id).Total);
    }

    [Fact]
    public async Task Eixos_pela_metade_sao_recusados_e_chapa_nao_tem_altura()
    {
        Assert.Equal("validacao", await Http.FalharAsync(Post, "veiculos", new VeiculoDto { Placa = "EIX1A23", Descricao = "X", Comprimento = 6000, Largura = 2400, Altura = 2400, CapacidadeKg = 5000, EixoTraseiro = 4000 }));
        var f = await Http.ObterAsync<FardoSugerido>("caixas/fardo-sugerido?comprimento=1200&largura=800&altura=0&onda=B&caixasPorFardo=50&modelo=CHAPA");
        Assert.Equal((1200, 800, 150, 19200), (f.Comprimento, f.Largura, f.Altura, f.PesoGramas));
        using var r = await Http.ChamarAsync(HttpMethod.Get, "caixas/fardo-sugerido?comprimento=200&largura=200&altura=50&onda=E&caixasPorFardo=50&modelo=CORTE_VINCO");
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }

    /// <summary>Responde como o OSRM, sem rede.</summary>
    private sealed class MapaFalso(HttpStatusCode status, string corpo) : HttpMessageHandler
    {
        public Uri? Pedido { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            Pedido = r.RequestUri;
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(corpo, Encoding.UTF8, "application/json") });
        }
    }

    private static IMatrizRotas Rotas(HttpMessageHandler? mapa)
    {
        var b = Host.CreateEmptyApplicationBuilder(null);
        b.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Rotas:Url"] = mapa is null ? "" : "http://mapa.teste", ["Rotas:FatorTempoCaminhao"] = "1.5" });
        b.Services.AddLogging().AddRotas(b.Configuration);
        if (mapa is not null) b.Services.AddHttpClient(RotasExtensoes.ClienteRotas).ConfigurePrimaryHttpMessageHandler(() => mapa);
        return b.Build().Services.CreateScope().ServiceProvider.GetRequiredService<IMatrizRotas>();
    }

    [Fact]
    public async Task Distancias_vem_do_mapa_e_na_falta_dele_da_estimativa()
    {
        (decimal, decimal)[] pontos = [(-22.5m, -51.25m), (-23m, -50m)];
        var mapa = new MapaFalso(HttpStatusCode.OK, """{"code":"Ok","durations":[[0,100.2],[90,0]],"distances":[[0,2000.4],[1800,0]],"sources":[{"distance":12.5},{"distance":800}]}""");
        var m = await Rotas(mapa).CalcularAsync(pontos, 60, default);
        Assert.Equal((OrigemDistancias.RUAS, 2001, 1800, 151, 135), (m.Origem, m.Metros[0, 1], m.Metros[1, 0], m.Segundos[0, 1], m.Segundos[1, 0]));
        Assert.Equal("/table/v1/driving/-51.25,-22.5;-50,-23", Uri.UnescapeDataString(mapa.Pedido!.AbsolutePath));

        // Ponto fora do mapa: o OSRM responde Ok com a rua mais próxima, a 83 km. Sem caminho, serviço com erro ou não configurado: vale a estimativa.
        foreach (var fora in new[] { new MapaFalso(HttpStatusCode.OK, """{"code":"Ok","durations":[[0,100.2],[90,0]],"distances":[[0,2000.4],[1800,0]],"sources":[{"distance":12.5},{"distance":83219}]}"""), new MapaFalso(HttpStatusCode.OK, """{"code":"Ok","durations":[[0,null],[90,0]],"distances":[[0,null],[1800,0]],"sources":[{"distance":1},{"distance":1}]}"""), new MapaFalso(HttpStatusCode.BadRequest, "{}"), null })
        {
            var e = await Rotas(fora).CalcularAsync(pontos, 60, default);
            Assert.Equal(OrigemDistancias.ESTIMADAS, e.Origem);
            Assert.InRange(e.Metros[0, 1], 170_000, 190_000);
            Assert.Equal(e.Metros[0, 1] / 1000d * 60, e.Segundos[0, 1], 0);
        }
    }
}
