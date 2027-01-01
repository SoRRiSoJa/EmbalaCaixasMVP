using EmbalaCaixasMVP.Application.Cadastros;
using EmbalaCaixasMVP.Application.Pedidos;
using EmbalaCaixasMVP.Domain.Producao;

namespace EmbalaCaixasMVP.Application.Producao;

/// <param name="MaquinaId">Nulo na chapa comprada e quando nenhuma máquina serve.</param>
/// <param name="Escolhida">A máquina foi escolhida por uma pessoa.</param>
/// <param name="Problema">Por que a etapa não pode ser feita assim.</param>
/// <param name="Trocas">Outras máquinas que fazem a primeira operação desta etapa.</param>
public sealed record EtapaDto(int Ordem, Operacao Operacoes, long? MaquinaId, string? Maquina, TipoMaquina? Tipo, int Quantidade, UnidadeProduto Unidade, decimal PreparoMinutos, decimal ProducaoMinutos, decimal Custo,
    bool ChapaComprada, bool Escolhida, string? Problema, IReadOnlyList<OpcaoMaquina> Trocas)
{
    public decimal Minutos => PreparoMinutos + ProducaoMinutos;
}

public sealed record OpcaoMaquina(long Id, string Nome);

/// <param name="Produzir">Fardos que faltam produzir. Zero quando o estoque atende.</param>
/// <param name="SemMedida">Falta a medida da chapa no cadastro: o tamanho não foi conferido e o tempo é aproximado.</param>
public sealed record ProcessoProduto(long CaixaId, string Codigo, string Descricao, int Produzir, int Pecas, bool SemMedida, IReadOnlyList<EtapaDto> Etapas)
{
    public bool Completo => Etapas.All(e => e.Problema is null);
    public decimal Minutos => Etapas.Sum(e => e.Minutos);
}

/// <param name="Gravado">O processo foi guardado na entrada na fila. Falso é uma prévia com as máquinas de agora.</param>
public sealed record ProcessoPedido(long PedidoId, bool Gravado, IReadOnlyList<ProcessoProduto> Produtos);

public sealed record TarefaMaquina(long PedidoId, string Cliente, DateOnly? EntregarAte, bool Urgente, long CaixaId, string Codigo, Operacao Operacoes, int Ordem, int Quantidade, UnidadeProduto Unidade, decimal PreparoMinutos, decimal ProducaoMinutos)
{
    public decimal Minutos => PreparoMinutos + ProducaoMinutos;
}

/// <param name="Aviso">Por que a máquina não pode trabalhar agora.</param>
public sealed record CargaMaquina(long Id, string Nome, TipoMaquina Tipo, string? Aviso, IReadOnlyList<TarefaMaquina> Tarefas)
{
    public decimal Minutos => Tarefas.Sum(t => t.Minutos);
}

public sealed record PendenciaProcesso(long PedidoId, string Cliente, string Codigo, Operacao Operacoes, string Problema);

/// <param name="Maquinas">Na ordem do processo. As tarefas seguem a ordem da fila.</param>
public sealed record CargaDasMaquinas(IReadOnlyList<CargaMaquina> Maquinas, IReadOnlyList<PendenciaProcesso> Pendencias);

public sealed record EtapaGravada(long PedidoId, long CaixaId, int Ordem, Operacao Operacoes, long? MaquinaId, Operacao Escolhida);

public interface IProcessoRepository
{
    Task<IReadOnlyList<EtapaGravada>> ListarAsync(IReadOnlyCollection<long> pedidos, CancellationToken ct);
    /// <summary>Troca as etapas de um produto do pedido.</summary>
    Task GravarAsync(long pedidoId, long caixaId, IReadOnlyList<Etapa> etapas, CancellationToken ct);
    Task ApagarAsync(long pedidoId, CancellationToken ct);
}

public sealed record ObterProcesso(long PedidoId) : IQuery<ProcessoPedido>;
/// <summary>Como um produto seria fabricado com as máquinas de agora.</summary>
public sealed record SimularProcesso(long CaixaId, int Fardos) : IQuery<ProcessoProduto>;
public sealed record ObterCargaDasMaquinas : IQuery<CargaDasMaquinas>;
/// <summary>Escolhe a máquina de uma operação e refaz o resto do caminho em volta dela.</summary>
public sealed record TrocarMaquina(long PedidoId, long CaixaId, Operacao Operacao, long MaquinaId) : ICommand<Nada>;
/// <summary>Esquece as trocas e escolhe de novo, com as máquinas de agora.</summary>
public sealed record RefazerProcesso(long PedidoId) : ICommand<Nada>;

