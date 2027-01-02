using EmbalaCaixasMVP.Domain.Comum;

namespace EmbalaCaixasMVP.Domain.Estoque;

/// <summary>Contas de giro: curva ABC, ponto de reposição, cobertura e prioridade de contagem.</summary>
public static class Giro
{
    /// <summary>Período olhado para trás em todas as contas.</summary>
    public const int Janela = 90;
    /// <summary>Com menos dias de saída que isto, a variação não diz nada, e não há sugestão.</summary>
    public const int MinimoDeDias = 5;
    /// <summary>Fator da distribuição normal para cobrir 95% dos prazos.</summary>
    private const double Seguranca = 1.645;

    /// <summary>Classe de cada item pelo peso que saiu. Quem não teve saída é C.</summary>
    public static IReadOnlyDictionary<long, ClasseGiro> Classificar(IEnumerable<(long Id, decimal Peso)> itens)
    {
        var ordem = itens.OrderByDescending(i => i.Peso).ThenBy(i => i.Id).ToList();
        var (total, antes, classes) = (ordem.Sum(i => i.Peso), 0m, new Dictionary<long, ClasseGiro>());
        foreach (var (id, peso) in ordem)
        {
            // Vale o que veio antes: o item que cruza os 80% ainda é A.
            classes[id] = peso <= 0 ? ClasseGiro.C : antes < total * 0.80m ? ClasseGiro.A : antes < total * 0.95m ? ClasseGiro.B : ClasseGiro.C;
            antes += peso;
        }
        return classes;
    }

    /// <summary>
    /// Ponto de reposição: a saída média durante o prazo mais a segurança para a variação. Nulo com pouco histórico.
    /// </summary>
    /// <param name="soma">Total que saiu na janela.</param>
    /// <param name="quadrados">Soma dos quadrados das saídas de cada dia.</param>
    /// <param name="diasComSaida">Dias da janela em que houve saída.</param>
    public static int? PontoDeReposicao(long soma, decimal quadrados, int diasComSaida, int prazoDias)
    {
        if (diasComSaida < MinimoDeDias) return null;
        var media = soma / (double)Janela;
        var variancia = Math.Max(0, (double)quadrados / Janela - media * media);
        return (int)Math.Ceiling(media * prazoDias + Seguranca * Math.Sqrt(variancia * prazoDias));
    }

    /// <summary>Dias que o disponível dura no ritmo da janela. Nulo quando nada saiu.</summary>
    public static int? Cobertura(int disponivel, long soma) => soma <= 0 ? null : (int)Math.Min(9_999, disponivel * (long)Janela / soma);

    /// <summary>De quantos em quantos dias cada classe deve ser contada.</summary>
    public static int IntervaloDeContagem(ClasseGiro classe) => classe switch { ClasseGiro.A => 30, ClasseGiro.B => 90, _ => 180 };

    /// <summary>Quanto do intervalo já passou. Acima de 1, a contagem está atrasada.</summary>
    public static decimal AtrasoDaContagem(ClasseGiro classe, int diasDesdeAUltima) => Math.Round(Math.Max(0, diasDesdeAUltima) / (decimal)IntervaloDeContagem(classe), 4);
}
