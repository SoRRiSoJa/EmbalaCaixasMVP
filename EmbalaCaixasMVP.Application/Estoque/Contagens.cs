using EmbalaCaixasMVP.Application.Producao;
using EmbalaCaixasMVP.Domain.Estoque;

namespace EmbalaCaixasMVP.Application.Estoque;

public sealed record ContagemResumo
{
    public long Id { get; init; }
    public AlvoContagem Alvo { get; init; }
    public SituacaoContagem Situacao { get; init; }
    public DateTime CriadaEm { get; init; }
    public string CriadaPor { get; init; } = "";
    public DateTime? EncerradaEm { get; init; }
    public string? EncerradaPor { get; init; }
    public int Itens { get; init; }
    public int Contados { get; init; }
    /// <summary>Nulo enquanto a contagem está aberta, para quem conta não saber antes.</summary>
    public int? Diferencas { get; init; }
}

public sealed record ContagemItemDto
{
    public long Id { get; init; }
    public long? LoteId { get; init; }
    public long? BobinaId { get; init; }
    /// <summary>Número do lote ou código da bobina.</summary>
    public string Numero { get; init; } = "";
    /// <summary>Código do produto ou do papel.</summary>
    public string Codigo { get; init; } = "";
    public string Descricao { get; init; } = "";
    public string? Endereco { get; init; }
    public ClasseGiro Classe { get; init; }
    public int? Contado { get; init; }
    public string? ContadoPor { get; init; }
    public DateTime? ContadoEm { get; init; }
    /// <summary>Saldo na hora da contagem. Só o administrador vê antes de encerrar.</summary>
    public int? Sistema { get; init; }
    public bool Ajustado { get; init; }
    public int? Diferenca => Contado - Sistema;
}

public sealed record ContagemDto(ContagemResumo Resumo, IReadOnlyList<ContagemItemDto> Itens);

/// <summary>Contagens dos últimos 90 dias: quantos itens foram contados e quantos bateram.</summary>
public sealed record AcertoContagem(int Contados, int Certos);

public sealed record PainelContagens(Pagina<ContagemResumo> Lista, AcertoContagem Acerto);

/// <summary>Lote ou bobina que pode entrar na contagem.</summary>
public sealed record CandidatoContagem
{
    public long Id { get; init; }
    /// <summary>Produto ou papel.</summary>
    public long ItemId { get; init; }
    /// <summary>Última contagem ou, sem nenhuma, a entrada no sistema.</summary>
    public DateTime Desde { get; init; }
}

public interface IContagemRepository
{
    Task<Pagina<ContagemResumo>> ListarAsync(Paginacao pagina, CancellationToken ct);
    Task<AcertoContagem> AcertoAsync(DateTimeOffset desde, CancellationToken ct);
    Task<ContagemResumo?> ObterAsync(long id, CancellationToken ct);
    Task<IReadOnlyList<ContagemItemDto>> ItensAsync(long id, CancellationToken ct);
    /// <summary>Com saldo e fora de outra contagem aberta.</summary>
    Task<IReadOnlyList<CandidatoContagem>> CandidatosAsync(AlvoContagem alvo, string? endereco, CancellationToken ct);
    Task<long> CriarAsync(AlvoContagem alvo, IReadOnlyCollection<(long Id, ClasseGiro Classe)> itens, long usuarioId, CancellationToken ct);
    /// <summary>Alvo e situação, com a linha travada.</summary>
    Task<(AlvoContagem Alvo, SituacaoContagem Situacao)?> TravarAsync(long id, CancellationToken ct);
    /// <summary>Grava o que foi contado e o saldo do sistema neste momento. Devolve quantos itens eram da contagem.</summary>
    Task<int> AnotarAsync(long id, IReadOnlyCollection<ItemContado> itens, long usuarioId, CancellationToken ct);
    Task MarcarAjustadosAsync(IReadOnlyCollection<long> itens, CancellationToken ct);
    Task EncerrarAsync(long id, SituacaoContagem situacao, long usuarioId, CancellationToken ct);
}

public sealed record ListarContagens(Paginacao Paginacao) : IQuery<PainelContagens>;
public sealed record ObterContagem(long Id) : IQuery<ContagemDto>;
/// <summary>Escolhe o que contar: primeiro o que está mais atrasado para a sua classe.</summary>
/// <param name="Endereco">Início do endereço, para contar uma rua só. Vazio é o galpão todo.</param>
public sealed record CriarContagem(AlvoContagem Alvo, int Quantidade, string? Endereco) : ICommand<long>;
public sealed record ItemContado(long ItemId, int Contado);
public sealed record AnotarContagem(long Id, IReadOnlyList<ItemContado> Itens) : ICommand<Nada>;
/// <summary>Encerra e acerta o saldo dos itens escolhidos. Diferença não escolhida fica só registrada.</summary>
public sealed record FecharContagem(long Id, IReadOnlyList<long> Ajustar) : ICommand<Nada>;
public sealed record CancelarContagem(long Id) : ICommand<Nada>;

