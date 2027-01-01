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
    private readonly HashSet<string> _aceitas = [];
    private readonly Dictionary<string, int> _recusadas = [];
    /// <summary>Quanto insistir em cada carga. Só o que foi recusado é testado de novo quando ele sobe.</summary>
    public int Esforco { get; set; }
    public bool HouveRecusa => _recusadas.Count > 0;
    public Problema Problema => problema;
    public Stopwatch Relogio { get; } = Stopwatch.StartNew();
    public int Jornada { get; } = problema.JornadaSegundos > 0 ? problema.JornadaSegundos : int.MaxValue;
    public int CargasTestadas { get; private set; }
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
        var chave = $"{classe}|{ordemLivre}|{string.Join(',', entregas)}";
        if (_aceitas.Contains(chave)) return true;
        if (_recusadas.TryGetValue(chave, out var esforco) && esforco >= Esforco) return false;
        CargasTestadas++;
        if (cabe(Classes[classe].Modelo, entregas, ordemLivre, Esforco)) { _recusadas.Remove(chave); return _aceitas.Add(chave); }
        _recusadas[chave] = Esforco;
        return false;
    }
}