public sealed class SimularProcessoValidator : AbstractValidator<SimularProcesso>
{
    public SimularProcessoValidator() => RuleFor(c => c.Fardos).InclusiveBetween(1, 100_000).WithName("Fardos");
}

public sealed class TrocarMaquinaValidator : AbstractValidator<TrocarMaquina>
{
    public TrocarMaquinaValidator() => RuleFor(c => c.Operacao).Must(o => o.Separar().Count() == 1 && Enum.IsDefined(o)).WithName("Operação").WithMessage("Informe uma operação só.");
}

/// <summary>Monta, guarda e confere por quais máquinas cada pedido passa.</summary>
public sealed class ProcessoServico(IMaquinaRepository maquinas, IProcessoRepository processos)
{
    public async Task<IReadOnlyList<MaquinaProducao>> MaquinasAsync(CancellationToken ct) => MaquinaDto.Etapas(await maquinas.ListarAsync(true, ct));

    /// <summary>Máquina inativa só serve para mostrar o que já foi gravado.</summary>
    private static IReadOnlyList<MaquinaProducao> Ativas(IReadOnlyList<MaquinaProducao> todas) => [.. todas.Where(m => m.Ativa)];

    public static ProdutoFabricado Produto(CaixaDto c)
    {
        (int, int)? chapa = c.Modelo switch
        {
            ModeloCaixa.MALETA => Domain.Cadastros.FardoPadrao.ChapaAberta(c.Comprimento, c.Largura, c.Altura),
            ModeloCaixa.CHAPA => (c.Comprimento, c.Largura),
            _ => c is { ChapaComprimento: { } x, ChapaLargura: { } y } ? (x, y) : null
        };
        return new(ProdutoFabricado.OperacoesDe(c.Modelo, c.CoresImpressao, c.Fechamento, c.Paletizar), c.Onda, chapa?.Item1, chapa?.Item2, c.Modelo != ModeloCaixa.MALETA,
            c.Modelo == ModeloCaixa.CORTE_VINCO ? c.PecasPorChapa : 1, c.CoresImpressao, c.CaixasPorFardo, c.FardoComprimento, c.FardoLargura, c.AreaM2);
    }

    /// <summary>Guarda o processo de cada produto do pedido, quando ele entra na fila.</summary>
    public async Task GravarAsync(long pedidoId, IEnumerable<(CaixaDto Caixa, int Fardos)> itens, CancellationToken ct)
    {
        var disponiveis = Ativas(await MaquinasAsync(ct));
        await processos.ApagarAsync(pedidoId, ct);
        foreach (var (caixa, fardos) in itens) await processos.GravarAsync(pedidoId, caixa.Id, Processo.Montar(Produto(caixa), fardos, disponiveis), ct);
    }

    public async Task<Resultado<Nada>> TrocarAsync(TrocarMaquina c, CaixaDto caixa, int fardos, CancellationToken ct)
    {
        var disponiveis = Ativas(await MaquinasAsync(ct));
        if (disponiveis.FirstOrDefault(m => m.Id == c.MaquinaId) is not { } maquina) return Erro.NaoEncontrado("Máquina");
        var produto = Produto(caixa);
        if (!produto.Operacoes.Contains(c.Operacao)) return Erro.Regra("operacao_invalida", $"{caixa.Codigo} não precisa da etapa \"{c.Operacao.Nome()}\".");
        if (Processo.Recusa(maquina, c.Operacao, produto, fardos) is { } motivo) return Erro.Regra("maquina_nao_serve", $"{maquina.Nome} não faz esta etapa: {motivo}.");
        // A escolha de agora vale mais: uma anterior que não sirva mais é esquecida.
        var fixas = new Dictionary<Operacao, long>();
        foreach (var e in (await processos.ListarAsync([c.PedidoId], ct)).Where(e => e.CaixaId == c.CaixaId && e.MaquinaId is not null))
            foreach (var o in e.Escolhida.Separar())
                if (disponiveis.FirstOrDefault(m => m.Id == e.MaquinaId) is { } m && produto.Operacoes.Contains(o) && Processo.Recusa(m, o, produto, fardos) is null) fixas[o] = m.Id;
        fixas[c.Operacao] = maquina.Id;
        var etapas = Processo.Montar(produto, fardos, disponiveis, fixas);
        // Uma escolha antiga pode impedir a nova: a FFG, por exemplo, precisa ficar também com o entalhe.
        if (etapas.Any(e => e.Problema is not null)) etapas = Processo.Montar(produto, fardos, disponiveis, new Dictionary<Operacao, long> { [c.Operacao] = maquina.Id });
        await processos.GravarAsync(c.PedidoId, c.CaixaId, etapas, ct);
        return Nada.Valor;
    }

