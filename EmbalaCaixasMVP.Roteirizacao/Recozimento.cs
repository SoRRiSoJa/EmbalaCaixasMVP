using System.Collections.Concurrent;

namespace EmbalaCaixasMVP.Roteirizacao;

/// <summary>
/// Melhora um plano com muitos pedidos por recozimento simulado: tira alguns pedidos vizinhos das suas viagens, põe cada um de volta onde sai mais barato
/// e, no começo, aceita também planos um pouco piores, para não ficar preso no primeiro que achou.
/// Quase todo o tempo vai em testar cargas. Por isso a carga só é testada quando o plano já seria aceito, e um previsor, que aprende com as respostas,
/// evita propor viagens que não devem caber. O previsor só economiza testes: nenhuma viagem entra no plano sem a carga conferida.
/// </summary>
internal sealed class Recozimento
{
    /// <summary>Medido com veículos, fardos e horários de uma fábrica: com 30 pedidos não há ganho, e com 120 pode faltar tempo para encaixar todos.</summary>
    public const int MinimoDeEntregas = 40, MaximoDeEntregas = 90;
    /// <summary>Os conjuntos de pedidos são guardados em 128 bits, um por entrega do problema.</summary>
    public const int MaximoNoProblema = 128;
    /// <summary>Piora aceita no começo e no fim, como parte do custo médio de uma viagem.</summary>
    private const double Quente = 0.05, Frio = 0.001;
    /// <summary>Chance de caber abaixo da qual a viagem nem é proposta, e a parte das vezes em que é proposta mesmo assim, para o previsor poder se corrigir.</summary>
    private const double ChanceMinima = 0.4, Teimosia = 0.02;
    private const double PassoDoPrevisor = 0.3;
    private const int MaximoRetirado = 10, Consertos = 4, OrdensPorConjunto = 4, Fases = 8;
    /// <summary>Tentativas de cada cadeia por pedido. Só se chega a elas quando as cargas respondem na hora: aí não há por que gastar o tempo todo.</summary>
    private const int TentativasPorPedido = 2_000;

    private sealed record Percurso(int Classe, int[] Entregas, long Custo, long Volume, long Peso, UInt128 Conjunto);

    private sealed class Rascunho
    {
        public required List<Percurso> Percursos { get; init; }
        public required List<int> Fora { get; set; }
        public required int[] Livres { get; init; }
        public long Total { get; set; }
        public Rascunho Copiar() => new() { Percursos = [.. Percursos], Fora = [.. Fora], Livres = [.. Livres], Total = Total };
    }

    private readonly Contexto _x;
    private readonly List<int> _atender;
    private readonly TimeSpan _inicio, _fim;
    private readonly int _n;
    /// <summary>Custo por classe e tempo de um local ao outro, com a fábrica na posição 0.</summary>
    private readonly long[][] _custo;
    private readonly int[] _tempo;
    private readonly int[][] _vizinhas;
    private readonly Lock _trava = new();
    private Rascunho _melhor;

    private readonly ConcurrentDictionary<(int Classe, string Ordem), bool> _ordens = new();
    private readonly ConcurrentDictionary<(int Classe, UInt128 Conjunto), bool> _conjuntos = new();
    private readonly ConcurrentDictionary<(int Classe, UInt128 Conjunto), int> _ordensRecusadas = new();
    private readonly ConcurrentQueue<UInt128>[] _naoCabem;

    /// <summary>Regressão logística: constante, volume, piso, peso e número de pedidos. Começa com o palpite de que até uns 80% do volume costuma caber.</summary>
    private readonly double[] _pesos = [9, -10, -1, -1, -0.15];
    private readonly Lock _travaPrevisor = new();
    private readonly ConcurrentDictionary<(int Classe, UInt128 Conjunto), double[]> _medidas = new();

