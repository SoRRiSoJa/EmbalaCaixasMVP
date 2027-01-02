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
    /// <summary>Parado por qualidade, sem contar o que já estava reservado.</summary>
    public int Bloqueado { get; init; }
    public int Lotes { get; init; }
    public DateOnly? MaisAntigo { get; init; }
    public int Minimo { get; init; }
    public int Livre => Saldo - Reservado - Bloqueado;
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
    public string? Endereco { get; init; }
    /// <summary>Por que está bloqueado. Nulo quando pode ser usado.</summary>
    public string? Bloqueio { get; init; }
}

/// <summary>Um bloqueio por qualidade, aberto ou já resolvido.</summary>
public sealed record BloqueioDto
{
    public string Motivo { get; init; } = "";
    public string BloqueadoPor { get; init; } = "";
    public DateTime BloqueadoEm { get; init; }
    public string? Liberacao { get; init; }
    public string? LiberadoPor { get; init; }
    public DateTime? LiberadoEm { get; init; }
}

/// <summary>Pedido com fardos deste lote que ainda estão no galpão.</summary>
public sealed record PedidoDoLote
{
    public long PedidoId { get; init; }
    public string Cliente { get; init; } = "";
    public StatusPedido Status { get; init; }
    public int Fardos { get; init; }
}

public sealed record LoteDetalhe(LoteDto Lote, IReadOnlyList<PedidoDoLote> Pedidos, IReadOnlyList<MovimentoDto> Movimentos, IReadOnlyList<BloqueioDto> Bloqueios);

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
    Task<Pagina<MovimentoDto>> MovimentosAsync(long? caixaId, long? loteId, Paginacao pagina, CancellationToken ct);
    Task<LoteDto?> LoteAsync(long id, CancellationToken ct);
    Task<IReadOnlyList<PedidoDoLote>> PedidosDoLoteAsync(long id, CancellationToken ct);
    Task<bool> EnderecarAsync(long id, string? endereco, CancellationToken ct);
    Task<bool> LoteExisteAsync(long caixaId, string numero, CancellationToken ct);
    Task<long> InserirLoteAsync(RegistrarLote lote, CancellationToken ct);
    /// <summary>Lotes com saldo das caixas pedidas, travados em ordem de id.</summary>
    Task<IReadOnlyList<Lote>> TravarPorCaixaAsync(IReadOnlyCollection<long> caixas, CancellationToken ct);
    Task<IReadOnlyList<Lote>> TravarAsync(IReadOnlyCollection<long> lotes, CancellationToken ct);
    Task GravarAsync(IReadOnlyCollection<Lote> lotes, CancellationToken ct);
    Task MovimentarAsync(IReadOnlyCollection<NovoMovimento> movimentos, CancellationToken ct);
}

/// <summary>Lote ou bobina: o que pode ser bloqueado.</summary>
public readonly record struct ItemEstoque(long? LoteId, long? BobinaId)
{
    public static ItemEstoque Lote(long id) => new(id, null);
    public static ItemEstoque Bobina(long id) => new(null, id);
}

/// <summary>Histórico dos bloqueios. Se o item está bloqueado agora, quem diz é o próprio item.</summary>
public interface IBloqueioRepository
{
    Task<IReadOnlyList<BloqueioDto>> ListarAsync(ItemEstoque item, CancellationToken ct);
    Task AbrirAsync(ItemEstoque item, string motivo, long usuarioId, CancellationToken ct);
    Task EncerrarAsync(ItemEstoque item, string liberacao, long usuarioId, CancellationToken ct);
}

public sealed record ListarSaldos(string? Busca) : IQuery<IReadOnlyList<SaldoCaixa>>;
public sealed record ListarLotes(long? CaixaId, string? Busca, bool Zerados, Paginacao Paginacao) : IQuery<Pagina<LoteDto>>;
public sealed record ListarMovimentos(long? CaixaId, Paginacao Paginacao) : IQuery<Pagina<MovimentoDto>>;
/// <summary>Entrada da produção no estoque.</summary>
public sealed record RegistrarLote(long CaixaId, string Numero, DateOnly FabricadoEm, int Fardos, string? Observacao, string? Endereco = null) : ICommand<long>;
/// <summary>Acerta o saldo de um lote depois da contagem.</summary>
public sealed record AjustarLote(long LoteId, int NovoSaldo, string Motivo) : ICommand<Nada>;
public sealed record ObterLote(long Id) : IQuery<LoteDetalhe>;
public sealed record EnderecarLote(long LoteId, string? Endereco) : ICommand<Nada>;
/// <summary>Para o lote por qualidade. O que estava separado para a fila de produção vai para outros lotes.</summary>
public sealed record BloquearLote(long LoteId, string Motivo) : ICommand<Nada>;
/// <summary>Devolve o lote ao uso, com a decisão tomada.</summary>
public sealed record LiberarLote(long LoteId, string Decisao) : ICommand<Nada>;

