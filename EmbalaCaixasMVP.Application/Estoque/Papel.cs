using EmbalaCaixasMVP.Application.Pedidos;
using EmbalaCaixasMVP.Domain.Estoque;

namespace EmbalaCaixasMVP.Application.Estoque;

/// <summary>Tipo de papel que a onduladeira usa. Largura em milímetros, gramatura em g/m², peso em quilos inteiros.</summary>
public sealed record PapelDto
{
    public long Id { get; init; }
    public string Codigo { get; init; } = "";
    public string Descricao { get; init; } = "";
    public UsoPapel Uso { get; init; }
    public int Gramatura { get; init; }
    public int Largura { get; init; }
    /// <summary>Quilos que a fábrica quer ter sempre. Zero é sem mínimo.</summary>
    public int EstoqueMinimoKg { get; init; }
    /// <summary>Dias entre pedir ao fornecedor e receber.</summary>
    public int ReposicaoDias { get; init; } = 20;
    public bool Ativo { get; init; } = true;
    // Só leitura: o que há no galpão.
    public int Bobinas { get; init; }
    public int SaldoKg { get; init; }
    public int BloqueadoKg { get; init; }
    public int LivreKg => SaldoKg - BloqueadoKg;
}

public sealed record BobinaDto
{
    public long Id { get; init; }
    public long PapelId { get; init; }
    public string Papel { get; init; } = "";
    public string Descricao { get; init; } = "";
    public int Gramatura { get; init; }
    public int Largura { get; init; }
    public string Codigo { get; init; } = "";
    public string? LoteFornecedor { get; init; }
    public DateOnly RecebidaEm { get; init; }
    public int PesoKg { get; init; }
    public int SaldoKg { get; init; }
    public string? Endereco { get; init; }
    public string? Bloqueio { get; init; }
    /// <summary>A mais antiga deste papel que pode ser usada.</summary>
    public bool Proxima { get; init; }
    /// <summary>Metros que restam, pelo peso.</summary>
    public int Metros => Gramatura > 0 && Largura > 0 ? Bobina.Metros(SaldoKg, Gramatura, Largura) : 0;
}

public sealed record MovimentoBobinaDto
{
    public DateTime OcorridoEm { get; init; }
    public TipoMovimentoPapel Tipo { get; init; }
    public int Kg { get; init; }
    public int SaldoKg { get; init; }
    public long? PedidoId { get; init; }
    public string? Motivo { get; init; }
    public string Usuario { get; init; } = "";
}

public sealed record BobinaDetalhe(BobinaDto Bobina, IReadOnlyList<MovimentoBobinaDto> Movimentos, IReadOnlyList<BloqueioDto> Bloqueios);

public sealed record NovoMovimentoBobina(long BobinaId, TipoMovimentoPapel Tipo, int Kg, int SaldoKg, long? PedidoId, string? Motivo, long UsuarioId);

public interface IPapelRepository
{
    Task<IReadOnlyList<PapelDto>> ListarAsync(string? busca, bool inativos, CancellationToken ct);
    Task<PapelDto?> ObterAsync(long id, CancellationToken ct);
    Task<bool> CodigoEmUsoAsync(string codigo, long? excetoId, CancellationToken ct);
    Task<long> InserirAsync(PapelDto papel, CancellationToken ct);
    Task<bool> AtualizarAsync(PapelDto papel, CancellationToken ct);

    /// <summary>Faz parte de alguma composição de chapa.</summary>
    Task<bool> EmComposicaoAsync(long id, CancellationToken ct);
    /// <summary>Quilos usados neste pedido, pelo que foi registrado nas bobinas.</summary>
    Task<IReadOnlyDictionary<long, int>> UsadoNoPedidoAsync(long pedidoId, CancellationToken ct);

