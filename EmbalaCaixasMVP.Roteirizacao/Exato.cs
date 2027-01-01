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
/// Com horário de recebimento, o caminho da programação dinâmica é só um limite: a espera entra no A*, que segue dando as ordens da mais barata para a mais cara.
/// </summary>
internal sealed class Exato
{
    public const int MaximoDeTrechos = 12;
    /// <summary>Ocupação que quase sempre cabe. Vale para conjuntos novos quando metade do tempo já passou.</summary>
    private const double OcupacaoFolgada = 0.7;
    /// <summary>Passos do A* de cada vez e no total, para um conjunto. Só os horários de recebimento chegam perto disso.</summary>
    private const int PassosPorVez = 2_000, PassosNoTotal = 60_000;
    private const long Nunca = Divisao.Nunca;

    private readonly Contexto _x;
    private readonly IReadOnlyList<Trecho> _trechos;
    private readonly int _n, _todos;
    private readonly long[] _volume, _peso, _multa;
    private readonly int[] _clientes;
    private readonly double[] _piso;
    private readonly Tabela?[] _tabelas;
    private readonly Divisao _divisao;

    /// <param name="usar">Quantos veículos de cada classe podem ser usados.</param>
    public Exato(Contexto contexto, IReadOnlyList<Trecho> trechos, int[] usar)
    {
        (_x, _trechos, _n) = (contexto, trechos, trechos.Count);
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
            _multa[s] = _multa[resto] + entregas.Sum(e => Contexto.Multa * e.Prioridade);
            _clientes[s] = Membros(s).SelectMany(t => _trechos[t].Entregas).Select(e => _x.Problema.Entregas[e].ClienteId).Distinct().Count();
        }
        if (piso is not null) for (var s = 1; s <= _todos; s++) _piso[s] = piso([.. Membros(s).SelectMany(t => _trechos[t].Entregas)]);
        _tabelas = [.. _x.Classes.Select((c, k) => usar[k] > 0 ? new Tabela(this, k) : null)];
        _divisao = new(_n, usar, _multa);
    }

    /// <param name="Minimo">Limite inferior do custo, com as multas. Nenhuma arrumação o melhora.</param>
    public sealed record Resultado(List<Viagem> Viagens, long Total, long Minimo);

    public Resultado Resolver(TimeSpan prazo, long teto = long.MaxValue)
    {
        // Primeiro, só o que é certo: volume, peso, jornada e distância. Isto dá o limite que serve de prova.
        List<(int Classe, int Conjunto)> divisao;
        long total;
        var inicio = _x.Relogio.Elapsed;
        while (true)
        {
            (divisao, total) = Dividir(c => c.Limite);
            // O limite vale a qualquer momento; com horários de recebimento, apertá-lo até o fim pode demorar.
            if (_x.TemHorario && _x.Relogio.Elapsed - inicio > (prazo - inicio) / 3) break;
            var mudou = false;
            foreach (var (k, s) in divisao) mudou |= _tabelas[k]!.Buscar(s);
            if (!mudou) break;
        }
        var minimo = total;
        if (minimo >= teto) return new([], long.MaxValue, minimo);

        inicio = _x.Relogio.Elapsed;
        var meio = inicio + (prazo - inicio) / 2;
        while (_x.Relogio.Elapsed < prazo)
        {
            var folgadas = _x.Relogio.Elapsed > meio;
            Adiantar(divisao, c => c.Conferido || !folgadas || c.Folgado ? c.Custo : Nunca, teto);
            var mudou = false;
            foreach (var (k, s) in divisao) mudou |= _tabelas[k]!.Conferir(s);
            if (!mudou) return Montar(divisao, total, minimo);
            var folgada = _x.Relogio.Elapsed > meio;
            do (divisao, total) = Dividir(c => c.Conferido || !folgada || c.Folgado ? c.Custo : Nunca);
            while (divisao.Count(d => _tabelas[d.Classe]!.Buscar(d.Conjunto)) > 0 && _x.Relogio.Elapsed < prazo);
            if (total >= teto) return new([], long.MaxValue, minimo);
        }
        // Acabou o tempo: a melhor divisão entre as cargas que já se sabe que cabem, aqui ou em outro grupo. Cada pedido sozinho foi testado no começo.
        foreach (var t in _tabelas) t?.Lembrar();
        (divisao, total) = Dividir(c => c.Conferido ? c.Custo : Nunca);
        return Montar(divisao, total, minimo);
    }

    /// <summary>
    /// Ocupa os núcleos com as próximas cargas: as da divisão atual e, enquanto sobrar núcleo, as das divisões que viriam se estas fossem recusadas,
    /// que é o que quase sempre acontece.
    /// </summary>
    private void Adiantar(List<(int Classe, int Conjunto)> divisao, Func<Candidato, long> valor, long teto)
    {
        var nucleos = 1 + _x.Livres;
        if (nucleos < 2) return;
        var consultas = new List<Contexto.Consulta>();
        var supostas = new List<(int Classe, int Conjunto)>();
        Divisao? copia = null;
        for (var total = 0L; total < teto && divisao.Count > 0;)
        {
            var antes = supostas.Count;
            foreach (var (k, s) in divisao)
            {
                if (_tabelas[k]!.Proximo(s, supostas.Count > 0) is not { } consulta) continue;
                supostas.Add((k, s));
                if (!_x.Sabida(consulta)) consultas.Add(consulta);
            }
            if (supostas.Count == antes || consultas.Count >= nucleos || supostas.Count > 4 * nucleos) break;
            (divisao, total) = (copia ??= _divisao.Clonar()).Resolver(k =>
            {
                var custos = _tabelas[k]!.Custos(valor);
                // Quem não cabe também não cabe com mais entregas.
                foreach (var (classe, s) in supostas) if (classe == k) for (var maior = s; maior <= _todos; maior = (maior + 1) | s) custos[maior] = Nunca;
                return custos;
            });
        }
        _x.Adiantar(consultas);
    }

    private Resultado Montar(List<(int Classe, int Conjunto)> divisao, long total, long minimo) =>
        new([.. divisao.Select(d => new Viagem(d.Classe, _tabelas[d.Classe]!.Ordem(d.Conjunto), _tabelas[d.Classe]!.Custo(d.Conjunto)))], total, minimo);

    /// <summary>Melhor divisão das entregas com os custos conhecidos até aqui. O que fica de fora paga multa.</summary>
    private (List<(int Classe, int Conjunto)>, long Total) Dividir(Func<Candidato, long> valor) => _divisao.Resolver(k => _tabelas[k]!.Custos(valor));

    private static IEnumerable<int> Membros(int conjunto)
    {
        for (; conjunto > 0; conjunto &= conjunto - 1) yield return BitOperations.TrailingZeroCount(conjunto);
    }

    /// <summary>A ordem mais barata ainda não descartada de um conjunto de entregas em uma classe de veículo.</summary>
    private sealed class Candidato
    {
        public long Custo;
        /// <summary>Nenhuma ordem deste conjunto custa menos. Só é menor que o custo quando o A* parou antes de achar a melhor.</summary>
        public long Limite;
        public int[]? Ordem;
        public bool Conferido, Folgado;
        public bool Exato = true;
        public int Testadas;
        public IEnumerator<(long Custo, int[]? Ordem)>? Ordens;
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
        /// <summary>Até quando dá para deixar o trecho j e ainda atender o conjunto dentro dos horários. Nulo quando ninguém tem horário.</summary>
        private readonly long[,]? _prazo;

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

            if (x.TemHorario) _prazo = Prazos();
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
                if (p._volume[s] <= v.VolumeUtil && p._peso[s] <= v.CapacidadeGramas && p._piso[s] * 0.999999 <= v.Piso && _faltaTempo[s, _n] <= x.Jornada && (_prazo is null || _prazo[s, _n] >= 0))
                    _candidatos[s] = new() { Custo = _falta[s, _n] + x.Saida(_k), Limite = _falta[s, _n] + x.Saida(_k), Folgado = p._volume[s] <= v.VolumeUtil * OcupacaoFolgada && p._peso[s] <= v.CapacidadeGramas * 0.9 };
        }

        public long[] Custos(Func<Candidato, long> valor) => [.. _candidatos.Select(c => c is null ? Nunca : valor(c))];

        /// <summary>A carga que <see cref="Conferir"/> testaria agora, sem mudar nada. Nulo quando o conjunto já foi conferido ou não há o que adiantar.</summary>
        /// <param name="suposicao">A divisão é só provável: testa apenas se cabe com a ordem livre, que é a pergunta que mais recusa.</param>
        public Contexto.Consulta? Proximo(int s, bool suposicao)
        {
            if (_candidatos[s] is not { Conferido: false } c) return null;
            var livre = c.Testadas == 0 && _p._clientes[s] > 1 ? Membros(s).SelectMany(t => _p._trechos[t].Entregas).Order().ToArray() : null;
            return livre is null && c.Ordem is null ? null : new(_k, livre, suposicao && livre is not null ? null : c.Ordem);
        }

        public long Custo(int s) => _candidatos[s]!.Custo;
        public int[] Ordem(int s) => _candidatos[s]!.Ordem!;

        private long[,] Prazos()
        {
            var (x, trechos, todos) = (_p._x, _p._trechos, _p._todos);
            var prazo = new long[todos + 1, _n + 1];
            for (var s = 0; s <= todos; s++)
                for (var j = 0; j <= _n; j++)
                {
                    prazo[s, j] = s == 0 ? long.MaxValue / 4 : long.MinValue / 2;
                    if (j < _n && (s >> j & 1) == 1) continue;
                    foreach (var i in Membros(s))
                    {
                        var (limite, entregas) = (prazo[s ^ (1 << i), i], trechos[i].Entregas);
                        for (var e = entregas.Length - 1; e >= 0; e--) limite = x.UltimaPartida(e > 0 ? entregas[e - 1] : j == _n ? -1 : trechos[j].Entregas[^1], entregas[e], limite);
                        prazo[s, j] = Math.Max(prazo[s, j], limite);
                    }
                }
            return prazo;
        }

        /// <summary>Garante que o conjunto tem uma ordem concreta. Verdadeiro quando o custo mudou ou a ordem ainda está sendo procurada.</summary>
        public bool Buscar(int s) => _candidatos[s] is { Ordem: null } && Proxima(s);

        private bool Proxima(int s)
        {
            var c = _candidatos[s]!;
            var antes = c.Custo;
            c.Ordens ??= EmOrdemDeCusto(s).GetEnumerator();
            if (!c.Ordens.MoveNext()) { _candidatos[s] = null; return true; }
            (c.Custo, c.Ordem) = (c.Ordens.Current.Custo + _p._x.Saida(_k), c.Ordens.Current.Ordem);
            if (c.Exato) c.Limite = c.Custo;
            return c.Custo != antes || c.Ordem is null;
        }

        /// <summary>Dá por conferido o que já foi aceito antes, sem testar nada.</summary>
        public void Lembrar()
        {
            for (var s = 1; s <= _p._todos; s++)
            {
                if (_candidatos[s] is not { Conferido: false } c || (c.Ordem is null && !BitOperations.IsPow2(s))) continue;
                while (_candidatos[s] is { Ordem: null }) Proxima(s);
                if (_candidatos[s] is { Ordem: { } ordem }) c.Conferido = _p._x.JaCoube(_k, ordem);
            }
        }

        /// <summary>Arruma a carga na ordem atual. Verdadeiro quando não coube e a divisão precisa ser refeita.</summary>
        public bool Conferir(int s)
        {
            var c = _candidatos[s]!;
            if (c.Conferido) return false;
            if (c.Ordem is null) { Proxima(s); return true; }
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
        /// A* sobre as ordens de visita. O que falta percorrer vem da programação dinâmica, então cada ordem completa sai da fila já no lugar certo:
        /// da mais barata para a mais cara. Ordem nula quer dizer que a busca continua e que nenhuma custa menos do que o valor dado.
        /// Passando do limite, termina com as ordens achadas por aproximação.
        /// </summary>
        private IEnumerable<(long, int[]?)> EmOrdemDeCusto(int conjunto)
        {
            var fila = new PriorityQueue<Passo, (long, int)>();
            fila.Enqueue(new(conjunto, _n, 0, 0, [], _p._x.Partida), (_falta[conjunto, _n], 0));
            for (var passos = 1; fila.TryDequeue(out var e, out var nota); passos++)
            {
                if (e.Falta == 0) { yield return (nota.Item1, Entregas(e)); continue; }
                foreach (var (novo, custo) in Seguintes(e)) fila.Enqueue(novo, (custo, -novo.Visitados.Length));
                if (passos % PassosPorVez != 0) continue;
                if (passos >= PassosNoTotal) break;
                yield return (nota.Item1, null);
            }
            if (fila.Count == 0) yield break;
            fila.Clear();
            _candidatos[conjunto]!.Exato = false;
            foreach (var (passo, custo) in Aproximadas(conjunto)) yield return (custo, Entregas(passo));
        }

        /// <summary>De todos os caminhos que visitam os mesmos trechos e param no mesmo lugar, segue só com o mais barato.</summary>
        private List<(Passo Passo, long Custo)> Aproximadas(int conjunto)
        {
            List<(Passo Passo, long Custo)> atuais = [(new(conjunto, _n, 0, 0, [], _p._x.Partida), 0)];
            for (var resto = conjunto; resto > 0; resto &= resto - 1)
                atuais = [.. atuais.SelectMany(a => Seguintes(a.Passo)).GroupBy(a => (a.Passo.Falta, a.Passo.Onde)).Select(g => g.MinBy(a => a.Custo))];
            return [.. atuais.OrderBy(a => a.Custo)];
        }

        private int[] Entregas(Passo p) => [.. p.Visitados.SelectMany(t => _p._trechos[t].Entregas)];

        /// <summary>Um caminho começado: o que falta visitar, onde está, o que gastou sem contar esperas e a que horas pode ter saído.</summary>
        private sealed record Passo(int Falta, int Onde, long Gasto, int Tempo, int[] Visitados, Trajeto[] Trajetos);

        private IEnumerable<(Passo Passo, long Custo)> Seguintes(Passo p)
        {
            var x = _p._x;
            foreach (var i in Membros(p.Falta))
            {
                var (falta, gasto, tempo) = (p.Falta ^ (1 << i), p.Gasto + _ida[p.Onde, i], p.Tempo + _tempo[p.Onde, i]);
                var resto = _faltaTempo[falta, i];
                if (tempo + resto > x.Jornada) continue;
                if (_prazo is null) { yield return (new(falta, i, gasto, tempo, [.. p.Visitados, i], p.Trajetos), gasto + _falta[falta, i]); continue; }

                var (trajetos, de) = (p.Trajetos, p.Onde == _n ? -1 : _p._trechos[p.Onde].Entregas[^1]);
                foreach (var e in _p._trechos[i].Entregas) { trajetos = x.Avancar(trajetos, de, e); de = e; }
                // Saída que não chega a tempo nos próximos, ou que estoura a jornada, não serve mais.
                trajetos = [.. trajetos.Where(t => t.Duracao + resto <= x.Jornada && t.De + t.Duracao <= _prazo[falta, i]).Select(t => t with { Ate = Math.Min(t.Ate, _prazo[falta, i] - t.Duracao) })];
                // A espera só cresce daqui para a frente: o custo nunca passa do verdadeiro, e no fim é igual a ele.
                if (trajetos.Length > 0) yield return (new(falta, i, gasto, tempo, [.. p.Visitados, i], trajetos), gasto + _falta[falta, i] + x.CustoEspera(_k, trajetos.Min(t => t.Duracao) - tempo));
            }
        }
    }
}
