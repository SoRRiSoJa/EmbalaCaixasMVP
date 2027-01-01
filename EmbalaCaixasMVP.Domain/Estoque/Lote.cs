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
    /// <summary>Parado por qualidade: não entra em reserva nova nem sai do galpão.</summary>
    public bool Bloqueado { get; private set; }
    public int Livre => Bloqueado ? 0 : Saldo - Reservado;

    public Resultado<Nada> Bloquear()
    {
        if (Bloqueado) return Erro.Regra("ja_bloqueado", $"O lote {Numero} já está bloqueado.");
        if (Saldo == 0) return Erro.Regra("sem_saldo", $"O lote {Numero} não tem mais fardos no galpão.");
        Bloqueado = true;
        return Nada.Valor;
    }

    public Resultado<Nada> Desbloquear()
    {
        if (!Bloqueado) return Erro.Regra("nao_bloqueado", $"O lote {Numero} não está bloqueado.");
        Bloqueado = false;
        return Nada.Valor;
    }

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
    /// <summary>
    /// Divide o estoque livre entre os pedidos da fila, na ordem recebida. Quem vem antes leva o que precisa, mesmo que não complete;
    /// o próximo fica com o resto.
    /// </summary>
    public static IReadOnlyDictionary<long, IReadOnlyList<Separacao>> Repartir(IEnumerable<Lote> lotes, IEnumerable<(long PedidoId, long CaixaId, int Fardos)> fila)
    {
        var porCaixa = lotes.OrderBy(l => l.FabricadoEm).ThenBy(l => l.Id).ToLookup(l => l.CaixaId);
        return fila.GroupBy(f => f.PedidoId).ToDictionary(g => g.Key, g => (IReadOnlyList<Separacao>)[.. g.SelectMany(f => Retirar(porCaixa[f.CaixaId], f.CaixaId, f.Fardos))]);
    }

    private static List<Separacao> Retirar(IEnumerable<Lote> lotes, long caixaId, int fardos)
    {
        var separacoes = new List<Separacao>();
        foreach (var lote in lotes)
        {
            if (fardos == 0) break;
            var reservado = lote.Reservar(fardos);
            if (reservado == 0) continue;
            separacoes.Add(new(lote.Id, caixaId, reservado));
            fardos -= reservado;
        }
        return separacoes;
    }

    /// <summary>Reserva do lote mais antigo para o mais novo. Ou separa tudo, ou não toca em nenhum lote.</summary>
    public static Resultado<IReadOnlyList<Separacao>> Separar(IEnumerable<Lote> lotes, IReadOnlyCollection<(long CaixaId, string Codigo, int Fardos)> itens)
    {
        var porCaixa = lotes.OrderBy(l => l.FabricadoEm).ThenBy(l => l.Id).ToLookup(l => l.CaixaId);
        var faltas = itens.Select(i => (i.Codigo, i.Fardos, Livre: porCaixa[i.CaixaId].Sum(l => l.Livre))).Where(f => f.Livre < f.Fardos).ToList();
        if (faltas.Count > 0)
            return Erro.Regra("estoque_insuficiente", "Estoque insuficiente. " + string.Join(" ", faltas.Select(f => $"{f.Codigo}: pedido de {f.Fardos}, {f.Livre} livres.")));

        return itens.SelectMany(i => Retirar(porCaixa[i.CaixaId], i.CaixaId, i.Fardos)).ToList();
    }
}
