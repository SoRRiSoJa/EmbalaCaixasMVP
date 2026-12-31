namespace EmbalaCaixasMVP.Application.Cadastros;

/// <summary>Medidas internas da carroceria, em milímetros.</summary>
public sealed record VeiculoDto
{
    public long Id { get; init; }
    public string Placa { get; init; } = "";
    public string Descricao { get; init; } = "";
    public TipoVeiculo Tipo { get; init; }
    public int Comprimento { get; init; }
    public int Largura { get; init; }
    public int Altura { get; init; }
    /// <summary>Vão da porta. Nulo quando é igual ao da carroceria.</summary>
    public int? PortaLargura { get; init; }
    public int? PortaAltura { get; init; }
    public int CapacidadeKg { get; init; }
    public decimal CustoSaida { get; init; }
    public decimal CustoKm { get; init; }
    /// <summary>Motorista e veículo parados ou rodando.</summary>
    public decimal CustoHora { get; init; }
    /// <summary>Posição do eixo dianteiro, ou do pino-rei, em mm a partir da parede da frente do baú. Antes dela, é negativa.</summary>
    public int? EixoDianteiro { get; init; }
    /// <summary>Centro do eixo ou conjunto traseiro, em mm a partir da parede da frente do baú.</summary>
    public int? EixoTraseiro { get; init; }
    public int? TaraDianteiraKg { get; init; }
    public int? TaraTraseiraKg { get; init; }
    public int? LimiteDianteiroKg { get; init; }
    public int? LimiteTraseiroKg { get; init; }
    public SituacaoVeiculo Situacao { get; init; }
    public bool Ativo { get; init; } = true;
    /// <summary>Pedido confirmado que já conta com este veículo.</summary>
    public long? PedidoId { get; init; }
    /// <summary>Viagem planejada ou em rota deste veículo.</summary>
    public long? ViagemId { get; init; }
    public bool TemEixos => EixoTraseiro is not null;
    public decimal VolumeM3 => Math.Round(Comprimento / 1000m * Largura / 1000m * Altura / 1000m, 1);
}

public interface IVeiculoRepository
{
    Task<IReadOnlyList<VeiculoDto>> ListarAsync(bool inativos, CancellationToken ct);
    Task<VeiculoDto?> ObterAsync(long id, CancellationToken ct);
    Task<bool> PlacaEmUsoAsync(string placa, long? excetoId, CancellationToken ct);
    Task<long> InserirAsync(VeiculoDto veiculo, CancellationToken ct);
    Task<bool> AtualizarAsync(VeiculoDto veiculo, CancellationToken ct);
    /// <summary>Trava os veículos da carga e devolve a situação de cada um.</summary>
    Task<IReadOnlyList<VeiculoDto>> TravarDaCargaAsync(long pedidoId, CancellationToken ct);
    Task<VeiculoDto?> TravarAsync(long id, CancellationToken ct);
    Task MudarSituacaoAsync(IReadOnlyCollection<long> ids, SituacaoVeiculo situacao, CancellationToken ct);
}

public sealed record ListarVeiculos(bool Inativos) : IQuery<IReadOnlyList<VeiculoDto>>;
public sealed record ObterVeiculo(long Id) : IQuery<VeiculoDto>;
public sealed record SalvarVeiculo(VeiculoDto Veiculo) : ICommand<long>;