    Task<Pagina<BobinaDto>> BobinasAsync(long? papelId, string? busca, bool vazias, Paginacao pagina, CancellationToken ct);
    Task<BobinaDto?> BobinaAsync(long id, CancellationToken ct);
    Task<IReadOnlyList<MovimentoBobinaDto>> MovimentosAsync(long bobinaId, CancellationToken ct);
    Task<bool> BobinaExisteAsync(string codigo, CancellationToken ct);
    Task<long> ReceberAsync(ReceberBobina bobina, CancellationToken ct);
    /// <summary>Travadas em ordem de id.</summary>
    Task<IReadOnlyList<Bobina>> TravarAsync(IReadOnlyCollection<long> ids, CancellationToken ct);
    Task GravarAsync(Bobina bobina, CancellationToken ct);
    Task<bool> EnderecarAsync(long id, string? endereco, CancellationToken ct);
    Task MovimentarAsync(NovoMovimentoBobina movimento, CancellationToken ct);
}

public sealed record ListarPapeis(string? Busca, bool Inativos) : IQuery<IReadOnlyList<PapelDto>>;
public sealed record ObterPapel(long Id) : IQuery<PapelDto>;
/// <summary>Cria quando o Id é zero.</summary>
public sealed record SalvarPapel(PapelDto Papel) : ICommand<long>;
public sealed record ListarBobinas(long? PapelId, string? Busca, bool Vazias, Paginacao Paginacao) : IQuery<Pagina<BobinaDto>>;
public sealed record ObterBobina(long Id) : IQuery<BobinaDetalhe>;
/// <summary>Chegada de uma bobina do fornecedor, pelo peso da balança.</summary>
public sealed record ReceberBobina(long PapelId, string Codigo, string? LoteFornecedor, DateOnly RecebidaEm, int PesoKg, string? Endereco) : ICommand<long>;
/// <summary>Uso na onduladeira. Informa-se o peso do que sobrou; zero é que a bobina acabou.</summary>
public sealed record ConsumirBobina(long BobinaId, int SobraKg, long? PedidoId) : ICommand<Nada>;
public sealed record AjustarBobina(long BobinaId, int SaldoKg, string Motivo) : ICommand<Nada>;
public sealed record EnderecarBobina(long BobinaId, string? Endereco) : ICommand<Nada>;
public sealed record BloquearBobina(long BobinaId, string Motivo) : ICommand<Nada>;
public sealed record LiberarBobina(long BobinaId, string Decisao) : ICommand<Nada>;

public sealed class SalvarPapelValidator : AbstractValidator<SalvarPapel>
{
    public SalvarPapelValidator()
    {
        RuleFor(c => c.Papel.Codigo).NotEmpty().MaximumLength(20).WithName("Código");
        RuleFor(c => c.Papel.Descricao).NotEmpty().MaximumLength(120).WithName("Descrição");
        RuleFor(c => c.Papel.Uso).IsInEnum().WithName("Uso");
        RuleFor(c => c.Papel.Gramatura).InclusiveBetween(50, 600).WithName("Gramatura");
        RuleFor(c => c.Papel.Largura).InclusiveBetween(300, 4000).WithName("Largura da bobina (mm)");
        RuleFor(c => c.Papel.EstoqueMinimoKg).InclusiveBetween(0, 10_000_000).WithName("Estoque mínimo");
        RuleFor(c => c.Papel.ReposicaoDias).InclusiveBetween(1, 180).WithName("Prazo de reposição");
    }
}

public sealed class ReceberBobinaValidator : AbstractValidator<ReceberBobina>
{
    public ReceberBobinaValidator(IRelogio relogio)
    {
        RuleFor(c => c.PapelId).GreaterThan(0).WithMessage("Escolha o papel.");
        RuleFor(c => c.Codigo).NotEmpty().MaximumLength(30).WithName("Código da bobina");
        RuleFor(c => c.LoteFornecedor).MaximumLength(40).WithName("Lote do fornecedor");
        RuleFor(c => c.RecebidaEm).GreaterThan(new DateOnly(2000, 1, 1)).WithMessage("Informe a data de chegada.").Must(d => d <= relogio.Hoje).WithMessage("A data de chegada está no futuro.");
        RuleFor(c => c.PesoKg).InclusiveBetween(1, 10_000).WithName("Peso (kg)");
        RuleFor(c => c.Endereco).MaximumLength(EnderecoGalpao.Tamanho).WithName("Endereço no galpão");
    }
}

