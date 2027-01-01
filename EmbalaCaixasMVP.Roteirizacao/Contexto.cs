using System.Collections.Concurrent;
using System.Diagnostics;

namespace EmbalaCaixasMVP.Roteirizacao;

/// <summary>Saídas entre <paramref name="De"/> e <paramref name="Ate"/> que levam o mesmo tempo, com as esperas, até ficar livre no último cliente visitado.</summary>
internal readonly record struct Trajeto(long De, long Ate, long Duracao);

/// <summary>Custos em décimos de milésimo de real, inteiros: a soma não depende da ordem e a prova de ótimo compara números iguais.</summary>
internal sealed class Contexto(Problema problema, Cabe cabe, CancellationToken ct)
{
    public const decimal Escala = 10_000m;
    /// <summary>Preço de deixar um pedido para trás. Maior que qualquer frete: atender vem antes de economizar.</summary>
    public const long Multa = 100_000_000_000_000;

    public sealed record Classe(Transporte Modelo, List<Transporte> Veiculos);

    public const int EsforcoMaximo = 3;
    private readonly ConcurrentDictionary<string, bool> _aceitas = new();
    private readonly ConcurrentDictionary<string, int> _recusadas = new();
    private int _testadas;
    /// <summary>Quanto insistir em cada carga. Só o que foi recusado é testado de novo quando ele sobe.</summary>
    public int Esforco { get; private set; }

    public void Insistir(int esforco)
    {
        if (esforco == Esforco) return;
        Esforco = esforco;
        foreach (var r in _semOrdem) r.Clear();
    }

    /// <summary>Conjuntos que não couberam nem com a ordem livre, no esforço atual, por classe de veículo. Quem os contém também não cabe.</summary>
    private readonly ConcurrentQueue<UInt128>[] _semOrdem = [.. problema.Frota.Select(_ => new ConcurrentQueue<UInt128>())];
    public bool HouveRecusa => !_recusadas.IsEmpty;
    public Problema Problema => problema;
    public Stopwatch Relogio { get; } = Stopwatch.StartNew();
    public int Jornada { get; } = problema.JornadaSegundos > 0 ? problema.JornadaSegundos : int.MaxValue;
    public int CargasTestadas => _testadas;
    public CancellationToken Cancelamento => ct;
    public int Nucleos { get; } = Math.Min(problema.LimiteNucleos, Environment.ProcessorCount);
    /// <summary>Núcleos parados agora. Quem calcula já ocupa um.</summary>
    public int Livres => _livres;
    private int _livres = Math.Min(problema.LimiteNucleos, Environment.ProcessorCount) - 1;

    /// <summary>Pede núcleos emprestados. Devolve quantos conseguiu, que pode ser nenhum.</summary>
    public int Pegar(int ate)
    {
        while (true)
        {
            var (ha, pega) = (_livres, Math.Min(ate, _livres));
            if (pega <= 0) return 0;
            if (Interlocked.CompareExchange(ref _livres, ha - pega, ha) == ha) return pega;
        }
    }

    public void Soltar(int quantos) => Interlocked.Add(ref _livres, quantos);
    public List<Classe> Classes { get; } = [.. problema.Frota.GroupBy(v => v with { Id = 0 }).Select(g => new Classe(g.First(), [.. g])).OrderBy(c => c.Modelo.CustoSaida).ThenBy(c => c.Modelo.Id)];

    public long Saida(int classe) => (long)Math.Round(Classes[classe].Modelo.CustoSaida * Escala);

    /// <summary>Tempo de uma entrega até a outra, com a parada e a descarga no destino. A entrega -1 é a fábrica.</summary>
    public int Tempo(int de, int para)
    {
        var tempo = problema.Matriz.Segundos[de + 1, para + 1];
        if (para < 0) return tempo;
        var destino = problema.Entregas[para];
        return tempo + destino.DescargaSegundos + (MesmaParada(de, para) ? 0 : problema.SegundosPorParada);
    }

    public bool MesmaParada(int de, int para) => de >= 0 && para >= 0 && problema.Entregas[de].ClienteId == problema.Entregas[para].ClienteId;

    public long Custo(int classe, int de, int para)
    {
        var v = Classes[classe].Modelo;
        return (long)Math.Round((v.CustoKm * problema.Matriz.Metros[de + 1, para + 1] / 1000m + v.CustoHora * Tempo(de, para) / 3600m) * Escala);
    }

    /// <summary>Tempo parado à espera do cliente. Custa como o de viagem.</summary>
    public long CustoEspera(int classe, long segundos) => (long)Math.Round(Classes[classe].Modelo.CustoHora * segundos / 3600m * Escala);

    public bool TemHorario { get; } = problema.Entregas.Any(e => e.Janelas is not null);

    /// <summary>Saídas possíveis, antes de visitar alguém.</summary>
    public Trajeto[] Partida => [new(0, TemHorario ? problema.UltimaSaidaSegundos : 0, 0)];

