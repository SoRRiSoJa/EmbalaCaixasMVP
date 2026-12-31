using EmbalaCaixasMVP.Roteirizacao;

namespace EmbalaCaixasMVP.Tests.Unidade;

public sealed class RoteirizacaoTests
{
    private static readonly Cabe Sempre = (_, _, _, _) => true;

    /// <summary>Locais sorteados em um mapa, com ida e volta diferentes, como em ruas de mão única.</summary>
    private static Problema Sortear(Random r, int entregas, int veiculos, int jornada = 0)
    {
        var p = Enumerable.Range(0, entregas + 1).Select(_ => (X: r.Next(100_000), Y: r.Next(100_000))).ToArray();
        p[0] = (50_000, 50_000);
        int[,] metros = new int[entregas + 1, entregas + 1], segundos = new int[entregas + 1, entregas + 1];
        for (var a = 0; a <= entregas; a++)
            for (var b = 0; b <= entregas; b++)
                if (a != b) (metros[a, b], segundos[a, b]) = ((int)(Math.Sqrt(Math.Pow(p[a].X - p[b].X, 2) + Math.Pow(p[a].Y - p[b].Y, 2)) * (1 + r.NextDouble() / 5)), r.Next(600, 7000));
        return new([.. Enumerable.Range(1, entregas).Select(i => new Entrega(i, r.Next(1, entregas + 2), r.Next(1, 40), r.Next(1, 40), r.Next(0, 1800)))],
            [.. Enumerable.Range(1, veiculos).Select(i => new Transporte(i, r.Next(40, 120), r.Next(40, 120), r.Next(100, 900), r.Next(1, 8), r.Next(0, 60)))], new(metros, segundos)) { JornadaSegundos = jornada, SegundosPorParada = 900, TempoLimite = TimeSpan.FromMinutes(2) };
    }

    private static decimal Custo(Problema p, Transporte v, IReadOnlyList<int> ordem, out int segundos)
    {
        long metros = 0; segundos = 0; var de = -1;
        foreach (var e in ordem)
        {
            metros += p.Matriz.Metros[de + 1, e + 1];
            segundos += p.Matriz.Segundos[de + 1, e + 1] + p.Entregas[e].DescargaSegundos + (de >= 0 && p.Entregas[de].ClienteId == p.Entregas[e].ClienteId ? 0 : p.SegundosPorParada);
            de = e;
        }
        metros += p.Matriz.Metros[de + 1, 0]; segundos += p.Matriz.Segundos[de + 1, 0];
        return v.CustoSaida + v.CustoKm * metros / 1000 + v.CustoHora * segundos / 3600;
    }

    private static IEnumerable<int[]> Ordens(int[] itens) => itens.Length == 0 ? [[]] : itens.SelectMany(i => Ordens([.. itens.Where(x => x != i)]).Select(o => (int[])[i, .. o]));

    /// <summary>Experimenta tudo: cada entrega em cada veículo ou de fora, em todas as ordens.</summary>
    private static (int Fora, decimal Custo) ForcaBruta(Problema p, Cabe cabe)
    {
        var melhores = new Dictionary<(int, int), decimal?>();
        decimal? Melhor(int v, int conjunto)
        {
            if (melhores.TryGetValue((v, conjunto), out var m)) return m;
            int[] itens = [.. Enumerable.Range(0, p.Entregas.Count).Where(e => (conjunto >> e & 1) == 1)];
            var veiculo = p.Frota[v];
            if (itens.Sum(e => p.Entregas[e].Volume) <= veiculo.VolumeUtil && itens.Sum(e => p.Entregas[e].PesoGramas) <= veiculo.CapacidadeGramas)
                foreach (var o in Ordens(itens))
                {
                    var c = Custo(p, veiculo, o, out var s);
                    if ((p.JornadaSegundos == 0 || s <= p.JornadaSegundos) && (m is null || c < m) && cabe(veiculo, o, false, 0)) m = c;
                }
            return melhores[(v, conjunto)] = m;
        }
        var melhor = (Fora: int.MaxValue, Custo: decimal.MaxValue);
        var n = p.Frota.Count;
        for (var codigo = 0; codigo < Math.Pow(n + 1, p.Entregas.Count); codigo++)
        {
            var (conjuntos, resto, fora) = (new int[n], codigo, 0);
            for (var e = 0; e < p.Entregas.Count; e++, resto /= n + 1) if (resto % (n + 1) is > 0 and var v) conjuntos[v - 1] |= 1 << e; else fora++;
            decimal? total = 0;
            for (var v = 0; v < n && total is not null; v++) if (conjuntos[v] > 0) total += Melhor(v, conjuntos[v]);
            if (total is { } t && (fora, t).CompareTo(melhor) < 0) melhor = (fora, t);
        }
        return melhor;
    }

    [Fact]
    public void Ate_doze_entregas_o_resultado_e_o_mesmo_de_testar_tudo()
    {
        for (var semente = 1; semente <= 40; semente++)
        {
            var p = Sortear(new Random(semente), 5, 3, semente % 2 == 0 ? 30_000 : 0);
            var (fora, custo) = ForcaBruta(p, Sempre);
            var s = Roteirizador.Planejar(p, Sempre);
            Assert.Equal(fora, s.DeFora.Count);
            Assert.InRange(s.Custo, custo - 0.05m, custo + 0.05m);
            Assert.True(s.Comprovada);
        }
    }