public sealed class ConsumirBobinaValidator : AbstractValidator<ConsumirBobina>
{
    public ConsumirBobinaValidator()
    {
        RuleFor(c => c.SobraKg).InclusiveBetween(0, 10_000).WithName("Peso da sobra (kg)");
        RuleFor(c => c.PedidoId).GreaterThan(0).WithName("Pedido");
    }
}

public sealed class AjustarBobinaValidator : AbstractValidator<AjustarBobina>
{
    public AjustarBobinaValidator()
    {
        RuleFor(c => c.SaldoKg).InclusiveBetween(0, 10_000).WithName("Peso na balança (kg)");
        RuleFor(c => c.Motivo).NotEmpty().MaximumLength(200).WithName("Motivo");
    }
}

public sealed class EnderecarBobinaValidator : AbstractValidator<EnderecarBobina>
{
    public EnderecarBobinaValidator() => RuleFor(c => c.Endereco).MaximumLength(EnderecoGalpao.Tamanho).WithName("Endereço no galpão");
}

public sealed class BloquearBobinaValidator : AbstractValidator<BloquearBobina>
{
    public BloquearBobinaValidator() => RuleFor(c => c.Motivo).NotEmpty().MaximumLength(200).WithName("Motivo do bloqueio");
}

public sealed class LiberarBobinaValidator : AbstractValidator<LiberarBobina>
{
    public LiberarBobinaValidator() => RuleFor(c => c.Decisao).NotEmpty().MaximumLength(200).WithName("O que foi decidido");
}

