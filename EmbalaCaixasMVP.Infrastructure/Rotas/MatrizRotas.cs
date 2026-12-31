using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using EmbalaCaixasMVP.Application.Viagens;
using EmbalaCaixasMVP.Domain.Cadastros;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Refit;

namespace EmbalaCaixasMVP.Infrastructure.Rotas;

/// <summary>OSRM: menor caminho pelas ruas, sobre o mapa do OpenStreetMap. Roda na própria fábrica; só coordenadas são enviadas.</summary>
public interface IOsrmApi
{
    /// <param name="pontos">Longitude,latitude separados por ponto e vírgula.</param>
    [Get("/table/v1/driving/{pontos}?annotations=duration,distance")] Task<IApiResponse<OsrmTabela>> TabelaAsync(string pontos, CancellationToken ct);
}

/// <summary>Nulo onde não há caminho entre os dois pontos.</summary>
public sealed record OsrmTabela([property: JsonPropertyName("code")] string? Codigo, [property: JsonPropertyName("durations")] double?[][]? Segundos, [property: JsonPropertyName("distances")] double?[][]? Metros,
    [property: JsonPropertyName("sources")] OsrmPonto?[]? Pontos);

/// <param name="AteARua">Metros entre o ponto pedido e a rua usada no lugar dele.</param>
public sealed record OsrmPonto([property: JsonPropertyName("distance")] double? AteARua);

public sealed class CalculoRotas(IServiceProvider servicos, IOptions<RotasOpcoes> opcoes, ILogger<CalculoRotas> log) : IMatrizRotas
{
    // Ponto fora do mapa não dá erro: o OSRM usa a rua mais próxima que conhece, às vezes em outro estado.
    private const double MaximoAteARua = 5_000;

    public async Task<MatrizRotas> CalcularAsync(IReadOnlyList<(decimal Latitude, decimal Longitude)> pontos, int velocidadeKmh, CancellationToken ct) =>
        (string.IsNullOrWhiteSpace(opcoes.Value.Url) ? null : await PelasRuasAsync(pontos, ct)) ?? Estimar(pontos, velocidadeKmh);

    private async Task<MatrizRotas?> PelasRuasAsync(IReadOnlyList<(decimal Latitude, decimal Longitude)> pontos, CancellationToken ct)
    {
        try
        {
            using var r = await servicos.GetRequiredService<IOsrmApi>().TabelaAsync(string.Join(';', pontos.Select(p => string.Create(CultureInfo.InvariantCulture, $"{p.Longitude},{p.Latitude}"))), ct);
            if (r.Content?.Pontos is { } ruas && ruas.Any(p => p?.AteARua is null or > MaximoAteARua))
            {
                log.LogWarning("{Fora} de {Total} endereços estão fora do mapa de ruas instalado. Usada a estimativa.", ruas.Count(p => p?.AteARua is null or > MaximoAteARua), pontos.Count);
                return null;
            }
            if (r is { IsSuccessStatusCode: true, Content: { Codigo: "Ok", Segundos: { } s, Metros: { } m, Pontos: { } ps } } && ps.Length == pontos.Count && Completa(s, pontos.Count) && Completa(m, pontos.Count))
                return new(Converter(m, 1), Converter(s, opcoes.Value.FatorTempoCaminhao), OrigemDistancias.RUAS);
            log.LogWarning("O serviço de rotas não calculou todas as distâncias ({Status}). Usada a estimativa.", r.StatusCode);
        }
        // Sem o mapa, a programação do dia continua com a estimativa, e a tela avisa.
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            log.LogWarning("Serviço de rotas indisponível: {Motivo}. Usada a estimativa.", e.Message);
        }
        return null;
    }

    private static bool Completa(double?[][] tabela, int n) => tabela.Length == n && tabela.All(l => l.Length == n && l.All(v => v is >= 0));

    private static int[,] Converter(double?[][] tabela, double fator)
    {
        var matriz = new int[tabela.Length, tabela.Length];
        for (var a = 0; a < tabela.Length; a++) for (var b = 0; b < tabela.Length; b++) matriz[a, b] = (int)Math.Ceiling(tabela[a][b]!.Value * fator);
        return matriz;
    }

    private static MatrizRotas Estimar(IReadOnlyList<(decimal Latitude, decimal Longitude)> pontos, int velocidadeKmh)
    {
        int[,] metros = new int[pontos.Count, pontos.Count], segundos = new int[pontos.Count, pontos.Count];
        for (var a = 0; a < pontos.Count; a++)
            for (var b = 0; b < pontos.Count; b++)
            {
                if (a == b) continue;
                var km = Frete.DistanciaKm(pontos[a].Latitude, pontos[a].Longitude, pontos[b].Latitude, pontos[b].Longitude)!.Value;
                (metros[a, b], segundos[a, b]) = ((int)(km * 1000), (int)Math.Ceiling(km * 3600 / velocidadeKmh));
            }
        return new(metros, segundos, OrigemDistancias.ESTIMADAS);
    }
}

public static class RotasExtensoes
{
    public const string ClienteRotas = "rotas";

    public static IServiceCollection AddRotas(this IServiceCollection services, IConfiguration configuracao)
    {
        services.AddOptions<RotasOpcoes>().Bind(configuracao.GetSection(RotasOpcoes.Secao)).ValidateDataAnnotations()
            .Validate(o => string.IsNullOrWhiteSpace(o.Url) || Uri.TryCreate(o.Url, UriKind.Absolute, out _), "Rotas:Url precisa ser um endereço completo, como http://rotas:5000.").ValidateOnStart();
        services.AddScoped<IMatrizRotas, CalculoRotas>();
        services.AddRefitGeneratedClient<IOsrmApi>(new RefitSettings(new SystemTextJsonContentSerializer(new JsonSerializerOptions(JsonSerializerDefaults.Web) { TypeInfoResolver = new DefaultJsonTypeInfoResolver() })), ClienteRotas)
            .ConfigureHttpClient((sp, c) => { c.BaseAddress = new Uri(sp.GetRequiredService<IOptions<RotasOpcoes>>().Value.Url!); c.Timeout = TimeSpan.FromSeconds(12); })
            .AddStandardResilienceHandler().Configure(o =>
            {
                o.Retry.MaxRetryAttempts = 1;
                o.AttemptTimeout.Timeout = TimeSpan.FromSeconds(5);
                o.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(11);
            });
        return services;
    }
}
