using System.Net;
using EmbalaCaixasMVP.Application.Cadastros;
using EmbalaCaixasMVP.Application.Comum;
using EmbalaCaixasMVP.Application.Cargas;
using EmbalaCaixasMVP.Application.Estoque;
using EmbalaCaixasMVP.Application.Pedidos;
using EmbalaCaixasMVP.Arrumacao;
using EmbalaCaixasMVP.Domain.Comum;

namespace EmbalaCaixasMVP.Tests.Integracao;

/// <summary>Bloqueio, papel, reposição e contagem, com banco real.</summary>
[Collection("api")]
public sealed class EstoqueTests(ApiFixture api)
{
    private static readonly HttpMethod Post = HttpMethod.Post, Put = HttpMethod.Put;
    private HttpClient Http => api.Admin;
    private static string Unico(string p) => $"{p}{Guid.NewGuid():N}"[..10].ToUpperInvariant();
    private static readonly DateOnly Dia = new(2026, 6, 1);

    private Task<long> CaixaAsync(int minimo = 0) => Http.EnviarAsync<long>(Post, "caixas", new CaixaDto { Codigo = Unico("E"), Descricao = "Caixa de teste", Onda = TipoOnda.B, Comprimento = 400, Largura = 300, Altura = 200, Gramatura = 400, CaixasPorFardo = 25,
        FardoComprimento = 700, FardoLargura = 500, FardoAltura = 150, FardoPeso = 7200, EmpilhamentoMaximo = 10, Ativo = true, EstoqueMinimo = minimo, ReposicaoDias = 7 });
    private Task<long> LoteAsync(long caixa, int fardos, int dia = 0, string? endereco = null) => Http.EnviarAsync<long>(Post, "estoque/lotes", new RegistrarLote(caixa, Unico("L"), Dia.AddDays(dia), fardos, null, endereco));
    private async Task<long> PedidoAsync(long caixa, int fardos)
    {
        var cliente = await Http.EnviarAsync<long>(Post, "clientes", new ClienteDados { Nome = Unico("Cliente "), Cep = "19010000", Cidade = "Presidente Prudente", Uf = "SP" });
        return await Http.EnviarAsync<long>(Post, "pedidos", new SalvarPedido(null, cliente, null, null, [new(caixa, fardos)], Guid.NewGuid()));
    }
    private async Task<SaldoCaixa> SaldoAsync(long caixa) => (await Http.ObterAsync<List<SaldoCaixa>>("estoque/saldos")).Single(s => s.CaixaId == caixa);
    private Task<LoteDetalhe> VerAsync(long lote) => Http.ObterAsync<LoteDetalhe>($"estoque/lotes/{lote}");
    private Task<long> PapelAsync(int minimo = 0) => Http.EnviarAsync<long>(Post, "papeis", new PapelDto { Codigo = Unico("P"), Descricao = "Papel de teste", Uso = UsoPapel.CAPA, Gramatura = 200, Largura = 2000, EstoqueMinimoKg = minimo });
    private Task<long> BobinaAsync(long papel, int kg, int dia = 0, string? endereco = null) => Http.EnviarAsync<long>(Post, "bobinas", new ReceberBobina(papel, Unico("B"), "LF-1", Dia.AddDays(dia), kg, endereco));
    private async Task RecusaAsync(HttpClient http, HttpMethod metodo, string caminho, object? corpo, HttpStatusCode esperado, string trecho = "")
    {
        using var r = await http.ChamarAsync(metodo, caminho, corpo);
        var texto = await r.Content.ReadAsStringAsync();
        Assert.True(r.StatusCode == esperado, $"{caminho}: {(int)r.StatusCode} {texto}");
        Assert.Contains(trecho, texto);
    }