    /// <param name="gravadas">Nulo ou vazio monta uma prévia.</param>
    /// <param name="trocas">Inclui as outras máquinas possíveis de cada etapa.</param>
    public static ProcessoProduto Descrever(CaixaDto caixa, int fardos, IReadOnlyList<MaquinaProducao> todas, IReadOnlyCollection<EtapaGravada>? gravadas, bool trocas)
    {
        var (produto, disponiveis) = (Produto(caixa), Ativas(todas));
        // Sem nada a produzir, um fardo basta para conferir as máquinas; o tempo não é mostrado.
        var quantidade = Math.Max(fardos, 1);
        var etapas = gravadas is { Count: > 0 }
            ? [.. gravadas.OrderBy(g => g.Ordem).Select(g => (todas.FirstOrDefault(m => m.Id == g.MaquinaId) is { } m
                ? Processo.Avaliar(m, g.Operacoes, produto, quantidade) : Processo.SemEtapa(produto, quantidade, g.Operacoes, disponiveis)) with { Escolhida = g.Escolhida })]
            : Processo.Montar(produto, quantidade, disponiveis);
        return new(caixa.Id, caixa.Codigo, caixa.Descricao, fardos, fardos * caixa.CaixasPorFardo, produto.ChapaComprimento is null, [.. etapas.Select((e, i) =>
        {
            var m = todas.FirstOrDefault(x => x.Id == e.MaquinaId);
            OpcaoMaquina[] outras = trocas ? [.. disponiveis.Where(x => x.Id != e.MaquinaId && Processo.Recusa(x, e.Operacoes.Separar().First(), produto, quantidade) is null).Select(x => new OpcaoMaquina(x.Id, x.Nome))] : [];
            return new EtapaDto(i + 1, e.Operacoes, e.MaquinaId, m?.Nome, m?.Tipo, fardos == 0 ? 0 : e.Quantidade, e.Unidade, fardos == 0 ? 0 : e.PreparoMinutos, fardos == 0 ? 0 : e.ProducaoMinutos, fardos == 0 ? 0 : e.Custo,
                e.ChapaComprada, e.Escolhida != Operacao.NENHUMA, e.Problema, outras);
        })]);
    }
}

