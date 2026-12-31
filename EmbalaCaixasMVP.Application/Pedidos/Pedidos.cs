using EmbalaCaixasMVP.Application.Cadastros;
using EmbalaCaixasMVP.Application.Estoque;
using EmbalaCaixasMVP.Domain.Estoque;
using EmbalaCaixasMVP.Domain.Pedidos;

namespace EmbalaCaixasMVP.Application.Pedidos;

public sealed record PedidoResumo
{
    public long Id { get; init; }
    public string Cliente { get; init; } = "";
    public string Cidade { get; init; } = "";
    public string Uf { get; init; } = "";
    public StatusPedido Status { get; init; }
    public DateOnly? EntregarAte { get; init; }
    public DateTime CriadoEm { get; init; }
    public int Fardos { get; init; }
    /// <summary>Volume dos fardos, em m³.</summary>
    public decimal VolumeM3 { get; init; }
    public decimal PesoKg { get; init; }
    public bool TemCarga { get; init; }
    public int FardosFora { get; init; }
    public string? Veiculos { get; init; }
    public string? AvisoCarga { get; init; }
}

public sealed record PedidoItemDto
{
    public long CaixaId { get; init; }
    public string Codigo { get; init; } = "";
    public string Descricao { get; init; } = "";
    public int CaixasPorFardo { get; init; }
    public int Fardos { get; init; }
    public decimal VolumeM3 { get; init; }
    public decimal PesoKg { get; init; }
    /// <summary>Fardos livres no estoque, sem contar o que já está reservado.</summary>
    public int Livre { get; init; }
}

public sealed record PedidoLoteDto
{
    public long LoteId { get; init; }
    public string Numero { get; init; } = "";
    public string Codigo { get; init; } = "";
    public DateOnly FabricadoEm { get; init; }
    public int Fardos { get; init; }
}

public sealed record PedidoDto
{
    public long Id { get; init; }
    public long ClienteId { get; init; }
    public string Cliente { get; init; } = "";
    public string? Endereco { get; init; }
    public decimal? DistanciaKm { get; init; }
    public StatusPedido Status { get; init; }
    public DateOnly? EntregarAte { get; init; }
    public string? Observacao { get; init; }
    public string? AvisoCarga { get; init; }
    public bool TemCarga { get; init; }
    public DateTime CriadoEm { get; init; }
    public DateTime? ConfirmadoEm { get; init; }
    public DateTime? ExpedidoEm { get; init; }
    public DateTime? EntregueEm { get; init; }
    public DateTime? CanceladoEm { get; init; }
    public IReadOnlyList<PedidoItemDto> Itens { get; init; } = [];
    public IReadOnlyList<PedidoLoteDto> Lotes { get; init; } = [];
}

public sealed record ItemPedido(long CaixaId, int Fardos);

public interface IPedidoRepository
{
    Task<Pagina<PedidoResumo>> ListarAsync(string? busca, StatusPedido? status, Paginacao pagina, CancellationToken ct);
    Task<PedidoDto?> ObterAsync(long id, CancellationToken ct);
    Task<Pedido?> TravarAsync(long id, CancellationToken ct);
    Task<IReadOnlyList<(long CaixaId, string Codigo, int Fardos)>> ItensAsync(long id, CancellationToken ct);
    Task<IReadOnlyList<Separacao>> SeparacoesAsync(long id, CancellationToken ct);
    Task<long> InserirAsync(SalvarPedido pedido, long usuarioId, CancellationToken ct);
    Task AtualizarAsync(long id, SalvarPedido pedido, CancellationToken ct);
    Task GravarStatusAsync(Pedido pedido, CancellationToken ct);
    Task GravarSeparacoesAsync(long id, IReadOnlyCollection<Separacao> separacoes, CancellationToken ct);
    /// <summary>Fardos que ficaram fora da carga. Nulo quando não há carga.</summary>
    Task<int?> FardosForaAsync(long id, CancellationToken ct);
    Task AvisarCargaAsync(long id, string? aviso, CancellationToken ct);
}