public sealed class CriarContagemValidator : AbstractValidator<CriarContagem>
{
    public CriarContagemValidator()
    {
        RuleFor(c => c.Alvo).IsInEnum().WithName("O que contar");
        RuleFor(c => c.Quantidade).InclusiveBetween(1, 50).WithName("Quantidade");
        RuleFor(c => c.Endereco).MaximumLength(EnderecoGalpao.Tamanho).WithName("Endereço no galpão");
    }
}

public sealed class AnotarContagemValidator : AbstractValidator<AnotarContagem>
{
    public AnotarContagemValidator()
    {
        RuleFor(c => c.Itens).NotEmpty().WithMessage("Informe a quantidade de pelo menos um item.").Must(i => i is null || i.Select(x => x.ItemId).Distinct().Count() == i.Count).WithMessage("Há item repetido na contagem.");
        RuleForEach(c => c.Itens).Must(i => i.Contado is >= 0 and <= 100_000).WithMessage("A quantidade contada deve ficar entre 0 e 100.000.");
    }
}

public sealed class FecharContagemValidator : AbstractValidator<FecharContagem>
{
    public FecharContagemValidator() => RuleFor(c => c.Ajustar).NotNull();
}

public sealed class ContagemHandler(IContagemRepository contagens, IAnaliseRepository analise, IEstoqueRepository estoque, IPapelRepository papeis, FilaServico fila, IUsuarioAtual usuario, IRelogio relogio) :
    IRequestHandler<ListarContagens, Resultado<PainelContagens>>, IRequestHandler<ObterContagem, Resultado<ContagemDto>>, IRequestHandler<CriarContagem, Resultado<long>>,
    IRequestHandler<AnotarContagem, Resultado<Nada>>, IRequestHandler<FecharContagem, Resultado<Nada>>, IRequestHandler<CancelarContagem, Resultado<Nada>>
{
    private DateTimeOffset Inicio => relogio.Agora.AddDays(-Giro.Janela);

    public async Task<Resultado<PainelContagens>> Handle(ListarContagens q, CancellationToken ct) => new PainelContagens(await contagens.ListarAsync(q.Paginacao, ct), await contagens.AcertoAsync(Inicio, ct));

    public async Task<Resultado<ContagemDto>> Handle(ObterContagem q, CancellationToken ct)
    {
        if (await contagens.ObterAsync(q.Id, ct) is not { } resumo) return Erro.NaoEncontrado("Contagem");
        var itens = await contagens.ItensAsync(q.Id, ct);
        // Quem conta não recebe o saldo: saber o número esperado influencia a contagem.
        if (resumo.Situacao == SituacaoContagem.ABERTA && usuario.Nivel != NivelAcesso.ADMINISTRADOR) itens = [.. itens.Select(i => i with { Sistema = null })];
        return new ContagemDto(resumo, itens);
    }

    public async Task<Resultado<long>> Handle(CriarContagem c, CancellationToken ct)
    {
        // A trava da fila também impede que duas contagens escolham o mesmo item.
        await fila.TravarAsync(ct);
        var candidatos = await contagens.CandidatosAsync(c.Alvo, EnderecoGalpao.Normalizar(c.Endereco), ct);
        if (candidatos.Count == 0) return Erro.Regra("nada_para_contar", "Não há o que contar: nada com saldo neste endereço, ou já está em outra contagem aberta.");
        var classes = Giro.Classificar((await analise.SaidasAsync(c.Alvo, Inicio, ct)).Select(s => (s.Id, s.Peso)));
        var agora = relogio.Agora.UtcDateTime;
        var escolhidos = candidatos.Select(x => (x.Id, Classe: classes.GetValueOrDefault(x.ItemId, ClasseGiro.C), Dias: (int)(agora - x.Desde).TotalDays))
            .OrderByDescending(x => Giro.AtrasoDaContagem(x.Classe, x.Dias)).ThenBy(x => x.Classe).ThenBy(x => x.Id).Take(c.Quantidade).Select(x => (x.Id, x.Classe)).ToList();
        return await contagens.CriarAsync(c.Alvo, escolhidos, usuario.Id, ct);
    }

    public async Task<Resultado<Nada>> Handle(AnotarContagem c, CancellationToken ct)
    {
        if (await AbertaAsync(c.Id, ct) is { Sucesso: false } recusa) return recusa.Erro!;
        return await contagens.AnotarAsync(c.Id, c.Itens, usuario.Id, ct) == c.Itens.Count ? Nada.Valor : Erro.Regra("item_de_outra_contagem", "Há item que não é desta contagem. Abra a contagem de novo.");
    }

    public async Task<Resultado<Nada>> Handle(FecharContagem c, CancellationToken ct)
    {
        await fila.TravarAsync(ct);
        var aberta = await AbertaAsync(c.Id, ct);
        if (!aberta.Sucesso) return aberta.Erro!;
        var itens = await contagens.ItensAsync(c.Id, ct);
        if (itens.All(i => i.Contado is null)) return Erro.Regra("nada_contado", "Nenhum item foi contado. Cancele a contagem, se não for usar.");
        var ajustar = itens.Where(i => c.Ajustar.Contains(i.Id) && i.Diferenca is not null and not 0).ToList();

        var acerto = aberta.Valor == AlvoContagem.LOTES ? await AjustarLotesAsync(c.Id, ajustar, ct) : await AjustarBobinasAsync(c.Id, ajustar, ct);
        if (!acerto.Sucesso) return acerto;
        await contagens.MarcarAjustadosAsync([.. ajustar.Select(i => i.Id)], ct);
        await contagens.EncerrarAsync(c.Id, SituacaoContagem.FECHADA, usuario.Id, ct);
        return Nada.Valor;
    }

    public async Task<Resultado<Nada>> Handle(CancelarContagem c, CancellationToken ct)
    {
        if (await AbertaAsync(c.Id, ct) is { Sucesso: false } recusa) return recusa.Erro!;
        await contagens.EncerrarAsync(c.Id, SituacaoContagem.CANCELADA, usuario.Id, ct);
        return Nada.Valor;
    }

    private async Task<Resultado<AlvoContagem>> AbertaAsync(long id, CancellationToken ct) => await contagens.TravarAsync(id, ct) switch
    {
        null => Erro.NaoEncontrado("Contagem"),
        (var alvo, SituacaoContagem.ABERTA) => alvo,
        _ => Erro.Regra("contagem_encerrada", "Esta contagem já foi encerrada.")
    };

    // A diferença é somada ao saldo de agora: o que entrou ou saiu depois de contar continua valendo.
    private async Task<Resultado<Nada>> AjustarLotesAsync(long contagem, IReadOnlyCollection<ContagemItemDto> itens, CancellationToken ct)
    {
        if (itens.Count == 0) return Nada.Valor;
        var lotes = await estoque.TravarAsync([.. itens.Select(i => i.LoteId!.Value)], ct);
        var (movimentos, aumentaram) = (new List<NovoMovimento>(), new HashSet<long>());
        foreach (var i in itens)
        {
            var (lote, diferenca) = (lotes.Single(l => l.Id == i.LoteId), i.Diferenca!.Value);
            if (lote.Saldo + diferenca < 0) return Negativo("O lote", lote.Numero);
            if (lote.Ajustar(lote.Saldo + diferenca) is { Sucesso: false } recusa) return recusa;
            movimentos.Add(new(lote.Id, TipoMovimento.AJUSTE, diferenca, lote.Saldo, null, $"Contagem {contagem}", usuario.Id));
            if (diferenca > 0) aumentaram.Add(lote.CaixaId);
        }
        await estoque.GravarAsync(lotes, ct);
        await estoque.MovimentarAsync(movimentos, ct);
        await fila.AtenderAsync(aumentaram, ct);
        return Nada.Valor;
    }

    private async Task<Resultado<Nada>> AjustarBobinasAsync(long contagem, IReadOnlyCollection<ContagemItemDto> itens, CancellationToken ct)
    {
        if (itens.Count == 0) return Nada.Valor;
        var bobinas = await papeis.TravarAsync([.. itens.Select(i => i.BobinaId!.Value)], ct);
        foreach (var i in itens)
        {
            var (bobina, diferenca) = (bobinas.Single(b => b.Id == i.BobinaId), i.Diferenca!.Value);
            if (bobina.SaldoKg + diferenca < 0) return Negativo("A bobina", bobina.Codigo);
            bobina.Ajustar(bobina.SaldoKg + diferenca);
            await papeis.GravarAsync(bobina, ct);
            await papeis.MovimentarAsync(new(bobina.Id, TipoMovimentoPapel.AJUSTE, diferenca, bobina.SaldoKg, null, $"Contagem {contagem}", usuario.Id), ct);
        }
        return Nada.Valor;
    }

    private static Erro Negativo(string oQue, string numero) => Erro.Regra("saldo_negativo", $"{oQue} {numero} teve saída depois da contagem, e o acerto deixaria o saldo negativo. Conte de novo.");
}
