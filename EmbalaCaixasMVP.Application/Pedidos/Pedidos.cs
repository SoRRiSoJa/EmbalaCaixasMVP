using EmbalaCaixasMVP.Application.Cadastros;
using EmbalaCaixasMVP.Application.Estoque;
using EmbalaCaixasMVP.Application.Producao;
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
    public bool Urgente { get; init; }
    /// <summary>Viagem em que o pedido está, com outros ou sozinho.</summary>
    public long? ViagemId { get; init; }
    /// <summary>Total com IPI. Nulo quando falta preço em algum item.</summary>
    public decimal? Total { get; init; }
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
    public decimal? PrecoUnitario { get; init; }
    /// <summary>Fardos já separados para este pedido.</summary>
    public int Reservado { get; init; }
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
    public string? Endereco { get; init; }
    public bool Bloqueado { get; init; }
}

public sealed record PedidoDto : ComRecebimento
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
    public bool Urgente { get; init; }
    public long? ViagemId { get; init; }
    public decimal DescontoPct { get; init; }
    public decimal FreteCobrado { get; init; }
    public decimal IpiPct { get; init; }
    /// <summary>Nulo quando falta preço em algum item.</summary>
    public ValoresPedido? Valores => Preco.Calcular(Itens.Select(i => (i.Fardos * i.CaixasPorFardo, i.PrecoUnitario)), DescontoPct, FreteCobrado, IpiPct);
    public DateTime CriadoEm { get; init; }
    public DateTime? NaFilaEm { get; init; }
    public DateTime? ConfirmadoEm { get; init; }
    public DateTime? ExpedidoEm { get; init; }
    public DateTime? EntregueEm { get; init; }
    public DateTime? CanceladoEm { get; init; }
    public IReadOnlyList<PedidoItemDto> Itens { get; init; } = [];
    public IReadOnlyList<PedidoLoteDto> Lotes { get; init; } = [];
}

/// <param name="PrecoUnitario">Por peça. Nulo usa o preço do produto ou a tabela por m².</param>
public sealed record ItemPedido(long CaixaId, int Fardos, decimal? PrecoUnitario = null);

public interface IPedidoRepository
{
    Task<Pagina<PedidoResumo>> ListarAsync(string? busca, StatusPedido? status, Paginacao pagina, CancellationToken ct);
    Task<PedidoDto?> ObterAsync(long id, CancellationToken ct);
    Task<Pedido?> TravarAsync(long id, CancellationToken ct);
    Task<IReadOnlyList<(long CaixaId, string Codigo, int Fardos)>> ItensAsync(long id, CancellationToken ct);
    Task<IReadOnlyList<Separacao>> SeparacoesAsync(long id, CancellationToken ct);
    Task<long> InserirAsync(SalvarPedido pedido, decimal ipiPct, long usuarioId, CancellationToken ct);
    Task AtualizarAsync(long id, SalvarPedido pedido, decimal ipiPct, CancellationToken ct);
    Task GravarStatusAsync(Pedido pedido, CancellationToken ct);
    Task GravarSeparacoesAsync(long id, IReadOnlyCollection<Separacao> separacoes, CancellationToken ct);
    /// <summary>Fardos que ficaram fora da carga. Nulo quando não há carga.</summary>
    Task<int?> FardosForaAsync(long id, CancellationToken ct);
    /// <summary>Viagem em que o pedido está. Nulo quando viaja sozinho.</summary>
    Task<long?> ViagemAsync(long id, CancellationToken ct);
    Task AvisarCargaAsync(long id, string? aviso, CancellationToken ct);
}

public sealed record PedidoConfirmado(long PedidoId) : IEvento;

public sealed record ListarPedidos(string? Busca, StatusPedido? Status, Paginacao Paginacao) : IQuery<Pagina<PedidoResumo>>;
public sealed record ObterPedido(long Id) : IQuery<PedidoDto>;

/// <summary>Cria (Id nulo) ou altera um rascunho.</summary>
public sealed record SalvarPedido(long? Id, long ClienteId, DateOnly? EntregarAte, string? Observacao, IReadOnlyList<ItemPedido> Itens, Guid? ChaveIdempotencia = null,
    bool Urgente = false, decimal DescontoPct = 0, decimal FreteCobrado = 0) : ICommand<long>, IIdempotente;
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
        RuleForEach(c => c.Itens).ChildRules(i => {
            i.RuleFor(x => x.Fardos).InclusiveBetween(1, 5000).WithName("Fardos");
            i.RuleFor(x => x.PrecoUnitario).InclusiveBetween(0, 99_999).WithName("Preço por peça");
        });
        RuleFor(c => c.DescontoPct).InclusiveBetween(0, 100).WithName("Desconto (%)");
        RuleFor(c => c.FreteCobrado).InclusiveBetween(0, 9_999_999).WithName("Frete cobrado");
    }
}

