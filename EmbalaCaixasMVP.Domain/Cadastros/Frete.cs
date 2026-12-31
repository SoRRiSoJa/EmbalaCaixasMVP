namespace EmbalaCaixasMVP.Domain.Cadastros;

/// <summary>Custo estimado da viagem de um veículo até o cliente.</summary>
public static class Frete
{
    /// <summary>Quanto a estrada costuma ser mais longa que a linha reta.</summary>
    public const double FatorEstrada = 1.3;
    private const double RaioDaTerraKm = 6371;

    /// <summary>Distância de ida, em km. Nula quando falta a localização de um dos lados.</summary>
    public static decimal? DistanciaKm(decimal? latA, decimal? lonA, decimal? latB, decimal? lonB)
    {
        if (latA is null || lonA is null || latB is null || lonB is null) return null;
        double Rad(decimal g) => (double)g * Math.PI / 180;
        double dLat = Rad(latB.Value - latA.Value), dLon = Rad(lonB.Value - lonA.Value);
        var h = Math.Pow(Math.Sin(dLat / 2), 2) + Math.Cos(Rad(latA.Value)) * Math.Cos(Rad(latB.Value)) * Math.Pow(Math.Sin(dLon / 2), 2);
        return Math.Round((decimal)(2 * RaioDaTerraKm * Math.Asin(Math.Sqrt(Math.Min(1, h))) * FatorEstrada), 1);
    }

    /// <summary>Saída mais ida e volta. Sem distância, só a saída.</summary>
    public static decimal Custo(decimal saida, decimal porKm, decimal? distanciaKm, decimal porHora = 0, int velocidade = 60) =>
        Math.Round(saida + (porKm + porHora / velocidade) * 2 * (distanciaKm ?? 0), 2);
}
