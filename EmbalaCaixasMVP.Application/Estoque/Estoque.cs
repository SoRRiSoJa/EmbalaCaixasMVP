using EmbalaCaixasMVP.Application.Producao;
using EmbalaCaixasMVP.Domain.Estoque;

namespace EmbalaCaixasMVP.Application.Estoque;

public sealed record SaldoCaixa
{
    public long CaixaId { get; init; }
    public string Codigo { get; init; } = "";
    public string Descricao { get; init; } = "";
    public int CaixasPorFardo { get; init; }
    public int Saldo { get; init; }
    public int Reservado { get; init; }
    public int Lotes { get; init; }
    public DateOnly? MaisAntigo { get; init; }
    public int Livre => Saldo - Reservado;
}

public sealed record LoteDto
{
    public long Id { get; init; }
    public long CaixaId { get; init; }
    public string Codigo { get; init; } = "";
    public string Descricao { get; init; } = "";
    public string Numero { get; init; } = "";
    public DateOnly FabricadoEm { get; init; }
    public int Produzido { get; init; }
    public int Saldo { get; init; }
    public int Reservado { get; init; }
    public string? Observacao { get; init; }
}

public sealed record MovimentoDto
{
    public long Id { get; init; }
    public DateTime OcorridoEm { get; init; }
    public TipoMovimento Tipo { get; init; }
    public string Codigo { get; init; } = "";
    public string Lote { get; init; } = "";
    public int Fardos { get; init; }
    public int Saldo { get; init; }
    public long? PedidoId { get; init; }
    public string? Motivo { get; init; }
    public string Usuario { get; init; } = "";
}

public sealed record NovoMovimento(long LoteId, TipoMovimento Tipo, int Fardos, int Saldo, long? PedidoId, string? Motivo, long UsuarioId);

public interface IEstoqueRepository
{
    Task<IReadOnlyList<SaldoCaixa>> SaldosAsync(string? busca, CancellationToken ct);
    Task<Pagina<LoteDto>> LotesAsync(long? caixaId, string? busca, bool zerados, Paginacao pagina, CancellationToken ct);
    Task<Pagina<MovimentoDto>> MovimentosAsync(long? caixaId, Paginacao pagina, CancellationToken ct);
    Task<bool> LoteExisteAsync(long caixaId, string numero, CancellationToken ct);
    Task<long> InserirLoteAsync(RegistrarLote lote, CancellationToken ct);
    /// <summary>Lotes com saldo das caixas pedidas, travados em ordem de id.</summary>
    Task<IReadOnlyList<Lote>> TravarPorCaixaAsync(IReadOnlyCollection<long> caixas, CancellationToken ct);
    Task<IReadOnlyList<Lote>> TravarAsync(IReadOnlyCollection<long> lotes, CancellationToken ct);
    Task GravarAsync(IReadOnlyCollection<Lote> lotes, CancellationToken ct);
    Task MovimentarAsync(IReadOnlyCollection<NovoMovimento> movimentos, CancellationToken ct);
}

public sealed record ListarSaldos(string? Busca) : IQuery<IReadOnlyList<SaldoCaixa>>;
public sealed record ListarLotes(long? CaixaId, string? Busca, bool Zerados, Paginacao Paginacao) : IQuery<Pagina<LoteDto>>;
public sealed record ListarMovimentos(long? CaixaId, Paginacao Paginacao) : IQuery<Pagina<MovimentoDto>>;
/// <summary>Entrada da produção no estoque.</summary>
public sealed record RegistrarLote(long CaixaId, string Numero, DateOnly FabricadoEm, int Fardos, string? Observacao) : ICommand<long>;
/// <summary>Acerta o saldo de um lote depois da contagem.</summary>
public sealed record AjustarLote(long LoteId, int NovoSaldo, string Motivo) : ICommand<Nada>;

