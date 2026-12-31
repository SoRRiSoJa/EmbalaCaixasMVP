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
    public SituacaoVeiculo Situacao { get; init; }
    public bool Ativo { get; init; } = true;
    /// <summary>Pedido confirmado que já conta com este veículo.</summary>
    public long? PedidoId { get; init; }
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
