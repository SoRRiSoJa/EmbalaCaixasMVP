namespace EmbalaCaixasMVP.Domain.Pedidos;

/// <summary>Valores de um pedido, em reais. O IPI é estimativa para a proposta; a nota fiscal é de outro sistema.</summary>
public sealed record ValoresPedido(decimal Produtos, decimal Desconto, decimal Frete, decimal Ipi)
{
    /// <summary>O que fica com a fábrica: sem o imposto, que só passa por ela.</summary>
    public decimal Receita => Produtos - Desconto + Frete;
    public decimal Total => Receita + Ipi;
}

public static class Preco
{
    /// <summary>O preço próprio do produto vale mais que a tabela por m². Nulo quando não há nenhum dos dois.</summary>
    public static decimal? PorPeca(decimal? proprio, decimal? porM2, decimal areaM2) => proprio ?? (porM2 is { } p ? Math.Max(0.0001m, Math.Round(p * areaM2, 4)) : null);

    /// <summary>Nulo quando algum item está sem preço: um total pela metade engana mais do que ajuda.</summary>
    public static ValoresPedido? Calcular(IEnumerable<(int Pecas, decimal? Unitario)> itens, decimal descontoPct, decimal frete, decimal ipiPct)
    {
        decimal produtos = 0;
        foreach (var (pecas, unitario) in itens)
        {
            if (unitario is null) return null;
            produtos += Math.Round(pecas * unitario.Value, 2, MidpointRounding.AwayFromZero);
        }
        var desconto = Math.Round(produtos * descontoPct / 100, 2, MidpointRounding.AwayFromZero);
        return new(produtos, desconto, frete, Math.Round((produtos - desconto) * ipiPct / 100, 2, MidpointRounding.AwayFromZero));
    }

    /// <summary>
    /// Reparte o custo da viagem pelo que cada pedido exige dela: a parte do veículo que ocupa vezes a distância até o cliente.
    /// A soma das partes é sempre o custo inteiro.
    /// </summary>
    public static IReadOnlyList<decimal> Ratear(decimal custo, IReadOnlyList<(double Ocupacao, int Metros)> pedidos)
    {
        var pesos = pedidos.Select(p => Math.Max(p.Ocupacao, 0.0001) * Math.Max(p.Metros, 1)).ToList();
        var partes = pesos.Select(p => Math.Round(custo * (decimal)(p / pesos.Sum()), 2)).ToList();
        if (partes.Count > 0) partes[pesos.IndexOf(pesos.Max())] += custo - partes.Sum();
        return partes;
    }
}
