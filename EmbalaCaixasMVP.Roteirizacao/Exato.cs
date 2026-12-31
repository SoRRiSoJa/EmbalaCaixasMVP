using System.Numerics;

namespace EmbalaCaixasMVP.Roteirizacao;

/// <summary>Uma ou mais entregas visitadas sempre em sequência. No problema pequeno, cada entrega é um trecho.</summary>
internal sealed record Trecho(int[] Entregas);

/// <summary>Um veículo do plano, com os trechos na ordem de visita.</summary>
internal sealed record Viagem(int Classe, int[] Entregas, long Custo);

/// <summary>
/// Divide até 12 trechos entre os veículos pelo menor custo, sem deixar combinação de fora:
/// 1. programação dinâmica (Held-Karp) acha o menor caminho de cada conjunto de entregas;
/// 2. outra, sobre os conjuntos, reparte as entregas entre os veículos;
/// 3. só então a carga é arrumada. Se não couber naquela ordem, o A* dá a próxima ordem mais barata e a divisão é refeita.
/// O custo só sobe, então a primeira divisão em que tudo cabe é a melhor.
/// </summary>
internal sealed class Exato
{
    public const int MaximoDeTrechos = 12;
    /// <summary>Ocupação que quase sempre cabe. Vale para conjuntos novos quando metade do tempo já passou.</summary>
    private const double OcupacaoFolgada = 0.7;
    private const long Nunca = long.MaxValue / 4;

    private readonly Contexto _x;
    private readonly IReadOnlyList<Trecho> _trechos;
    private readonly int[] _usar;
    private readonly int _n, _todos;
    private readonly long[] _volume, _peso, _multa;
    private readonly int[] _clientes;
    private readonly double[] _piso;
    private readonly Tabela?[] _tabelas;

    /// <param name="usar">Quantos veículos de cada classe podem ser usados.</param>
    public Exato(Contexto contexto, IReadOnlyList<Trecho> trechos, int[] usar)
    {
        (_x, _trechos, _usar, _n) = (contexto, trechos, usar, trechos.Count);
        _todos = (1 << _n) - 1;
        _piso = new double[_todos + 1];
        var piso = _x.Problema.Entregas.Count <= MaximoDeTrechos ? _x.Problema.PisoMinimo : null;
        (_volume, _peso, _multa, _clientes) = (new long[_todos + 1], new long[_todos + 1], new long[_todos + 1], new int[_todos + 1]);
        for (var s = 1; s <= _todos; s++)
        {
            int i = BitOperations.TrailingZeroCount(s), resto = s & (s - 1);
            var entregas = _trechos[i].Entregas.Select(e => _x.Problema.Entregas[e]).ToList();
            _volume[s] = _volume[resto] + entregas.Sum(e => e.Volume);
            _peso[s] = _peso[resto] + entregas.Sum(e => e.PesoGramas);
            if (piso is not null) _piso[s] = piso([.. Membros(s).SelectMany(t => _trechos[t].Entregas)]);
            _multa[s] = _multa[resto] + entregas.Sum(e => Contexto.Multa * e.Prioridade);
            _clientes[s] = Membros(s).SelectMany(t => _trechos[t].Entregas).Select(e => _x.Problema.Entregas[e].ClienteId).Distinct().Count();
        }
        _tabelas = [.. _x.Classes.Select((c, k) => usar[k] > 0 ? new Tabela(this, k) : null)];
    }

    /// <param name="Minimo">Limite inferior do custo, com as multas. Nenhuma arrumação o melhora.</param>
    public sealed record Resultado(List<Viagem> Viagens, long Total, long Minimo);

    public Resultado Resolver(TimeSpan prazo, long teto = long.MaxValue)
    {
        // Primeiro, só o que é certo: volume, peso, jornada e distância. Isto dá o limite que serve de prova.
        List<(int Classe, int Conjunto)> divisao;
        long total;
        while (true)
        {
            (divisao, total) = Dividir(_ => true);
            var mudou = false;
            foreach (var (k, s) in divisao) mudou |= _tabelas[k]!.Buscar(s);
            if (!mudou) break;
        }
        var minimo = total;
        if (minimo >= teto) return new([], long.MaxValue, minimo);

        var inicio = _x.Relogio.Elapsed;
        var meio = inicio + (prazo - inicio) / 2;
        while (_x.Relogio.Elapsed < prazo)
        {
            var mudou = false;
            foreach (var (k, s) in divisao) mudou |= _tabelas[k]!.Conferir(s);
            if (!mudou) return Montar(divisao, total, minimo);
            var folgada = _x.Relogio.Elapsed > meio;
            do (divisao, total) = Dividir(c => c.Conferido || !folgada || c.Folgado);
            while (divisao.Count(d => _tabelas[d.Classe]!.Buscar(d.Conjunto)) > 0);
            if (total >= teto) return new([], long.MaxValue, minimo);
        }
        // Acabou o tempo: a melhor divisão entre as cargas que já se sabe que cabem.
        (divisao, total) = Dividir(c => c.Conferido);
        return Montar(divisao, total, minimo);
    }

