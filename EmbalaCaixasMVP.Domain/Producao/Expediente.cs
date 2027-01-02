using EmbalaCaixasMVP.Domain.Cadastros;

namespace EmbalaCaixasMVP.Domain.Producao;

/// <summary>Horas em que a fábrica produz. Um turno por dia marcado, que pode passar da meia-noite.</summary>
public sealed record Expediente(TimeOnly Inicio, decimal Horas, DiasSemana Dias)
{
    /// <summary>Minutos de trabalho entre duas horas. Negativo quando a segunda já passou.</summary>
    public decimal Minutos(DateTime de, DateTime ate)
    {
        if (ate < de) return -Minutos(ate, de);
        decimal total = 0;
        foreach (var (inicio, fim) in Turnos(de).TakeWhile(t => t.Inicio < ate))
            total += (decimal)Math.Max(0, ((fim < ate ? fim : ate) - (inicio > de ? inicio : de)).TotalMinutes);
        return total;
    }

    /// <summary>Hora em que estes minutos de trabalho terminam.</summary>
    public DateTime Depois(DateTime de, decimal minutos)
    {
        foreach (var (inicio, fim) in Turnos(de))
        {
            var comeco = inicio > de ? inicio : de;
            var cabem = (decimal)(fim - comeco).TotalMinutes;
            if (minutos <= cabem) return comeco.AddMinutes((double)minutos);
            minutos -= Math.Max(0, cabem);
        }
        return de;
    }

    /// <summary>Do turno que ainda não acabou em diante, por até dez anos.</summary>
    private IEnumerable<(DateTime Inicio, DateTime Fim)> Turnos(DateTime de)
    {
        for (var (dia, n) = (de.Date.AddDays(-1), 0); n < 3660; dia = dia.AddDays(1), n++)
        {
            if (!Dias.HasFlag((DiasSemana)(1 << (int)dia.DayOfWeek))) continue;
            var inicio = dia + Inicio.ToTimeSpan();
            var fim = inicio.AddHours((double)Horas);
            if (fim > de) yield return (inicio, fim);
        }
    }
}
