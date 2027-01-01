namespace EmbalaCaixasMVP.Roteirizacao;

/// <summary>
/// Escolhe que veículo leva quais pedidos e em que ordem, pelo menor custo de saída, quilômetros e horas. Sem estado e sem dependências:
/// quem chama diz se a carga cabe.
/// </summary>
public static class Roteirizador
{
    /// <summary>Até aqui, o problema é resolvido inteiro. Acima, em pedaços deste tamanho.</summary>
    public const int EntregasNoExato = Exato.MaximoDeTrechos;

    public static Solucao Planejar(Problema problema, Cabe cabe, CancellationToken ct = default)
    {
        Validar(problema);
        var x = new Contexto(problema, cabe, ct);
        var deFora = new List<(int, MotivoFora)>();
        var atender = new List<int>();
        // Cada pedido sozinho, no veículo mais barato que talvez o leve.
        x.Adiantar([.. Enumerable.Range(0, problema.Entregas.Count).Select(e => (Classe: Podem(x, e).Append(-1).First(), Entrega: e)).Where(c => c.Classe >= 0).Select(c => new Contexto.Consulta(c.Classe, null, [c.Entrega]))]);
        for (var e = 0; e < problema.Entregas.Count; e++)
        {
            if (Impedimento(x, e) is { } motivo) deFora.Add((e, motivo)); else atender.Add(e);
        }
        if (atender.Count == 0) return new([], deFora, 0, 0, true, x.CargasTestadas, x.Relogio.Elapsed);

        var frota = x.Classes.Select(c => c.Veiculos.Count).ToArray();
        List<Viagem> viagens;
        long? minimo = null;
        if (atender.Count <= EntregasNoExato)
        {
            var r = new Exato(x, [.. atender.Select(e => new Trecho([e]))], frota).Resolver(problema.TempoLimite);
            // Sobrou tempo e falta a prova: insiste nas cargas recusadas que dariam um plano mais barato.
            for (var esforco = 1; esforco <= Contexto.EsforcoMaximo && r.Total > r.Minimo && x.Relogio.Elapsed < problema.TempoLimite; esforco++)
            {
                x.Insistir(esforco);
                var novo = new Exato(x, [.. atender.Select(e => new Trecho([e]))], frota).Resolver(problema.TempoLimite, r.Total);
                if (novo.Total < r.Total) r = r with { Viagens = novo.Viagens, Total = novo.Total };
            }
            (viagens, minimo) = (r.Viagens, r.Minimo);
        }
        else viagens = EmPedacos(x, atender, frota);

        var atendidas = viagens.SelectMany(v => v.Entregas).ToHashSet();
        var esquecidas = atender.Where(e => !atendidas.Contains(e)).ToList();
        deFora.AddRange(esquecidas.Select(e => (e, MotivoFora.SEM_VEICULO)));
        var custo = viagens.Sum(v => v.Custo);
        // Com pedidos de fora por falta de veículo, o limite só vale se também ele deixa a mesma multa.
        var semMulta = minimo - esquecidas.Sum(e => Contexto.Multa * problema.Entregas[e].Prioridade);
        if (semMulta < 0) semMulta = null;

        var livres = x.Classes.Select(c => new Queue<Transporte>(c.Veiculos)).ToList();
        var rotas = viagens.OrderBy(v => v.Entregas.Min()).Select(v => Detalhar(x, livres[v.Classe].Dequeue(), v)).ToList();
        return new(rotas, [.. deFora.OrderBy(d => d.Item1)], Reais(custo), semMulta is { } m ? Reais(m) : null, semMulta == custo, x.CargasTestadas, x.Relogio.Elapsed);
    }

    /// <summary>Até que parte do tempo vai o recozimento, quando é usado. O resto é dos grupos refeitos pelo método exato.</summary>
    private const double ParteDoRecozimento = 0.7;

    private static decimal Reais(long custo) => Math.Round(custo / Contexto.Escala, 2, MidpointRounding.AwayFromZero);

    private static IEnumerable<int> Podem(Contexto x, int entrega) => Enumerable.Range(0, x.Classes.Count)
        .Where(k => x.Problema.Entregas[entrega].Volume <= x.Classes[k].Modelo.VolumeUtil && x.Problema.Entregas[entrega].PesoGramas <= x.Classes[k].Modelo.CapacidadeGramas);