    private Resultado Montar(List<(int Classe, int Conjunto)> divisao, long total, long minimo) =>
        new([.. divisao.Select(d => new Viagem(d.Classe, _tabelas[d.Classe]!.Ordem(d.Conjunto), _tabelas[d.Classe]!.Custo(d.Conjunto)))], total, minimo);

    /// <summary>Melhor divisão das entregas com os custos conhecidos até aqui. O que fica de fora paga multa.</summary>
    private (List<(int Classe, int Conjunto)>, long Total) Dividir(Func<Candidato, bool> aceita)
    {
        var melhor = new long[_todos + 1];
        Array.Fill(melhor, Nunca);
        melhor[0] = 0;
        var camadas = new List<(int Classe, int[] Escolha)>();
        for (var k = 0; k < _tabelas.Length; k++)
        {
            if (_tabelas[k] is not { } tabela) continue;
            var custos = tabela.Custos(aceita);
            for (var v = 0; v < Math.Min(_usar[k], _n); v++)
            {
                long[] novo = [.. melhor];
                var escolha = new int[_todos + 1];
                for (var s = 1; s <= _todos; s++)
                    for (var t = s; t > 0; t = (t - 1) & s)
                    {
                        if (custos[t] >= Nunca || melhor[s ^ t] >= Nunca) continue;
                        var custo = custos[t] + melhor[s ^ t];
                        if (custo < novo[s]) (novo[s], escolha[s]) = (custo, t);
                    }
                camadas.Add((k, escolha));
                melhor = novo;
            }
        }
        var (total, conjunto) = Enumerable.Range(0, _todos + 1).Where(s => melhor[s] < Nunca).Select(s => (melhor[s] + _multa[_todos ^ s], s)).Min();
        var divisao = new List<(int, int)>();
        for (var c = camadas.Count - 1; c >= 0; c--)
        {
            if (camadas[c].Escolha[conjunto] is not (> 0 and var t)) continue;
            divisao.Add((camadas[c].Classe, t));
            conjunto ^= t;
        }
        return (divisao, total);
    }

    private static IEnumerable<int> Membros(int conjunto)
    {
        for (; conjunto > 0; conjunto &= conjunto - 1) yield return BitOperations.TrailingZeroCount(conjunto);
    }

    /// <summary>A ordem mais barata ainda não descartada de um conjunto de entregas em uma classe de veículo.</summary>
    private sealed class Candidato
    {
        public long Custo;
        public int[]? Ordem;
        public bool Conferido, Folgado;
        public int Testadas;
        public IEnumerator<(long Custo, int[] Ordem)>? Ordens;
    }

    private sealed class Tabela
    {
        private readonly Exato _p;
        private readonly int _k, _n;
        private readonly Candidato?[] _candidatos;
        /// <summary>Ida entre trechos, já somado o que se gasta dentro do trecho de chegada. A linha n é a saída da fábrica.</summary>
        private readonly long[,] _ida;
        private readonly int[,] _tempo;
        /// <summary>Menor custo e menor tempo para, estando no trecho j, visitar o conjunto e voltar à fábrica.</summary>
        private readonly long[,] _falta;
        private readonly int[,] _faltaTempo;