public sealed class SalvarVeiculoValidator : AbstractValidator<SalvarVeiculo>
{
    public SalvarVeiculoValidator()
    {
        RuleFor(c => c.Veiculo.Placa).Matches("^[A-Za-z]{3}-?[0-9][A-Za-z0-9][0-9]{2}$").WithMessage("Informe a placa no formato ABC1D23 ou ABC-1234.");
        RuleFor(c => c.Veiculo.Descricao).NotEmpty().MaximumLength(80).WithName("Descrição");
        RuleFor(c => c.Veiculo.Tipo).IsInEnum().WithName("Tipo");
        RuleFor(c => c.Veiculo.Situacao).IsInEnum().WithName("Situação");
        RuleFor(c => c.Veiculo.Comprimento).InclusiveBetween(500, 20000).WithName("Comprimento (mm)");
        RuleFor(c => c.Veiculo.Largura).InclusiveBetween(500, 3500).WithName("Largura (mm)");
        RuleFor(c => c.Veiculo.Altura).InclusiveBetween(500, 4000).WithName("Altura (mm)");
        RuleFor(c => c.Veiculo.PortaLargura).GreaterThanOrEqualTo(300).LessThanOrEqualTo(c => c.Veiculo.Largura).WithName("Largura da porta (mm)");
        RuleFor(c => c.Veiculo.PortaAltura).GreaterThanOrEqualTo(300).LessThanOrEqualTo(c => c.Veiculo.Altura).WithName("Altura da porta (mm)");
        RuleFor(c => c.Veiculo.CapacidadeKg).InclusiveBetween(100, 80000).WithName("Capacidade (kg)");
        RuleFor(c => c.Veiculo.CustoSaida).InclusiveBetween(0, 99999).WithName("Custo de saída");
        RuleFor(c => c.Veiculo.CustoKm).InclusiveBetween(0, 9999).WithName("Custo por km");
        RuleFor(c => c.Veiculo.CustoHora).InclusiveBetween(0, 9999).WithName("Custo por hora");
        RuleFor(c => c.Veiculo).Must(v => new[] { v.EixoDianteiro, v.EixoTraseiro, v.TaraDianteiraKg, v.TaraTraseiraKg, v.LimiteDianteiroKg, v.LimiteTraseiroKg }.Count(x => x is not null) is 0 or 6)
            .WithName("Eixos").WithMessage("Para conferir o peso por eixo, preencha os seis campos dos eixos. Para não conferir, deixe todos vazios.");
        When(c => c.Veiculo.TemEixos && c.Veiculo.EixoDianteiro is not null, () =>
        {
            RuleFor(c => c.Veiculo.EixoDianteiro).InclusiveBetween(-6000, 20000).WithName("Posição do eixo dianteiro (mm)");
            RuleFor(c => c.Veiculo.EixoTraseiro).InclusiveBetween(-6000, 20000).GreaterThan(c => c.Veiculo.EixoDianteiro).WithMessage("O eixo traseiro fica atrás do dianteiro.");
            RuleFor(c => c.Veiculo.TaraDianteiraKg).InclusiveBetween(0, 40000).WithName("Tara no eixo dianteiro (kg)");
            RuleFor(c => c.Veiculo.TaraTraseiraKg).InclusiveBetween(0, 40000).WithName("Tara no eixo traseiro (kg)");
            RuleFor(c => c.Veiculo.LimiteDianteiroKg).LessThanOrEqualTo(60000).GreaterThan(c => c.Veiculo.TaraDianteiraKg).WithMessage("O limite do eixo dianteiro precisa ser maior que a tara.");
            RuleFor(c => c.Veiculo.LimiteTraseiroKg).LessThanOrEqualTo(60000).GreaterThan(c => c.Veiculo.TaraTraseiraKg).WithMessage("O limite do eixo traseiro precisa ser maior que a tara.");
        });
    }
}

public sealed class VeiculosHandler(IVeiculoRepository veiculos) :
    IRequestHandler<ListarVeiculos, Resultado<IReadOnlyList<VeiculoDto>>>, IRequestHandler<ObterVeiculo, Resultado<VeiculoDto>>, IRequestHandler<SalvarVeiculo, Resultado<long>>
{
    public async Task<Resultado<IReadOnlyList<VeiculoDto>>> Handle(ListarVeiculos q, CancellationToken ct) => Resultado.De(await veiculos.ListarAsync(q.Inativos, ct));

    public async Task<Resultado<VeiculoDto>> Handle(ObterVeiculo q, CancellationToken ct) => await veiculos.ObterAsync(q.Id, ct) is { } v ? v : Erro.NaoEncontrado("Veículo");

    public async Task<Resultado<long>> Handle(SalvarVeiculo c, CancellationToken ct)
    {
        var v = c.Veiculo with { Placa = c.Veiculo.Placa.Replace("-", "").ToUpperInvariant(), Descricao = c.Veiculo.Descricao.Trim() };
        if (await veiculos.PlacaEmUsoAsync(v.Placa, v.Id == 0 ? null : v.Id, ct)) return Erro.Conflito("placa_em_uso", "Já existe um veículo com esta placa.");
        if (v.Id == 0) return await veiculos.InserirAsync(v, ct);
        return await veiculos.AtualizarAsync(v, ct) ? v.Id : Erro.NaoEncontrado("Veículo");
    }
}
