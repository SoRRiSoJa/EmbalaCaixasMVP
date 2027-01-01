using EmbalaCaixasMVP.Application.Cadastros;
using EmbalaCaixasMVP.Application.Producao;
using EmbalaCaixasMVP.Domain.Comum;
using EmbalaCaixasMVP.Domain.Producao;

namespace EmbalaCaixasMVP.Tests.Unidade;

public sealed class ProcessoTests
{
    private static MaquinaProducao M(long id, TipoMaquina tipo, int velocidade = 6000, int preparo = 10, Operacao extras = 0, int cores = 4, int largura = 2500, int comprimento = 1500) =>
        new(id, $"M{id}", tipo, CatalogoMaquinas.De(tipo).Padrao | extras, null, largura, null, tipo == TipoMaquina.ONDULADEIRA ? 5000 : comprimento, OndasAceitas.TODAS, cores, velocidade, preparo, 60);

    private static readonly MaquinaProducao Linha = M(1, TipoMaquina.ONDULADEIRA, 100), Flexo = M(2, TipoMaquina.IMPRESSORA_FLEXO), Slotter = M(3, TipoMaquina.SLOTTER), Coladeira = M(4, TipoMaquina.COLADEIRA),
        Amarradeira = M(5, TipoMaquina.AMARRADEIRA, 600), Ffg = M(6, TipoMaquina.FFG, 12000, 15), Plana = M(7, TipoMaquina.CORTE_VINCO_PLANA, 3000), Grampeadeira = M(8, TipoMaquina.GRAMPEADEIRA, 1000);

    /// <summary>Maleta 40 × 30 × 20: chapa de 143,5 × 50 cm.</summary>
    private static CaixaDto Maleta => new() { Codigo = "T", Modelo = ModeloCaixa.MALETA, Onda = TipoOnda.B, Comprimento = 400, Largura = 300, Altura = 200, Gramatura = 400, CaixasPorFardo = 25, FardoComprimento = 700, FardoLargura = 500, FardoPeso = 7000, CoresImpressao = 2 };
    private static IReadOnlyList<Etapa> Montar(CaixaDto c, int fardos, params MaquinaProducao[] maquinas) => Processo.Montar(ProcessoServico.Produto(c), fardos, maquinas);
    private static long?[] Ids(IEnumerable<Etapa> e) => [.. e.Select(x => x.MaquinaId)];

    [Fact]
    public void Maleta_impressa_passa_pelas_maquinas_na_ordem_do_processo()
    {
        var etapas = Montar(Maleta, 40, Amarradeira, Coladeira, Slotter, Flexo, Linha);
        Assert.Equal([1, 2, 3, 4, 5], Ids(etapas));
        Assert.Equal([Operacao.ONDULAR, Operacao.IMPRIMIR, Operacao.ENTALHAR, Operacao.COLAR, Operacao.AMARRAR], etapas.Select(e => e.Operacoes));
        // 1.000 chapas, cinco lado a lado na largura de 250 cm: 200 cortes de 1,435 m a 100 m/min.
        Assert.Equal(2.87m, etapas[0].ProducaoMinutos);
        Assert.Equal((10m, 10m, 20m), (etapas[1].PreparoMinutos, etapas[1].ProducaoMinutos, etapas[1].Custo));
    }

    [Fact]
    public void Linha_integrada_substitui_tres_maquinas_quando_e_mais_rapida()
    {
        Assert.Equal([1, 6, 5], Ids(Montar(Maleta, 40, Linha, Flexo, Slotter, Coladeira, Amarradeira, Ffg)));
        // Preparo caro em tiragem pequena: volta para as máquinas separadas.
        Assert.Equal([1, 2, 3, 4, 5], Ids(Montar(Maleta, 1, Linha, Flexo, Slotter, Coladeira, Amarradeira, Ffg with { PreparoMinutos = 60 })));
    }

