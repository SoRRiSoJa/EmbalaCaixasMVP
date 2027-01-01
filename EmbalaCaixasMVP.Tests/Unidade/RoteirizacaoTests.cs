using EmbalaCaixasMVP.Roteirizacao;

namespace EmbalaCaixasMVP.Tests.Unidade;

public sealed class RoteirizacaoTests
{
    private static readonly Cabe Sempre = (_, _, _, _, _) => true;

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

    /// <summary>Dá a cada cliente um ou dois períodos de recebimento por dia, com todos os tempos em múltiplos de cinco minutos.</summary>
    private static Problema ComHorario(Problema p, Random r, int ultimaSaida = 21_600)
    {
        static int Cinco(int s) => s / 300 * 300;
        // Pedidos do mesmo cliente ficam no mesmo lugar, e ir direto nunca demora mais do que dar a volta por outro ponto.
        var n = p.Entregas.Count + 1;
        int Lugar(int i) => i == 0 ? 0 : p.Entregas.ToList().FindIndex(e => e.ClienteId == p.Entregas[i - 1].ClienteId) + 1;
        int[,] segundos = new int[n, n], metros = new int[n, n];
        for (var a = 0; a < n; a++) for (var b = 0; b < n; b++) (segundos[a, b], metros[a, b]) = (Cinco(p.Matriz.Segundos[Lugar(a), Lugar(b)]), p.Matriz.Metros[Lugar(a), Lugar(b)]);
        for (var c = 0; c < n; c++) for (var a = 0; a < n; a++) for (var b = 0; b < n; b++) segundos[a, b] = Math.Min(segundos[a, b], segundos[a, c] + segundos[c, b]);
        var horarios = p.Entregas.Select(e => e.ClienteId).Distinct().ToDictionary(c => c, _ =>
        {
            int abre = Cinco(r.Next(-7200, 25_000)), fecha = abre + Cinco(r.Next(1800, 9000)), volta = fecha + Cinco(r.Next(1800, 9000));
            Janela[]? dia = r.Next(4) switch { 0 => null, 1 => [new(abre, fecha)], _ => [new(abre, fecha), new(volta, volta + Cinco(r.Next(1800, 9000)))] };
            return dia;
        });
        return p with { Entregas = [.. p.Entregas.Select(e => e with { DescargaSegundos = Cinco(e.DescargaSegundos), Janelas = horarios[e.ClienteId] })], Matriz = new(metros, segundos), UltimaSaidaSegundos = ultimaSaida };
    }

