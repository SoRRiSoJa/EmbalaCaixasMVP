using EmbalaCaixasMVP.Domain.Producao;

namespace EmbalaCaixasMVP.Application.Cadastros;

/// <summary>Medidas em milímetros. Largura atravessa a máquina; comprimento é o do avanço. Limite nulo não restringe.</summary>
public sealed record MaquinaDto
{
    public long Id { get; init; }
    public string Codigo { get; init; } = "";
    public string Nome { get; init; } = "";
    public TipoMaquina Tipo { get; init; }
    /// <summary>Onduladeira de que este conjunto faz parte.</summary>
    public long? LinhaId { get; init; }
    public string? Linha { get; init; }
    public string? Fabricante { get; init; }
    public string? Modelo { get; init; }
    public int? Ano { get; init; }
    public Operacao Operacoes { get; init; }
    public int? LarguraMin { get; init; }
    public int? LarguraMax { get; init; }
    public int? ComprimentoMin { get; init; }
    public int? ComprimentoMax { get; init; }
    /// <summary>Sobra aparada na largura do papel.</summary>
    public int Refile { get; init; }
    public OndasAceitas Ondas { get; init; } = OndasAceitas.TODAS;
    public int Cores { get; init; }
    /// <summary>Velocidade real de trabalho, na unidade do tipo.</summary>
    public int? Velocidade { get; init; }
    public int PreparoMinutos { get; init; }
    /// <summary>Quando o produto de antes usa o mesmo papel, tinta ou faca. Nulo é igual ao preparo normal.</summary>
    public int? PreparoParcial { get; init; }
    /// <summary>A mais, quando a tinta que sai é mais escura que a que entra.</summary>
    public int LavagemMinutos { get; init; }
    public decimal CustoHora { get; init; }
    /// <summary>Dados técnicos do tipo, só para consulta. As chaves estão em <see cref="CatalogoMaquinas"/>.</summary>
    public Dictionary<string, decimal> Ficha { get; init; } = [];
    public SituacaoMaquina Situacao { get; init; }
    public string? Observacao { get; init; }
    public bool Ativo { get; init; } = true;

    public MaquinaProducao ParaProducao() => new(Id, Nome, Tipo, Operacoes, LarguraMin, LarguraMax, ComprimentoMin, ComprimentoMax, Ondas, Cores, Velocidade, PreparoMinutos, CustoHora, Refile,
        Ficha.TryGetValue("cortes_largura", out var n) && n >= 1 ? (int)n : null, !Ativo ? "está inativa" : Situacao == SituacaoMaquina.MANUTENCAO ? "está em manutenção" : null, Ativo, PreparoParcial, LavagemMinutos);

    /// <summary>As máquinas que formam etapas, cada linha já limitada pelos conjuntos ativos dela.</summary>
    public static IReadOnlyList<MaquinaProducao> Etapas(IReadOnlyCollection<MaquinaDto> todas)
    {
        var conjuntos = todas.Where(m => m is { LinhaId: not null, Ativo: true }).ToLookup(m => m.LinhaId!.Value, m => m.ParaProducao());
        return [.. todas.Where(m => m.LinhaId is null).OrderBy(m => m.Id).Select(m => m.ParaProducao().ComConjuntos([.. conjuntos[m.Id]]))];
    }
}

public interface IMaquinaRepository
{
    /// <summary>Na ordem do processo, cada conjunto depois da linha dele.</summary>
    Task<IReadOnlyList<MaquinaDto>> ListarAsync(bool inativas, CancellationToken ct);
    Task<MaquinaDto?> ObterAsync(long id, CancellationToken ct);
    Task<bool> CodigoEmUsoAsync(string codigo, long? excetoId, CancellationToken ct);
    Task<long> InserirAsync(MaquinaDto maquina, CancellationToken ct);
    Task<bool> AtualizarAsync(MaquinaDto maquina, CancellationToken ct);
}

