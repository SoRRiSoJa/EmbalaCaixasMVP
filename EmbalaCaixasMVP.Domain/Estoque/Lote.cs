using EmbalaCaixasMVP.Domain.Comum;

namespace EmbalaCaixasMVP.Domain.Estoque;

/// <summary>Produção de uma caixa, contada em fardos. O reservado faz parte do saldo.</summary>
public sealed class Lote
{
    public long Id { get; init; }
    public long CaixaId { get; init; }
    public string Numero { get; init; } = "";
    public DateOnly FabricadoEm { get; init; }
    public int Saldo { get; private set; }
    public int Reservado { get; private set; }
    public int Livre => Saldo - Reservado;

    public Resultado<Nada> Ajustar(int novoSaldo)
    {
        if (novoSaldo < Reservado) return Erro.Regra("saldo_reservado", $"O lote {Numero} tem {Reservado} fardos reservados para pedidos. O saldo não pode ficar abaixo disso.");
        Saldo = novoSaldo;
        return Nada.Valor;
    }

    /// <summary>Reserva até a quantidade pedida e devolve quanto conseguiu.</summary>
    public int Reservar(int quantidade)
    {
        var reservar = Math.Clamp(quantidade, 0, Livre);
        Reservado += reservar;
        return reservar;
    }

    public void Liberar(int quantidade) => Reservado -= Conferir(quantidade);

    public void Expedir(int quantidade)
    {
        Reservado -= Conferir(quantidade);
        Saldo -= quantidade;
    }

    private int Conferir(int quantidade) => quantidade >= 0 && quantidade <= Reservado
        ? quantidade : throw new InvalidOperationException($"O lote {Numero} tem {Reservado} fardos reservados; não é possível movimentar {quantidade}.");
}

public readonly record struct Separacao(long LoteId, long CaixaId, int Quantidade);

public static class Separador
{
    /// <summary>Reserva do lote mais antigo para o mais novo. Ou separa tudo, ou não toca em nenhum lote.</summary>
    public static Resultado<IReadOnlyList<Separacao>> Separar(IEnumerable<Lote> lotes, IReadOnlyCollection<(long CaixaId, string Codigo, int Fardos)> itens)
    {
        var porCaixa = lotes.OrderBy(l => l.FabricadoEm).ThenBy(l => l.Id).ToLookup(l => l.CaixaId);
        var faltas = itens.Select(i => (i.Codigo, i.Fardos, Livre: porCaixa[i.CaixaId].Sum(l => l.Livre))).Where(f => f.Livre < f.Fardos).ToList();
        if (faltas.Count > 0)
            return Erro.Regra("estoque_insuficiente", "Estoque insuficiente. " + string.Join(" ", faltas.Select(f => $"{f.Codigo}: pedido de {f.Fardos}, {f.Livre} livres.")));

        var separacoes = new List<Separacao>();
        foreach (var (caixaId, _, fardos) in itens)
        {
            var falta = fardos;
            foreach (var lote in porCaixa[caixaId])
            {
                if (falta == 0) break;
                var reservado = lote.Reservar(falta);
                if (reservado == 0) continue;
                separacoes.Add(new(lote.Id, caixaId, reservado));
                falta -= reservado;
            }
        }
        return separacoes;
    }
}