    /// <summary>
    /// Leva o trajeto até a próxima entrega. De cada trecho de espera fica só a saída mais tardia: as anteriores terminam na mesma hora e demoram mais.
    /// Vazio quando nenhuma saída chega dentro do horário.
    /// </summary>
    public Trajeto[] Avancar(Trajeto[] trajetos, int de, int para)
    {
        var total = Tempo(de, para);
        if (para < 0 || problema.Entregas[para].Janelas is not { } janelas || MesmaParada(de, para)) return [.. trajetos.Select(t => t with { Duracao = t.Duracao + total })];
        var viagem = problema.Matriz.Segundos[de + 1, para + 1];
        var novo = new List<Trajeto>();
        foreach (var t in trajetos)
        {
            long atraso = t.Duracao + viagem, primeira = t.De + atraso, ultima = t.Ate + atraso, fechou = long.MinValue;
            foreach (var j in janelas)
            {
                // Mesmo saindo por último, chega com o cliente fechado: espera abrir.
                if (ultima > fechou && ultima < j.Inicio) novo.Add(new(t.Ate, t.Ate, j.Inicio - t.Ate + total - viagem));
                var (a, b) = (Math.Max(primeira, j.Inicio), Math.Min(ultima, j.Fim));
                if (a <= b) novo.Add(new(a - atraso, b - atraso, t.Duracao + total));
                fechou = j.Fim;
            }
        }
        return [.. novo];
    }

    /// <summary>Última hora em que dá para deixar <paramref name="de"/> e ainda atender <paramref name="para"/>, que precisa ficar livre até <paramref name="limite"/>.</summary>
    public long UltimaPartida(int de, int para, long limite)
    {
        var total = Tempo(de, para);
        if (para < 0 || problema.Entregas[para].Janelas is not { } janelas || MesmaParada(de, para)) return limite - total;
        var viagem = problema.Matriz.Segundos[de + 1, para + 1];
        for (var i = janelas.Count - 1; i >= 0; i--)
            if (limite - (total - viagem) is var inicio && inicio >= janelas[i].Inicio) return Math.Min(inicio, janelas[i].Fim) - viagem;
        return long.MinValue / 2;
    }

    public bool Cabe(int classe, int[] entregas, bool ordemLivre)
    {
        ct.ThrowIfCancellationRequested();
        if (Resposta(classe, entregas, ordemLivre) is { } sabida) return sabida;
        var emprestados = Pegar(Nucleos);
        try
        {
            return Guardar(classe, entregas, ordemLivre, cabe(Classes[classe].Modelo, entregas, ordemLivre, Esforco, 1 + emprestados));
        }
        finally
        {
            Soltar(emprestados);
        }
    }

    public bool JaCoube(int classe, int[] entregas) => _aceitas.ContainsKey(Chave(classe, entregas, false));

    private static string Chave(int classe, int[] entregas, bool ordemLivre) => $"{classe}|{ordemLivre}|{string.Join(',', entregas)}";

    /// <summary>O que já se sabe desta carga, no esforço atual. Nulo quando ainda precisa ser testada.</summary>
    private bool? Resposta(int classe, int[] entregas, bool ordemLivre)
    {
        var chave = Chave(classe, entregas, ordemLivre);
        if (_aceitas.ContainsKey(chave)) return true;
        if (_recusadas.TryGetValue(chave, out var esforco) && esforco >= Esforco) return false;
        if (!ordemLivre || Conjunto(entregas) is not { } conjunto) return null;
        foreach (var r in _semOrdem[classe]) if ((conjunto & r) == r) return false;
        return null;
    }

    /// <summary>Nulo acima de 128 pedidos: aí cada conjunto é testado.</summary>
    private UInt128? Conjunto(int[] entregas)
    {
        if (problema.Entregas.Count > 128) return null;
        UInt128 conjunto = 0;
        foreach (var e in entregas) conjunto |= UInt128.One << e;
        return conjunto;
    }

    private bool Guardar(int classe, int[] entregas, bool ordemLivre, bool coube)
    {
        var chave = Chave(classe, entregas, ordemLivre);
        Interlocked.Increment(ref _testadas);
        if (coube) { _recusadas.TryRemove(chave, out _); _aceitas[chave] = true; }
        else
        {
            _recusadas[chave] = Esforco;
            if (ordemLivre && Conjunto(entregas) is { } conjunto) _semOrdem[classe].Enqueue(conjunto);
        }
        return coube;
    }

    /// <summary>Uma carga que a busca vai perguntar, ou deve perguntar, em seguida.</summary>
    /// <param name="Livre">Entregas em ordem crescente, quando a primeira pergunta é se cabe com a ordem livre.</param>
    /// <param name="Ordem">Ordem de visita a testar depois, se a primeira resposta for sim.</param>
    public readonly record struct Consulta(int Classe, int[]? Livre, int[]? Ordem);

    public bool Sabida(Consulta c) => (c.Livre is null || Resposta(c.Classe, c.Livre, true) is not null) && (c.Ordem is null || (c.Livre is not null && Resposta(c.Classe, c.Livre, true) == false) || Resposta(c.Classe, c.Ordem, false) is not null);

    /// <summary>
    /// Testa várias cargas ao mesmo tempo e guarda as respostas. Não decide nada: a busca continua fazendo as mesmas perguntas, na mesma ordem,
    /// e só encontra a resposta pronta. Por isso o número de núcleos não muda o plano.
    /// </summary>
    public void Adiantar(List<Consulta> consultas)
    {
        consultas.RemoveAll(Sabida);
        if (consultas.Count < 2) return;
        var emprestados = Pegar(consultas.Count - 1);
        try
        {
            if (emprestados == 0) return;
            Parallel.For(0, consultas.Count, new ParallelOptions { MaxDegreeOfParallelism = 1 + emprestados, CancellationToken = ct }, i =>
            {
                var c = consultas[i];
                if ((c.Livre is null || Cabe(c.Classe, c.Livre, true)) && c.Ordem is not null) Cabe(c.Classe, c.Ordem, false);
            });
        }
        finally
        {
            Soltar(emprestados);
        }
    }
}