public sealed record PedidoConfirmado(long PedidoId) : IEvento;

public sealed record ListarPedidos(string? Busca, StatusPedido? Status, Paginacao Paginacao) : IQuery<Pagina<PedidoResumo>>;
public sealed record ObterPedido(long Id) : IQuery<PedidoDto>;

/// <summary>Cria (Id nulo) ou altera um rascunho.</summary>
public sealed record SalvarPedido(long? Id, long ClienteId, DateOnly? EntregarAte, string? Observacao, IReadOnlyList<ItemPedido> Itens, Guid? ChaveIdempotencia = null) : ICommand<long>, IIdempotente;
public sealed record ConfirmarPedido(long Id) : ICommand<Nada>;
public sealed record ExpedirPedido(long Id) : ICommand<Nada>;
public sealed record EntregarPedido(long Id) : ICommand<Nada>;
public sealed record CancelarPedido(long Id) : ICommand<Nada>;

public sealed class SalvarPedidoValidator : AbstractValidator<SalvarPedido>
{
    public SalvarPedidoValidator()
    {
        RuleFor(c => c.ClienteId).GreaterThan(0).WithMessage("Escolha o cliente.");
        RuleFor(c => c.Observacao).MaximumLength(500).WithName("Observação");
        RuleFor(c => c.Itens).NotEmpty().WithMessage("Inclua ao menos uma caixa no pedido.")
            .Must(i => i.Select(x => x.CaixaId).Distinct().Count() == i.Count).WithMessage("A mesma caixa aparece mais de uma vez.").When(c => c.Itens is not null);
        RuleForEach(c => c.Itens).ChildRules(i => i.RuleFor(x => x.Fardos).InclusiveBetween(1, 5000).WithName("Fardos"));
    }
}

