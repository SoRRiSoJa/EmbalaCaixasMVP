using EmbalaCaixasMVP.Application.Cadastros;
using EmbalaCaixasMVP.Domain.Producao;

namespace EmbalaCaixasMVP.Application.Estoque;

/// <summary>Os papéis de uma chapa, de fora para dentro. Vários produtos usam a mesma.</summary>
public sealed record ComposicaoDto
{
    public long Id { get; init; }
    public string Codigo { get; init; } = "";
    public string Descricao { get; init; } = "";
    public TipoOnda Onda { get; init; }
    public bool Ativo { get; init; } = true;
    /// <summary>Papel de cada camada.</summary>
    public IReadOnlyList<long> Papeis { get; init; } = [];
    // Só leitura.
    public IReadOnlyList<CamadaDto> Camadas { get; init; } = [];
    /// <summary>Peso do metro quadrado, pelos papéis e pela ondulação.</summary>
    public int Gramatura { get; init; }
    public int Largura { get; init; }
    public int Produtos { get; init; }
}

public sealed record CamadaDto
{
    public long ComposicaoId { get; init; }
    public long PapelId { get; init; }
    public string Codigo { get; init; } = "";
    public string Descricao { get; init; } = "";
    public UsoPapel Uso { get; init; }
    public int Gramatura { get; init; }
    public int Largura { get; init; }
    public Camada Camada => new(Uso, Gramatura, Largura);
}

public interface IComposicaoRepository
{
    Task<IReadOnlyList<ComposicaoDto>> ListarAsync(bool inativas, CancellationToken ct);
    Task<ComposicaoDto?> ObterAsync(long id, CancellationToken ct);
    Task<bool> CodigoEmUsoAsync(string codigo, long? excetoId, CancellationToken ct);
    /// <summary>Insere quando o Id é zero e troca as camadas. Nulo quando não existe.</summary>
    Task<long?> SalvarAsync(ComposicaoDto composicao, CancellationToken ct);
}

public sealed record ListarComposicoes(bool Inativas) : IQuery<IReadOnlyList<ComposicaoDto>>;
public sealed record ObterComposicao(long Id) : IQuery<ComposicaoDto>;
/// <summary>Cria quando o Id é zero.</summary>
public sealed record SalvarComposicao(ComposicaoDto Composicao) : ICommand<long>;

public sealed class SalvarComposicaoValidator : AbstractValidator<SalvarComposicao>
{
    public SalvarComposicaoValidator()
    {
        RuleFor(c => c.Composicao.Codigo).NotEmpty().MaximumLength(20).WithName("Código");
        RuleFor(c => c.Composicao.Descricao).NotEmpty().MaximumLength(120).WithName("Descrição");
        RuleFor(c => c.Composicao.Onda).IsInEnum().WithName("Onda");
        RuleFor(c => c.Composicao.Papeis).NotEmpty().WithMessage("Escolha os papéis da chapa.");
    }
}

public sealed class ComposicoesHandler(IComposicaoRepository composicoes, IPapelRepository papeis, IParametrosRepository parametros) :
    IRequestHandler<ListarComposicoes, Resultado<IReadOnlyList<ComposicaoDto>>>, IRequestHandler<ObterComposicao, Resultado<ComposicaoDto>>, IRequestHandler<SalvarComposicao, Resultado<long>>
{
    public async Task<Resultado<IReadOnlyList<ComposicaoDto>>> Handle(ListarComposicoes q, CancellationToken ct)
    {
        var fatores = (await parametros.ObterAsync(ct)).Fatores;
        return Resultado.De<IReadOnlyList<ComposicaoDto>>([.. (await composicoes.ListarAsync(q.Inativas, ct)).Select(c => ComPeso(c, fatores))]);
    }

    public async Task<Resultado<ComposicaoDto>> Handle(ObterComposicao q, CancellationToken ct) =>
        await composicoes.ObterAsync(q.Id, ct) is { } c ? ComPeso(c, (await parametros.ObterAsync(ct)).Fatores) : Erro.NaoEncontrado("Composição");

    private static ComposicaoDto ComPeso(ComposicaoDto c, FatoresOnda f) => c with { Gramatura = Composicao.Gramatura(c.Onda, [.. c.Camadas.Select(x => x.Camada)], f), Largura = c.Camadas[0].Largura };

    public async Task<Resultado<long>> Handle(SalvarComposicao c, CancellationToken ct)
    {
        var nova = c.Composicao with { Codigo = c.Composicao.Codigo.Trim().ToUpperInvariant(), Descricao = c.Composicao.Descricao.Trim() };
        var todos = (await papeis.ListarAsync(null, true, ct)).ToDictionary(p => p.Id);
        if (nova.Papeis.Any(p => !todos.ContainsKey(p))) return Erro.NaoEncontrado("Papel");
        if (Composicao.Problema(nova.Onda, [.. nova.Papeis.Select(p => new Camada(todos[p].Uso, todos[p].Gramatura, todos[p].Largura))]) is { } problema) return Erro.Regra("composicao_invalida", problema);
        if (await composicoes.CodigoEmUsoAsync(nova.Codigo, nova.Id == 0 ? null : nova.Id, ct)) return Erro.Conflito("codigo_em_uso", "Já existe uma composição com este código.");
        if (nova.Id > 0 && await composicoes.ObterAsync(nova.Id, ct) is { Produtos: > 0 } atual && atual.Onda != nova.Onda) return Erro.Regra("onda_em_uso", "Há produtos com esta composição: a onda não pode mudar. Cadastre outra.");
        return await composicoes.SalvarAsync(nova, ct) is { } id ? id : Erro.NaoEncontrado("Composição");
    }
}