    /// <summary>Simula a viagem, minuto a minuto do relógio. Nulo quando chega depois de o cliente fechar.</summary>
    private static int? Duracao(Problema p, IReadOnlyList<int> ordem, int saida)
    {
        var (agora, de) = (saida, -1);
        foreach (var e in ordem)
        {
            agora += p.Matriz.Segundos[de + 1, e + 1];
            if (de < 0 || p.Entregas[de].ClienteId != p.Entregas[e].ClienteId)
            {
                if (p.Entregas[e].Janelas is { } janelas)
                {
                    var aberta = janelas.Where(j => agora <= j.Fim).Select(j => (int?)j.Inicio).FirstOrDefault();
                    if (aberta is not { } abre) return null;
                    agora = Math.Max(agora, abre);
                }
                agora += p.SegundosPorParada;
            }
            agora += p.Entregas[e].DescargaSegundos;
            de = e;
        }
        return agora + p.Matriz.Segundos[de + 1, 0] - saida;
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
        if (p.Entregas.Any(e => e.Janelas is not null))
        {
            segundos = Enumerable.Range(0, p.UltimaSaidaSegundos / 300 + 1).Min(i => Duracao(p, ordem, i * 300)) ?? int.MaxValue;
            if (segundos == int.MaxValue) return decimal.MaxValue;
        }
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
                    if (c < decimal.MaxValue && (p.JornadaSegundos == 0 || s <= p.JornadaSegundos) && (m is null || c < m) && cabe(veiculo, o, false, 0, 1)) m = c;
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
    public void Com_horario_de_recebimento_o_resultado_e_o_mesmo_de_testar_tudo()
    {
        var comEspera = 0;
        for (var semente = 1; semente <= 60; semente++)
        {
            var r = new Random(semente);
            var p = ComHorario(Sortear(r, 5, 3, semente % 2 == 0 ? 30_000 : 0), r, semente % 3 * 10_800);
            if (semente % 4 == 0) p = p with { OrdensPorConjunto = 1000 };
            Cabe cabe = semente % 4 == 0 ? (_, o, livre, _, _) => livre || !o.Zip(o.Skip(1)).Any(x => p.Entregas[x.First].ClienteId % 2 == 0 && p.Entregas[x.Second].ClienteId % 2 == 1) : Sempre;
            var (fora, custo) = ForcaBruta(p, cabe);
            var s = Roteirizador.Planejar(p, cabe);
            Assert.Equal(fora, s.DeFora.Count);
            Assert.InRange(s.Custo, custo - 0.05m, custo + 0.05m);
            if (semente % 4 != 0) Assert.True(s.Comprovada);
            if (s.CustoMinimo is { } minimo) Assert.True(minimo <= s.Custo);
            foreach (var rota in s.Rotas) { ConferirHorarios(p, rota); comEspera += rota.Esperas.Count(e => e > 0); }
        }
        Assert.True(comEspera > 10);
    }

    private static void ConferirHorarios(Problema p, Rota r)
    {
        Assert.InRange(r.Saida, 0, p.UltimaSaidaSegundos);
        Assert.Equal(Duracao(p, r.Entregas, r.Saida), r.Segundos);
        for (var i = 0; i < r.Entregas.Count; i++)
        {
            if (p.Entregas[r.Entregas[i]].Janelas is not { } janelas || i > 0 && p.Entregas[r.Entregas[i - 1]].ClienteId == p.Entregas[r.Entregas[i]].ClienteId) continue;
            Assert.Contains(janelas, j => r.Saida + r.Chegadas[i] + r.Esperas[i] is var inicio && inicio >= j.Inicio && inicio <= j.Fim);
        }
    }

    [Fact]
    public void Sai_mais_tarde_para_nao_esperar_na_porta_do_cliente()
    {
        int[,] metros = { { 0, 60_000, 60_000 }, { 60_000, 0, 10_000 }, { 60_000, 10_000, 0 } }, segundos = { { 0, 3600, 3600 }, { 3600, 0, 600 }, { 3600, 600, 0 } };
        var p = new Problema([new(1, 1, 10, 1) { Janelas = [new(21_600, 30_000)] }, new(2, 2, 10, 1)], [new(1, 50, 100, 100, 2, 30)], new(metros, segundos)) { UltimaSaidaSegundos = 36_000, JornadaSegundos = 36_000 };
        var r = Assert.Single(Roteirizador.Planejar(p, Sempre).Rotas);
        Assert.All(r.Esperas, e => Assert.Equal(0, e));
        Assert.Equal(7800, r.Segundos);
        // Com a saída fixa, espera. E quem só recebe antes de o veículo conseguir chegar fica de fora, com o motivo.
        r = Assert.Single(Roteirizador.Planejar(p with { UltimaSaidaSegundos = 0 }, Sempre).Rotas);
        Assert.Equal([2, 1], r.Entregas.Select(e => e + 1));
        Assert.Equal([0, 21_600 - 4200], r.Esperas);
        foreach (Janela[] nunca in new Janela[][] { [new(0, 3599)], [] })
            Assert.Equal([(0, MotivoFora.FORA_DO_HORARIO)], Roteirizador.Planejar(p with { Entregas = [p.Entregas[0] with { Janelas = nunca }, p.Entregas[1]] }, Sempre).DeFora);
    }

    [Theory]
    [InlineData(12, 1)] [InlineData(12, 2)] [InlineData(12, 3)] [InlineData(40, 4)]
    public void Muitas_entregas_pequenas_com_horario_saem_no_tempo_e_dentro_dele(int entregas, int semente)
    {
        var r = new Random(semente);
        var p = ComHorario(Sortear(r, entregas, 8, 43_200), r);
        p = p with { Entregas = [.. p.Entregas.Select(e => e with { Volume = 1, PesoGramas = 1 })], Matriz = p.Matriz with { Segundos = Reduzir(p.Matriz.Segundos) }, TempoLimite = TimeSpan.FromSeconds(6) };
        var s = Roteirizador.Planejar(p, Sempre);
        Assert.Equal(Enumerable.Range(0, entregas), s.Rotas.SelectMany(x => x.Entregas).Concat(s.DeFora.Select(d => d.Entrega)).Order());
        Assert.DoesNotContain(s.DeFora, d => d.Motivo == MotivoFora.SEM_VEICULO);
        Assert.All(s.Rotas, x => { ConferirHorarios(p, x); Assert.True(x.Segundos <= p.JornadaSegundos); });
        if (entregas <= Roteirizador.EntregasNoExato) Assert.True(s.Comprovada);
        Assert.True(s.Duracao < TimeSpan.FromSeconds(15));
    }

    private static int[,] Reduzir(int[,] segundos)
    {
        var menor = (int[,])segundos.Clone();
        for (var a = 0; a < menor.GetLength(0); a++) for (var b = 0; b < menor.GetLength(1); b++) menor[a, b] = menor[a, b] / 900 * 300;
        return menor;
    }

    [Fact]
    public void Quando_a_carga_recusa_uma_ordem_vale_a_proxima_mais_barata()
    {
        for (var semente = 1; semente <= 30; semente++)
        {
            var p = Sortear(new Random(semente), 5, 2) with { OrdensPorConjunto = 1000 };
            // Uma regra que depende da ordem, como a do peso no eixo: a entrega ímpar não pode vir logo depois da par.
            Cabe cabe = (_, o, livre, _, _) => livre || !o.Zip(o.Skip(1)).Any(x => x.First % 2 == 0 && x.Second % 2 == 1);
            var (fora, custo) = ForcaBruta(p, cabe);
            var s = Roteirizador.Planejar(p, cabe);
            Assert.All(s.Rotas, r => Assert.True(cabe(r.Veiculo, r.Entregas, false, 0, 1)));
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
        // Cada rota e o total são arredondados ao centavo em separado: a soma pode diferir em meio centavo por parcela.
        Assert.InRange(s.Custo - s.Rotas.Sum(r => r.Custo), -0.005m * (s.Rotas.Count + 1), 0.005m * (s.Rotas.Count + 1));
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
        var s = Roteirizador.Planejar(p, (_, o, _, esforco, _) => o.Count == 1 || esforco >= 2);
        Assert.Single(s.Rotas);
        Assert.True(s.Comprovada);
        var nunca = Roteirizador.Planejar(p, (_, o, _, _, _) => o.Count == 1);
        Assert.Equal(2, nunca.Rotas.Count);
        Assert.False(nunca.Comprovada);
        Assert.Equal(s.Custo, nunca.CustoMinimo);
    }

    [Theory]
    [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(4)] [InlineData(5)] [InlineData(6)]
    public void Mais_nucleos_testam_cargas_juntas_sem_mudar_o_plano(int semente)
    {
        // Acima de 12 entregas a busca anda em pedaços, com vários grupos ao mesmo tempo.
        var r = new Random(semente);
        var p = Sortear(r, semente % 2 == 0 ? 10 : 13, 5);
        if (semente > 4) p = ComHorario(p, r);
        // Recusa que depende só do conjunto e da ordem, e que piora quando entra mais um.
        Cabe cabe = (v, o, livre, _, nucleos) =>
        {
            Assert.InRange(nucleos, 1, 8);
            return o.Sum(e => p.Entregas[e].Volume) <= v.VolumeUtil * 0.8 && (livre || !o.Zip(o.Skip(1)).Any(x => x.First % 5 == 0 && x.Second % 3 == 1));
        };
        string Plano(int nucleos)
        {
            var s = Roteirizador.Planejar(p with { LimiteNucleos = nucleos }, cabe);
            return $"{s.Custo} {s.CustoMinimo} {s.Comprovada} {string.Join(',', s.DeFora)} {string.Join('|', s.Rotas.Select(x => $"{x.Veiculo.Id}:{string.Join(',', x.Entregas)}"))}";
        }
        var sozinho = Plano(1);
        foreach (var nucleos in new[] { 2, 4, 8 }) Assert.Equal(sozinho, Plano(nucleos));
    }

    [Theory]
    [InlineData(20, 1, 1)] [InlineData(40, 2, 4)] [InlineData(90, 3, 4)] [InlineData(100, 4, 4)]
    public void Com_muitos_pedidos_so_entra_no_plano_carga_aprovada_e_o_custo_confere(int entregas, int semente, int nucleos)
    {
        var r = new Random(semente);
        var p = Sortear(r, entregas, entregas) with { TempoLimite = TimeSpan.FromSeconds(4), LimiteNucleos = nucleos };
        if (semente % 2 == 1) p = ComHorario(p, r);
        var aprovadas = new System.Collections.Concurrent.ConcurrentDictionary<string, bool>();
        var s = Roteirizador.Planejar(p, (v, o, livre, _, _) =>
        {
            var cabe = o.Sum(e => p.Entregas[e].Volume) <= v.VolumeUtil * 0.8 && (livre || !o.Zip(o.Skip(1)).Any(x => x.First % 5 == 0 && x.Second % 3 == 1));
            if (cabe && !livre) aprovadas[$"{v with { Id = 0 }}|{string.Join(',', o)}"] = true;
            return cabe;
        });
        Assert.Equal(Enumerable.Range(0, entregas), s.Rotas.SelectMany(x => x.Entregas).Concat(s.DeFora.Select(d => d.Entrega)).Order());
        Assert.Equal(s.Rotas.Count, s.Rotas.Select(x => x.Veiculo.Id).Distinct().Count());
        foreach (var rota in s.Rotas)
        {
            Assert.Contains($"{rota.Veiculo with { Id = 0 }}|{string.Join(',', rota.Entregas)}", aprovadas.Keys);
            Assert.InRange(rota.Custo - Custo(p, rota.Veiculo, rota.Entregas, out _), -0.02m, 0.02m);
        }
        Assert.InRange(s.Rotas.Sum(x => x.Custo) - s.Custo, -0.01m * entregas, 0.01m * entregas);
        Assert.False(s.Comprovada);
    }

    [Fact]
    public void Com_bairros_separados_cada_veiculo_fica_com_um()
    {
        // Seis bairros em volta da fábrica, com oito pedidos cada, e seis veículos em que cabem oito: o certo é um veículo por bairro.
        var r = new Random(1);
        var pontos = Enumerable.Range(0, 48).Select(i => (X: 50_000 * Math.Cos(i % 6 * Math.PI / 3) + r.Next(8000), Y: 50_000 * Math.Sin(i % 6 * Math.PI / 3) + r.Next(8000))).Prepend((X: 0d, Y: 0d)).ToArray();
        int[,] metros = new int[49, 49];
        for (var a = 0; a < 49; a++) for (var b = 0; b < 49; b++) metros[a, b] = (int)Math.Sqrt(Math.Pow(pontos[a].X - pontos[b].X, 2) + Math.Pow(pontos[a].Y - pontos[b].Y, 2));
        var p = new Problema([.. Enumerable.Range(1, 48).Select(i => new Entrega(i, i, 1, 1))], [.. Enumerable.Range(1, 6).Select(i => new Transporte(i, 8, 8, 100, 1, 0))], new(metros, new int[49, 49])) { TempoLimite = TimeSpan.FromSeconds(5), LimiteNucleos = 2 };
        var s = Roteirizador.Planejar(p, Sempre);
        Assert.Empty(s.DeFora);
        Assert.All(s.Rotas, x => Assert.Single(x.Entregas.Select(e => e % 6).Distinct()));
    }

    [Fact]
    public void Previsor_enganado_nao_deixa_pedido_de_fora()
    {
        // Tudo é pequeno e parece caber, mas só cabem dois por veículo.
        var p = Sortear(new Random(3), 40, 20) with { TempoLimite = TimeSpan.FromSeconds(3), LimiteNucleos = 4 };
        p = p with { Entregas = [.. p.Entregas.Select(e => e with { Volume = 1, PesoGramas = 1 })] };
        var s = Roteirizador.Planejar(p, (_, o, _, _, _) => o.Count <= 2);
        Assert.Empty(s.DeFora);
        Assert.All(s.Rotas, x => Assert.Equal(2, x.Entregas.Count));
    }

    [Fact]
    public void Sem_tempo_para_procurar_ninguem_fica_de_fora_com_veiculo_parado()
    {
        // Cada teste de carga demora: o tempo acaba logo no primeiro pedaço.
        var p = Sortear(new Random(7), 30, 1) with { TempoLimite = TimeSpan.FromMilliseconds(300) };
        p = p with { Frota = [.. Enumerable.Range(1, 30).Select(i => new Transporte(i, 120, 120, 100, 1, 0))] };
        var s = Roteirizador.Planejar(p, (_, o, _, _, _) => { if (o.Count > 1) Thread.Sleep(40); return o.Count <= 3; });
        Assert.Empty(s.DeFora);
        Assert.Equal(30, s.Rotas.Sum(r => r.Entregas.Count));
    }
}
