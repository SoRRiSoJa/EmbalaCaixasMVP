namespace EmbalaCaixasMVP.Web.Comum;

/// <summary>As telas usam centímetros, metros e quilos; a API, milímetros e gramas inteiros.</summary>
public static class Medida
{
    private static int Inteiro(decimal v) => (int)Math.Clamp(Math.Round(v, MidpointRounding.AwayFromZero), 0, int.MaxValue / 2);
    public static int Mm(decimal cm) => Inteiro(cm * 10);
    public static int MmDeMetros(decimal m) => Inteiro(m * 1000);
    /// <summary>Posição ao longo do veículo: antes da parede da frente do baú, é negativa.</summary>
    public static int? MmComSinal(decimal? m) => m is { } v ? (int)Math.Clamp(Math.Round(v * 1000, MidpointRounding.AwayFromZero), -1_000_000, 1_000_000) : null;
    public static int Gramas(decimal kg) => Inteiro(kg * 1000);
}
