using EmbalaCaixasMVP.Application.Pedidos;
using EmbalaCaixasMVP.Domain.Estoque;

namespace EmbalaCaixasMVP.Application.Estoque;

/// <summary>Tinta de impressão. Peso em gramas.</summary>
public sealed record TintaDto
{
    public long Id { get; init; }
    public string Codigo { get; init; } = "";
    public string Nome { get; init; } = "";
    /// <summary>De 1, a mais clara, a 9, a mais escura.</summary>
    public int Tom { get; init; } = 5;
    /// <summary>Gramas para imprimir um metro quadrado por inteiro. Nulo: sem previsão de consumo.</summary>
    public decimal? GastoGM2 { get; init; }
    public int EstoqueMinimoG { get; init; }
    public string? Endereco { get; init; }
    public bool Ativo { get; init; } = true;
    // Só leitura.
    public int SaldoG { get; init; }
    public int Produtos { get; init; }
}

public sealed record MovimentoTintaDto
{
    public DateTime OcorridoEm { get; init; }
    public TipoMovimentoPapel Tipo { get; init; }
    public int Gramas { get; init; }
    public int SaldoG { get; init; }
    public long? PedidoId { get; init; }
    public string? Motivo { get; init; }
    public string Usuario { get; init; } = "";
}

public sealed record TintaDetalhe(TintaDto Tinta, IReadOnlyList<MovimentoTintaDto> Movimentos);

public interface ITintaRepository
{
    Task<IReadOnlyList<TintaDto>> ListarAsync(bool inativas, CancellationToken ct);
    Task<TintaDto?> ObterAsync(long id, CancellationToken ct);
    Task<bool> CodigoEmUsoAsync(string codigo, long? excetoId, CancellationToken ct);
    /// <summary>Insere quando o Id é zero. O saldo não muda aqui. Nulo quando não existe.</summary>
    Task<long?> SalvarAsync(TintaDto tinta, CancellationToken ct);
    /// <summary>Gramas usadas neste pedido.</summary>
    Task<IReadOnlyDictionary<long, int>> UsadoNoPedidoAsync(long pedidoId, CancellationToken ct);
    Task<IReadOnlyList<MovimentoTintaDto>> MovimentosAsync(long id, CancellationToken ct);
    /// <summary>Saldo atual, com a linha travada.</summary>
    Task<int?> TravarAsync(long id, CancellationToken ct);
    Task MovimentarAsync(long id, TipoMovimentoPapel tipo, int gramas, int saldo, long? pedidoId, string? motivo, long usuarioId, CancellationToken ct);
}

public sealed record ListarTintas(bool Inativas) : IQuery<IReadOnlyList<TintaDto>>;
public sealed record ObterTinta(long Id) : IQuery<TintaDetalhe>;
/// <summary>Cria quando o Id é zero.</summary>
public sealed record SalvarTinta(TintaDto Tinta) : ICommand<long>;
/// <summary>Chegada, uso ou ajuste. Na chegada, <paramref name="Gramas"/> é o que entrou; no uso e no ajuste, é o que a balança mostra agora.</summary>
public sealed record MovimentarTinta(long TintaId, TipoMovimentoPapel Tipo, int Gramas, long? PedidoId, string? Motivo) : ICommand<Nada>;

public sealed class SalvarTintaValidator : AbstractValidator<SalvarTinta>
{
    public SalvarTintaValidator()
    {
        RuleFor(c => c.Tinta.Codigo).NotEmpty().MaximumLength(20).WithName("Código");
        RuleFor(c => c.Tinta.Nome).NotEmpty().MaximumLength(80).WithName("Nome");
        RuleFor(c => c.Tinta.Tom).InclusiveBetween(1, 9).WithName("Tom");
        RuleFor(c => c.Tinta.GastoGM2).InclusiveBetween(0.1m, 100).WithName("Gasto (g/m²)");
        RuleFor(c => c.Tinta.EstoqueMinimoG).InclusiveBetween(0, 100_000_000).WithName("Estoque mínimo");
        RuleFor(c => c.Tinta.Endereco).MaximumLength(EnderecoGalpao.Tamanho).WithName("Endereço");
    }
}

