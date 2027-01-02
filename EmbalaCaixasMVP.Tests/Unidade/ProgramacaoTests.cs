using EmbalaCaixasMVP.Domain.Cadastros;
using EmbalaCaixasMVP.Domain.Comum;
using EmbalaCaixasMVP.Domain.Producao;

namespace EmbalaCaixasMVP.Tests.Unidade;

/// <summary>Composição da chapa, horário de trabalho e sequência sugerida.</summary>
public sealed class ProgramacaoTests
{
    // ------------------------------------------------------------ papel
    private static readonly FatoresOnda Fatores = new(1.28m, 1.33m, 1.43m);
    private static readonly Camada Capa = new(UsoPapel.CAPA, 150, 2200), Miolo = new(UsoPapel.MIOLO, 110, 2200);
    private static readonly MaquinaProducao Linha = new(1, "Linha", TipoMaquina.ONDULADEIRA, Operacao.ONDULAR, 700, 2200, 500, 5000, OndasAceitas.TODAS, 0, 150, 12, 0, 40);
    private static ProdutoFabricado Chapa(TipoOnda onda) => new([Operacao.ONDULAR], onda, 1000, 500, false, 1, 0, 10, 1000, 500, 0.5m);

    [Fact]
    public void Papel_previsto_confere_com_a_conta_a_mao()
    {
        // 100 chapas de 100 × 50 cm: cabem 4 de 50 cm nos 216 cm úteis, em 25 cortes de 1 m.
        var p = Composicao.Prever(Chapa(TipoOnda.B), 10, Linha, [Capa, Miolo, Capa], Fatores, 0)!;
        Assert.Equal((100, 25m, 4, false), (p.Chapas, p.Metros, p.LadoALado, p.Aproximada));
        // Capa: 25 m × 2,2 m × 150 g = 8,25 kg. Miolo: 25 × 2,2 × 110 × 1,33 = 8,05 kg.
        Assert.Equal([8.2m, 8.0m, 8.2m], p.Kg);
        Assert.Equal(2000m / 2200, p.Aproveitamento);
        Assert.Equal(105, Composicao.Prever(Chapa(TipoOnda.B), 10, Linha, [Capa, Miolo, Capa], Fatores, 5)!.Chapas);
        // Papel mais estreito leva menos chapas lado a lado e anda mais.
        Camada[] estreito = [Capa with { Largura = 1100 }, Miolo with { Largura = 1100 }, Capa with { Largura = 1100 }];
        Assert.Equal((2, 50m), Composicao.Prever(Chapa(TipoOnda.B), 10, Linha, estreito, Fatores, 0) is { } e ? (e.LadoALado, e.Metros) : default);
        Assert.Null(Composicao.Prever(Chapa(TipoOnda.B), 10, Linha, [.. estreito.Select(c => c with { Largura = 500 })], Fatores, 0));
    }

    [Fact]
    public void Parede_dupla_usa_o_fator_de_cada_onda_e_exige_cinco_papeis()
    {
        Assert.Equal((int)Math.Round(450 + 110 * 1.33m + 110 * 1.43m), Composicao.Gramatura(TipoOnda.BC, [Capa, Miolo, Capa, Miolo, Capa], Fatores));
        Assert.Null(Composicao.Problema(TipoOnda.BC, [Capa, Miolo, Miolo, Miolo, Capa]));
        Assert.Contains("5 papéis", Composicao.Problema(TipoOnda.BC, [Capa, Miolo, Capa]));
        Assert.Contains("miolo", Composicao.Problema(TipoOnda.B, [Capa, Capa, Capa]));
        Assert.Contains("capa", Composicao.Problema(TipoOnda.B, [Miolo, Miolo, Capa]));
        Assert.Contains("mesma largura", Composicao.Problema(TipoOnda.B, [Capa, Miolo with { Largura = 1800 }, Capa]));
    }