public sealed class PedidosHandler(IPedidoRepository pedidos, IEstoqueRepository estoque, IVeiculoRepository veiculos, IClienteRepository clientes, IOutbox outbox, IUsuarioAtual usuario) :
    IRequestHandler<ListarPedidos, Resultado<Pagina<PedidoResumo>>>, IRequestHandler<ObterPedido, Resultado<PedidoDto>>, IRequestHandler<SalvarPedido, Resultado<long>>,
    IRequestHandler<ConfirmarPedido, Resultado<Nada>>, IRequestHandler<ExpedirPedido, Resultado<Nada>>, IRequestHandler<EntregarPedido, Resultado<Nada>>, IRequestHandler<CancelarPedido, Resultado<Nada>>
{
    public async Task<Resultado<Pagina<PedidoResumo>>> Handle(ListarPedidos q, CancellationToken ct) => await pedidos.ListarAsync(q.Busca, q.Status, q.Paginacao, ct);

    public async Task<Resultado<PedidoDto>> Handle(ObterPedido q, CancellationToken ct) => await pedidos.ObterAsync(q.Id, ct) is { } p ? p : Erro.NaoEncontrado("Pedido");

    public async Task<Resultado<long>> Handle(SalvarPedido c, CancellationToken ct)
    {
        if (await clientes.ObterAsync(c.ClienteId, ct) is not { } cliente) return Erro.NaoEncontrado("Cliente");
        if (!cliente.Dados.Ativo) return Erro.Regra("cliente_inativo", "Este cliente está inativo.");
        if (c.Id is not { } id) return await pedidos.InserirAsync(c, usuario.Id, ct);
        if (await pedidos.TravarAsync(id, ct) is not { } pedido) return Erro.NaoEncontrado("Pedido");
        if (pedido.PodeEditar() is { Sucesso: false } recusa) return recusa.Erro!;
        await pedidos.AtualizarAsync(id, c, ct);
        return id;
    }

    public async Task<Resultado<Nada>> Handle(ConfirmarPedido c, CancellationToken ct)
    {
        if (await pedidos.TravarAsync(c.Id, ct) is not { } pedido) return Erro.NaoEncontrado("Pedido");
        if (pedido.Confirmar() is { Sucesso: false } recusa) return recusa;

        var itens = await pedidos.ItensAsync(c.Id, ct);
        var lotes = await estoque.TravarPorCaixaAsync([.. itens.Select(i => i.CaixaId)], ct);
        var separacao = Separador.Separar(lotes, itens);
        if (!separacao.Sucesso) return separacao.Erro!;

        await estoque.GravarAsync([.. lotes], ct);
        await pedidos.GravarSeparacoesAsync(c.Id, [.. separacao.Valor], ct);
        await pedidos.GravarStatusAsync(pedido, ct);
        // A carga é calculada em seguida, fora desta requisição.
        await outbox.PublicarAsync(new PedidoConfirmado(c.Id), ct);
        return Nada.Valor;
    }

    public async Task<Resultado<Nada>> Handle(ExpedirPedido c, CancellationToken ct)
    {
        if (await pedidos.TravarAsync(c.Id, ct) is not { } pedido) return Erro.NaoEncontrado("Pedido");
        if (pedido.Expedir(await pedidos.FardosForaAsync(c.Id, ct)) is { Sucesso: false } recusa) return recusa;

        var frota = await veiculos.TravarDaCargaAsync(c.Id, ct);
        var presos = frota.Where(v => !v.Ativo || v.Situacao != SituacaoVeiculo.DISPONIVEL).Select(v => v.Placa).ToList();
        if (presos.Count > 0) return Erro.Regra("veiculo_indisponivel", $"Veículo indisponível: {string.Join(", ", presos)}. Recalcule a carga com outros veículos.");
        await veiculos.MudarSituacaoAsync([.. frota.Select(v => v.Id)], SituacaoVeiculo.EM_VIAGEM, ct);

        var separacoes = await pedidos.SeparacoesAsync(c.Id, ct);
        var lotes = await estoque.TravarAsync([.. separacoes.Select(s => s.LoteId)], ct);
        var movimentos = new List<NovoMovimento>();
        foreach (var s in separacoes)
        {
            var lote = lotes.Single(l => l.Id == s.LoteId);
            lote.Expedir(s.Quantidade);
            movimentos.Add(new(lote.Id, TipoMovimento.EXPEDICAO, -s.Quantidade, lote.Saldo, c.Id, null, usuario.Id));
        }
        await estoque.GravarAsync([.. lotes], ct);
        await estoque.MovimentarAsync(movimentos, ct);
        await pedidos.GravarStatusAsync(pedido, ct);
        return Nada.Valor;
    }

    public async Task<Resultado<Nada>> Handle(EntregarPedido c, CancellationToken ct)
    {
        if (await pedidos.TravarAsync(c.Id, ct) is not { } pedido) return Erro.NaoEncontrado("Pedido");
        if (pedido.Entregar() is { Sucesso: false } recusa) return recusa;
        var frota = await veiculos.TravarDaCargaAsync(c.Id, ct);
        // Quem foi para a oficina no meio da viagem continua lá.
        await veiculos.MudarSituacaoAsync([.. frota.Where(v => v.Situacao == SituacaoVeiculo.EM_VIAGEM).Select(v => v.Id)], SituacaoVeiculo.DISPONIVEL, ct);
        await pedidos.GravarStatusAsync(pedido, ct);
        return Nada.Valor;
    }

    public async Task<Resultado<Nada>> Handle(CancelarPedido c, CancellationToken ct)
    {
        if (await pedidos.TravarAsync(c.Id, ct) is not { } pedido) return Erro.NaoEncontrado("Pedido");
        if (pedido.Cancelar() is { Sucesso: false } recusa) return recusa;
        var separacoes = await pedidos.SeparacoesAsync(c.Id, ct);
        var lotes = await estoque.TravarAsync([.. separacoes.Select(s => s.LoteId)], ct);
        foreach (var s in separacoes) lotes.Single(l => l.Id == s.LoteId).Liberar(s.Quantidade);
        await estoque.GravarAsync([.. lotes], ct);
        await pedidos.GravarSeparacoesAsync(c.Id, [], ct);
        await pedidos.GravarStatusAsync(pedido, ct);
        return Nada.Valor;
    }
}