public sealed class RegistrarLoteValidator : AbstractValidator<RegistrarLote>
{
    public RegistrarLoteValidator(IRelogio relogio)
    {
        RuleFor(c => c.CaixaId).GreaterThan(0).WithMessage("Escolha a caixa.");
        RuleFor(c => c.Numero).NotEmpty().MaximumLength(30).WithName("Número do lote");
        RuleFor(c => c.FabricadoEm).GreaterThan(new DateOnly(2000, 1, 1)).WithMessage("Informe a data de fabricação.").Must(d => d <= relogio.Hoje).WithMessage("A data de fabricação está no futuro.");
        RuleFor(c => c.Fardos).InclusiveBetween(1, 100_000).WithName("Fardos");
        RuleFor(c => c.Observacao).MaximumLength(200).WithName("Observação");
        RuleFor(c => c.Endereco).MaximumLength(EnderecoGalpao.Tamanho).WithName("Endereço no galpão");
    }
}

public sealed class EnderecarLoteValidator : AbstractValidator<EnderecarLote>
{
    public EnderecarLoteValidator() => RuleFor(c => c.Endereco).MaximumLength(EnderecoGalpao.Tamanho).WithName("Endereço no galpão");
}

public sealed class BloquearLoteValidator : AbstractValidator<BloquearLote>
{
    public BloquearLoteValidator() => RuleFor(c => c.Motivo).NotEmpty().MaximumLength(200).WithName("Motivo do bloqueio");
}

public sealed class LiberarLoteValidator : AbstractValidator<LiberarLote>
{
    public LiberarLoteValidator() => RuleFor(c => c.Decisao).NotEmpty().MaximumLength(200).WithName("O que foi decidido");
}

public sealed class AjustarLoteValidator : AbstractValidator<AjustarLote>
{
    public AjustarLoteValidator()
    {
        RuleFor(c => c.NovoSaldo).InclusiveBetween(0, 100_000).WithName("Saldo contado");
        RuleFor(c => c.Motivo).NotEmpty().MaximumLength(200).WithName("Motivo");
    }
}

public sealed class EstoqueHandler(IEstoqueRepository estoque, IBloqueioRepository bloqueios, FilaServico fila, IUsuarioAtual usuario) :
    IRequestHandler<ListarSaldos, Resultado<IReadOnlyList<SaldoCaixa>>>, IRequestHandler<ListarLotes, Resultado<Pagina<LoteDto>>>, IRequestHandler<ListarMovimentos, Resultado<Pagina<MovimentoDto>>>,
    IRequestHandler<RegistrarLote, Resultado<long>>, IRequestHandler<AjustarLote, Resultado<Nada>>, IRequestHandler<ObterLote, Resultado<LoteDetalhe>>,
    IRequestHandler<EnderecarLote, Resultado<Nada>>, IRequestHandler<BloquearLote, Resultado<Nada>>, IRequestHandler<LiberarLote, Resultado<Nada>>
{
    public async Task<Resultado<IReadOnlyList<SaldoCaixa>>> Handle(ListarSaldos q, CancellationToken ct) => Resultado.De(await estoque.SaldosAsync(q.Busca, ct));
    public async Task<Resultado<Pagina<LoteDto>>> Handle(ListarLotes q, CancellationToken ct) => await estoque.LotesAsync(q.CaixaId, q.Busca, q.Zerados, q.Paginacao, ct);
    public async Task<Resultado<Pagina<MovimentoDto>>> Handle(ListarMovimentos q, CancellationToken ct) => await estoque.MovimentosAsync(q.CaixaId, null, q.Paginacao, ct);

    public async Task<Resultado<LoteDetalhe>> Handle(ObterLote q, CancellationToken ct) => await estoque.LoteAsync(q.Id, ct) is { } lote
        ? new LoteDetalhe(lote, await estoque.PedidosDoLoteAsync(q.Id, ct), (await estoque.MovimentosAsync(null, q.Id, new(1, 100), ct)).Itens, await bloqueios.ListarAsync(ItemEstoque.Lote(q.Id), ct))
        : Erro.NaoEncontrado("Lote");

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

    public async Task<Resultado<Nada>> Handle(EnderecarLote c, CancellationToken ct) =>
        await estoque.EnderecarAsync(c.LoteId, EnderecoGalpao.Normalizar(c.Endereco), ct) ? Nada.Valor : Erro.NaoEncontrado("Lote");

    public async Task<Resultado<Nada>> Handle(BloquearLote c, CancellationToken ct)
    {
        await fila.TravarAsync(ct);
        if (await estoque.TravarAsync([c.LoteId], ct) is not [var lote]) return Erro.NaoEncontrado("Lote");
        if (lote.Bloquear() is { Sucesso: false } recusa) return recusa;
        await estoque.GravarAsync([lote], ct);
        await bloqueios.AbrirAsync(ItemEstoque.Lote(lote.Id), c.Motivo.Trim(), usuario.Id, ct);
        // A fila troca os fardos deste lote pelos de outros. Pedido confirmado mantém os seus e não sai até a decisão.
        await fila.AtenderAsync([lote.CaixaId], ct);
        return Nada.Valor;
    }

    public async Task<Resultado<Nada>> Handle(LiberarLote c, CancellationToken ct)
    {
        await fila.TravarAsync(ct);
        if (await estoque.TravarAsync([c.LoteId], ct) is not [var lote]) return Erro.NaoEncontrado("Lote");
        if (lote.Desbloquear() is { Sucesso: false } recusa) return recusa;
        await estoque.GravarAsync([lote], ct);
        await bloqueios.EncerrarAsync(ItemEstoque.Lote(lote.Id), c.Decisao.Trim(), usuario.Id, ct);
        await fila.AtenderAsync([lote.CaixaId], ct);
        return Nada.Valor;
    }
}