    [Fact]
    public void Quando_a_carga_recusa_uma_ordem_vale_a_proxima_mais_barata()
    {
        for (var semente = 1; semente <= 30; semente++)
        {
            var p = Sortear(new Random(semente), 5, 2) with { OrdensPorConjunto = 1000 };
            // Uma regra que depende da ordem, como a do peso no eixo: a entrega ímpar não pode vir logo depois da par.
            Cabe cabe = (_, o, livre, _) => livre || !o.Zip(o.Skip(1)).Any(x => x.First % 2 == 0 && x.Second % 2 == 1);
            var (fora, custo) = ForcaBruta(p, cabe);
            var s = Roteirizador.Planejar(p, cabe);
            Assert.All(s.Rotas, r => Assert.True(cabe(r.Veiculo, r.Entregas, false, 0)));
            Assert.Equal(fora, s.DeFora.Count);
            Assert.InRange(s.Custo, custo - 0.05m, custo + 0.05m);
            // O limite continua valendo mesmo quando a carga encarece o plano.
            if (s.CustoMinimo is { } minimo) Assert.True(minimo <= s.Custo);
        }
    }

    [Theory]
    [InlineData(12)] [InlineData(45)]
    public void Todo_plano_respeita_capacidade_jornada_e_nao_repete_entrega(int entregas)
    {
        var p = Sortear(new Random(entregas), entregas, 14, 36_000) with { TempoLimite = TimeSpan.FromSeconds(5) };
        var s = Roteirizador.Planejar(p, Sempre);
        Assert.NotEmpty(s.Rotas);
        Assert.Equal(Enumerable.Range(0, entregas), s.Rotas.SelectMany(r => r.Entregas).Concat(s.DeFora.Select(d => d.Entrega)).Order());
        Assert.Distinct(s.Rotas.Select(r => r.Veiculo.Id));
        foreach (var r in s.Rotas)
        {
            Assert.InRange(r.Custo, Custo(p, r.Veiculo, r.Entregas, out var segundos) - 0.05m, Custo(p, r.Veiculo, r.Entregas, out _) + 0.05m);
            Assert.Equal(segundos, r.Segundos);
            Assert.True(segundos <= p.JornadaSegundos);
            Assert.True(r.Entregas.Sum(e => p.Entregas[e].Volume) <= r.Veiculo.VolumeUtil && r.Entregas.Sum(e => p.Entregas[e].PesoGramas) <= r.Veiculo.CapacidadeGramas);
        }
        Assert.Equal(s.Rotas.Sum(r => r.Custo), s.Custo, 1);
        if (entregas > Roteirizador.EntregasNoExato) Assert.Null(s.CustoMinimo);
    }

    [Fact]
    public void Um_veiculo_faz_varias_entregas_pequenas_mesmo_acima_do_tamanho_do_exato()
    {
        var r = new Random(3);
        var p = Sortear(r, 20, 4);
        p = p with { Entregas = [.. p.Entregas.Select(e => e with { Volume = 1, PesoGramas = 1 })], Frota = [.. p.Frota.Select(v => v with { CustoSaida = 2000 })], TempoLimite = TimeSpan.FromSeconds(10) };
        var s = Roteirizador.Planejar(p, Sempre);
        Assert.Empty(s.DeFora);
        Assert.Single(s.Rotas);
    }

    [Fact]
    public void O_que_fica_de_fora_vem_com_o_motivo_e_o_urgente_vai_primeiro()
    {
        int[,] metros = { { 0, 9000, 9000, 9000, 900_000 }, { 9000, 0, 9000, 9000, 900_000 }, { 9000, 9000, 0, 9000, 900_000 }, { 9000, 9000, 9000, 0, 900_000 }, { 900_000, 900_000, 900_000, 900_000, 0 } };
        int[,] segundos = new int[5, 5];
        for (var a = 0; a < 5; a++) for (var b = 0; b < 5; b++) segundos[a, b] = metros[a, b] / 15;
        var s = Roteirizador.Planejar(new([new(1, 1, 10, 1), new(2, 2, 10, 1, 0, 50), new(3, 3, 99, 1), new(4, 4, 5, 1)], [new(1, 12, 100, 100, 2, 0)], new(metros, segundos)) { JornadaSegundos = 36_000 }, Sempre);
        Assert.Equal([1], Assert.Single(s.Rotas).Entregas);
        Assert.Equal([(0, MotivoFora.SEM_VEICULO), (2, MotivoFora.NAO_CABE), (3, MotivoFora.LONGE_DEMAIS)], s.DeFora);
    }

    [Fact]
    public void Insiste_na_carga_recusada_quando_ainda_pode_haver_plano_mais_barato()
    {
        int[,] metros = { { 0, 100_000, 100_000 }, { 100_000, 0, 5_000 }, { 100_000, 5_000, 0 } };
        var p = new Problema([new(1, 1, 10, 1), new(2, 2, 10, 1)], [new(1, 50, 100, 100, 2, 0), new(2, 50, 100, 100, 2, 0)], new(metros, metros));
        // As duas entregas juntas só cabem para quem procura mais.
        var s = Roteirizador.Planejar(p, (_, o, _, esforco) => o.Count == 1 || esforco >= 2);
        Assert.Single(s.Rotas);
        Assert.True(s.Comprovada);
        var nunca = Roteirizador.Planejar(p, (_, o, _, _) => o.Count == 1);
        Assert.Equal(2, nunca.Rotas.Count);
        Assert.False(nunca.Comprovada);
        Assert.Equal(s.Custo, nunca.CustoMinimo);
    }
}