public sealed record ListarMaquinas(bool Inativas) : IQuery<IReadOnlyList<MaquinaDto>>;
public sealed record ObterMaquina(long Id) : IQuery<MaquinaDto>;
/// <summary>Cria quando o Id é zero. O tipo não muda depois.</summary>
public sealed record SalvarMaquina(MaquinaDto Maquina) : ICommand<long>;

public sealed class SalvarMaquinaValidator : AbstractValidator<SalvarMaquina>
{
    public SalvarMaquinaValidator()
    {
        RuleFor(c => c.Maquina.Codigo).NotEmpty().MaximumLength(20).WithName("Código");
        RuleFor(c => c.Maquina.Nome).NotEmpty().MaximumLength(80).WithName("Nome");
        RuleFor(c => c.Maquina.Tipo).IsInEnum().WithName("Tipo");
        RuleFor(c => c.Maquina.Situacao).IsInEnum().WithName("Situação");
        RuleFor(c => c.Maquina.Fabricante).MaximumLength(60).WithName("Fabricante");
        RuleFor(c => c.Maquina.Modelo).MaximumLength(60).WithName("Modelo");
        RuleFor(c => c.Maquina.Ano).InclusiveBetween(1900, 2100).WithName("Ano");
        RuleFor(c => c.Maquina.Observacao).MaximumLength(500).WithName("Observação");
        RuleFor(c => c.Maquina.LarguraMin).InclusiveBetween(1, 20_000).WithName("Largura mínima (mm)");
        RuleFor(c => c.Maquina.LarguraMax).InclusiveBetween(1, 20_000).WithName("Largura máxima (mm)");
        RuleFor(c => c.Maquina.ComprimentoMin).InclusiveBetween(1, 20_000).WithName("Comprimento mínimo (mm)");
        RuleFor(c => c.Maquina.ComprimentoMax).InclusiveBetween(1, 20_000).WithName("Comprimento máximo (mm)");
        RuleFor(c => c.Maquina).Must(m => !(m.LarguraMin > m.LarguraMax) && !(m.ComprimentoMin > m.ComprimentoMax)).WithName("Medidas").WithMessage("A medida mínima não pode passar da máxima.");
        RuleFor(c => c.Maquina.Refile).InclusiveBetween(0, 500).WithName("Refile (mm)");
        RuleFor(c => c.Maquina.Velocidade).InclusiveBetween(1, 1_000_000).WithName("Velocidade");
        RuleFor(c => c.Maquina.PreparoMinutos).InclusiveBetween(0, 1440).WithName("Preparo (min)");
        RuleFor(c => c.Maquina.PreparoParcial).InclusiveBetween(0, 1440).WithName("Preparo parcial (min)");
        RuleFor(c => c.Maquina).Must(m => !(m.PreparoParcial > m.PreparoMinutos)).WithName("Preparo parcial").WithMessage("O preparo parcial não pode passar do preparo normal.");
        RuleFor(c => c.Maquina.LavagemMinutos).InclusiveBetween(0, 1440).WithName("Lavagem (min)");
        RuleFor(c => c.Maquina.CustoHora).InclusiveBetween(0, 99_999).WithName("Custo por hora");
        RuleFor(c => c.Maquina.Cores).InclusiveBetween(0, 12).WithName("Cores");
        RuleFor(c => c.Maquina.Ondas).Must(o => (o & ~OndasAceitas.TODAS) == 0).WithName("Ondas").WithMessage("Há uma onda desconhecida.");
        When(c => Enum.IsDefined(c.Maquina.Tipo), () =>
        {
            RuleFor(c => c.Maquina).Must(m => m.Ficha.All(f => f.Value is >= 0 and <= 10_000_000 && Info(m).Ficha.Any(x => x.Chave == f.Key))).WithName("Ficha")
                .WithMessage("A ficha técnica tem um dado que não é deste tipo de máquina, ou um valor negativo.").When(c => c.Maquina.Ficha is not null);
            RuleFor(c => c.Maquina.Ficha).NotNull().WithName("Ficha");
            RuleFor(c => c.Maquina.LinhaId).NotNull().When(c => Info(c.Maquina).Conjunto).WithMessage("Escolha a onduladeira de que este conjunto faz parte.");
            RuleFor(c => c.Maquina.LinhaId).Null().When(c => !Info(c.Maquina).Conjunto).WithMessage("Só os conjuntos da onduladeira fazem parte de uma linha.");
            When(c => !Info(c.Maquina).Conjunto, () =>
            {
                RuleFor(c => c.Maquina.Velocidade).NotNull().WithMessage("Informe a velocidade de trabalho.");
                RuleFor(c => c.Maquina).Must(m => m.Operacoes.HasFlag(Info(m).Padrao) && (m.Operacoes & ~Info(m).Possiveis) == 0).WithName("Operações").WithMessage("As operações não combinam com o tipo da máquina.");
                RuleFor(c => c.Maquina.Cores).GreaterThan(0).When(c => c.Maquina.Operacoes.HasFlag(Operacao.IMPRIMIR)).WithMessage("Informe quantas cores a máquina imprime.");
                RuleFor(c => c.Maquina.Ondas).NotEqual(OndasAceitas.NENHUMA).When(c => Info(c.Maquina).UsaOndas).WithMessage("Marque ao menos uma onda.");
                RuleFor(c => c.Maquina.LarguraMax).NotNull().When(c => c.Maquina.Tipo == TipoMaquina.ONDULADEIRA).WithMessage("Informe a largura útil da onduladeira.");
            });
        });
    }

