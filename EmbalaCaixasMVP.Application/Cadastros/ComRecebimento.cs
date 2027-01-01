using EmbalaCaixasMVP.Domain.Cadastros;

namespace EmbalaCaixasMVP.Application.Cadastros;

/// <summary>Leitura que traz junto o horário de recebimento do cliente.</summary>
public abstract record ComRecebimento
{
    public TimeOnly? RecebeDe { get; init; }
    public TimeOnly? RecebeAte { get; init; }
    public TimeOnly? RecebeDe2 { get; init; }
    public TimeOnly? RecebeAte2 { get; init; }
    /// <summary>Soma de domingo 1, segunda 2, terça 4, quarta 8, quinta 16, sexta 32 e sábado 64.</summary>
    public int RecebeDias { get; init; } = (int)DiasSemana.TODOS;
    public Recebimento Horario() => new(RecebeDe, RecebeAte, RecebeDe2, RecebeAte2, (DiasSemana)RecebeDias);
}