    private static MotivoFora? Impedimento(Contexto x, int entrega)
    {
        var podem = Podem(x, entrega).ToList();
        // Antes de dizer que não cabe em nenhum, vale insistir.
        var cabe = false;
        for (var esforco = 0; !cabe && podem.Count > 0 && esforco < Contexto.EsforcoMaximo && (esforco == 0 || x.Relogio.Elapsed < x.Problema.TempoLimite / 2); esforco++)
        {
            x.Insistir(esforco);
            cabe = podem.Any(k => x.Cabe(k, [entrega], false));
        }
        x.Insistir(0);
        if (!cabe) return MotivoFora.NAO_CABE;
        if (x.Tempo(-1, entrega) + x.Tempo(entrega, -1) > x.Jornada) return MotivoFora.LONGE_DEMAIS;
        return x.Avancar(x.Avancar(x.Partida, -1, entrega), entrega, -1).Any(t => t.Duracao <= x.Jornada) ? null : MotivoFora.FORA_DO_HORARIO;
    }

    private static Rota Detalhar(Contexto x, Transporte veiculo, Viagem v)
    {
        var trajetos = x.Partida;
        foreach (var (a, b) in v.Entregas.Prepend(-1).Zip(v.Entregas.Append(-1))) trajetos = x.Avancar(trajetos, a, b);
        // Entre as saídas que custam o mesmo, a mais cedo: sobra folga para um atraso na estrada.
        var saida = (int)trajetos.OrderBy(t => t.Duracao).ThenBy(t => t.De).First().De;
        int metros = 0, segundos = 0, de = -1;
        var (chegadas, esperas) = (new List<int>(), new List<int>());
        foreach (var e in v.Entregas)
        {
            // Outro pedido do mesmo cliente: o veículo já está lá.
            chegadas.Add(x.MesmaParada(de, e) ? chegadas[^1] : segundos + x.Problema.Matriz.Segundos[de + 1, e + 1]);
            var agora = saida + chegadas[^1];
            esperas.Add(x.MesmaParada(de, e) || x.Problema.Entregas[e].Janelas is not { } janelas ? 0 : Math.Max(0, janelas.First(j => j.Fim >= agora).Inicio - agora));
            segundos += esperas[^1];
            metros += x.Problema.Matriz.Metros[de + 1, e + 1];
            segundos += x.Tempo(de, e);
            de = e;
        }
        return new(veiculo, v.Entregas, saida, chegadas, esperas, metros + x.Problema.Matriz.Metros[de + 1, 0], segundos + x.Tempo(de, -1), Reais(v.Custo));
    }

    /// <param name="Usar">Veículos de cada classe que o grupo pode ocupar.</param>
    /// <param name="Custo">O que ele custa hoje, com a multa dos pedidos de fora.</param>
    private sealed record Grupo(List<Viagem> Viagens, List<int> Soltas, int[] Usar, long Custo, string Chave);