public sealed class PapelHandler(IPapelRepository papeis, IBloqueioRepository bloqueios, IPedidoRepository pedidos, IUsuarioAtual usuario) :
    IRequestHandler<ListarPapeis, Resultado<IReadOnlyList<PapelDto>>>, IRequestHandler<ObterPapel, Resultado<PapelDto>>, IRequestHandler<SalvarPapel, Resultado<long>>,
    IRequestHandler<ListarBobinas, Resultado<Pagina<BobinaDto>>>, IRequestHandler<ObterBobina, Resultado<BobinaDetalhe>>, IRequestHandler<ReceberBobina, Resultado<long>>, IRequestHandler<ConsumirBobina, Resultado<Nada>>,
    IRequestHandler<AjustarBobina, Resultado<Nada>>, IRequestHandler<EnderecarBobina, Resultado<Nada>>, IRequestHandler<BloquearBobina, Resultado<Nada>>, IRequestHandler<LiberarBobina, Resultado<Nada>>
{
    public async Task<Resultado<IReadOnlyList<PapelDto>>> Handle(ListarPapeis q, CancellationToken ct) => Resultado.De(await papeis.ListarAsync(q.Busca, q.Inativos, ct));
    public async Task<Resultado<PapelDto>> Handle(ObterPapel q, CancellationToken ct) => await papeis.ObterAsync(q.Id, ct) is { } p ? p : Erro.NaoEncontrado("Papel");
    public async Task<Resultado<Pagina<BobinaDto>>> Handle(ListarBobinas q, CancellationToken ct) => await papeis.BobinasAsync(q.PapelId, q.Busca, q.Vazias, q.Paginacao, ct);

    public async Task<Resultado<BobinaDetalhe>> Handle(ObterBobina q, CancellationToken ct) => await papeis.BobinaAsync(q.Id, ct) is { } b
        ? new BobinaDetalhe(b, await papeis.MovimentosAsync(q.Id, ct), await bloqueios.ListarAsync(ItemEstoque.Bobina(q.Id), ct)) : Erro.NaoEncontrado("Bobina");

    public async Task<Resultado<long>> Handle(SalvarPapel c, CancellationToken ct)
    {
        var papel = c.Papel with { Codigo = c.Papel.Codigo.Trim().ToUpperInvariant(), Descricao = c.Papel.Descricao.Trim() };
        if (await papeis.CodigoEmUsoAsync(papel.Codigo, papel.Id == 0 ? null : papel.Id, ct)) return Erro.Conflito("codigo_em_uso", "Já existe um papel com este código.");
        if (papel.Id == 0) return await papeis.InserirAsync(papel, ct);
        if (await papeis.ObterAsync(papel.Id, ct) is { } atual && (atual.Uso, atual.Largura) != (papel.Uso, papel.Largura) && await papeis.EmComposicaoAsync(papel.Id, ct))
            return Erro.Regra("papel_em_composicao", "Este papel faz parte de uma composição de chapa: o uso e a largura não podem mudar. Cadastre outro papel.");
        return await papeis.AtualizarAsync(papel, ct) ? papel.Id : Erro.NaoEncontrado("Papel");
    }

    public async Task<Resultado<long>> Handle(ReceberBobina c, CancellationToken ct)
    {
        c = c with { Codigo = c.Codigo.Trim().ToUpperInvariant() };
        if (await papeis.ObterAsync(c.PapelId, ct) is null) return Erro.NaoEncontrado("Papel");
        if (await papeis.BobinaExisteAsync(c.Codigo, ct)) return Erro.Conflito("bobina_existente", "Já existe uma bobina com este código.");
        var id = await papeis.ReceberAsync(c, ct);
        await papeis.MovimentarAsync(new(id, TipoMovimentoPapel.ENTRADA, c.PesoKg, c.PesoKg, null, null, usuario.Id), ct);
        return id;
    }

    public async Task<Resultado<Nada>> Handle(ConsumirBobina c, CancellationToken ct)
    {
        if (await papeis.TravarAsync([c.BobinaId], ct) is not [var bobina]) return Erro.NaoEncontrado("Bobina");
        if (c.PedidoId is { } pedido && await pedidos.ObterAsync(pedido, ct) is null) return Erro.NaoEncontrado($"Pedido {pedido}");
        var usado = bobina.Consumir(c.SobraKg);
        if (!usado.Sucesso) return usado.Erro!;
        await papeis.GravarAsync(bobina, ct);
        await papeis.MovimentarAsync(new(bobina.Id, TipoMovimentoPapel.CONSUMO, -usado.Valor, bobina.SaldoKg, c.PedidoId, null, usuario.Id), ct);
        return Nada.Valor;
    }

    public async Task<Resultado<Nada>> Handle(AjustarBobina c, CancellationToken ct)
    {
        if (await papeis.TravarAsync([c.BobinaId], ct) is not [var bobina]) return Erro.NaoEncontrado("Bobina");
        var diferenca = c.SaldoKg - bobina.SaldoKg;
        if (diferenca == 0) return Erro.Regra("sem_diferenca", "O peso informado é igual ao atual.");
        bobina.Ajustar(c.SaldoKg);
        await papeis.GravarAsync(bobina, ct);
        await papeis.MovimentarAsync(new(bobina.Id, TipoMovimentoPapel.AJUSTE, diferenca, bobina.SaldoKg, null, c.Motivo.Trim(), usuario.Id), ct);
        return Nada.Valor;
    }

    public async Task<Resultado<Nada>> Handle(EnderecarBobina c, CancellationToken ct) =>
        await papeis.EnderecarAsync(c.BobinaId, EnderecoGalpao.Normalizar(c.Endereco), ct) ? Nada.Valor : Erro.NaoEncontrado("Bobina");

    public async Task<Resultado<Nada>> Handle(BloquearBobina c, CancellationToken ct)
    {
        if (await papeis.TravarAsync([c.BobinaId], ct) is not [var bobina]) return Erro.NaoEncontrado("Bobina");
        if (bobina.Bloquear() is { Sucesso: false } recusa) return recusa;
        await papeis.GravarAsync(bobina, ct);
        await bloqueios.AbrirAsync(ItemEstoque.Bobina(bobina.Id), c.Motivo.Trim(), usuario.Id, ct);
        return Nada.Valor;
    }

    public async Task<Resultado<Nada>> Handle(LiberarBobina c, CancellationToken ct)
    {
        if (await papeis.TravarAsync([c.BobinaId], ct) is not [var bobina]) return Erro.NaoEncontrado("Bobina");
        if (bobina.Desbloquear() is { Sucesso: false } recusa) return recusa;
        await papeis.GravarAsync(bobina, ct);
        await bloqueios.EncerrarAsync(ItemEstoque.Bobina(bobina.Id), c.Decisao.Trim(), usuario.Id, ct);
        return Nada.Valor;
    }
}