        public Tabela(Exato p, int classe)
        {
            (_p, _k, _n) = (p, classe, p._n);
            var x = p._x;
            (_ida, _tempo) = (new long[_n + 1, _n + 1], new int[_n + 1, _n + 1]);
            for (var a = 0; a <= _n; a++)
                for (var b = 0; b <= _n; b++)
                {
                    if (a == b) continue;
                    var caminho = b == _n ? [] : p._trechos[b].Entregas;
                    var de = a == _n ? -1 : p._trechos[a].Entregas[^1];
                    foreach (var e in caminho.Append(b == _n ? -1 : int.MinValue).Where(e => e != int.MinValue))
                    {
                        _ida[a, b] += x.Custo(_k, de, e);
                        _tempo[a, b] += x.Tempo(de, e);
                        de = e;
                    }
                }

            (_falta, _faltaTempo) = (new long[p._todos + 1, _n + 1], new int[p._todos + 1, _n + 1]);
            for (var s = 0; s <= p._todos; s++)
                for (var j = 0; j <= _n; j++)
                {
                    if (s == 0) { (_falta[s, j], _faltaTempo[s, j]) = (_ida[j, _n], _tempo[j, _n]); continue; }
                    if (j < _n && (s >> j & 1) == 1) continue;
                    var (custo, tempo) = (long.MaxValue, int.MaxValue);
                    for (var r = s; r > 0; r &= r - 1)
                    {
                        var i = BitOperations.TrailingZeroCount(r);
                        custo = Math.Min(custo, _ida[j, i] + _falta[s ^ (1 << i), i]);
                        tempo = Math.Min(tempo, _tempo[j, i] + _faltaTempo[s ^ (1 << i), i]);
                    }
                    (_falta[s, j], _faltaTempo[s, j]) = (custo, tempo);
                }

            var v = x.Classes[_k].Modelo;
            _candidatos = new Candidato?[p._todos + 1];
            for (var s = 1; s <= p._todos; s++)
                if (p._volume[s] <= v.VolumeUtil && p._peso[s] <= v.CapacidadeGramas && p._piso[s] * 0.999999 <= v.Piso && _faltaTempo[s, _n] <= x.Jornada)
                    _candidatos[s] = new() { Custo = _falta[s, _n] + x.Saida(_k), Folgado = p._volume[s] <= v.VolumeUtil * OcupacaoFolgada && p._peso[s] <= v.CapacidadeGramas * 0.9 };
        }

        public long[] Custos(Func<Candidato, bool> aceita) => [.. _candidatos.Select(c => c is not null && aceita(c) ? c.Custo : Nunca)];
        public long Custo(int s) => _candidatos[s]!.Custo;
        public int[] Ordem(int s) => _candidatos[s]!.Ordem!;

        /// <summary>Garante que o conjunto tem uma ordem concreta. Verdadeiro quando isso mudou o custo.</summary>
        public bool Buscar(int s) => _candidatos[s] is { Ordem: null } && Proxima(s);

        private bool Proxima(int s)
        {
            var c = _candidatos[s]!;
            var antes = c.Custo;
            c.Ordens ??= EmOrdemDeCusto(s).GetEnumerator();
            if (!c.Ordens.MoveNext()) { _candidatos[s] = null; return true; }
            (c.Custo, c.Ordem) = (c.Ordens.Current.Custo + _p._x.Saida(_k), c.Ordens.Current.Ordem);
            return c.Custo != antes;
        }

        /// <summary>Arruma a carga na ordem atual. Verdadeiro quando não coube e a divisão precisa ser refeita.</summary>
        public bool Conferir(int s)
        {
            var c = _candidatos[s]!;
            if (c.Conferido) return false;
            // Se não cabe nem com a ordem livre, nenhuma ordem resolve, nem um conjunto com mais entregas.
            if (c.Testadas == 0 && _p._clientes[s] > 1 && !_p._x.Cabe(_k, [.. c.Ordem!.Order()], true))
            {
                for (var maior = s; maior <= _p._todos; maior = (maior + 1) | s) if (_candidatos[maior] is { Conferido: false }) _candidatos[maior] = null;
                return true;
            }
            c.Testadas++;
            if (_p._x.Cabe(_k, c.Ordem!, false)) { c.Conferido = true; return false; }
            if (c.Testadas >= _p._x.Problema.OrdensPorConjunto || _p._clientes[s] == 1) _candidatos[s] = null;
            else Proxima(s);
            return true;
        }

        /// <summary>
        /// A* sobre as ordens de visita. O que falta percorrer é conhecido com exatidão pela programação dinâmica,
        /// então cada ordem completa sai da fila já no lugar certo: da mais barata para a mais cara.
        /// </summary>
        private IEnumerable<(long, int[])> EmOrdemDeCusto(int conjunto)
        {
            var fila = new PriorityQueue<(int Falta, int Onde, long Gasto, int Tempo, int[] Visitados), (long, int)>();
            fila.Enqueue((conjunto, _n, 0, 0, []), (_falta[conjunto, _n], 0));
            while (fila.TryDequeue(out var e, out var nota))
            {
                if (e.Falta == 0) { yield return (nota.Item1, [.. e.Visitados.SelectMany(t => _p._trechos[t].Entregas)]); continue; }
                foreach (var i in Membros(e.Falta))
                {
                    var (falta, gasto, tempo) = (e.Falta ^ (1 << i), e.Gasto + _ida[e.Onde, i], e.Tempo + _tempo[e.Onde, i]);
                    if (tempo + _faltaTempo[falta, i] <= _p._x.Jornada) fila.Enqueue((falta, i, gasto, tempo, [.. e.Visitados, i]), (gasto + _falta[falta, i], -e.Visitados.Length));
                }
            }
        }
    }
}