public sealed class MovimentarTintaValidator : AbstractValidator<MovimentarTinta>
{
    public MovimentarTintaValidator()
    {
        RuleFor(c => c.Tipo).IsInEnum().WithName("Movimento");
        RuleFor(c => c.Gramas).InclusiveBetween(1, 10_000_000).When(c => c.Tipo == TipoMovimentoPapel.ENTRADA).WithName("Peso que chegou");
        RuleFor(c => c.Gramas).InclusiveBetween(0, 100_000_000).When(c => c.Tipo != TipoMovimentoPapel.ENTRADA).WithName("Peso que sobrou");
        RuleFor(c => c.Motivo).MaximumLength(200).WithName("Motivo");
        RuleFor(c => c.Motivo).NotEmpty().When(c => c.Tipo == TipoMovimentoPapel.AJUSTE).WithName("Motivo");
        RuleFor(c => c.PedidoId).GreaterThan(0).WithName("Pedido");
    }
}

public sealed class TintasHandler(ITintaRepository tintas, IPedidoRepository pedidos, IUsuarioAtual usuario) :
    IRequestHandler<ListarTintas, Resultado<IReadOnlyList<TintaDto>>>, IRequestHandler<ObterTinta, Resultado<TintaDetalhe>>, IRequestHandler<SalvarTinta, Resultado<long>>, IRequestHandler<MovimentarTinta, Resultado<Nada>>
{
    public async Task<Resultado<IReadOnlyList<TintaDto>>> Handle(ListarTintas q, CancellationToken ct) => Resultado.De(await tintas.ListarAsync(q.Inativas, ct));
    public async Task<Resultado<TintaDetalhe>> Handle(ObterTinta q, CancellationToken ct) => await tintas.ObterAsync(q.Id, ct) is { } t ? new TintaDetalhe(t, await tintas.MovimentosAsync(q.Id, ct)) : Erro.NaoEncontrado("Tinta");

    public async Task<Resultado<long>> Handle(SalvarTinta c, CancellationToken ct)
    {
        var tinta = c.Tinta with { Codigo = c.Tinta.Codigo.Trim().ToUpperInvariant(), Nome = c.Tinta.Nome.Trim(), Endereco = EnderecoGalpao.Normalizar(c.Tinta.Endereco) };
        if (await tintas.CodigoEmUsoAsync(tinta.Codigo, tinta.Id == 0 ? null : tinta.Id, ct)) return Erro.Conflito("codigo_em_uso", "Já existe uma tinta com este código.");
        return await tintas.SalvarAsync(tinta, ct) is { } id ? id : Erro.NaoEncontrado("Tinta");
    }

    public async Task<Resultado<Nada>> Handle(MovimentarTinta c, CancellationToken ct)
    {
        // O acerto de saldo é do administrador, como no papel e nos lotes.
        if (c.Tipo == TipoMovimentoPapel.AJUSTE && usuario.Nivel != NivelAcesso.ADMINISTRADOR) return Erro.Regra("so_administrador", "Só o administrador ajusta o saldo.");
        if (await tintas.TravarAsync(c.TintaId, ct) is not { } saldo) return Erro.NaoEncontrado("Tinta");
        if (c.PedidoId is { } pedido && await pedidos.ObterAsync(pedido, ct) is null) return Erro.NaoEncontrado($"Pedido {pedido}");
        var novo = c.Tipo == TipoMovimentoPapel.ENTRADA ? saldo + c.Gramas : c.Gramas;
        if (c.Tipo == TipoMovimentoPapel.CONSUMO && novo >= saldo) return Erro.Regra("sobra_invalida", $"Havia {saldo / 1000m:0.###} kg. A sobra precisa pesar menos que isso. Se o saldo estava errado, peça um ajuste.");
        if (novo == saldo) return Erro.Regra("sem_diferenca", "O peso informado é igual ao atual.");
        await tintas.MovimentarAsync(c.TintaId, c.Tipo, novo - saldo, novo, c.Tipo == TipoMovimentoPapel.CONSUMO ? c.PedidoId : null, string.IsNullOrWhiteSpace(c.Motivo) ? null : c.Motivo.Trim(), usuario.Id, ct);
        return Nada.Valor;
    }
}
