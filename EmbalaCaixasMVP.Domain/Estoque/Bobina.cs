using EmbalaCaixasMVP.Domain.Comum;

namespace EmbalaCaixasMVP.Domain.Estoque;

/// <summary>Bobina de papel, em quilos inteiros. O saldo é sempre o que a balança mostrou por último.</summary>
public sealed class Bobina
{
    public long Id { get; init; }
    public long PapelId { get; init; }
    public string Codigo { get; init; } = "";
    public int SaldoKg { get; private set; }
    public bool Bloqueado { get; private set; }

    /// <summary>Registra o peso da sobra que voltou da máquina e devolve quanto foi usado.</summary>
    public Resultado<int> Consumir(int sobraKg)
    {
        if (Bloqueado) return Erro.Regra("bobina_bloqueada", $"A bobina {Codigo} está bloqueada. Libere antes de usar.");
        if (SaldoKg == 0) return Erro.Regra("bobina_vazia", $"A bobina {Codigo} já acabou.");
        if (sobraKg >= SaldoKg) return Erro.Regra("sobra_invalida", $"A bobina {Codigo} tinha {SaldoKg} kg. A sobra precisa pesar menos que isso. Se o saldo estava errado, peça um ajuste.");
        var usado = SaldoKg - sobraKg;
        SaldoKg = sobraKg;
        return usado;
    }

    public void Ajustar(int saldoKg) => SaldoKg = saldoKg >= 0 ? saldoKg : throw new ArgumentOutOfRangeException(nameof(saldoKg));

    public Resultado<Nada> Bloquear()
    {
        if (Bloqueado) return Erro.Regra("ja_bloqueado", $"A bobina {Codigo} já está bloqueada.");
        if (SaldoKg == 0) return Erro.Regra("sem_saldo", $"A bobina {Codigo} já acabou.");
        Bloqueado = true;
        return Nada.Valor;
    }

    public Resultado<Nada> Desbloquear()
    {
        if (!Bloqueado) return Erro.Regra("nao_bloqueado", $"A bobina {Codigo} não está bloqueada.");
        Bloqueado = false;
        return Nada.Valor;
    }

    /// <summary>Metros de papel, pelo peso, pela gramatura e pela largura em milímetros.</summary>
    public static int Metros(int kg, int gramatura, int larguraMm) => (int)(kg * 1_000_000L / ((long)gramatura * larguraMm));
}