    // ------------------------------------------------------------ expediente
    [Fact]
    public void Expediente_pula_a_noite_e_o_fim_de_semana()
    {
        var x = new Expediente(new(7, 0), 8, DiasSemana.SEGUNDA | DiasSemana.TERCA | DiasSemana.QUARTA | DiasSemana.QUINTA | DiasSemana.SEXTA);
        DateTime sexta = new(2026, 6, 5, 14, 0, 0), segunda = new(2026, 6, 8, 7, 0, 0);
        Assert.Equal(segunda.AddMinutes(30), x.Depois(sexta, 90));
        Assert.Equal(60, x.Minutos(sexta, segunda));
        Assert.Equal(-60, x.Minutos(segunda, sexta));
        Assert.Equal(480, x.Minutos(new(2026, 6, 6, 9, 0, 0), new(2026, 6, 9, 7, 0, 0)));
        // Turno que passa da meia-noite continua no dia seguinte.
        var noite = new Expediente(new(22, 0), 8, DiasSemana.SEXTA);
        Assert.Equal(new DateTime(2026, 6, 6, 5, 0, 0), noite.Depois(new(2026, 6, 6, 4, 0, 0), 60));
    }

    // ------------------------------------------------------------ preparo
    private static Montagem M(long caixa, long? composicao = null, int chapa = 1000, TintaUsada[]? tintas = null, long[]? facas = null, int fardo = 600) => new(caixa, TipoOnda.B, composicao, chapa, 500, fardo, 400, tintas ?? [], facas ?? []);
    private static readonly TintaUsada Preto = new(1, 1, 9), Amarelo = new(1, 2, 3);

    [Fact]
    public void Preparo_depende_do_que_estava_na_maquina()
    {
        static (decimal, TipoPreparo, bool) De(MaquinaNaFila m, Montagem a, Montagem b, Operacao o) => Programador.Preparar(m, (a, o), b, o);
        MaquinaNaFila ondula = new(1, 12, 3, 0), flexo = new(2, 20, 8, 12), semParcial = new(3, 20, null, 0);
        Assert.Equal((12, TipoPreparo.COMPLETO, false), Programador.Preparar(ondula, null, M(1, 7), Operacao.ONDULAR));
        Assert.Equal((0, TipoPreparo.NENHUM, false), De(ondula, M(1, 7), M(1, 7), Operacao.ONDULAR));
        Assert.Equal((3, TipoPreparo.PARCIAL, false), De(ondula, M(1, 7), M(2, 7, 1200), Operacao.ONDULAR));
        Assert.Equal((12, TipoPreparo.COMPLETO, false), De(ondula, M(1, 7), M(2, 8), Operacao.ONDULAR));
        // Sem a composição no cadastro, não dá para dizer que o papel é o mesmo.
        Assert.Equal((12, TipoPreparo.COMPLETO, false), De(ondula, M(1), M(2), Operacao.ONDULAR));
        // Da escura para a clara lava; da clara para a escura, não.
        Assert.Equal((32, TipoPreparo.COMPLETO, true), De(flexo, M(1, tintas: [Preto]), M(2, tintas: [Amarelo]), Operacao.IMPRIMIR));
        Assert.Equal((20, TipoPreparo.COMPLETO, false), De(flexo, M(1, tintas: [Amarelo]), M(2, tintas: [Preto]), Operacao.IMPRIMIR));
        Assert.Equal((8, TipoPreparo.PARCIAL, false), De(flexo, M(1, tintas: [Preto]), M(2, tintas: [Preto]), Operacao.IMPRIMIR));
        Assert.Equal((20, TipoPreparo.COMPLETO, false), De(semParcial, M(1, tintas: [Preto]), M(2, tintas: [Preto]), Operacao.IMPRIMIR));
    }

    // ------------------------------------------------------------ sequência
    private static Servico S(long pedido, decimal? prazo, Montagem m, decimal minutos = 30, bool urgente = false) => new(pedido, (int)pedido, urgente, prazo, m, [[new(1, Operacao.ONDULAR, 1, minutos)]]);

    [Fact]
    public void Junta_o_mesmo_papel_sem_atrasar_ninguem()
    {
        MaquinaNaFila[] maquinas = [new(1, 30, 5, 0)];
        var p = Programador.Programar([S(1, 5000, M(1, 1)), S(2, 5000, M(2, 2)), S(3, 5000, M(3, 1)), S(4, 5000, M(4, 2))], maquinas);
        Assert.Equal((120, 70), (p.Atual.Preparo, p.Sugerida.Preparo));
        Assert.Equal(0, p.Sugerida.Atrasados);
        // Quando juntar atrasaria o segundo pedido, o prazo vence.
        var apertado = Programador.Programar([S(1, 5000, M(1, 1)), S(2, 125, M(2, 2)), S(3, 5000, M(3, 1))], maquinas);
        Assert.Equal(0, apertado.Sugerida.Atrasados);
    }

