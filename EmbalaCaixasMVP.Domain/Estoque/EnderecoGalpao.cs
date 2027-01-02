namespace EmbalaCaixasMVP.Domain.Estoque;

/// <summary>Lugar no galpão, no formato que a fábrica usar: "A-03-2".</summary>
public static class EnderecoGalpao
{
    public const int Tamanho = 20;

    /// <summary>Maiúsculas, sem espaços sobrando: o mesmo lugar não vira dois. Vazio é nulo.</summary>
    public static string? Normalizar(string? texto)
    {
        var limpo = string.Join(' ', (texto ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant().Replace(" - ", "-");
        return limpo.Length == 0 ? null : limpo;
    }
}