    /// <param name="inicial">Plano de partida, com as cargas já conferidas.</param>
    public Recozimento(Contexto contexto, List<int> atender, int[] frota, List<Viagem> inicial, TimeSpan fim)
    {
        (_x, _atender, _inicio, _fim, _n) = (contexto, atender, contexto.Relogio.Elapsed, fim, contexto.Problema.Entregas.Count + 1);
        _custo = [.. Enumerable.Range(0, _x.Classes.Count).Select(k => Entre((a, b) => _x.Custo(k, a, b)))];
        _tempo = Entre(_x.Tempo);
        _vizinhas = new int[_n - 1][];
        foreach (var e in atender) _vizinhas[e] = [.. atender.OrderBy(o => o == e ? -1 : _x.Problema.Matriz.Metros[e + 1, o + 1])];
        _naoCabem = [.. _x.Classes.Select(_ => new ConcurrentQueue<UInt128>())];

        _melhor = new() { Percursos = [], Fora = [.. atender.Except(inicial.SelectMany(v => v.Entregas))], Livres = [.. frota] };
        foreach (var v in inicial)
        {
            var p = Montar(v.Classe, v.Entregas, v.Custo);
            _melhor.Percursos.Add(p);
            _melhor.Livres[v.Classe]--;
            (_ordens[(p.Classe, Chave(p.Entregas))], _conjuntos[(p.Classe, p.Conjunto)]) = (true, true);
        }
        _melhor.Total = _melhor.Percursos.Sum(p => p.Custo) + _melhor.Fora.Sum(Multa);
    }

    private T[] Entre<T>(Func<int, int, T> valor) where T : struct
    {
        var tabela = new T[_n * _n];
        for (var a = 0; a < _n; a++) for (var b = 0; b < _n; b++) if (a != b) tabela[a * _n + b] = valor(a - 1, b - 1);
        return tabela;
    }

    /// <summary>
    /// Uma cadeia por núcleo, em fases. Ao fim de cada uma, metade das cadeias volta ao melhor plano, e a outra metade segue o seu caminho.
    /// Como para pelo relógio, duas execuções podem dar planos diferentes.
    /// </summary>
    public List<Viagem> Resolver()
    {
        var emprestados = _x.Pegar(_x.Nucleos - 1);
        try
        {
            var cadeias = Enumerable.Range(0, 1 + emprestados).Select(i => (Plano: _melhor, Sorteio: new Random(100 + i))).ToArray();
            for (var fase = 0; fase < Fases && _x.Relogio.Elapsed < _fim; fase++)
            {
                var daVez = fase;
                Parallel.For(0, cadeias.Length, new ParallelOptions { MaxDegreeOfParallelism = cadeias.Length, CancellationToken = _x.Cancelamento }, i => cadeias[i].Plano = Seguir(cadeias[i].Plano, cadeias[i].Sorteio, daVez));
                for (var i = 0; i < cadeias.Length; i += 2) cadeias[i].Plano = _melhor;
            }
        }
        finally
        {
            _x.Soltar(emprestados);
        }
        return [.. _melhor.Percursos.Select(p => new Viagem(p.Classe, p.Entregas, p.Custo))];
    }

    private Rascunho Seguir(Rascunho atual, Random sorteio, int fase)
    {
        var melhor = atual;
        var tentativas = TentativasPorPedido * _atender.Count;
        // Quanto da busca já passou, pelo relógio ou pelas tentativas: vale o que estiver mais adiantado.
        double Passado(int feitas) => Math.Max((_x.Relogio.Elapsed - _inicio) / (_fim - _inicio), (fase + (double)feitas * Fases / tentativas) / Fases);
        for (var (n, passado) = (0, Passado(0)); passado < (fase + 1d) / Fases; passado = Passado(++n))
        {
            _x.Cancelamento.ThrowIfCancellationRequested();
            var novo = atual.Copiar();
            Retirar(novo, Escolher(novo, sorteio));
            Inserir(novo, sorteio);
            var temperatura = Quente * Math.Pow(Frio / Quente, passado) * atual.Percursos.Sum(p => (double)p.Custo) / Math.Max(1, atual.Percursos.Count);
            var teto = atual.Total - temperatura * Math.Log(1 - sorteio.NextDouble());
            if (novo.Total >= teto || !Consertar(novo, atual, sorteio, teto)) continue;
            atual = novo;
            if (novo.Total >= melhor.Total) continue;
            melhor = novo;
            lock (_trava) if (novo.Total < _melhor.Total) _melhor = novo;
        }
        return melhor;
    }