    [Fact]
    public void Urgente_passa_na_frente_mesmo_com_folga()
    {
        var p = Programador.Programar([S(1, 100, M(1, 1), 60), S(2, 5000, M(2, 2), 60, urgente: true)], [new(1, 10, null, 0)]);
        Assert.Equal(1, p.Sugerida.Marcacoes[0].Servico);
        Assert.Equal(70, p.Sugerida.Fins[2]);
    }

    [Fact]
    public void Troca_de_maquina_quando_a_fila_de_uma_esta_cheia()
    {
        static Servico Dois(long id) => new(id, (int)id, false, 100, M(id), [[new(1, Operacao.IMPRIMIR, 1, 60)], [new(1, Operacao.IMPRIMIR, 2, 80)]]);
        var p = Programador.Programar([Dois(1), Dois(2)], [new(1, 10, null, 0), new(2, 10, null, 0)]);
        Assert.Equal((1, 0), (p.Atual.Atrasados, p.Sugerida.Atrasados));
        Assert.Equal(1, p.Caminhos.Sum());
    }

    [Fact]
    public void Parado_so_ocupa_a_maquina_com_o_que_ja_comecou()
    {
        var parado = new Servico(1, 1, false, 10, M(1), [[new(1, Operacao.ONDULAR, 1, 45, true), new(2, Operacao.AMARRAR, 1, 30)]], true);
        var p = Programador.Programar([parado, S(2, null, M(2), 20)], [new(1, 10, null, 0)]);
        Assert.Equal([0, 45], p.Sugerida.Marcacoes.Select(m => m.Inicio));
        Assert.Equal([2L], p.Sugerida.Fins.Keys);
        Assert.Equal(75, p.Sugerida.Fim);
        Assert.Empty(Programador.Programar([], []).Sugerida.Marcacoes);
    }

    /// <summary>Filas sorteadas: a sugestão respeita a ordem das etapas, uma por máquina, e nunca é pior que a fila.</summary>
    [Fact]
    public void Nunca_e_pior_que_a_fila_nem_poe_duas_etapas_na_mesma_maquina()
    {
        for (var semente = 1; semente <= 60; semente++)
        {
            var r = new Random(semente);
            MaquinaNaFila[] maquinas = [.. Enumerable.Range(1, 5).Select(i => new MaquinaNaFila(i, r.Next(5, 40), r.Next(2) == 0 ? null : r.Next(1, 5), r.Next(0, 15), 1 + r.Next(-3, 6) / 10m))];
            var servicos = Enumerable.Range(1, r.Next(2, 18)).Select(i =>
            {
                IReadOnlyList<Passo> Caminho() => [.. Enumerable.Range(1, r.Next(1, 4)).Select(o => new Passo(o, (Operacao)(1 << (o - 1)), r.Next(1, 6), r.Next(1, 120)))];
                return new Servico((i + 1) / 2, i, r.Next(6) == 0, r.Next(4) == 0 ? null : r.Next(-200, 1500), M(r.Next(1, 6), r.Next(1, 4), r.Next(1, 4) * 500, [new(1, r.Next(1, 4), r.Next(1, 10))]), [.. Enumerable.Range(0, r.Next(1, 4)).Select(_ => Caminho())], r.Next(10) == 0);
            }).ToList();
            var p = Programador.Programar(servicos, maquinas);
            Assert.False(p.Atual.MelhorQue(p.Sugerida), $"semente {semente}");
            foreach (var agenda in new[] { p.Atual, p.Sugerida })
                foreach (var grupo in agenda.Marcacoes.GroupBy(m => $"maquina {m.Passo.MaquinaId}").Concat(agenda.Marcacoes.GroupBy(m => $"servico {m.Servico}")))
                    foreach (var (a, b) in grupo.OrderBy(m => m.Inicio).ThenBy(m => m.Fim).Zip(grupo.OrderBy(m => m.Inicio).ThenBy(m => m.Fim).Skip(1)))
                        Assert.True(b.Inicio >= a.Fim && (!grupo.Key.StartsWith("servico") || b.Passo.Ordem > a.Passo.Ordem), $"semente {semente}, {grupo.Key}");
            Assert.Equal(servicos.Select((s, i) => s.Parado ? 0 : s.Caminhos[p.Caminhos[i]].Count).Sum(), p.Sugerida.Marcacoes.Count);
            // O mesmo pedido de cálculo dá sempre a mesma resposta.
            Assert.Equal(p.Sugerida.Marcacoes, Programador.Programar(servicos, maquinas).Sugerida.Marcacoes);
        }
    }
}
