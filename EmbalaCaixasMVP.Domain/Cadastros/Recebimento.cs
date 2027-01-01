namespace EmbalaCaixasMVP.Domain.Cadastros;

/// <summary>Dias em que o cliente recebe. O valor é o que vai para o banco.</summary>
[Flags]
public enum DiasSemana { NENHUM = 0, DOMINGO = 1, SEGUNDA = 2, TERCA = 4, QUARTA = 8, QUINTA = 16, SEXTA = 32, SABADO = 64, TODOS = 127 }

/// <summary>
/// Horário de recebimento de um cliente: até dois períodos por dia. Vale a hora da chegada; a descarga pode passar do fim.
/// Sem período, recebe a qualquer hora de qualquer dia.
/// </summary>
public sealed record Recebimento(TimeOnly? De = null, TimeOnly? Ate = null, TimeOnly? De2 = null, TimeOnly? Ate2 = null, DiasSemana Dias = DiasSemana.TODOS)
{
    private static readonly string[] Nomes = ["dom", "seg", "ter", "qua", "qui", "sex", "sáb"];

    public bool Livre => De is null;

    /// <summary>O que está errado no preenchimento, ou nulo.</summary>
    public string? Problema()
    {
        if (De is null != Ate is null || De2 is null != Ate2 is null) return "Informe o começo e o fim de cada período de recebimento.";
        if (De2 is not null && De is null) return "Preencha o primeiro período de recebimento antes do segundo.";
        if (Ate <= De || Ate2 <= De2) return "O fim do recebimento precisa ser depois do começo.";
        if (De2 <= Ate) return "O segundo período de recebimento começa depois do fim do primeiro.";
        if (Dias is <= DiasSemana.NENHUM or > DiasSemana.TODOS) return "Marque ao menos um dia de recebimento.";
        // Sem hora, "só na terça" começaria à meia-noite.
        return De is null && Dias != DiasSemana.TODOS ? "Para receber só em alguns dias, informe também o horário." : null;
    }

    /// <summary>Períodos em segundos a partir de <paramref name="inicio"/>, até o fim do horizonte. Nulo quando recebe a qualquer hora.</summary>
    public IReadOnlyList<(int Inicio, int Fim)>? Periodos(DateTime inicio, int horizonteSegundos)
    {
        if (Livre) return null;
        var periodos = new List<(int, int)>();
        for (var dia = inicio.Date; (dia - inicio).TotalSeconds <= horizonteSegundos; dia = dia.AddDays(1))
        {
            if (!Recebe(dia.DayOfWeek)) continue;
            foreach (var (de, ate) in NoDia())
                if ((int)(dia - inicio + ate).TotalSeconds is var fim && fim >= 0) periodos.Add(((int)(dia - inicio + de).TotalSeconds, fim));
        }
        return periodos;
    }

    /// <summary>Quanto quem chega nesta hora espera até ser recebido. Nulo quando não há recebimento nos sete dias seguintes.</summary>
    public TimeSpan? Espera(DateTime chegada)
    {
        if (Periodos(chegada, 8 * 86_400) is not { } periodos) return TimeSpan.Zero;
        return periodos.Count == 0 ? null : TimeSpan.FromSeconds(Math.Max(0, periodos[0].Inicio));
    }

    /// <summary>Por exemplo, "seg a sex, das 7h às 11h e das 13h às 16h30". Vazio quando recebe a qualquer hora.</summary>
    public string Texto()
    {
        if (Livre) return "";
        var horas = $"das {Hora(De!.Value)} às {Hora(Ate!.Value)}" + (De2 is null ? "" : $" e das {Hora(De2.Value)} às {Hora(Ate2!.Value)}");
        if (Dias == DiasSemana.TODOS) return horas;
        // A semana começa na segunda para quem trabalha.
        int[] dias = [.. Enumerable.Range(1, 7).Select(d => d % 7).Where(d => Recebe((DayOfWeek)d))];
        var seguidos = dias.Length > 2 && dias.Zip(dias.Skip(1)).All(p => p.Second == (p.First + 1) % 7);
        var texto = seguidos ? $"{Nomes[dias[0]]} a {Nomes[dias[^1]]}" : dias.Length == 1 ? Nomes[dias[0]] : $"{string.Join(", ", dias[..^1].Select(d => Nomes[d]))} e {Nomes[dias[^1]]}";
        return $"{texto}, {horas}";
    }

    private bool Recebe(DayOfWeek dia) => ((int)Dias >> (int)dia & 1) == 1;
    private IEnumerable<(TimeSpan De, TimeSpan Ate)> NoDia()
    {
        yield return (De!.Value.ToTimeSpan(), Ate!.Value.ToTimeSpan());
        if (De2 is not null) yield return (De2.Value.ToTimeSpan(), Ate2!.Value.ToTimeSpan());
    }
    private static string Hora(TimeOnly h) => h.Minute == 0 ? $"{h.Hour}h" : $"{h.Hour}h{h.Minute:00}";
}
