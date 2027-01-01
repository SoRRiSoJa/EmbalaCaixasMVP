using EmbalaCaixasMVP.Domain.Comum;

namespace EmbalaCaixasMVP.Domain.Cadastros;

/// <summary>Medidas em milímetros e peso em gramas.</summary>
public readonly record struct FardoCalculado(int Comprimento, int Largura, int Altura, int PesoGramas);

/// <summary>
/// Fardo esperado de uma caixa normal (FEFCO 0201), dobrada e colada: a chapa fica com C+L de comprimento e A+L de largura,
/// porque as abas de cima e de baixo têm meia largura cada. É uma sugestão; a medida da trena vale mais.
/// </summary>
public static class FardoPadrao
{
    /// <summary>Tira de colagem que fecha a caixa.</summary>
    private const int AbaDeCola = 35;

    /// <summary>Espessura nominal da chapa, em centésimos de milímetro.</summary>
    public static int Espessura(TipoOnda onda) => onda switch { TipoOnda.E => 160, TipoOnda.B => 300, TipoOnda.C => 400, _ => 650 };

    /// <summary>Gramatura usual da chapa, em g/m².</summary>
    public static int Gramatura(TipoOnda onda) => onda switch { TipoOnda.E => 380, TipoOnda.B => 400, TipoOnda.C => 440, _ => 700 };

    /// <summary>Papelão gasto em uma peça, em m². No corte e vinco, que não tem fórmula, sai do peso e da gramatura.</summary>
    public static decimal AreaM2(ModeloCaixa modelo, int comprimento, int largura, int altura, int gramatura, int fardoPeso, int caixasPorFardo) => modelo switch
    {
        ModeloCaixa.MALETA => (2L * (comprimento + largura) + AbaDeCola) * (altura + largura) / 1_000_000m,
        ModeloCaixa.CHAPA => (long)comprimento * largura / 1_000_000m,
        _ => (decimal)fardoPeso / caixasPorFardo / gramatura
    };

    /// <summary>Chapa aberta da maleta: o comprimento dá a volta na caixa, a largura segue a altura e as ondas.</summary>
    public static (int Comprimento, int Largura) ChapaAberta(int comprimento, int largura, int altura) => (2 * (comprimento + largura) + AbaDeCola, altura + largura);

    /// <summary>Chapas empilhadas, sem dobra.</summary>
    public static FardoCalculado Chapas(int comprimento, int largura, TipoOnda onda, int gramatura, int porFardo) =>
        new(comprimento, largura, (int)Math.Ceiling(1m * Espessura(onda) * porFardo / 100), (int)Math.Round((decimal)comprimento * largura * gramatura * porFardo / 1_000_000m));

    public static FardoCalculado Calcular(int comprimento, int largura, int altura, TipoOnda onda, int gramatura, int caixasPorFardo)
    {
        long area = (2L * (comprimento + largura) + AbaDeCola) * (altura + largura);
        return new(comprimento + largura, altura + largura,
            (int)Math.Ceiling(2m * Espessura(onda) * caixasPorFardo / 100),
            (int)Math.Round((decimal)area * gramatura * caixasPorFardo / 1_000_000m));
    }
}