    [Fact]
    public void Cada_produto_pede_as_suas_etapas()
    {
        static Operacao[] De(CaixaDto c) => [.. ProcessoServico.Produto(c).Operacoes];
        Assert.Equal([Operacao.ONDULAR, Operacao.AMARRAR], De(Maleta with { Modelo = ModeloCaixa.CHAPA, CoresImpressao = 0 }));
        Assert.Equal([Operacao.ONDULAR, Operacao.ENTALHAR, Operacao.GRAMPEAR, Operacao.AMARRAR, Operacao.PALETIZAR], De(Maleta with { CoresImpressao = 0, Fechamento = Fechamento.GRAMPO, Paletizar = true }));
        Assert.Equal([Operacao.ONDULAR, Operacao.IMPRIMIR, Operacao.CORTE_VINCO, Operacao.AMARRAR], De(Maleta with { Modelo = ModeloCaixa.CORTE_VINCO, Fechamento = Fechamento.NENHUM }));
    }

    [Fact]
    public void Sem_onduladeira_a_chapa_e_comprada_e_sem_slotter_falta_maquina()
    {
        var etapas = Montar(Maleta, 40, Flexo, Coladeira, Amarradeira);
        Assert.True(etapas[0] is { ChapaComprada: true, Problema: null, MaquinaId: null });
        Assert.Contains("nenhuma máquina cadastrada", etapas.Single(e => e.Operacoes == Operacao.ENTALHAR).Problema);
        // O resto do caminho continua valendo.
        Assert.Equal([null, 2, null, 4, 5], Ids(etapas));
    }

    [Theory]
    [InlineData(1000, 1500, 4, null, "fora dos limites")]
    [InlineData(2500, 400, 4, null, "fora dos limites")]
    [InlineData(2500, 1500, 1, null, "imprime até 1 cor,")]
    [InlineData(2500, 1500, 4, "está em manutenção", "manutenção")]
    public void Maquina_que_nao_serve_diz_o_motivo(int largura, int comprimento, int cores, string? parada, string motivo) =>
        Assert.Contains(motivo, Processo.Avaliar(Flexo with { LarguraMax = largura, ComprimentoMax = comprimento, Cores = cores, Parada = parada }, Operacao.IMPRIMIR, ProcessoServico.Produto(Maleta), 1).Problema);

    [Fact]
    public void Onda_que_a_maquina_nao_aceita_e_recusada() =>
        Assert.Contains("onda BC", Processo.Avaliar(Slotter with { Ondas = OndasAceitas.B | OndasAceitas.C }, Operacao.ENTALHAR, ProcessoServico.Produto(Maleta with { Onda = TipoOnda.BC }), 1).Problema);

    [Fact]
    public void Maquina_escolhida_a_mao_fica_e_o_resto_se_ajusta()
    {
        MaquinaProducao[] todas = [Linha, Flexo, Slotter, Coladeira, Amarradeira, Ffg];
        var etapas = Processo.Montar(ProcessoServico.Produto(Maleta), 400, todas, new Dictionary<Operacao, long> { [Operacao.IMPRIMIR] = Flexo.Id });
        Assert.Equal(Operacao.IMPRIMIR, etapas.Single(e => e.MaquinaId == Flexo.Id).Escolhida);
        Assert.All(etapas, e => Assert.Null(e.Problema));
    }

    [Fact]
    public void Conjunto_parado_para_a_linha_e_o_mais_lento_da_o_passo()
    {
        MaquinaDto linha = new() { Id = 1, Nome = "Linha", Tipo = TipoMaquina.ONDULADEIRA, Operacoes = Operacao.ONDULAR, LarguraMax = 2500, Velocidade = 200 },
            forno = new() { Id = 2, Nome = "Forno", Tipo = TipoMaquina.COLADEIRA_DUPLA, LinhaId = 1, LarguraMax = 2200, Velocidade = 120 };
        var m = Assert.Single(MaquinaDto.Etapas([linha, forno]));
        Assert.Equal((2200, 120, null), (m.LarguraMax, m.Velocidade, m.Parada));
        Assert.Equal("Forno está em manutenção", MaquinaDto.Etapas([linha, forno with { Situacao = SituacaoMaquina.MANUTENCAO }]).Single().Parada);
        Assert.Null(MaquinaDto.Etapas([linha, forno with { Situacao = SituacaoMaquina.MANUTENCAO, Ativo = false }]).Single().Parada);
    }

