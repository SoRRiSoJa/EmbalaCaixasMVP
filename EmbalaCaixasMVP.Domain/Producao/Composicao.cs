using EmbalaCaixasMVP.Domain.Comum;

namespace EmbalaCaixasMVP.Domain.Producao;

/// <summary>Metros de miolo em cada metro de chapa. Muda com o cilindro ondulador de cada fábrica.</summary>
public sealed record FatoresOnda(decimal E, decimal B, decimal C);

/// <param name="Gramatura">Em g/m².</param>
/// <param name="Largura">Da bobina, em mm.</param>
public sealed record Camada(UsoPapel Uso, int Gramatura, int Largura);

/// <param name="Kg">De cada camada, na ordem da composição.</param>
/// <param name="Chapas">Já com a perda prevista.</param>
/// <param name="Aproveitamento">Parte da largura do papel que vira chapa, de 0 a 1.</param>
/// <param name="Aproximada">A medida da chapa não está no cadastro: supõe a largura toda aproveitada.</param>
public sealed record PapelPrevisto(IReadOnlyList<decimal> Kg, int Chapas, decimal Metros, int LadoALado, decimal Aproveitamento, bool Aproximada);

/// <summary>Chapa de papelão: três folhas na parede simples, cinco na dupla, de fora para dentro. As pares são miolo.</summary>
public static class Composicao
{
    public static int Camadas(TipoOnda onda) => onda == TipoOnda.BC ? 5 : 3;

    /// <summary>O que está errado nas camadas, ou nulo.</summary>
    public static string? Problema(TipoOnda onda, IReadOnlyList<Camada> camadas)
    {
        if (camadas.Count != Camadas(onda)) return $"A onda {onda} leva {Camadas(onda)} papéis, da capa de fora para a de dentro.";
        for (var i = 0; i < camadas.Count; i++)
        {
            // A folha do meio da parede dupla pode ser dos dois tipos.
            if (i % 2 == 1 && camadas[i].Uso != UsoPapel.MIOLO) return $"O {i + 1}º papel é o ondulado: escolha um miolo.";
            if ((i == 0 || i == camadas.Count - 1) && camadas[i].Uso != UsoPapel.CAPA) return $"O {i + 1}º papel fica do lado {(i == 0 ? "de fora" : "de dentro")}: escolha uma capa.";
        }
        return camadas.Select(c => c.Largura).Distinct().Count() > 1 ? "Os papéis precisam ter a mesma largura: eles correm juntos na onduladeira." : null;
    }

    /// <summary>Metros da folha para cada metro de chapa. Na parede dupla, a onda B fica do lado de fora.</summary>
    public static decimal Fator(TipoOnda onda, int camada, FatoresOnda f) => camada % 2 == 0 ? 1 : onda switch { TipoOnda.E => f.E, TipoOnda.B => f.B, TipoOnda.C => f.C, _ => camada == 1 ? f.B : f.C };

    /// <summary>Peso de um metro quadrado de chapa, sem a cola.</summary>
    public static int Gramatura(TipoOnda onda, IReadOnlyList<Camada> camadas, FatoresOnda f) => (int)Math.Round(camadas.Select((c, i) => c.Gramatura * Fator(onda, i, f)).Sum());

    /// <summary>Papel para produzir estes fardos na linha. Nulo quando a chapa não cabe no papel.</summary>
    /// <param name="perdaPct">Chapas a mais para cobrir acerto, defeito e refugo. Refile e sobra lateral já entram pela largura da bobina.</param>
    public static PapelPrevisto? Prever(ProdutoFabricado produto, int fardos, MaquinaProducao linha, IReadOnlyList<Camada> camadas, FatoresOnda fatores, decimal perdaPct)
    {
        var largura = camadas[0].Largura;
        var chapas = (int)Math.Ceiling(Processo.Chapas(produto, fardos) * (1 + perdaPct / 100));
        if (Processo.NaLinha(linha, produto with { PapelLargura = largura }, chapas) is not { } p) return null;
        return new([.. camadas.Select((c, i) => Math.Round(p.Metros * largura * c.Gramatura * Fator(produto.Onda, i, fatores) / 1_000_000m, 1))], chapas, p.Metros, p.LadoALado, (decimal)p.Aproveitado / largura, p.LadoALado == 0);
    }
}
