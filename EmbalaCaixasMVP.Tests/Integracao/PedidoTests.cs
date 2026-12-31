using System.Net;
using EmbalaCaixasMVP.Application.Cadastros;
using EmbalaCaixasMVP.Application.Cargas;
using EmbalaCaixasMVP.Application.Comum;
using EmbalaCaixasMVP.Application.Estoque;
using EmbalaCaixasMVP.Application.Pedidos;
using EmbalaCaixasMVP.Arrumacao;
using EmbalaCaixasMVP.Domain.Comum;

namespace EmbalaCaixasMVP.Tests.Integracao;

/// <summary>O caminho da fábrica: produzir, vender, reservar, carregar, expedir e entregar, com banco e mensageria reais.</summary>
[Collection("api")]
public sealed class PedidoTests(ApiFixture api)
{
    private static readonly HttpMethod Post = HttpMethod.Post, Put = HttpMethod.Put;
    private HttpClient Http => api.Admin;
    private static string Unico(string p) => $"{p}{Guid.NewGuid():N}"[..10].ToUpperInvariant();

    private Task<long> CaixaAsync() => Http.EnviarAsync<long>(Post, "caixas", new CaixaDto { Codigo = Unico("T"), Descricao = "Caixa de teste", Onda = TipoOnda.B, Comprimento = 400, Largura = 300, Altura = 200, Gramatura = 400, CaixasPorFardo = 25,
        FardoComprimento = 700, FardoLargura = 500, FardoAltura = 150, FardoPeso = 7200, EmpilhamentoMaximo = 10, Ativo = true });
    private Task<long> LoteAsync(long caixa, int fardos, int dia = 1) => Http.EnviarAsync<long>(Post, "estoque/lotes", new RegistrarLote(caixa, Unico("L"), new DateOnly(2026, 6, dia), fardos, null));
    private Task<long> ClienteAsync() => Http.EnviarAsync<long>(Post, "clientes", new ClienteDados { Nome = Unico("Cliente "), Cep = "19010000", Cidade = "Presidente Prudente", Uf = "SP" });
    private async Task<long> VeiculoAsync() => await Http.EnviarAsync<long>(Post, "veiculos", new VeiculoDto { Placa = $"TST{Random.Shared.Next(1000, 9999)}", Descricao = "Veículo de teste", Tipo = TipoVeiculo.VUC, Comprimento = 4300, Largura = 2100, Altura = 2100, CapacidadeKg = 3000, CustoSaida = 1, CustoKm = 0.01m, Ativo = true });
    private async Task<SaldoCaixa> SaldoAsync(long caixa) => (await Http.ObterAsync<List<SaldoCaixa>>("estoque/saldos")).Single(s => s.CaixaId == caixa);
    private async Task<long> PedidoAsync(long caixa, int fardos) => await Http.EnviarAsync<long>(Post, "pedidos", new SalvarPedido(null, await ClienteAsync(), null, null, [new(caixa, fardos)], Guid.NewGuid()));

    private async Task<PedidoDto> EsperarCargaAsync(long id)
    {
        for (var i = 0; i < 150; i++)
        {
            var p = await Http.ObterAsync<PedidoDto>($"pedidos/{id}");
            if (p.TemCarga || p.AvisoCarga is not null) return p;
            await Task.Delay(100);
        }
        throw new TimeoutException("A carga não foi calculada pela fila.");
    }

    [Fact]
    public async Task Do_lote_a_entrega()
    {
        var caixa = await CaixaAsync();
        var (velho, _) = (await LoteAsync(caixa, 30, 1), await LoteAsync(caixa, 50, 2));
        var veiculo = await VeiculoAsync();
        var id = await PedidoAsync(caixa, 40);

        await Http.EnviarAsync<Nada>(Post, $"pedidos/{id}/confirmar");
        Assert.Equal((80, 40, 40), await SaldoAsync(caixa) is var s ? (s.Saldo, s.Reservado, s.Livre) : default);

        // A fila calcula sozinha.
        var pedido = await EsperarCargaAsync(id);
        Assert.True(pedido.TemCarga, pedido.AvisoCarga);
        Assert.Equal([30, 10], pedido.Lotes.Select(l => l.Fardos));

        await Http.EnviarAsync<long>(Post, $"pedidos/{id}/carga", new CalcularCarga(id, ModoCarga.SOLTA, [veiculo]));
        var carga = await Http.ObterAsync<CargaDto>($"pedidos/{id}/carga");
        var v = Assert.Single(carga.Veiculos);
        Assert.Equal((0, 40), (carga.FardosFora, v.Fardos.Count));
        // O lote mais antigo sai inteiro, e cada fardo sabe de que lote é.
        Assert.Equal([10, 30], v.Fardos.GroupBy(f => f.Lote).Select(g => g.Count()).Order());

        await Http.EnviarAsync<Nada>(Post, $"pedidos/{id}/expedir");
        Assert.Equal((40, 0), await SaldoAsync(caixa) is var d ? (d.Saldo, d.Reservado) : default);
        Assert.Equal(SituacaoVeiculo.EM_VIAGEM, (await Http.ObterAsync<VeiculoDto>($"veiculos/{veiculo}")).Situacao);
        Assert.Equal(0, await api.SqlAsync<int>($"select saldo from lote where id = {velho}"));
        Assert.Equal("pedido_nao_cancelado", await Http.FalharAsync(Post, $"pedidos/{id}/cancelar"));

        await Http.EnviarAsync<Nada>(Post, $"pedidos/{id}/entregar");
        Assert.Equal(SituacaoVeiculo.DISPONIVEL, (await Http.ObterAsync<VeiculoDto>($"veiculos/{veiculo}")).Situacao);
        var movimentos = await Http.ObterAsync<Pagina<MovimentoDto>>($"estoque/movimentos?caixaId={caixa}");
        Assert.Equal(40, movimentos.Itens.Where(m => m.PedidoId is null).Sum(m => m.Fardos) + movimentos.Itens.Where(m => m.PedidoId == id && m.Fardos < 0).Sum(m => m.Fardos));
    }

