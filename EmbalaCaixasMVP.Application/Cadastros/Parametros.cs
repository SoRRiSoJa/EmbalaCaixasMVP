using EmbalaCaixasMVP.Domain.Cadastros;
using EmbalaCaixasMVP.Domain.Producao;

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
    public decimal IpiPct { get; init; }
    /// <summary>Para estimar o tempo quando as distâncias não vêm do mapa.</summary>
    public int VelocidadeMedia { get; init; } = 60;
    /// <summary>Espera, manobra e papéis em cada cliente.</summary>
    public int MinutosParada { get; init; } = 20;
    public int MinutosCemFardos { get; init; } = 40;
    /// <summary>Tempo máximo de uma viagem, da saída à volta.</summary>
    public decimal JornadaHoras { get; init; } = 10;
    /// <summary>Entre estas horas os veículos podem sair da fábrica.</summary>
    public TimeOnly SaidaDe { get; init; } = new(7, 0);
    public TimeOnly SaidaAte { get; init; } = new(18, 0);
    public IReadOnlyList<PrecoOnda> Precos { get; init; } = [];
    /// <summary>Endereço que os celulares da fábrica usam, para o QR Code das etiquetas. Nulo usa o da página que imprimiu.</summary>
    public string? EnderecoSistema { get; init; }
    /// <summary>Metros de miolo em cada metro de chapa.</summary>
    public decimal FatorE { get; init; } = 1.28m;
    public decimal FatorB { get; init; } = 1.33m;
    public decimal FatorC { get; init; } = 1.43m;
    /// <summary>Papel a mais para cobrir acerto, defeito e refugo.</summary>
    public decimal PerdaPapelPct { get; init; } = 5;
    public TimeOnly ProducaoInicio { get; init; } = new(7, 0);
    public decimal ProducaoHoras { get; init; } = 8;
    public DiasSemana ProducaoDias { get; init; } = DiasSemana.SEGUNDA | DiasSemana.TERCA | DiasSemana.QUARTA | DiasSemana.QUINTA | DiasSemana.SEXTA;

    internal FatoresOnda Fatores => new(FatorE, FatorB, FatorC);
    internal Expediente Expediente => new(ProducaoInicio, ProducaoHoras, ProducaoDias);
}

/// <summary>Preço de tabela do papelão, por metro quadrado.</summary>
public sealed record PrecoOnda(TipoOnda Onda, decimal? PrecoM2);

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
        RuleFor(c => c.Dados.IpiPct).InclusiveBetween(0, 100).WithName("IPI (%)");
        RuleFor(c => c.Dados.VelocidadeMedia).InclusiveBetween(10, 110).WithName("Velocidade média (km/h)");
        RuleFor(c => c.Dados.MinutosParada).InclusiveBetween(0, 480).WithName("Minutos por parada");
        RuleFor(c => c.Dados.MinutosCemFardos).InclusiveBetween(0, 600).WithName("Minutos para descarregar 100 fardos");
        RuleFor(c => c.Dados.JornadaHoras).InclusiveBetween(1, 240).WithName("Duração máxima da viagem (horas)");
        RuleFor(c => c.Dados.SaidaAte).GreaterThanOrEqualTo(c => c.Dados.SaidaDe).WithMessage("A última saída não pode ser antes da primeira.");
        RuleFor(c => c.Dados.EnderecoSistema).MaximumLength(200).Must(e => Uri.TryCreate(e, UriKind.Absolute, out var u) && u.Scheme is "http" or "https").When(c => !string.IsNullOrWhiteSpace(c.Dados.EnderecoSistema)).WithMessage("O endereço do sistema começa com http:// ou https://.");
        RuleFor(c => c.Dados.FatorE).InclusiveBetween(1, 2).WithName("Ondulação da onda E");
        RuleFor(c => c.Dados.FatorB).InclusiveBetween(1, 2).WithName("Ondulação da onda B");
        RuleFor(c => c.Dados.FatorC).InclusiveBetween(1, 2).WithName("Ondulação da onda C");
        RuleFor(c => c.Dados.PerdaPapelPct).InclusiveBetween(0, 50).WithName("Perda prevista (%)");
        RuleFor(c => c.Dados.ProducaoHoras).InclusiveBetween(1, 24).WithName("Horas de produção por dia");
        RuleFor(c => c.Dados.ProducaoDias).Must(d => d is > DiasSemana.NENHUM and <= DiasSemana.TODOS).WithMessage("Marque ao menos um dia de produção.");
        RuleForEach(c => c.Dados.Precos).ChildRules(p => { p.RuleFor(x => x.Onda).IsInEnum(); p.RuleFor(x => x.PrecoM2).GreaterThan(0).LessThanOrEqualTo(99_999).WithName("Preço por m²"); });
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
        await parametros.SalvarAsync(novo with { EnderecoSistema = novo.EnderecoSistema?.Trim().TrimEnd('/') }, ct);
        return Nada.Valor;
    }
}