    /// <summary>
    /// Muitos pedidos: parte de uma solução montada por vizinhança e refaz, com o método exato, grupos de viagens próximas até nenhum melhorar.
    /// Entre as duas coisas, quando a quantidade compensa, o recozimento procura outros planos mexendo em todas as viagens.
    /// Quando o grupo passa do tamanho do exato, entregas vizinhas na mesma rota andam juntas.
    /// </summary>
    private static List<Viagem> EmPedacos(Contexto x, List<int> atender, int[] frota)
    {
        var limite = x.Problema.TempoLimite;
        int[] livres = [.. frota];
        var viagens = new List<Viagem>();
        var faltam = Vizinhanca(x, atender);

        void Trocar(IEnumerable<Viagem> saem, IEnumerable<Viagem> entram)
        {
            foreach (var v in saem) { viagens.Remove(v); livres[v.Classe]++; faltam.AddRange(v.Entregas); }
            foreach (var v in entram) { viagens.Add(v); livres[v.Classe]--; faltam.RemoveAll(v.Entregas.Contains); }
        }

        // Um terço do tempo para a solução inicial, dividido entre os pedaços.
        var partes = faltam.Chunk(EntregasNoExato).ToList();
        for (var p = 0; p < partes.Count; p++)
            Trocar([], new Exato(x, [.. partes[p].Select(e => new Trecho([e]))], livres).Resolver(limite / 3 * (p + 1) / partes.Count).Viagens);

        if (atender.Count is >= Recozimento.MinimoDeEntregas and <= Recozimento.MaximoDeEntregas && x.Problema.Entregas.Count <= Recozimento.MaximoNoProblema && x.Relogio.Elapsed < limite * ParteDoRecozimento)
        {
            var melhores = new Recozimento(x, atender, frota, viagens, limite * ParteDoRecozimento).Resolver();
            Trocar([.. viagens], melhores);
        }

        // O grupo de uma viagem com as vizinhas mais próximas e os pedidos ainda de fora. A chave diz tudo o que muda o cálculo dele.
        Grupo Reunir(Viagem semente, int tamanho)
        {
            var grupo = viagens.OrderBy(v => v == semente ? -1 : Distancia(x, semente, v)).Take(tamanho).ToList();
            var soltas = faltam.OrderBy(e => semente.Entregas.Min(s => Perto(x, s, e))).Take(3).ToList();
            return new(grupo, soltas, [.. livres.Select((q, k) => Math.Min(q, tamanho) + grupo.Count(v => v.Classe == k))], grupo.Sum(v => v.Custo) + soltas.Sum(e => Contexto.Multa * x.Problema.Entregas[e].Prioridade),
                string.Join('/', grupo.Select(v => $"{v.Classe}:{string.Join(',', v.Entregas)}").Order()) + "+" + string.Join(',', soltas) + "+" + string.Join(',', livres));
        }

        var parados = new HashSet<string>();
        var prontos = new Dictionary<string, Exato.Resultado>();
        // Quando nenhum grupo melhora mais, recomeça insistindo nas cargas recusadas.
        for (int passo = 0; passo < 3 * (Contexto.EsforcoMaximo + 1) && x.Relogio.Elapsed < limite; passo++)
        {
            var tamanho = 2 + passo % 3;
            if (passo > 0 && tamanho == 2)
            {
                if (!x.HouveRecusa) break;
                x.Insistir(x.Esforco + 1);
                parados.Clear();
                prontos.Clear();
            }
            var melhorou = true;
            while (melhorou && x.Relogio.Elapsed < limite)
            {
                melhorou = false;
                var sementes = viagens.ToList();
                for (var i = 0; i < sementes.Count && x.Relogio.Elapsed < limite; i++)
                {
                    if (!viagens.Contains(sementes[i])) continue;
                    var g = Reunir(sementes[i], tamanho);
                    if (!parados.Add(g.Chave)) continue;
                    // Quase nenhum grupo melhora, então os próximos são calculados junto com este. Se um melhorar e mudar outro, a chave muda e o outro é refeito.
                    if (!prontos.ContainsKey(g.Chave))
                    {
                        var juntos = sementes.Skip(i + 1).Where(viagens.Contains).Select(v => Reunir(v, tamanho)).Where(o => !parados.Contains(o.Chave) && !prontos.ContainsKey(o.Chave)).Prepend(g).DistinctBy(o => o.Chave).Take(x.Nucleos).ToList();
                        var resultados = new Exato.Resultado[juntos.Count];
                        var prazo = x.Relogio.Elapsed + (limite - x.Relogio.Elapsed) / 4;
                        // Quem termina antes empresta o núcleo aos que ainda calculam.
                        var emprestados = x.Pegar(juntos.Count - 1);
                        Parallel.For(0, juntos.Count, new ParallelOptions { MaxDegreeOfParallelism = 1 + emprestados, CancellationToken = x.Cancelamento }, n =>
                        {
                            resultados[n] = new Exato(x, Juntar(x, juntos[n].Viagens, juntos[n].Soltas), juntos[n].Usar).Resolver(prazo, juntos[n].Custo);
                            if (Interlocked.Decrement(ref emprestados) >= 0) x.Soltar(1);
                        });
                        for (var n = 0; n < juntos.Count; n++) prontos[juntos[n].Chave] = resultados[n];
                    }
                    var novo = prontos[g.Chave];
                    if (novo.Total >= g.Custo) continue;
                    Trocar(g.Viagens, novo.Viagens);
                    melhorou = true;
                }
            }
        }
        return viagens;
    }