public sealed class RegistrarLoteValidator : AbstractValidator<RegistrarLote>
{
    public RegistrarLoteValidator(IRelogio relogio)
    {
        RuleFor(c => c.CaixaId).GreaterThan(0).WithMessage("Escolha a caixa.");
        RuleFor(c => c.Numero).NotEmpty().MaximumLength(30).WithName("Número do lote");
        RuleFor(c => c.FabricadoEm).GreaterThan(new DateOnly(2000, 1, 1)).WithMessage("Informe a data de fabricação.").Must(d => d <= relogio.Hoje).WithMessage("A data de fabricação está no futuro.");
        RuleFor(c => c.Fardos).InclusiveBetween(1, 100_000).WithName("Fardos");
        RuleFor(c => c.Observacao).MaximumLength(200).WithName("Observação");
    }
}

public sealed class AjustarLoteValidator : AbstractValidator<AjustarLote>
{
    public AjustarLoteValidator()
    {
        RuleFor(c => c.NovoSaldo).InclusiveBetween(0, 100_000).WithName("Saldo contado");
        RuleFor(c => c.Motivo).NotEmpty().MaximumLength(200).WithName("Motivo");
    }
}

public sealed class EstoqueHandler(IEstoqueRepository estoque, FilaServico fila, IUsuarioAtual usuario) :
    IRequestHandler<ListarSaldos, Resultado<IReadOnlyList<SaldoCaixa>>>, IRequestHandler<ListarLotes, Resultado<Pagina<LoteDto>>>, IRequestHandler<ListarMovimentos, Resultado<Pagina<MovimentoDto>>>,
    IRequestHandler<RegistrarLote, Resultado<long>>, IRequestHandler<AjustarLote, Resultado<Nada>>
{
    public async Task<Resultado<IReadOnlyList<SaldoCaixa>>> Handle(ListarSaldos q, CancellationToken ct) => Resultado.De(await estoque.SaldosAsync(q.Busca, ct));
    public async Task<Resultado<Pagina<LoteDto>>> Handle(ListarLotes q, CancellationToken ct) => await estoque.LotesAsync(q.CaixaId, q.Busca, q.Zerados, q.Paginacao, ct);
    public async Task<Resultado<Pagina<MovimentoDto>>> Handle(ListarMovimentos q, CancellationToken ct) => await estoque.MovimentosAsync(q.CaixaId, q.Paginacao, ct);

    public async Task<Resultado<long>> Handle(RegistrarLote c, CancellationToken ct)
    {
        c = c with { Numero = c.Numero.Trim().ToUpperInvariant() };
        if (await estoque.LoteExisteAsync(c.CaixaId, c.Numero, ct)) return Erro.Conflito("lote_existente", "Este lote já foi registrado para esta caixa.");
        await fila.TravarAsync(ct);
        var id = await estoque.InserirLoteAsync(c, ct);
        await estoque.MovimentarAsync([new(id, TipoMovimento.ENTRADA, c.Fardos, c.Fardos, null, null, usuario.Id)], ct);
        await fila.AtenderAsync([c.CaixaId], ct);
        return id;
    }

    public async Task<Resultado<Nada>> Handle(AjustarLote c, CancellationToken ct)
    {
        await fila.TravarAsync(ct);
        if (await estoque.TravarAsync([c.LoteId], ct) is not [var lote]) return Erro.NaoEncontrado("Lote");
        var diferenca = c.NovoSaldo - lote.Saldo;
        if (diferenca == 0) return Erro.Regra("sem_diferenca", "O saldo informado é igual ao atual.");
        var ajuste = lote.Ajustar(c.NovoSaldo);
        if (!ajuste.Sucesso) return ajuste;
        await estoque.GravarAsync([lote], ct);
        await estoque.MovimentarAsync([new(lote.Id, TipoMovimento.AJUSTE, diferenca, lote.Saldo, null, c.Motivo.Trim(), usuario.Id)], ct);
        if (diferenca > 0) await fila.AtenderAsync([lote.CaixaId], ct);
        return Nada.Valor;
    }
}