    [Fact]
    public void Corte_e_vinco_conta_chapas_pela_faca()
    {
        var c = Maleta with { Modelo = ModeloCaixa.CORTE_VINCO, Fechamento = Fechamento.COLA, CoresImpressao = 0, ChapaComprimento = 950, ChapaLargura = 1300, PecasPorChapa = 4 };
        var etapas = Montar(c, 10, Linha, Plana with { LarguraMax = 1400, ComprimentoMax = 1000 }, Coladeira with { LarguraMax = 600 }, Amarradeira);
        // 250 peças em 63 chapas, que giram para caber. A peça solta não é medida pela chapa.
        Assert.Equal([1, 7, 4, 5], Ids(etapas));
        Assert.Equal(63, etapas[1].Quantidade);
        Assert.Equal(2.5m, etapas[2].ProducaoMinutos);
        Assert.Equal((250, UnidadeProduto.PECA), (etapas[2].Quantidade, etapas[2].Unidade));
        // A FFG não entra só para colar, mesmo mais rápida.
        Assert.DoesNotContain(Montar(c, 10, Linha, Plana, Coladeira, Amarradeira, Ffg with { PreparoMinutos = 0 }), e => e.MaquinaId == Ffg.Id);
        // Sem a medida da chapa, o processo sai mesmo assim.
        Assert.All(Montar(c with { ChapaComprimento = null, ChapaLargura = null }, 10, Linha, Plana, Coladeira, Amarradeira), e => Assert.Null(e.Problema));
    }

    /// <summary>O caminho escolhido contra a busca por todos os caminhos, em fábricas sorteadas.</summary>
    [Fact]
    public void Nenhum_caminho_e_mais_rapido_que_o_escolhido()
    {
        var r = new Random(7);
        TipoMaquina[] tipos = [TipoMaquina.ONDULADEIRA, TipoMaquina.IMPRESSORA_FLEXO, TipoMaquina.SLOTTER, TipoMaquina.FFG, TipoMaquina.COLADEIRA, TipoMaquina.AMARRADEIRA];
        for (var n = 0; n < 200; n++)
        {
            var maquinas = tipos.SelectMany(t => Enumerable.Range(0, r.Next(1, 4)).Select(_ => t)).Select((t, i) => M(i + 1, t, r.Next(20, 9000), r.Next(0, 60), r.Next(2) == 0 ? CatalogoMaquinas.De(t).Opcionais : 0, r.Next(1, 4), r.Next(1200, 2600))).ToArray();
            var produto = ProcessoServico.Produto(Maleta);
            var fardos = r.Next(1, 300);
            decimal? Melhor(int i)
            {
                if (i == produto.Operacoes.Count) return 0;
                decimal? menor = null;
                var bloco = Operacao.NENHUMA;
                for (var j = i; j < produto.Operacoes.Count; j++)
                {
                    bloco |= produto.Operacoes[j];
                    if (Melhor(j + 1) is not { } resto) continue;
                    foreach (var e in maquinas.Select(m => Processo.Avaliar(m, bloco, produto, fardos)).Where(e => e.Problema is null)) menor = Math.Min(menor ?? decimal.MaxValue, e.Minutos + resto);
                }
                return menor;
            }
            var etapas = Processo.Montar(produto, fardos, maquinas);
            if (Melhor(0) is { } otimo) Assert.Equal(otimo, etapas.Sum(e => e.Minutos));
            else Assert.Contains(etapas, e => e.Problema is not null);
        }
    }
}