public sealed class ProcessosHandler(ProcessoServico servico, IProcessoRepository processos, IPedidoRepository pedidos, ICaixaRepository caixas, IFilaRepository fila) :
    IRequestHandler<ObterProcesso, Resultado<ProcessoPedido>>, IRequestHandler<SimularProcesso, Resultado<ProcessoProduto>>, IRequestHandler<ObterCargaDasMaquinas, Resultado<CargaDasMaquinas>>,
    IRequestHandler<TrocarMaquina, Resultado<Nada>>, IRequestHandler<RefazerProcesso, Resultado<Nada>>
{
    public async Task<Resultado<ProcessoPedido>> Handle(ObterProcesso q, CancellationToken ct)
    {
        if (await pedidos.ObterAsync(q.PedidoId, ct) is not { } p) return Erro.NaoEncontrado("Pedido");
        var produtos = await ProdutosAsync(ct);
        var todas = await servico.MaquinasAsync(ct);
        var gravadas = (await processos.ListarAsync([p.Id], ct)).ToLookup(e => e.CaixaId);
        return new ProcessoPedido(p.Id, gravadas.Count > 0, [.. p.Itens.Select(i => ProcessoServico.Descrever(produtos[i.CaixaId], p.Status switch
        {
            StatusPedido.RASCUNHO => Math.Max(0, i.Fardos - i.Livre), StatusPedido.NA_FILA => i.Fardos - i.Reservado, _ => 0
        }, todas, [.. gravadas[i.CaixaId]], p.Status == StatusPedido.NA_FILA && i.Fardos > i.Reservado))]);
    }

    public async Task<Resultado<ProcessoProduto>> Handle(SimularProcesso q, CancellationToken ct) => await caixas.ObterAsync(q.CaixaId, ct) is { } c
        ? ProcessoServico.Descrever(c, q.Fardos, await servico.MaquinasAsync(ct), null, false) : Erro.NaoEncontrado("Produto");

    public async Task<Resultado<CargaDasMaquinas>> Handle(ObterCargaDasMaquinas q, CancellationToken ct)
    {
        var (naFila, produtos, todas) = (await fila.PedidosAsync(ct), await ProdutosAsync(ct), await servico.MaquinasAsync(ct));
        var faltas = (await fila.FaltasAsync(ct)).Where(f => f.Fardos > f.Reservado).ToLookup(f => f.PedidoId);
        var gravadas = (await processos.ListarAsync([.. naFila.Select(p => p.Id)], ct)).ToLookup(e => (e.PedidoId, e.CaixaId));
        var tarefas = new Dictionary<long, List<TarefaMaquina>>();
        var pendencias = new List<PendenciaProcesso>();
        foreach (var p in naFila)
            foreach (var f in faltas[p.Id])
            {
                var x = ProcessoServico.Descrever(produtos[f.CaixaId], f.Fardos - f.Reservado, todas, [.. gravadas[(p.Id, f.CaixaId)]], false);
                foreach (var e in x.Etapas)
                {
                    if (e.Problema is not null) pendencias.Add(new(p.Id, p.Cliente, x.Codigo, e.Operacoes, e.Maquina is null ? e.Problema : $"{e.Maquina}: {e.Problema}"));
                    if (e.MaquinaId is not { } id || e.Problema is not null) continue;
                    if (!tarefas.TryGetValue(id, out var lista)) tarefas[id] = lista = [];
                    // O mesmo produto para vários pedidos sai em uma preparação só.
                    lista.Add(new(p.Id, p.Cliente, p.EntregarAte, p.Urgente, x.CaixaId, x.Codigo, e.Operacoes, e.Ordem, e.Quantidade, e.Unidade, lista.Any(t => t.CaixaId == x.CaixaId && t.Operacoes == e.Operacoes) ? 0 : e.PreparoMinutos, e.ProducaoMinutos));
                }
            }
        return new CargaDasMaquinas([.. todas.Where(m => m.Ativa || tarefas.ContainsKey(m.Id)).OrderBy(m => m.Tipo).ThenBy(m => m.Nome).Select(m => new CargaMaquina(m.Id, m.Nome, m.Tipo, m.Parada, tarefas.GetValueOrDefault(m.Id) ?? []))], pendencias);
    }

    public async Task<Resultado<Nada>> Handle(TrocarMaquina c, CancellationToken ct)
    {
        if (await NaFilaAsync(c.PedidoId, ct) is { Sucesso: false } recusa) return recusa;
        if ((await fila.FaltasAsync(ct)).FirstOrDefault(f => f.PedidoId == c.PedidoId && f.CaixaId == c.CaixaId) is not { } falta) return Erro.NaoEncontrado("Produto no pedido");
        return await servico.TrocarAsync(c, (await caixas.ObterAsync(c.CaixaId, ct))!, Math.Max(1, falta.Fardos - falta.Reservado), ct);
    }

    public async Task<Resultado<Nada>> Handle(RefazerProcesso c, CancellationToken ct)
    {
        if (await NaFilaAsync(c.PedidoId, ct) is { Sucesso: false } recusa) return recusa;
        var produtos = await ProdutosAsync(ct);
        await servico.GravarAsync(c.PedidoId, (await fila.FaltasAsync(ct)).Where(f => f.PedidoId == c.PedidoId).Select(f => (produtos[f.CaixaId], Math.Max(1, f.Fardos - f.Reservado))).ToList(), ct);
        return Nada.Valor;
    }

    private async Task<Dictionary<long, CaixaDto>> ProdutosAsync(CancellationToken ct) => (await caixas.ListarAsync(null, true, ct)).ToDictionary(c => c.Id);

    private async Task<Resultado<Nada>> NaFilaAsync(long id, CancellationToken ct)
    {
        if (await pedidos.TravarAsync(id, ct) is not { } pedido) return Erro.NaoEncontrado("Pedido");
        return pedido.Status == StatusPedido.NA_FILA ? Nada.Valor : Erro.Regra("pedido_fora_da_fila", "O processo só pode ser mudado enquanto o pedido está na fila de produção.");
    }
}
