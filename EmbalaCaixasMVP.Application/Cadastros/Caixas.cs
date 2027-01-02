using EmbalaCaixasMVP.Application.Estoque;
using EmbalaCaixasMVP.Domain.Cadastros;

namespace EmbalaCaixasMVP.Application.Cadastros;

/// <summary>Modelo de caixa e o fardo em que ela é vendida. Medidas em milímetros, peso do fardo em gramas.</summary>
public sealed record CaixaDto
{
    public long Id { get; init; }
    public string Codigo { get; init; } = "";
    public string Descricao { get; init; } = "";
    public ModeloCaixa Modelo { get; init; }
    public CorCapa Cor { get; init; }
    /// <summary>Capa com resina, que resiste à umidade.</summary>
    public bool Resina { get; init; }
    public TipoOnda Onda { get; init; }
    public int Comprimento { get; init; }
    public int Largura { get; init; }
    public int Altura { get; init; }
    public int Gramatura { get; init; }
    public int CaixasPorFardo { get; init; }
    public int FardoComprimento { get; init; }
    public int FardoLargura { get; init; }
    public int FardoAltura { get; init; }
    public int FardoPeso { get; init; }
    public int EmpilhamentoMaximo { get; init; } = 10;
    public bool PodeTombar { get; init; }
    public bool Ativo { get; init; } = true;
    /// <summary>Preço por peça. Nulo usa a tabela por metro quadrado.</summary>
    public decimal? Preco { get; init; }
    /// <summary>Zero é sem impressão.</summary>
    public int CoresImpressao { get; init; }
    public Fechamento Fechamento { get; init; }
    /// <summary>Chapa que entra na faca, no corte e vinco. Nos outros tipos, sai das medidas do produto.</summary>
    public int? ChapaComprimento { get; init; }
    /// <summary>Dimensão no sentido das ondas.</summary>
    public int? ChapaLargura { get; init; }
    public int PecasPorChapa { get; init; } = 1;
    /// <summary>Sai da produção sobre paletes.</summary>
    public bool Paletizar { get; init; }
    /// <summary>Fardos livres que a fábrica quer ter sempre. Zero é sem mínimo.</summary>
    public int EstoqueMinimo { get; init; }
    /// <summary>Dias entre decidir produzir e ter os fardos no galpão.</summary>
    public int ReposicaoDias { get; init; } = 5;
    /// <summary>Papéis da chapa. Nulo: o papel deste produto não é previsto.</summary>
    public long? ComposicaoId { get; init; }
    /// <summary>Uma por unidade de impressão. Vazio: a tinta não é prevista.</summary>
    public IReadOnlyList<TintaDaCaixa> Tintas { get; init; } = [];
    // Só leitura, da composição.
    public string? Composicao { get; init; }
    public int? PapelLargura { get; init; }
    /// <summary>Papelão gasto em uma peça.</summary>
    public decimal AreaM2 => FardoPadrao.AreaM2(Modelo, Comprimento, Largura, Altura, Math.Max(Gramatura, 1), FardoPeso, Math.Max(CaixasPorFardo, 1));
}

/// <param name="Ordem">Unidade de impressão em que a tinta entra.</param>
/// <param name="CoberturaPct">Parte da peça aberta que esta tinta cobre.</param>
public sealed record TintaDaCaixa(int Ordem, long TintaId, decimal CoberturaPct);

public interface ICaixaRepository
{
    Task<IReadOnlyList<CaixaDto>> ListarAsync(string? busca, bool inativas, CancellationToken ct);
    Task<CaixaDto?> ObterAsync(long id, CancellationToken ct);
    Task<bool> CodigoEmUsoAsync(string codigo, long? excetoId, CancellationToken ct);
    Task<long> InserirAsync(CaixaDto caixa, CancellationToken ct);
    Task<bool> AtualizarAsync(CaixaDto caixa, CancellationToken ct);
}

public sealed record ListarCaixas(string? Busca, bool Inativas) : IQuery<IReadOnlyList<CaixaDto>>;
public sealed record ObterCaixa(long Id) : IQuery<CaixaDto>;
/// <summary>Cria quando o Id é zero.</summary>
public sealed record SalvarCaixa(CaixaDto Caixa) : ICommand<long>;
/// <summary>Medidas e peso esperados do fardo. Gramatura zero usa a mais comum para a onda.</summary>
public sealed record SugerirFardo(int Comprimento, int Largura, int Altura, TipoOnda Onda, int Gramatura, int CaixasPorFardo, ModeloCaixa Modelo = ModeloCaixa.MALETA) : IQuery<FardoSugerido>;
public sealed record FardoSugerido(int Comprimento, int Largura, int Altura, int PesoGramas, int Gramatura);