    [Fact]
    public async Task Lote_bloqueado_sai_da_fila_e_segura_a_expedicao()
    {
        var caixa = await CaixaAsync();
        var lote = await LoteAsync(caixa, 20, 0, " a-01 ");
        long confirmado = await PedidoAsync(caixa, 8), naFila = await PedidoAsync(caixa, 30);
        await Http.EnviarAsync<Nada>(Post, $"pedidos/{confirmado}/confirmar");
        await Http.EnviarAsync<Nada>(Post, $"pedidos/{naFila}/produzir");
        Assert.Equal((20, 20, 0), await SaldoAsync(caixa) is var s ? (s.Saldo, s.Reservado, s.Livre) : default);

        // O operador para o lote; só o administrador libera.
        using var operador = await api.CriarUsuarioAsync(NivelAcesso.OPERADOR);
        await operador.EnviarAsync<Nada>(Post, $"estoque/lotes/{lote}/bloqueio", new BloquearLote(lote, "Úmido"));
        await RecusaAsync(operador, Post, $"estoque/lotes/{lote}/liberacao", new LiberarLote(lote, "Secou"), HttpStatusCode.Forbidden);
        await RecusaAsync(Http, Post, $"estoque/lotes/{lote}/bloqueio", new BloquearLote(lote, "De novo"), HttpStatusCode.UnprocessableEntity, "bloqueado");

        // A fila devolveu os seus; o confirmado continua com a reserva, mas não sai.
        var d = await VerAsync(lote);
        Assert.Equal(("A-01", "Úmido", 20, 8), (d.Lote.Endereco, d.Lote.Bloqueio, d.Lote.Saldo, d.Lote.Reservado));
        Assert.Equal(confirmado, Assert.Single(d.Pedidos).PedidoId);
        Assert.Equal((8, 12, 0), await SaldoAsync(caixa) is var b ? (b.Reservado, b.Bloqueado, b.Livre) : default);
        var veiculo = await Http.EnviarAsync<long>(Post, "veiculos", new VeiculoDto { Placa = $"EST{Random.Shared.Next(1000, 9999)}", Descricao = "Teste", Tipo = TipoVeiculo.VUC, Comprimento = 4300, Largura = 2100, Altura = 2100, CapacidadeKg = 3000, CustoSaida = 1, CustoKm = 0.01m, Ativo = true });
        await Http.EnviarAsync<long>(Post, $"pedidos/{confirmado}/carga", new CalcularCarga(confirmado, ModoCarga.SOLTA, [veiculo]));
        await RecusaAsync(Http, Post, $"pedidos/{confirmado}/expedir", null, HttpStatusCode.UnprocessableEntity, d.Lote.Numero);
        Assert.Equal("DISPONIVEL", await api.SqlAsync<string>($"select situacao from veiculo where id = {veiculo}"));
        // Rascunho não enxerga o bloqueado como livre, nem consegue reservar.
        var novo = await PedidoAsync(caixa, 1);
        Assert.Equal(0, (await Http.ObterAsync<PedidoDto>($"pedidos/{novo}")).Itens[0].Livre);
        await RecusaAsync(Http, Post, $"pedidos/{novo}/confirmar", null, HttpStatusCode.UnprocessableEntity, "insuficiente");

        await Http.EnviarAsync<Nada>(Post, $"estoque/lotes/{lote}/liberacao", new LiberarLote(lote, "Secou e passou no teste"));
        d = await VerAsync(lote);
        Assert.Equal((null, 20), (d.Lote.Bloqueio, d.Lote.Reservado));
        Assert.Equal("Secou e passou no teste", Assert.Single(d.Bloqueios).Liberacao);
        await Http.EnviarAsync<Nada>(Post, $"pedidos/{confirmado}/expedir");
        Assert.Equal(12, (await VerAsync(lote)).Lote.Saldo);
    }