    /// <summary>Pedidos próximos de um sorteado, em trechos seguidos das viagens por onde passam: é ali que trocar de veículo ou de ordem pode render.</summary>
    private HashSet<int> Escolher(Rascunho s, Random sorteio)
    {
        var quantos = 1 + sorteio.Next(Math.Max(1, Math.Min(MaximoRetirado, _atender.Count / 2)));
        var inteiras = sorteio.Next(4) == 0;
        var saem = new HashSet<int>();
        foreach (var e in _vizinhas[_atender[sorteio.Next(_atender.Count)]])
        {
            if (saem.Count >= quantos) break;
            if (saem.Contains(e) || s.Percursos.Find(p => p.Entregas.Contains(e)) is not { Entregas: var ordem }) continue;
            var trecho = inteiras ? ordem.Length : 1 + sorteio.Next(ordem.Length);
            var de = Math.Clamp(Array.IndexOf(ordem, e) - sorteio.Next(trecho), 0, ordem.Length - trecho);
            saem.UnionWith(ordem[de..(de + trecho)]);
        }
        return saem;
    }

    private void Retirar(Rascunho s, HashSet<int> saem)
    {
        for (var i = s.Percursos.Count - 1; i >= 0; i--)
        {
            var p = s.Percursos[i];
            if (!p.Entregas.Any(saem.Contains)) continue;
            int[] ficam = [.. p.Entregas.Where(e => !saem.Contains(e))];
            s.Total -= p.Custo;
            if (ficam.Length > 0 && Custo(p.Classe, ficam) is { } custo)
            {
                s.Percursos[i] = Montar(p.Classe, ficam, custo);
                s.Total += custo;
                continue;
            }
            // Sem o pedido do meio, a viagem pode perder o horário de outro: aí saem todos.
            saem.UnionWith(ficam);
            s.Percursos.RemoveAt(i);
            s.Livres[p.Classe]++;
        }
        foreach (var e in saem.Except(s.Fora).ToList()) { s.Fora.Add(e); s.Total += Multa(e); }
    }

    /// <summary>Põe cada pedido de fora no lugar mais barato: em uma viagem que já existe, na mesma em outro veículo livre, ou em uma nova.</summary>
    private void Inserir(Rascunho s, Random sorteio)
    {
        var ordem = sorteio.Next(11);
        double Nota(int e) => ordem < 4 ? sorteio.NextDouble() : ordem < 8 ? -_x.Problema.Entregas[e].Volume : (ordem < 10 ? -1d : 1) * _x.Problema.Matriz.Metros[0, e + 1];
        var sobram = new List<int>();
        foreach (var e in s.Fora.Order().OrderByDescending(e => _x.Problema.Entregas[e].Prioridade).ThenBy(Nota).ToList())
        {
            var (melhor, onde, novo) = (long.MaxValue, -1, (Percurso?)null);
            for (var i = -1; i < s.Percursos.Count; i++)
                for (var k = 0; k < _custo.Length; k++)
                    if (i >= 0 && s.Percursos[i].Classe == k || s.Livres[k] > 0)
                        if (Encaixar(i < 0 ? null : s.Percursos[i], k, e, melhor, sorteio) is var (percurso, acrescimo)) (melhor, onde, novo) = (acrescimo, i, percurso);

            if (novo is null) { sobram.Add(e); continue; }
            if (onde < 0) s.Percursos.Add(novo); else { s.Livres[s.Percursos[onde].Classe]++; s.Percursos[onde] = novo; }
            s.Livres[novo.Classe]--;
            s.Total += melhor - Multa(e);
        }
        s.Fora = sobram;
    }

