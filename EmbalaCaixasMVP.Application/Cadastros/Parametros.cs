namespace EmbalaCaixasMVP.Application.Cadastros;

/// <summary>Dados da fábrica e padrões do cálculo de carga. Medidas em milímetros.</summary>
public sealed record ParametrosDto
{
    public string Empresa { get; init; } = "";
    public string? Cep { get; init; }
    public string? Logradouro { get; init; }
    public string? Numero { get; init; }
    public string? Bairro { get; init; }
    public string? Cidade { get; init; }
    public string? Uf { get; init; }
    public decimal? Latitude { get; init; }
    public decimal? Longitude { get; init; }
    public int ApoioMinimoPct { get; init; } = 75;
    public int PaleteComprimento { get; init; } = 1200;
    public int PaleteLargura { get; init; } = 1000;
    public int PaleteAlturaBase { get; init; } = 150;
    public int PaleteAlturaMaxima { get; init; } = 2000;
    public decimal PaletePesoKg { get; init; } = 25;
    public int PaleteCargaKg { get; init; } = 1000;
}

public interface IParametrosRepository
{
    Task<ParametrosDto> ObterAsync(CancellationToken ct);
    Task SalvarAsync(ParametrosDto parametros, CancellationToken ct);
}

public sealed record ObterParametros : IQuery<ParametrosDto>;
public sealed record SalvarParametros(ParametrosDto Dados) : ICommand<Nada>;

public sealed class SalvarParametrosValidator : AbstractValidator<SalvarParametros>
{
    public SalvarParametrosValidator()
    {
        RuleFor(c => c.Dados.Empresa).NotEmpty().MaximumLength(120).WithName("Nome da fábrica");
        RuleFor(c => c.Dados.Cep).Must(x => Documento.SoDigitos(x)?.Length == 8).WithMessage("O CEP tem 8 números.").When(c => !string.IsNullOrWhiteSpace(c.Dados.Cep));
        RuleFor(c => c.Dados.Uf).Must(u => SalvarClienteValidator.Estados.Contains(u)).WithMessage("Escolha o estado.").When(c => !string.IsNullOrWhiteSpace(c.Dados.Uf));
        RuleFor(c => c.Dados.Logradouro).MaximumLength(120).WithName("Endereço");
        RuleFor(c => c.Dados.Numero).MaximumLength(15).WithName("Número");
        RuleFor(c => c.Dados.Bairro).MaximumLength(80).WithName("Bairro");
        RuleFor(c => c.Dados.Cidade).MaximumLength(80).WithName("Cidade");
        RuleFor(c => c.Dados.ApoioMinimoPct).InclusiveBetween(50, 100).WithName("Apoio mínimo");
        RuleFor(c => c.Dados.PaleteComprimento).InclusiveBetween(400, 3000).WithName("Comprimento do palete (mm)");
        RuleFor(c => c.Dados.PaleteLargura).InclusiveBetween(400, 3000).WithName("Largura do palete (mm)");
        RuleFor(c => c.Dados.PaleteAlturaBase).InclusiveBetween(50, 400).WithName("Altura da base (mm)");
        RuleFor(c => c.Dados.PaleteAlturaMaxima).InclusiveBetween(500, 3200).WithName("Altura máxima (mm)");
        RuleFor(c => c.Dados.PaletePesoKg).InclusiveBetween(1, 200).WithName("Peso do palete vazio (kg)");
        RuleFor(c => c.Dados.PaleteCargaKg).InclusiveBetween(50, 5000).WithName("Carga máxima do palete (kg)");
    }
}

public sealed class ParametrosHandler(IParametrosRepository parametros, IConsultaCep ceps) :
    IRequestHandler<ObterParametros, Resultado<ParametrosDto>>, IRequestHandler<SalvarParametros, Resultado<Nada>>
{
    public async Task<Resultado<ParametrosDto>> Handle(ObterParametros q, CancellationToken ct) => await parametros.ObterAsync(ct);

    public async Task<Resultado<Nada>> Handle(SalvarParametros c, CancellationToken ct)
    {
        var atual = await parametros.ObterAsync(ct);
        var novo = c.Dados with { Cep = Documento.SoDigitos(c.Dados.Cep), Latitude = atual.Latitude, Longitude = atual.Longitude };
        if (novo.Cep is null) novo = novo with { Latitude = null, Longitude = null };
        else if (novo.Cep != atual.Cep || atual.Latitude is null)
        {
            var endereco = await ceps.BuscarAsync(novo.Cep, ct);
            novo = novo with { Latitude = endereco?.Latitude, Longitude = endereco?.Longitude };
        }
        await parametros.SalvarAsync(novo, ct);
        return Nada.Valor;
    }
}