public sealed class SalvarCaixaValidator : AbstractValidator<SalvarCaixa>
{
    public SalvarCaixaValidator()
    {
        RuleFor(c => c.Caixa.Codigo).NotEmpty().MaximumLength(20).WithName("Código");
        RuleFor(c => c.Caixa.Descricao).NotEmpty().MaximumLength(120).WithName("Descrição");
        RuleFor(c => c.Caixa.Onda).IsInEnum().WithName("Onda");
        RuleFor(c => c.Caixa.Comprimento).InclusiveBetween(50, 3000).WithName("Comprimento da caixa (mm)");
        RuleFor(c => c.Caixa.Largura).InclusiveBetween(50, 3000).WithName("Largura da caixa (mm)");
        RuleFor(c => c.Caixa.Altura).InclusiveBetween(20, 3000).When(c => c.Caixa.Modelo != ModeloCaixa.CHAPA).WithName("Altura da caixa (mm)");
        RuleFor(c => c.Caixa.Modelo).IsInEnum().WithName("Modelo");
        RuleFor(c => c.Caixa.Cor).IsInEnum().WithName("Cor");
        RuleFor(c => c.Caixa.Preco).GreaterThan(0).LessThanOrEqualTo(99_999).WithName("Preço por peça");
        RuleFor(c => c.Caixa.Gramatura).InclusiveBetween(100, 3000).WithName("Gramatura");
        RuleFor(c => c.Caixa.CaixasPorFardo).InclusiveBetween(1, 500).WithName("Caixas por fardo");
        RuleFor(c => c.Caixa.FardoComprimento).InclusiveBetween(50, 6000).WithName("Comprimento do fardo (mm)");
        RuleFor(c => c.Caixa.FardoLargura).InclusiveBetween(50, 6000).WithName("Largura do fardo (mm)");
        RuleFor(c => c.Caixa.FardoAltura).InclusiveBetween(10, 3000).WithName("Altura do fardo (mm)");
        RuleFor(c => c.Caixa.FardoPeso).InclusiveBetween(100, 2_000_000).WithName("Peso do fardo (g)");
        RuleFor(c => c.Caixa.CoresImpressao).InclusiveBetween(0, 12).WithName("Cores da impressão");
        RuleFor(c => c.Caixa.Fechamento).IsInEnum().WithName("Fechamento");
        RuleFor(c => c.Caixa.PecasPorChapa).InclusiveBetween(1, 200).WithName("Peças por chapa");
        RuleFor(c => c.Caixa.ChapaComprimento).InclusiveBetween(50, 10_000).WithName("Comprimento da chapa (mm)");
        RuleFor(c => c.Caixa.ChapaLargura).InclusiveBetween(50, 10_000).WithName("Largura da chapa (mm)");
        RuleFor(c => c.Caixa).Must(c => c.ChapaComprimento is null == c.ChapaLargura is null).WithName("Chapa").WithMessage("Informe o comprimento e a largura da chapa, ou deixe os dois em branco.");
        RuleFor(c => c.Caixa.EstoqueMinimo).InclusiveBetween(0, 100_000).WithName("Estoque mínimo");
        RuleFor(c => c.Caixa.ReposicaoDias).InclusiveBetween(1, 180).WithName("Prazo de reposição");
        RuleFor(c => c.Caixa.Tintas).Must((c, t) => t.Select(x => x.Ordem).Distinct().Count() == t.Count && t.All(x => x.Ordem >= 1 && x.Ordem <= c.Caixa.CoresImpressao)).WithName("Tintas")
            .WithMessage("Há mais tintas do que cores na impressão, ou duas na mesma unidade.");
        RuleForEach(c => c.Caixa.Tintas).Must(t => t.TintaId > 0 && t.CoberturaPct is > 0 and <= 100).WithName("Tintas").WithMessage("Em cada tinta, informe a cobertura, acima de 0 e até 100%.");
        RuleFor(c => c.Caixa.EmpilhamentoMaximo).InclusiveBetween(1, 50).WithName("Empilhamento máximo");
    }
}