    /// <summary>A melhor posição do pedido nesta viagem, com um veículo da classe. Nulo se não couber ou se o acréscimo não ficar abaixo do teto.</summary>
    private (Percurso Percurso, long Acrescimo)? Encaixar(Percurso? p, int classe, int e, long teto, Random sorteio)
    {
        var (veiculo, entrega) = (_x.Classes[classe].Modelo, _x.Problema.Entregas[e]);
        if ((p?.Volume ?? 0) + entrega.Volume > veiculo.VolumeUtil || (p?.Peso ?? 0) + entrega.PesoGramas > veiculo.CapacidadeGramas) return null;
        var (custo, ordem) = (_custo[classe], p?.Entregas ?? []);
        // Sem contar a espera, que só aumenta: serve para descartar antes da conta completa.
        var troca = p is null ? _x.Saida(classe) : p.Classe == classe ? 0 : SemEspera(classe, ordem) - p.Custo;
        if (troca >= teto) return null;

        (Percurso, long)? melhor = null;
        var conjunto = (p?.Conjunto ?? 0) | UInt128.One << e;
        bool? promete = null;
        for (var i = 0; i <= ordem.Length; i++)
        {
            // De vez em quando pula uma posição: a escolha sempre igual prenderia a busca.
            if (sorteio.Next(100) == 0) continue;
            int antes = i == 0 ? 0 : ordem[i - 1] + 1, depois = i == ordem.Length ? 0 : ordem[i] + 1;
            if (troca + custo[antes * _n + e + 1] + custo[(e + 1) * _n + depois] - custo[antes * _n + depois] >= teto) continue;
            if (!(promete ??= Promete(classe, conjunto, sorteio))) return null;
            int[] nova = [.. ordem[..i], e, .. ordem[i..]];
            if (_ordens.TryGetValue((classe, Chave(nova)), out var coube) && !coube) continue;
            if (Custo(classe, nova) is not { } total || total - (p?.Custo ?? 0) is var acrescimo && acrescimo >= teto) continue;
            (melhor, teto) = ((Montar(classe, nova, total), acrescimo), acrescimo);
        }
        return melhor;
    }

    /// <summary>
    /// Testa as cargas das viagens que mudaram. Na recusada, tira um dos pedidos que acabaram de entrar e o põe em outro lugar, agora sabendo que ali não cabe.
    /// </summary>
    private bool Consertar(Rascunho novo, Rascunho anterior, Random sorteio, double teto)
    {
        for (var vez = 0; ; vez++)
        {
            var saem = new HashSet<int>();
            foreach (var p in novo.Percursos)
            {
                if (anterior.Percursos.Contains(p) || Cabe(p)) continue;
                var antes = anterior.Percursos.Where(a => (a.Conjunto & p.Conjunto) != 0).MaxBy(a => p.Entregas.Count(a.Entregas.Contains));
                int[] chegaram = [.. p.Entregas.Where(e => antes is null || !antes.Entregas.Contains(e))];
                if (chegaram.Length == 0) chegaram = p.Entregas;
                saem.Add(chegaram[sorteio.Next(chegaram.Length)]);
            }
            if (saem.Count == 0) return true;
            if (vez == Consertos) return false;
            Retirar(novo, saem);
            Inserir(novo, sorteio);
            if (novo.Total >= teto) return false;
        }
    }

    private bool Cabe(Percurso p)
    {
        var (conjunto, ordem) = ((p.Classe, p.Conjunto), (p.Classe, Chave(p.Entregas)));
        if (_ordens.TryGetValue(ordem, out var sabida)) return sabida;
        bool? livre = _conjuntos.TryGetValue(conjunto, out var l) ? l : null;
        if (livre == false) return false;
        // Quando deve caber, vai direto à pergunta que interessa. Quando não deve, começa pela mais fácil: a recusa dela vale para toda ordem e para quem levar mais.
        var direto = livre == true || Chance(p.Classe, p.Conjunto) > 0.5;
        var coube = direto && _x.Cabe(p.Classe, p.Entregas, false);
        if (livre is null)
        {
            livre = coube || _x.Cabe(p.Classe, [.. p.Entregas.Order()], true);
            _conjuntos[conjunto] = livre.Value;
            if (livre == false) _naoCabem[p.Classe].Enqueue(p.Conjunto);
            else if (!direto) coube = _x.Cabe(p.Classe, p.Entregas, false);
        }
        Aprender(conjunto, coube);
        _ordens[ordem] = coube;
        if (!coube && livre == true && _ordensRecusadas.AddOrUpdate(conjunto, 1, (_, v) => v + 1) >= OrdensPorConjunto) _conjuntos[conjunto] = false;
        return coube;
    }

