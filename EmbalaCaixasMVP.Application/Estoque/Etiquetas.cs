namespace EmbalaCaixasMVP.Application.Estoque;

/// <summary>O que uma etiqueta lida identifica.</summary>
public sealed record ItemEtiquetado
{
    public TipoEtiqueta Tipo { get; init; }
    public long Id { get; init; }
    public string Codigo { get; init; } = "";
    public string Descricao { get; init; } = "";
}

/// <summary>Código curto da etiqueta: uma letra e o número do cadastro. L de lote, B de bobina, F de ferramenta, T de tinta, P de produto.</summary>
public static class CodigoEtiqueta
{
    private static readonly Dictionary<char, TipoEtiqueta> Letras = new() { ['L'] = TipoEtiqueta.LOTE, ['B'] = TipoEtiqueta.BOBINA, ['F'] = TipoEtiqueta.FERRAMENTA, ['T'] = TipoEtiqueta.TINTA, ['P'] = TipoEtiqueta.PRODUTO };

    public static string De(TipoEtiqueta tipo, long id) => $"{Letras.First(l => l.Value == tipo).Key}{id}";

    public static (TipoEtiqueta Tipo, long Id)? Ler(string codigo) =>
        codigo.Length is > 1 and < 20 && Letras.TryGetValue(char.ToUpperInvariant(codigo[0]), out var tipo) && codigo[1..].All(char.IsAsciiDigit) && long.TryParse(codigo[1..], out var id) ? (tipo, id) : null;
}

public interface IEtiquetaRepository
{
    /// <summary>Pelo código da etiqueta ou pelo número escrito: o do lote, o da bobina ou o do cadastro.</summary>
    Task<IReadOnlyList<ItemEtiquetado>> BuscarAsync(TipoEtiqueta? tipo, long? id, string texto, CancellationToken ct);
}

/// <param name="Codigo">Lido da etiqueta ou digitado. O endereço do QR Code também serve.</param>
public sealed record LerEtiqueta(string Codigo) : IQuery<IReadOnlyList<ItemEtiquetado>>;

public sealed class LerEtiquetaValidator : AbstractValidator<LerEtiqueta>
{
    public LerEtiquetaValidator() => RuleFor(c => c.Codigo).NotEmpty().MaximumLength(300).WithName("Código");
}

public sealed class EtiquetasHandler(IEtiquetaRepository etiquetas) : IRequestHandler<LerEtiqueta, Resultado<IReadOnlyList<ItemEtiquetado>>>
{
    public async Task<Resultado<IReadOnlyList<ItemEtiquetado>>> Handle(LerEtiqueta q, CancellationToken ct)
    {
        // Leitor de QR Code manda o endereço inteiro.
        var texto = q.Codigo.Trim();
        if (texto.Contains("://")) texto = texto.TrimEnd('/')[(texto.TrimEnd('/').LastIndexOf('/') + 1)..];
        var lido = CodigoEtiqueta.Ler(texto);
        return Resultado.De(await etiquetas.BuscarAsync(lido?.Tipo, lido?.Id, texto, ct));
    }
}