public sealed class PedidosHandler(IPedidoRepository pedidos, IEstoqueRepository estoque, IVeiculoRepository veiculos, IClienteRepository clientes, ICaixaRepository caixas, IParametrosRepository parametros, FilaServico fila, IProcessoRepository processos, IOutbox outbox, IUsuarioAtual usuario) :
    IRequestHandler<ListarPedidos, Resultado<Pagina<PedidoResumo>>>, IRequestHandler<ObterPedido, Resultado<PedidoDto>>, IRequestHandler<SalvarPedido, Resultado<long>>,
    IRequestHandler<ConfirmarPedido, Resultado<Nada>>, IRequestHandler<ExpedirPedido, Resultado<Nada>>, IRequestHandler<EntregarPedido, Resultado<Nada>>, IRequestHandler<CancelarPedido, Resultado<Nada>>
{
    public async Task<Resultado<Pagina<PedidoResumo>>> Handle(ListarPedidos q, CancellationToken ct) => await pedidos.ListarAsync(q.Busca, q.Status, q.Paginacao, ct);

    public async Task<Resultado<PedidoDto>> Handle(ObterPedido q, CancellationToken ct) => await pedidos.ObterAsync(q.Id, ct) is { } p ? p : Erro.NaoEncontrado("Pedido");

    public async Task<Resultado<long>> Handle(SalvarPedido c, CancellationToken ct)
    {
        if (await clientes.ObterAsync(c.ClienteId, ct) is not { } cliente) return Erro.NaoEncontrado("Cliente");
        if (!cliente.Dados.Ativo) return Erro.Regra("cliente_inativo", "Este cliente está inativo.");
        var fabrica = await parametros.ObterAsync(ct);
        var produtos = (await caixas.ListarAsync(null, true, ct)).ToDictionary(x => x.Id);
        if (c.Itens.Any(i => !produtos.ContainsKey(i.CaixaId))) return Erro.NaoEncontrado("Produto");
        // O preço é copiado para o pedido: mudar a tabela depois não altera o que já foi combinado.
        c = c with { Itens = [.. c.Itens.Select(i => i with { PrecoUnitario = i.PrecoUnitario ?? Preco.PorPeca(produtos[i.CaixaId].Preco, fabrica.Precos.FirstOrDefault(p => p.Onda == produtos[i.CaixaId].Onda)?.PrecoM2, produtos[i.CaixaId].AreaM2) })] };
        if (c.Id is not { } id) return await pedidos.InserirAsync(c, fabrica.IpiPct, usuario.Id, ct);
        if (await pedidos.TravarAsync(id, ct) is not { } pedido) return Erro.NaoEncontrado("Pedido");
        if (pedido.PodeEditar() is { Sucesso: false } recusa) return recusa.Erro!;
        await pedidos.AtualizarAsync(id, c, fabrica.IpiPct, ct);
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
        if (await pedidos.ViagemAsync(c.Id, ct) is { } viagem) return NaViagem(viagem);
        if (pedido.Expedir(await pedidos.FardosForaAsync(c.Id, ct)) is { Sucesso: false } recusa) return recusa;

        var frota = await veiculos.TravarDaCargaAsync(c.Id, ct);
        var presos = frota.Where(v => !v.Ativo || v.Situacao != SituacaoVeiculo.DISPONIVEL).Select(v => v.Placa).ToList();
        if (presos.Count > 0) return Erro.Regra("veiculo_indisponivel", $"Veículo indisponível: {string.Join(", ", presos)}. Recalcule a carga com outros veículos.");
        await veiculos.MudarSituacaoAsync([.. frota.Select(v => v.Id)], SituacaoVeiculo.EM_VIAGEM, ct);

        if (await BaixarAsync([c.Id], pedidos, estoque, usuario.Id, ct) is { Sucesso: false } bloqueado) return bloqueado;
        await pedidos.GravarStatusAsync(pedido, ct);
        return Nada.Valor;
    }

    public async Task<Resultado<Nada>> Handle(EntregarPedido c, CancellationToken ct)
    {
        if (await pedidos.TravarAsync(c.Id, ct) is not { } pedido) return Erro.NaoEncontrado("Pedido");
        if (await pedidos.ViagemAsync(c.Id, ct) is { } viagem) return Erro.Regra("pedido_na_viagem", $"Este pedido está na viagem {viagem}. Registre a entrega por ela.");
        if (pedido.Entregar() is { Sucesso: false } recusa) return recusa;
        var frota = await veiculos.TravarDaCargaAsync(c.Id, ct);
        // Quem foi para a oficina no meio da viagem continua lá.
        await veiculos.MudarSituacaoAsync([.. frota.Where(v => v.Situacao == SituacaoVeiculo.EM_VIAGEM).Select(v => v.Id)], SituacaoVeiculo.DISPONIVEL, ct);
        await pedidos.GravarStatusAsync(pedido, ct);
        return Nada.Valor;
    }

    internal static Erro NaViagem(long viagem) => Erro.Regra("pedido_na_viagem", $"Este pedido está na viagem {viagem}. Desfaça a viagem para mexer nele sozinho.");

    /// <summary>Tira do galpão os fardos separados para os pedidos. Lote bloqueado não sai.</summary>
    internal static async Task<Resultado<Nada>> BaixarAsync(IReadOnlyCollection<long> ids, IPedidoRepository pedidos, IEstoqueRepository estoque, long usuario, CancellationToken ct)
    {
        var separacoes = new List<(long Pedido, Separacao Item)>();
        foreach (var id in ids) separacoes.AddRange((await pedidos.SeparacoesAsync(id, ct)).Select(s => (id, s)));
        var lotes = await estoque.TravarAsync([.. separacoes.Select(s => s.Item.LoteId).Distinct()], ct);
        if (lotes.Where(l => l.Bloqueado).ToList() is { Count: > 0 } parados)
        {
            var presos = separacoes.Where(s => parados.Any(l => l.Id == s.Item.LoteId)).Select(s => s.Pedido).Distinct().Order().ToList();
            return Erro.Regra("lote_bloqueado", $"Há fardos de lote bloqueado por qualidade: {string.Join(", ", parados.Select(l => l.Numero))} ({(presos.Count == 1 ? "pedido" : "pedidos")} {string.Join(", ", presos)}). Libere o lote em Estoque antes da saída.");
        }
        var movimentos = new List<NovoMovimento>();
        foreach (var (pedido, s) in separacoes)
        {
            var lote = lotes.Single(l => l.Id == s.LoteId);
            lote.Expedir(s.Quantidade);
            movimentos.Add(new(lote.Id, TipoMovimento.EXPEDICAO, -s.Quantidade, lote.Saldo, pedido, null, usuario));
        }
        await estoque.GravarAsync([.. lotes], ct);
        await estoque.MovimentarAsync(movimentos, ct);
        return Nada.Valor;
    }

    public async Task<Resultado<Nada>> Handle(CancelarPedido c, CancellationToken ct)
    {
        await fila.TravarAsync(ct);
        if (await pedidos.TravarAsync(c.Id, ct) is not { } pedido) return Erro.NaoEncontrado("Pedido");
        if (await pedidos.ViagemAsync(c.Id, ct) is { } viagem && pedido.Status == StatusPedido.CONFIRMADO) return NaViagem(viagem);
        if ((await processos.ListarAsync([c.Id], ct)).Any(e => e.Aberta)) return Erro.Regra("etapa_em_andamento", "Há uma etapa em andamento na produção. Conclua ou desfaça o registro antes de cancelar.");
        if (pedido.Cancelar() is { Sucesso: false } recusa) return recusa;
        var separacoes = await pedidos.SeparacoesAsync(c.Id, ct);
        var lotes = await estoque.TravarAsync([.. separacoes.Select(s => s.LoteId)], ct);
        foreach (var s in separacoes) lotes.Single(l => l.Id == s.LoteId).Liberar(s.Quantidade);
        await estoque.GravarAsync([.. lotes], ct);
        await pedidos.GravarSeparacoesAsync(c.Id, [], ct);
        await pedidos.GravarStatusAsync(pedido, ct);
        // O que foi devolvido pode completar quem espera na fila.
        await fila.AtenderAsync([.. separacoes.Select(s => s.CaixaId).Distinct()], ct);
        return Nada.Valor;
    }
}