public sealed class SugerirFardoValidator : AbstractValidator<SugerirFardo>
{
    public SugerirFardoValidator()
    {
        RuleFor(c => c.Comprimento).InclusiveBetween(50, 3000);
        RuleFor(c => c.Largura).InclusiveBetween(50, 3000);
        RuleFor(c => c.Altura).InclusiveBetween(20, 3000).When(c => c.Modelo != ModeloCaixa.CHAPA);
        RuleFor(c => c.Modelo).IsInEnum().NotEqual(ModeloCaixa.CORTE_VINCO).WithMessage("No corte e vinco, o tamanho do fardo depende da faca. Meça e pese um fardo pronto.");
        RuleFor(c => c.Onda).IsInEnum();
        RuleFor(c => c.Gramatura).InclusiveBetween(0, 3000);
        RuleFor(c => c.CaixasPorFardo).InclusiveBetween(1, 500).WithName("Caixas por fardo");
    }
}

public sealed class CaixasHandler(ICaixaRepository caixas, IComposicaoRepository composicoes, ITintaRepository tintas) :
    IRequestHandler<ListarCaixas, Resultado<IReadOnlyList<CaixaDto>>>, IRequestHandler<ObterCaixa, Resultado<CaixaDto>>,
    IRequestHandler<SalvarCaixa, Resultado<long>>, IRequestHandler<SugerirFardo, Resultado<FardoSugerido>>
{
    public async Task<Resultado<IReadOnlyList<CaixaDto>>> Handle(ListarCaixas q, CancellationToken ct) => Resultado.De(await caixas.ListarAsync(q.Busca, q.Inativas, ct));

    public async Task<Resultado<CaixaDto>> Handle(ObterCaixa q, CancellationToken ct) => await caixas.ObterAsync(q.Id, ct) is { } c ? c : Erro.NaoEncontrado("Caixa");

    public async Task<Resultado<long>> Handle(SalvarCaixa c, CancellationToken ct)
    {
        var caixa = c.Caixa with { Codigo = c.Caixa.Codigo.Trim().ToUpperInvariant(), Descricao = c.Caixa.Descricao.Trim(), Altura = c.Caixa.Modelo == ModeloCaixa.CHAPA ? 0 : c.Caixa.Altura };
        if (caixa.Modelo == ModeloCaixa.CHAPA) caixa = caixa with { Fechamento = Fechamento.NENHUM };
        if (caixa.Modelo != ModeloCaixa.CORTE_VINCO) caixa = caixa with { ChapaComprimento = null, ChapaLargura = null, PecasPorChapa = 1 };
        if (await caixas.CodigoEmUsoAsync(caixa.Codigo, caixa.Id == 0 ? null : caixa.Id, ct)) return Erro.Conflito("codigo_em_uso", "Já existe uma caixa com este código.");
        if (caixa.ComposicaoId is { } papeis)
        {
            if (await composicoes.ObterAsync(papeis, ct) is not { } composicao) return Erro.NaoEncontrado("Composição");
            if (composicao.Onda != caixa.Onda) return Erro.Regra("onda_diferente", $"A composição {composicao.Codigo} é de onda {composicao.Onda}, e o produto é de onda {caixa.Onda}.");
        }
        if (caixa.Tintas.Count > 0 && (await tintas.ListarAsync(true, ct)).Select(t => t.Id).ToHashSet() is var existentes && caixa.Tintas.Any(t => !existentes.Contains(t.TintaId))) return Erro.NaoEncontrado("Tinta");
        if (caixa.Id == 0) return await caixas.InserirAsync(caixa, ct);
        return await caixas.AtualizarAsync(caixa, ct) ? caixa.Id : Erro.NaoEncontrado("Caixa");
    }

    public Task<Resultado<FardoSugerido>> Handle(SugerirFardo q, CancellationToken ct)
    {
        var gramatura = q.Gramatura > 0 ? q.Gramatura : FardoPadrao.Gramatura(q.Onda);
        var f = q.Modelo == ModeloCaixa.CHAPA ? FardoPadrao.Chapas(q.Comprimento, q.Largura, q.Onda, gramatura, q.CaixasPorFardo) : FardoPadrao.Calcular(q.Comprimento, q.Largura, q.Altura, q.Onda, gramatura, q.CaixasPorFardo);
        return Task.FromResult<Resultado<FardoSugerido>>(new FardoSugerido(f.Comprimento, f.Largura, f.Altura, f.PesoGramas, gramatura));
    }
}