    private bool Promete(int classe, UInt128 conjunto, Random sorteio)
    {
        if (_conjuntos.TryGetValue((classe, conjunto), out var sabida)) return sabida;
        foreach (var n in _naoCabem[classe]) if ((n & conjunto) == n) return _conjuntos[(classe, conjunto)] = false;
        return sorteio.NextDouble() < Teimosia || Chance(classe, conjunto) >= ChanceMinima;
    }

    private double[] Medidas((int Classe, UInt128 Conjunto) c) => _medidas.GetOrAdd(c, _ =>
    {
        var (veiculo, entregas) = (_x.Classes[c.Classe].Modelo, _atender.Where(e => (c.Conjunto >> e & 1) != 0).ToList());
        return [1, entregas.Sum(e => _x.Problema.Entregas[e].Volume) / (double)Math.Max(1, veiculo.VolumeUtil), (_x.Problema.PisoMinimo?.Invoke(entregas) ?? 0) / veiculo.Piso,
            entregas.Sum(e => _x.Problema.Entregas[e].PesoGramas) / (double)Math.Max(1, veiculo.CapacidadeGramas), entregas.Count];
    });

    private double Chance(int classe, UInt128 conjunto) => Chance(Medidas((classe, conjunto)));

    private double Chance(double[] medidas)
    {
        lock (_travaPrevisor)
        {
            var soma = 0d;
            for (var i = 0; i < medidas.Length; i++) soma += _pesos[i] * medidas[i];
            return 1 / (1 + Math.Exp(-soma));
        }
    }

    private void Aprender((int, UInt128) conjunto, bool coube)
    {
        var medidas = Medidas(conjunto);
        lock (_travaPrevisor)
        {
            var erro = (coube ? 1 : 0) - Chance(medidas);
            for (var i = 0; i < medidas.Length; i++) _pesos[i] += PassoDoPrevisor * erro * medidas[i];
        }
    }

    private static string Chave(int[] entregas) => string.Join(',', entregas);
    private long Multa(int e) => Contexto.Multa * _x.Problema.Entregas[e].Prioridade;

    private Percurso Montar(int classe, int[] entregas, long custo)
    {
        var (volume, peso, conjunto) = (0L, 0L, UInt128.Zero);
        foreach (var e in entregas)
        {
            volume += _x.Problema.Entregas[e].Volume;
            peso += _x.Problema.Entregas[e].PesoGramas;
            conjunto |= UInt128.One << e;
        }
        return new(classe, entregas, custo, volume, peso, conjunto);
    }

    private long SemEspera(int classe, int[] ordem)
    {
        var (total, de) = (_x.Saida(classe), 0);
        foreach (var e in ordem) { total += _custo[classe][de * _n + e + 1]; de = e + 1; }
        return total + _custo[classe][de * _n];
    }

    /// <summary>Custo inteiro da viagem, com a espera. Nulo quando passa da jornada ou chega fora do horário de alguém.</summary>
    private long? Custo(int classe, int[] ordem)
    {
        var (tempo, de) = (0L, 0);
        foreach (var e in ordem) { tempo += _tempo[de * _n + e + 1]; de = e + 1; }
        tempo += _tempo[de * _n];
        if (tempo > _x.Jornada) return null;
        if (!_x.TemHorario) return SemEspera(classe, ordem);
        var trajetos = _x.Partida;
        foreach (var (a, b) in ordem.Prepend(-1).Zip(ordem.Append(-1))) if ((trajetos = _x.Avancar(trajetos, a, b)).Length == 0) return null;
        var menor = trajetos.Min(t => t.Duracao);
        return menor > _x.Jornada ? null : SemEspera(classe, ordem) + _x.CustoEspera(classe, menor - tempo);
    }
}
