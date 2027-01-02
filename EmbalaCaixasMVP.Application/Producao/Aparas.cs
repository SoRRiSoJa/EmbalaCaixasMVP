using EmbalaCaixasMVP.Application.Cadastros;
using EmbalaCaixasMVP.Application.Pedidos;

namespace EmbalaCaixasMVP.Application.Producao;

/// <summary>Sobra de papel e papelão pesada, ou retirada para a reciclagem.</summary>
public sealed record AparaDto
{
    public long Id { get; init; }
    public TipoApara Tipo { get; init; }
    public DateOnly Data { get; init; }
    public int Kg { get; init; }
    public OrigemApara? Origem { get; init; }
    public string? Maquina { get; init; }
    public long? PedidoId { get; init; }
    public string? Observacao { get; init; }
    public string Usuario { get; init; } = "";
}

public sealed record AparasPorOrigem(OrigemApara Origem, int Kg);

/// <param name="PapelKg">Papel usado nos mesmos dias, pelos pesos das bobinas.</param>
/// <param name="NoPatioKg">Gerado menos retirado, desde o começo.</param>
/// <param name="PerdaPrevistaPct">A dos ajustes, usada na previsão de papel.</param>
public sealed record ResumoAparas(int Dias, int PapelKg, int NoPatioKg, decimal PerdaPrevistaPct, IReadOnlyList<AparasPorOrigem> Origens)
{
    public int Kg => Origens.Sum(o => o.Kg);
    /// <summary>Aparas sobre o papel usado. Nulo sem uso de papel registrado.</summary>
    public decimal? Pct => Sobre(Kg);
    /// <summary>Sem o recorte que faz parte do desenho da caixa.</summary>
    public decimal? EvitavelPct => Sobre(Origens.Where(o => o.Origem != OrigemApara.CORTE).Sum(o => o.Kg));
    public decimal? Sobre(int kg) => PapelKg > 0 ? Math.Round(kg * 100m / PapelKg, 1) : null;
}

public sealed record PainelAparas(ResumoAparas Resumo, Pagina<AparaDto> Registros);

public interface IAparaRepository
{
    Task<Pagina<AparaDto>> ListarAsync(Paginacao pagina, CancellationToken ct);
    Task<(int PapelKg, int NoPatioKg, IReadOnlyList<AparasPorOrigem> Origens)> ResumirAsync(DateOnly desde, CancellationToken ct);
    /// <summary>Uma alteração por vez, até o fim da transação: a retirada confere o que há no pátio.</summary>
    Task<int> TravarPatioAsync(CancellationToken ct);
    Task<long> InserirAsync(RegistrarApara apara, long usuarioId, CancellationToken ct);
    Task<bool> ExcluirAsync(long id, CancellationToken ct);
}

public sealed record ListarAparas(int Dias, Paginacao Paginacao) : IQuery<PainelAparas>;
/// <param name="Origem">Só na sobra gerada.</param>
public sealed record RegistrarApara(TipoApara Tipo, DateOnly Data, int Kg, OrigemApara? Origem, long? MaquinaId, long? PedidoId, string? Observacao) : ICommand<long>;
/// <summary>Apaga um registro errado.</summary>
public sealed record ExcluirApara(long Id) : ICommand<Nada>;

public sealed class RegistrarAparaValidator : AbstractValidator<RegistrarApara>
{
    public RegistrarAparaValidator(IRelogio relogio)
    {
        RuleFor(c => c.Tipo).IsInEnum().WithName("Tipo");
        RuleFor(c => c.Data).GreaterThan(new DateOnly(2000, 1, 1)).WithMessage("Informe o dia da pesagem.").Must(d => d <= relogio.Hoje).WithMessage("O dia da pesagem está no futuro.");
        RuleFor(c => c.Kg).InclusiveBetween(1, 100_000).WithName("Peso (kg)");
        RuleFor(c => c.Origem).Must(o => o is { } v && Enum.IsDefined(v)).When(c => c.Tipo == TipoApara.GERADA).WithName("Origem").WithMessage("Diga de onde veio a sobra.");
        RuleFor(c => c).Must(c => c is { Origem: null, MaquinaId: null, PedidoId: null }).When(c => c.Tipo == TipoApara.RETIRADA).WithName("Retirada").WithMessage("A retirada leva só o dia, o peso e a observação.");
        RuleFor(c => c.Observacao).MaximumLength(200).WithName("Observação");
    }
}

public sealed class ListarAparasValidator : AbstractValidator<ListarAparas>
{
    public ListarAparasValidator() => RuleFor(c => c.Dias).InclusiveBetween(1, 366).WithName("Dias");
}

public sealed class AparasHandler(IAparaRepository aparas, IMaquinaRepository maquinas, IPedidoRepository pedidos, IParametrosRepository parametros, IUsuarioAtual usuario, IRelogio relogio) :
    IRequestHandler<ListarAparas, Resultado<PainelAparas>>, IRequestHandler<RegistrarApara, Resultado<long>>, IRequestHandler<ExcluirApara, Resultado<Nada>>
{
    public async Task<Resultado<PainelAparas>> Handle(ListarAparas q, CancellationToken ct)
    {
        var (papel, patio, origens) = await aparas.ResumirAsync(relogio.Hoje.AddDays(-q.Dias + 1), ct);
        return new PainelAparas(new(q.Dias, papel, patio, (await parametros.ObterAsync(ct)).PerdaPapelPct, origens), await aparas.ListarAsync(q.Paginacao, ct));
    }

    public async Task<Resultado<long>> Handle(RegistrarApara c, CancellationToken ct)
    {
        if (c.MaquinaId is { } m && await maquinas.ObterAsync(m, ct) is null) return Erro.NaoEncontrado("Máquina");
        if (c.PedidoId is { } p && await pedidos.ObterAsync(p, ct) is null) return Erro.NaoEncontrado($"Pedido {p}");
        var patio = await aparas.TravarPatioAsync(ct);
        if (c.Tipo == TipoApara.RETIRADA && c.Kg > patio) return Erro.Regra("sem_aparas", $"Pelos registros, há {patio} kg para retirar. Registre antes as aparas que faltam.");
        return await aparas.InserirAsync(c, usuario.Id, ct);
    }

    public async Task<Resultado<Nada>> Handle(ExcluirApara c, CancellationToken ct)
    {
        await aparas.TravarPatioAsync(ct);
        if (!await aparas.ExcluirAsync(c.Id, ct)) return Erro.NaoEncontrado("Registro");
        return await aparas.TravarPatioAsync(ct) >= 0 ? Nada.Valor : Erro.Regra("sem_aparas", "Este peso já foi retirado para a reciclagem. Apague antes a retirada.");
    }
}