    private static InfoMaquina Info(MaquinaDto m) => CatalogoMaquinas.De(m.Tipo);
}

public sealed class MaquinasHandler(IMaquinaRepository maquinas) :
    IRequestHandler<ListarMaquinas, Resultado<IReadOnlyList<MaquinaDto>>>, IRequestHandler<ObterMaquina, Resultado<MaquinaDto>>, IRequestHandler<SalvarMaquina, Resultado<long>>
{
    public async Task<Resultado<IReadOnlyList<MaquinaDto>>> Handle(ListarMaquinas q, CancellationToken ct) => Resultado.De(await maquinas.ListarAsync(q.Inativas, ct));

    public async Task<Resultado<MaquinaDto>> Handle(ObterMaquina q, CancellationToken ct) => await maquinas.ObterAsync(q.Id, ct) is { } m ? m : Erro.NaoEncontrado("Máquina");

    public async Task<Resultado<long>> Handle(SalvarMaquina c, CancellationToken ct)
    {
        var info = CatalogoMaquinas.De(c.Maquina.Tipo);
        var m = c.Maquina with { Codigo = c.Maquina.Codigo.Trim().ToUpperInvariant(), Nome = c.Maquina.Nome.Trim(), Operacoes = info.Conjunto ? Operacao.NENHUMA : c.Maquina.Operacoes, Cores = c.Maquina.Operacoes.HasFlag(Operacao.IMPRIMIR) ? c.Maquina.Cores : 0 };
        if (await maquinas.CodigoEmUsoAsync(m.Codigo, m.Id == 0 ? null : m.Id, ct)) return Erro.Conflito("codigo_em_uso", "Já existe uma máquina com este código.");
        if (m.LinhaId is { } linha && (await maquinas.ObterAsync(linha, ct))?.Tipo != TipoMaquina.ONDULADEIRA) return Erro.Regra("linha_invalida", "O conjunto precisa fazer parte de uma onduladeira.");
        if (m.Id == 0) return await maquinas.InserirAsync(m, ct);
        if (await maquinas.ObterAsync(m.Id, ct) is not { } atual) return Erro.NaoEncontrado("Máquina");
        if (atual.Tipo != m.Tipo) return Erro.Regra("tipo_fixo", "O tipo da máquina não pode ser trocado. Inative esta e cadastre outra.");
        await maquinas.AtualizarAsync(m, ct);
        return m.Id;
    }
}