    /// <summary>Entregas em fila: cada uma seguida da mais próxima ainda não visitada, a começar da mais distante da fábrica.</summary>
    private static List<int> Vizinhanca(Contexto x, List<int> entregas)
    {
        var restam = entregas.ToList();
        var fila = new List<int>();
        var atual = restam.MaxBy(e => x.Problema.Matriz.Metros[0, e + 1]);
        while (restam.Count > 0)
        {
            fila.Add(atual);
            restam.Remove(atual);
            if (restam.Count > 0) atual = restam.MinBy(e => Perto(x, atual, e));
        }
        return fila;
    }

    private static int Perto(Contexto x, int a, int b) => x.Problema.Matriz.Metros[a + 1, b + 1];
    private static int Distancia(Contexto x, Viagem a, Viagem b) => a.Entregas.Min(i => b.Entregas.Min(j => Perto(x, i, j)));

    /// <summary>Reduz o grupo ao tamanho do exato, unindo primeiro as entregas seguidas mais próximas.</summary>
    private static List<Trecho> Juntar(Contexto x, List<Viagem> grupo, List<int> soltas)
    {
        var rotas = grupo.Select(v => v.Entregas.Select(e => new Trecho([e])).ToList()).ToList();
        while (rotas.Sum(r => r.Count) + soltas.Count > EntregasNoExato)
        {
            var pares = rotas.SelectMany(r => Enumerable.Range(0, r.Count - 1).Select(i => (Rota: r, i, Metros: Perto(x, r[i].Entregas[^1], r[i + 1].Entregas[0])))).ToList();
            if (pares.Count == 0) break;
            var (rota, em, _) = pares.MinBy(p => p.Metros);
            rota[em] = new([.. rota[em].Entregas, .. rota[em + 1].Entregas]);
            rota.RemoveAt(em + 1);
        }
        return [.. rotas.SelectMany(r => r), .. soltas.Select(e => new Trecho([e]))];
    }

    private static void Validar(Problema p)
    {
        var n = p.Entregas.Count + 1;
        if (p.Matriz.Metros.GetLength(0) != n || p.Matriz.Metros.GetLength(1) != n || p.Matriz.Segundos.GetLength(0) != n || p.Matriz.Segundos.GetLength(1) != n)
            throw new ArgumentException("A matriz precisa de uma linha e uma coluna para a fábrica e para cada entrega.", nameof(p));
        if (p.Matriz.Metros.Cast<int>().Any(v => v < 0) || p.Matriz.Segundos.Cast<int>().Any(v => v < 0)) throw new ArgumentException("Distância e tempo não podem ser negativos.", nameof(p));
        if (p.Entregas.Any(e => e.Prioridade is < 1 or > 100 || e.Volume < 0 || e.PesoGramas < 0 || e.DescargaSegundos < 0)) throw new ArgumentException("Entrega com volume, peso, descarga ou prioridade inválida.", nameof(p));
        if (p.LimiteNucleos < 1) throw new ArgumentException("O limite de núcleos precisa ser de pelo menos 1.", nameof(p));
        if (p.UltimaSaidaSegundos < 0) throw new ArgumentException("A última saída não pode ser antes da primeira.", nameof(p));
        if (p.Entregas.Any(e => e.Janelas is { } j && (j.Any(x => x.Fim < x.Inicio) || j.Zip(j.Skip(1)).Any(x => x.Second.Inicio <= x.First.Fim)))) throw new ArgumentException("Os horários de recebimento precisam estar em ordem e sem sobreposição.", nameof(p));
        if (p.Frota.Any(v => v.CustoSaida < 0 || v.CustoKm < 0 || v.CustoHora < 0)) throw new ArgumentException("Custo não pode ser negativo.", nameof(p));
        if (p.Frota.Select(v => v.Id).Distinct().Count() != p.Frota.Count) throw new ArgumentException("Há veículos com o mesmo Id.", nameof(p));
    }
}