    [Fact]
    public async Task Bloqueio_passa_a_reserva_da_fila_para_outro_lote()
    {
        var caixa = await CaixaAsync();
        var (velho, novo) = (await LoteAsync(caixa, 10), await LoteAsync(caixa, 10, 5));
        var pedido = await PedidoAsync(caixa, 25);
        await Http.EnviarAsync<Nada>(Post, $"pedidos/{pedido}/produzir");
        await Http.EnviarAsync<Nada>(Post, $"estoque/lotes/{velho}/bloqueio", new BloquearLote(velho, "Medida errada"));
        Assert.Equal((0, 10), ((await VerAsync(velho)).Lote.Reservado, (await VerAsync(novo)).Lote.Reservado));
        // O lote novo completa o pedido sem usar o bloqueado.
        await LoteAsync(caixa, 15, 6);
        Assert.Equal(StatusPedido.CONFIRMADO, (await Http.ObterAsync<PedidoDto>($"pedidos/{pedido}")).Status);
        Assert.Equal(0, (await VerAsync(velho)).Lote.Reservado);
    }

    [Fact]
    public async Task Bobina_da_chegada_ao_fim()
    {
        var papel = await PapelAsync(3000);
        var (nova, velha) = (await BobinaAsync(papel, 1900, 9), await BobinaAsync(papel, 1850, 1, "p-07"));
        async Task<BobinaDto[]> Lista() => [.. (await Http.ObterAsync<Pagina<BobinaDto>>($"bobinas?papelId={papel}")).Itens];
        // A mais antiga vem primeiro e está marcada.
        Assert.Equal([(velha, true), (nova, false)], (await Lista()).Select(b => (b.Id, b.Proxima)));

        var pedido = await PedidoAsync(await CaixaAsync(), 1);
        await Http.EnviarAsync<Nada>(Post, $"bobinas/{velha}/consumo", new ConsumirBobina(velha, 740, pedido));
        var d = await Http.ObterAsync<BobinaDetalhe>($"bobinas/{velha}");
        Assert.Equal((740, 1850, "P-07"), (d.Bobina.SaldoKg, d.Bobina.Metros, d.Bobina.Endereco));
        Assert.Equal((-1110, 740, pedido), d.Movimentos[0] is var m ? (m.Kg, m.SaldoKg, m.PedidoId) : default);
        // O envio repetido não consome de novo.
        await RecusaAsync(Http, Post, $"bobinas/{velha}/consumo", new ConsumirBobina(velha, 740, pedido), HttpStatusCode.UnprocessableEntity, "sobra");
        await RecusaAsync(Http, Post, $"bobinas/{velha}/consumo", new ConsumirBobina(velha, 700, 99_999_999), HttpStatusCode.NotFound);
        await RecusaAsync(Http, Post, $"bobinas/{velha}/consumo", new ConsumirBobina(velha, -1, null), HttpStatusCode.BadRequest);
        await RecusaAsync(Http, Post, "bobinas", new ReceberBobina(papel, d.Bobina.Codigo.ToLowerInvariant(), null, Dia, 100, null), HttpStatusCode.Conflict);

        // Bloqueada, sai da vez e não pode ser usada.
        await Http.EnviarAsync<Nada>(Post, $"bobinas/{velha}/bloqueio", new BloquearBobina(velha, "Borda amassada"));
        Assert.Equal([(velha, false), (nova, true)], (await Lista()).Select(b => (b.Id, b.Proxima)));
        await RecusaAsync(Http, Post, $"bobinas/{velha}/consumo", new ConsumirBobina(velha, 0, null), HttpStatusCode.UnprocessableEntity, "bloqueada");
        var item = (await Http.ObterAsync<AnaliseEstoque>("estoque/analise")).Papeis.Single(p => p.Id == papel);
        Assert.Equal((2640, 1900, 1100, true), (item.Saldo, item.Livre, item.Repor, item.AbaixoDoMinimo));
        await Http.EnviarAsync<Nada>(Post, $"bobinas/{velha}/liberacao", new LiberarBobina(velha, "Refilada"));
        await Http.EnviarAsync<Nada>(Post, $"bobinas/{velha}/consumo", new ConsumirBobina(velha, 0, null));
        Assert.Equal(nova, Assert.Single(await Lista()).Id);

        using var operador = await api.CriarUsuarioAsync(NivelAcesso.OPERADOR);
        await RecusaAsync(operador, Post, $"bobinas/{nova}/ajuste", new AjustarBobina(nova, 1, "x"), HttpStatusCode.Forbidden);
        await RecusaAsync(operador, Post, "papeis", new PapelDto { Codigo = "X", Descricao = "X", Gramatura = 100, Largura = 1000 }, HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Reposicao_soma_a_falta_da_fila_ao_minimo()
    {
        var caixa = await CaixaAsync(50);
        await LoteAsync(caixa, 20);
        async Task<ItemAnalise> Ver() => (await Http.ObterAsync<AnaliseEstoque>("estoque/analise")).Produtos.Single(p => p.Id == caixa);
        Assert.Equal((20, 0, 30, null, ClasseGiro.C), await Ver() is var a ? (a.Livre, a.Falta, a.Repor, a.Sugerido, a.Classe) : default);
        await Http.EnviarAsync<Nada>(Post, $"pedidos/{await PedidoAsync(caixa, 60)}/produzir");
        // Os 20 foram para o pedido, que ainda espera 40; faltam os 40 e o mínimo.
        Assert.Equal((0, 40, 90), await Ver() is var b ? (b.Livre, b.Falta, b.Repor) : default);
        Assert.Equal((0, 0, 20), await Ver() is var c ? (c.Ate30, c.De31a90, c.Mais90) : default);

        // A demonstração tem três meses de saídas: a soma das classes cobre tudo, e o sugerido aparece.
        var todos = (await Http.ObterAsync<AnaliseEstoque>("estoque/analise")).Produtos;
        var calcados = todos.Single(p => p.Codigo == "CX 06");
        Assert.True(calcados is { Classe: ClasseGiro.A, Sugerido: > 0, CoberturaDias: > 0 }, calcados.ToString());
    }

    [Fact]
    public async Task Contagem_acerta_pela_diferenca_mesmo_com_movimento_depois()
    {
        var (caixa, rua) = (await CaixaAsync(), Unico("R"));
        long a = await LoteAsync(caixa, 30, 0, $"{rua}-1"), b = await LoteAsync(caixa, 40, 1, $"{rua}-2"), c = await LoteAsync(caixa, 50, 2, $"{rua}-3");
        using var operador = await api.CriarUsuarioAsync(NivelAcesso.OPERADOR);
        var id = await operador.EnviarAsync<long>(Post, "contagens", new CriarContagem(AlvoContagem.LOTES, 10, rua.ToLowerInvariant()));
        await RecusaAsync(Http, Post, "contagens", new CriarContagem(AlvoContagem.LOTES, 10, rua), HttpStatusCode.UnprocessableEntity, "outra contagem");
        Task<ContagemDto> Ver(HttpClient http) => http.ObterAsync<ContagemDto>($"contagens/{id}");
        var itens = (await Ver(operador)).Itens.ToDictionary(i => i.LoteId!.Value, i => i.Id);
        Assert.Equal([a, b, c], itens.Keys.Order());

        await operador.EnviarAsync<Nada>(Post, $"contagens/{id}/itens", new AnotarContagem(id, [new(itens[a], 28), new(itens[b], 43)]));
        await RecusaAsync(operador, Post, $"contagens/{id}/itens", new AnotarContagem(id, [new(itens[a] + 1_000_000, 1)]), HttpStatusCode.UnprocessableEntity);
        // Quem conta não recebe o saldo do sistema; o administrador recebe.
        Assert.All((await Ver(operador)).Itens, i => Assert.Null(i.Sistema));
        Assert.Equal([-2, 3], (await Ver(Http)).Itens.Where(i => i.Contado is not null).Select(i => i.Diferenca!.Value).Order());
        await RecusaAsync(operador, Post, $"contagens/{id}/fechar", new FecharContagem(id, []), HttpStatusCode.Forbidden);

        // Um acerto depois da contagem não se perde: 30 viram 25 e, com a diferença, 23.
        await Http.EnviarAsync<Nada>(Post, $"estoque/lotes/{a}/ajuste", new AjustarLote(a, 25, "Cinco molhados"));
        await Http.EnviarAsync<Nada>(Post, $"contagens/{id}/fechar", new FecharContagem(id, [itens[a]]));
        Assert.Equal((23, 40, 50), ((await VerAsync(a)).Lote.Saldo, (await VerAsync(b)).Lote.Saldo, (await VerAsync(c)).Lote.Saldo));
        Assert.Equal($"Contagem {id}", (await VerAsync(a)).Movimentos[0].Motivo);
        var fechada = await Ver(operador);
        Assert.Equal((SituacaoContagem.FECHADA, 2, 2), (fechada.Resumo.Situacao, fechada.Resumo.Contados, fechada.Resumo.Diferencas));
        Assert.Equal([itens[a]], fechada.Itens.Where(i => i.Ajustado).Select(i => i.Id));
        await RecusaAsync(Http, Post, $"contagens/{id}/fechar", new FecharContagem(id, []), HttpStatusCode.UnprocessableEntity, "encerrada");
        Assert.True((await Http.ObterAsync<PainelContagens>("contagens")).Acerto.Contados >= 2);
    }

    [Fact]
    public async Task Contagem_nao_deixa_o_saldo_abaixo_do_reservado()
    {
        var (caixa, rua) = (await CaixaAsync(), Unico("R"));
        var lote = await LoteAsync(caixa, 30, 0, rua);
        await Http.EnviarAsync<Nada>(Post, $"pedidos/{await PedidoAsync(caixa, 25)}/confirmar");
        var id = await Http.EnviarAsync<long>(Post, "contagens", new CriarContagem(AlvoContagem.LOTES, 5, rua));
        var item = (await Http.ObterAsync<ContagemDto>($"contagens/{id}")).Itens.Single().Id;
        await RecusaAsync(Http, Post, $"contagens/{id}/fechar", new FecharContagem(id, [item]), HttpStatusCode.UnprocessableEntity, "contado");
        await Http.EnviarAsync<Nada>(Post, $"contagens/{id}/itens", new AnotarContagem(id, [new(item, 20)]));
        await RecusaAsync(Http, Post, $"contagens/{id}/fechar", new FecharContagem(id, [item]), HttpStatusCode.UnprocessableEntity, "reservados");
        Assert.Equal((30, "ABERTA"), ((await VerAsync(lote)).Lote.Saldo, await api.SqlAsync<string>($"select situacao from contagem where id = {id}")));
        // Cancelada, o lote volta a poder ser contado.
        await Http.EnviarAsync<Nada>(Post, $"contagens/{id}/cancelar");
        await Http.EnviarAsync<long>(Post, "contagens", new CriarContagem(AlvoContagem.LOTES, 5, rua));
    }

    [Fact]
    public async Task Contagem_de_bobinas_acerta_os_quilos()
    {
        var (papel, rua) = (await PapelAsync(), Unico("R"));
        var bobina = await BobinaAsync(papel, 1000, 0, rua);
        var id = await Http.EnviarAsync<long>(Post, "contagens", new CriarContagem(AlvoContagem.BOBINAS, 5, rua));
        var item = (await Http.ObterAsync<ContagemDto>($"contagens/{id}")).Itens.Single().Id;
        await Http.EnviarAsync<Nada>(Post, $"contagens/{id}/itens", new AnotarContagem(id, [new(item, 960)]));
        await Http.EnviarAsync<Nada>(Post, $"contagens/{id}/fechar", new FecharContagem(id, [item]));
        var d = await Http.ObterAsync<BobinaDetalhe>($"bobinas/{bobina}");
        Assert.Equal((960, TipoMovimentoPapel.AJUSTE, -40), (d.Bobina.SaldoKg, d.Movimentos[0].Tipo, d.Movimentos[0].Kg));
    }
}