    [Fact]
    public async Task Cancelar_devolve_a_reserva()
    {
        var caixa = await CaixaAsync();
        await LoteAsync(caixa, 20);
        var id = await PedidoAsync(caixa, 15);
        await Http.EnviarAsync<Nada>(Post, $"pedidos/{id}/confirmar");
        await EsperarCargaAsync(id);
        await Http.EnviarAsync<Nada>(Post, $"pedidos/{id}/cancelar");
        Assert.Equal((20, 0), await SaldoAsync(caixa) is var s ? (s.Saldo, s.Reservado) : default);
    }

    [Fact]
    public async Task Dois_pedidos_ao_mesmo_tempo_nao_vendem_o_mesmo_fardo()
    {
        var caixa = await CaixaAsync();
        await LoteAsync(caixa, 10);
        long[] pedidos = [await PedidoAsync(caixa, 7), await PedidoAsync(caixa, 7), await PedidoAsync(caixa, 7)];
        var respostas = await Task.WhenAll(pedidos.Select(p => Http.ChamarAsync(Post, $"pedidos/{p}/confirmar")));
        Assert.Single(respostas, r => r.IsSuccessStatusCode);
        Assert.Equal(3, (await SaldoAsync(caixa)).Livre);
    }

    [Fact]
    public async Task Pedido_repetido_com_a_mesma_chave_entra_uma_vez()
    {
        var caixa = await CaixaAsync();
        var comando = new SalvarPedido(null, await ClienteAsync(), null, null, [new(caixa, 5)], Guid.NewGuid());
        await Http.EnviarAsync<long>(Post, "pedidos", comando);
        Assert.Equal("operacao_repetida", await Http.FalharAsync(Post, "pedidos", comando));
        Assert.Equal(1, await api.SqlAsync<long>($"select count(*) from pedido where cliente_id = {comando.ClienteId}"));
    }

    [Fact]
    public async Task Carga_incompleta_nao_sai()
    {
        var caixa = await CaixaAsync();
        await LoteAsync(caixa, 600);
        var veiculo = await VeiculoAsync();
        var id = await PedidoAsync(caixa, 500);
        await Http.EnviarAsync<Nada>(Post, $"pedidos/{id}/confirmar");
        await EsperarCargaAsync(id);
        await Http.EnviarAsync<long>(Post, $"pedidos/{id}/carga", new CalcularCarga(id, ModoCarga.SOLTA, [veiculo]));
        var carga = await Http.ObterAsync<CargaDto>($"pedidos/{id}/carga");
        Assert.Equal(500, carga.FardosFora + carga.Veiculos.Sum(v => v.Fardos.Count));
        Assert.True(carga.FardosFora > 0);
        Assert.Equal("carga_incompleta", await Http.FalharAsync(Post, $"pedidos/{id}/expedir"));
    }

    [Fact]
    public async Task Cep_preenche_e_localiza_e_a_falha_dele_nao_impede_o_cadastro()
    {
        var e = await Http.ObterAsync<EnderecoCep>("ceps/19010000");
        Assert.Equal(("Rua de Teste", "SP"), (e.Logradouro, e.Uf));
        Assert.NotNull(e.Latitude);
        using var fora = await Http.ChamarAsync(HttpMethod.Get, "ceps/19020000");
        Assert.False(fora.IsSuccessStatusCode);
        Assert.NotEqual(HttpStatusCode.InternalServerError, fora.StatusCode);
        var id = await Http.EnviarAsync<long>(Post, "clientes", new ClienteDados { Nome = Unico("Sem CEP "), Cep = "19020000", Cidade = "Cidade", Uf = "SP" });
        Assert.Null((await Http.ObterAsync<ClienteDto>($"clientes/{id}")).DistanciaKm);
    }

    [Fact]
    public async Task Operador_nao_mexe_no_que_e_do_administrador()
    {
        var operador = await api.CriarUsuarioAsync(NivelAcesso.OPERADOR);
        foreach (var (metodo, caminho) in new[] { (Post, "caixas"), (Post, "veiculos"), (Put, "parametros"), (Post, "usuarios"), (Post, "estoque/lotes/1/ajuste") })
        {
            using var r = await operador.ChamarAsync(metodo, caminho, new { });
            Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
        }
        using var anonimo = await api.Anonimo().ChamarAsync(HttpMethod.Get, "pedidos");
        Assert.Equal(HttpStatusCode.Unauthorized, anonimo.StatusCode);
    }

    [Fact]
    public async Task Modulo_responde_direto_sem_cadastro()
    {
        var plano = await Http.EnviarAsync<Plano>(Post, "arrumacoes/simular", new SimularCarga([new(1, "Van", new(2800, 1700, 1750), 1200, 100)], [new(1, "CX", new(600, 500, 200), 6000, 30)]));
        Assert.Equal(30, plano.Veiculos.Sum(v => v.Fardos.Count));
        Assert.Equal("validacao", await Http.FalharAsync(Post, "arrumacoes/simular", new SimularCarga([], [])));
    }
}
