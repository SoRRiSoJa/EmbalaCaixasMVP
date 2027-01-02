using EmbalaCaixasMVP.Application.Pedidos;

namespace EmbalaCaixasMVP.Application.Painel;

public sealed record PainelNumeros
{
    public int Rascunhos { get; init; }
    public int NaFila { get; init; }
    public int Confirmados { get; init; }
    public int Expedidos { get; init; }
    /// <summary>Confirmados com a data de entrega vencida.</summary>
    public int Atrasados { get; init; }
    public int FardosNoGalpao { get; init; }
    public int FardosReservados { get; init; }
    /// <summary>Parados por qualidade, sem contar os reservados.</summary>
    public int FardosBloqueados { get; init; }
    /// <summary>Produtos e papéis com menos do que o mínimo.</summary>
    public int AbaixoDoMinimo { get; init; }
    public int VeiculosDisponiveis { get; init; }
    public int VeiculosEmViagem { get; init; }
    public int VeiculosEmManutencao { get; init; }
    /// <summary>Ocupação média do volume nas cargas expedidas em 30 dias. Nula quando não houve expedição.</summary>
    public decimal? OcupacaoMedia { get; init; }
    public int Expedidos30Dias { get; init; }
    public int ViagensPlanejadas { get; init; }
    public int ViagensEmRota { get; init; }
}

public sealed record PainelDto(PainelNumeros Numeros, IReadOnlyList<PedidoResumo> AExpedir, IReadOnlyList<PedidoResumo> EmViagem);

public interface IPainelRepository
{
    Task<PainelNumeros> NumerosAsync(DateOnly hoje, CancellationToken ct);
}

public sealed record ObterPainel : IQuery<PainelDto>;

public sealed class ObterPainelHandler(IPainelRepository painel, IPedidoRepository pedidos, IRelogio relogio) : IRequestHandler<ObterPainel, Resultado<PainelDto>>
{
    public async Task<Resultado<PainelDto>> Handle(ObterPainel q, CancellationToken ct) => new PainelDto(await painel.NumerosAsync(relogio.Hoje, ct),
        (await pedidos.ListarAsync(null, StatusPedido.CONFIRMADO, new(1, 20), ct)).Itens, (await pedidos.ListarAsync(null, StatusPedido.EXPEDIDO, new(1, 20), ct)).Itens);
}
