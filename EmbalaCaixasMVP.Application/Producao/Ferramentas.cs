using EmbalaCaixasMVP.Application.Cadastros;
using EmbalaCaixasMVP.Domain.Estoque;

namespace EmbalaCaixasMVP.Application.Producao;

/// <summary>Faca de corte e vinco ou clichê de impressão.</summary>
public sealed record FerramentaDto
{
    public long Id { get; init; }
    public string Codigo { get; init; } = "";
    public string Descricao { get; init; } = "";
    public TipoFerramenta Tipo { get; init; }
    public string? Endereco { get; init; }
    public SituacaoFerramenta Situacao { get; init; }
    /// <summary>Batidas entre uma revisão e outra. Nulo não avisa.</summary>
    public int? VidaBatidas { get; init; }
    /// <summary>Batidas que já tinha na última revisão ou no cadastro.</summary>
    public int BatidasAntes { get; init; }
    public string? Observacao { get; init; }
    public bool Ativo { get; init; } = true;
    /// <summary>Produtos feitos com ela.</summary>
    public IReadOnlyList<long> Produtos { get; init; } = [];
    // Só leitura.
    public IReadOnlyList<string> Codigos { get; init; } = [];
    public DateTime RevisadaEm { get; init; }
    /// <summary>Chapas que passaram por ela desde a revisão, pelas etapas concluídas.</summary>
    public int Batidas { get; init; }
    public bool RevisaoVencida => VidaBatidas is { } v && Batidas >= v;
}

public interface IFerramentaRepository
{
    Task<IReadOnlyList<FerramentaDto>> ListarAsync(string? busca, bool inativas, CancellationToken ct);
    Task<FerramentaDto?> ObterAsync(long id, CancellationToken ct);
    Task<bool> CodigoEmUsoAsync(string codigo, long? excetoId, CancellationToken ct);
    /// <summary>Insere quando o Id é zero e troca a lista de produtos. Nulo quando não existe.</summary>
    Task<long?> SalvarAsync(FerramentaDto ferramenta, CancellationToken ct);
    Task<bool> MudarSituacaoAsync(long id, SituacaoFerramenta situacao, CancellationToken ct);
    /// <summary>Zera as batidas e deixa disponível.</summary>
    Task<bool> RevisarAsync(long id, CancellationToken ct);
}

public sealed record ListarFerramentas(string? Busca, bool Inativas) : IQuery<IReadOnlyList<FerramentaDto>>;
public sealed record ObterFerramenta(long Id) : IQuery<FerramentaDto>;
/// <summary>Cria quando o Id é zero.</summary>
public sealed record SalvarFerramenta(FerramentaDto Ferramenta) : ICommand<long>;
/// <summary>Manda para a manutenção ou traz de volta.</summary>
public sealed record MudarSituacaoFerramenta(long Id, SituacaoFerramenta Situacao) : ICommand<Nada>;
/// <summary>A ferramenta foi revisada: a contagem de batidas recomeça.</summary>
public sealed record RevisarFerramenta(long Id) : ICommand<Nada>;

public sealed class SalvarFerramentaValidator : AbstractValidator<SalvarFerramenta>
{
    public SalvarFerramentaValidator()
    {
        RuleFor(c => c.Ferramenta.Codigo).NotEmpty().MaximumLength(20).WithName("Código");
        RuleFor(c => c.Ferramenta.Descricao).NotEmpty().MaximumLength(120).WithName("Descrição");
        RuleFor(c => c.Ferramenta.Tipo).IsInEnum().WithName("Tipo");
        RuleFor(c => c.Ferramenta.Situacao).IsInEnum().WithName("Situação");
        RuleFor(c => c.Ferramenta.Endereco).MaximumLength(EnderecoGalpao.Tamanho).WithName("Endereço");
        RuleFor(c => c.Ferramenta.VidaBatidas).InclusiveBetween(1, 100_000_000).WithName("Batidas entre revisões");
        RuleFor(c => c.Ferramenta.BatidasAntes).InclusiveBetween(0, 100_000_000).WithName("Batidas que já tem");
        RuleFor(c => c.Ferramenta.Observacao).MaximumLength(500).WithName("Observação");
    }
}

public sealed class MudarSituacaoFerramentaValidator : AbstractValidator<MudarSituacaoFerramenta>
{
    public MudarSituacaoFerramentaValidator() => RuleFor(c => c.Situacao).IsInEnum().WithName("Situação");
}

public sealed class FerramentasHandler(IFerramentaRepository ferramentas, ICaixaRepository caixas) :
    IRequestHandler<ListarFerramentas, Resultado<IReadOnlyList<FerramentaDto>>>, IRequestHandler<ObterFerramenta, Resultado<FerramentaDto>>, IRequestHandler<SalvarFerramenta, Resultado<long>>,
    IRequestHandler<MudarSituacaoFerramenta, Resultado<Nada>>, IRequestHandler<RevisarFerramenta, Resultado<Nada>>
{
    public async Task<Resultado<IReadOnlyList<FerramentaDto>>> Handle(ListarFerramentas q, CancellationToken ct) => Resultado.De(await ferramentas.ListarAsync(q.Busca, q.Inativas, ct));
    public async Task<Resultado<FerramentaDto>> Handle(ObterFerramenta q, CancellationToken ct) => await ferramentas.ObterAsync(q.Id, ct) is { } f ? f : Erro.NaoEncontrado("Ferramenta");

    public async Task<Resultado<long>> Handle(SalvarFerramenta c, CancellationToken ct)
    {
        var f = c.Ferramenta with { Codigo = c.Ferramenta.Codigo.Trim().ToUpperInvariant(), Descricao = c.Ferramenta.Descricao.Trim(), Endereco = EnderecoGalpao.Normalizar(c.Ferramenta.Endereco), Produtos = [.. c.Ferramenta.Produtos.Distinct()] };
        if (await ferramentas.CodigoEmUsoAsync(f.Codigo, f.Id == 0 ? null : f.Id, ct)) return Erro.Conflito("codigo_em_uso", "Já existe uma ferramenta com este código.");
        var produtos = (await caixas.ListarAsync(null, true, ct)).ToDictionary(p => p.Id);
        foreach (var id in f.Produtos)
        {
            if (!produtos.TryGetValue(id, out var p)) return Erro.NaoEncontrado("Produto");
            if (f.Tipo == TipoFerramenta.FACA && p.Modelo != ModeloCaixa.CORTE_VINCO) return Erro.Regra("produto_sem_faca", $"{p.Codigo} não é de corte e vinco: não usa faca.");
            if (f.Tipo == TipoFerramenta.CLICHE && p.CoresImpressao == 0) return Erro.Regra("produto_sem_impressao", $"{p.Codigo} não tem impressão: não usa clichê.");
        }
        return await ferramentas.SalvarAsync(f, ct) is { } salvo ? salvo : Erro.NaoEncontrado("Ferramenta");
    }

    public async Task<Resultado<Nada>> Handle(MudarSituacaoFerramenta c, CancellationToken ct) => await ferramentas.MudarSituacaoAsync(c.Id, c.Situacao, ct) ? Nada.Valor : Erro.NaoEncontrado("Ferramenta");
    public async Task<Resultado<Nada>> Handle(RevisarFerramenta c, CancellationToken ct) => await ferramentas.RevisarAsync(c.Id, ct) ? Nada.Valor : Erro.NaoEncontrado("Ferramenta");
}
