using EmbalaCaixasMVP.Application.Cadastros;
using EmbalaCaixasMVP.Application.Estoque;
using EmbalaCaixasMVP.Application.Pedidos;
using EmbalaCaixasMVP.Domain.Estoque;
using EmbalaCaixasMVP.Domain.Pedidos;

namespace EmbalaCaixasMVP.Application.Producao;

public sealed record PedidoNaFila
{
    public long Id { get; init; }
    public string Cliente { get; init; } = "";
    public string Cidade { get; init; } = "";
    public string Uf { get; init; } = "";
    public DateOnly? EntregarAte { get; init; }
    public bool Urgente { get; init; }
    public DateTime NaFilaEm { get; init; }
    public int Fardos { get; init; }
    public int Reservado { get; init; }
    /// <summary>Etapas da passada atual, somando os produtos que faltam.</summary>
    public int Etapas { get; init; }
    public int Concluidas { get; init; }
    /// <summary>O que está em andamento: "CX 24 em Flexo 1".</summary>
    public IReadOnlyList<string> Agora { get; init; } = [];
}

/// <summary>O que falta de um produto para atender um pedido da fila.</summary>
public sealed record FaltaNaFila(long PedidoId, long CaixaId, int Fardos, int Reservado);

/// <summary>O que produzir de um produto para zerar a fila.</summary>
/// <param name="Passagem">Máquinas do processo, na ordem, pelo primeiro pedido que espera.</param>
/// <param name="Pendente">Alguma etapa está sem máquina.</param>
public sealed record ProduzirDto(long CaixaId, string Codigo, string Descricao, int Falta, int Pecas, decimal AreaM2, DateOnly? EntregarAte, bool Urgente, IReadOnlyList<long> Pedidos, IReadOnlyList<string> Passagem, bool Pendente);

/// <param name="Pedidos">Na ordem em que recebem o que for produzido.</param>
/// <param name="Produzir">Do mais urgente para o que pode esperar.</param>
public sealed record FilaDto(IReadOnlyList<PedidoNaFila> Pedidos, IReadOnlyList<ProduzirDto> Produzir);

public interface IFilaRepository
{
    /// <summary>Uma alteração da fila por vez, até o fim da transação. Vem antes de travar pedido ou lote.</summary>
    Task TravarAsync(CancellationToken ct);
    /// <summary>Na ordem de atendimento: urgente, prazo, chegada.</summary>
    Task<IReadOnlyList<PedidoNaFila>> PedidosAsync(CancellationToken ct);
    Task<IReadOnlyList<FaltaNaFila>> FaltasAsync(CancellationToken ct);
}

public sealed record ObterFila : IQuery<FilaDto>;
/// <summary>Reserva o que houver e deixa o resto do pedido esperando a produção.</summary>
public sealed record EnviarParaProducao(long Id) : ICommand<Nada>;
/// <summary>Volta a rascunho e devolve o que estava reservado.</summary>
public sealed record TirarDaFila(long Id) : ICommand<Nada>;

/// <summary>Reparte o estoque livre entre os pedidos que esperam produção.</summary>
public sealed class FilaServico(IFilaRepository fila, IPedidoRepository pedidos, IEstoqueRepository estoque, IOutbox outbox)
{
    public Task TravarAsync(CancellationToken ct) => fila.TravarAsync(ct);

    /// <summary>
    /// Refaz a divisão destes produtos do zero, na ordem da fila: um pedido urgente que chega depois passa na frente.
    /// Pedido que completou é confirmado e segue para o cálculo da carga.
    /// </summary>
    public async Task AtenderAsync(IReadOnlyCollection<long> caixas, CancellationToken ct)
    {
        if (caixas.Count == 0) return;
        var ordem = await fila.PedidosAsync(ct);
        var faltas = await fila.FaltasAsync(ct);
        var envolvidos = faltas.Where(f => caixas.Contains(f.CaixaId)).ToLookup(f => f.PedidoId);
        if (envolvidos.Count == 0) return;

        var travados = new Dictionary<long, Pedido>();
        foreach (var id in envolvidos.Select(g => g.Key).Order()) travados[id] = (await pedidos.TravarAsync(id, ct))!;
        var lotes = await estoque.TravarPorCaixaAsync(caixas, ct);
        var mantidas = new Dictionary<long, List<Separacao>>();
        foreach (var id in travados.Keys)
        {
            var separacoes = await pedidos.SeparacoesAsync(id, ct);
            foreach (var s in separacoes.Where(s => caixas.Contains(s.CaixaId))) lotes.Single(l => l.Id == s.LoteId).Liberar(s.Quantidade);
            mantidas[id] = [.. separacoes.Where(s => !caixas.Contains(s.CaixaId))];
        }

        var novas = Separador.Repartir(lotes, ordem.SelectMany(p => envolvidos[p.Id]).Select(f => (f.PedidoId, f.CaixaId, f.Fardos)));
        await estoque.GravarAsync([.. lotes], ct);
        foreach (var (id, pedido) in travados)
        {
            Separacao[] todas = [.. mantidas[id], .. novas.GetValueOrDefault(id, [])];
            await pedidos.GravarSeparacoesAsync(id, todas, ct);
            if (todas.Sum(s => s.Quantidade) < faltas.Where(f => f.PedidoId == id).Sum(f => f.Fardos) || !pedido.Confirmar().Sucesso) continue;
            await pedidos.GravarStatusAsync(pedido, ct);
            await outbox.PublicarAsync(new PedidoConfirmado(id), ct);
        }
    }
}

public sealed class ProducaoHandler(IFilaRepository fila, FilaServico servico, IPedidoRepository pedidos, IEstoqueRepository estoque, ICaixaRepository caixas, ProcessoServico processo, IProcessoRepository processos) :
    IRequestHandler<ObterFila, Resultado<FilaDto>>, IRequestHandler<EnviarParaProducao, Resultado<Nada>>, IRequestHandler<TirarDaFila, Resultado<Nada>>
{
    public async Task<Resultado<FilaDto>> Handle(ObterFila q, CancellationToken ct)
    {
        var naFila = await fila.PedidosAsync(ct);
        var porId = naFila.ToDictionary(p => p.Id);
        var produtos = (await caixas.ListarAsync(null, true, ct)).ToDictionary(c => c.Id);
        var todas = await processo.MaquinasAsync(ct);
        var gravadas = (await processos.ListarAsync([.. porId.Keys], ct)).ToLookup(e => (e.PedidoId, e.CaixaId));
        var faltas = await fila.FaltasAsync(ct);
        var produzir = faltas.Where(f => f.Fardos > f.Reservado && porId.ContainsKey(f.PedidoId)).GroupBy(f => f.CaixaId).Select(g =>
        {
            var (c, falta) = (produtos[g.Key], g.Sum(f => f.Fardos - f.Reservado));
            var esperam = naFila.Where(p => g.Any(f => f.PedidoId == p.Id)).ToList();
            var etapas = ProcessoServico.Descrever(c, falta, todas, [.. gravadas[(esperam[0].Id, c.Id)]], false).Etapas;
            return new ProduzirDto(c.Id, c.Codigo, c.Descricao, falta, falta * c.CaixasPorFardo, Math.Round(falta * c.CaixasPorFardo * c.AreaM2, 1), esperam.Min(p => p.EntregarAte), esperam.Any(p => p.Urgente), [.. esperam.Select(p => p.Id)],
                [.. etapas.Where(e => e.Maquina is not null || e.ChapaComprada).Select(e => e.Maquina ?? "Chapa comprada")], etapas.Any(e => e.Problema is not null));
        });
        var andamento = naFila.Select(p =>
        {
            var etapas = faltas.Where(f => f.PedidoId == p.Id && f.Fardos > f.Reservado).SelectMany(f => ProcessoServico.Descrever(produtos[f.CaixaId], f.Fardos - f.Reservado, todas, [.. gravadas[(p.Id, f.CaixaId)]], false).Etapas.Where(e => !e.ChapaComprada).Select(e => (produtos[f.CaixaId].Codigo, Etapa: e))).ToList();
            return p with { Etapas = etapas.Count, Concluidas = etapas.Count(e => e.Etapa.Registro?.ConcluidaEm is not null), Agora = [.. etapas.Where(e => e.Etapa.Registro is { ConcluidaEm: null }).Select(e => $"{e.Codigo} em {e.Etapa.Maquina}{(e.Etapa.Registro!.Pausa is null ? "" : ", em pausa")}")] };
        });
        return new FilaDto([.. andamento], [.. produzir.OrderByDescending(p => p.Urgente).ThenBy(p => p.EntregarAte ?? DateOnly.MaxValue).ThenBy(p => p.Codigo)]);
    }

    public async Task<Resultado<Nada>> Handle(EnviarParaProducao c, CancellationToken ct)
    {
        await servico.TravarAsync(ct);
        if (await pedidos.TravarAsync(c.Id, ct) is not { } pedido) return Erro.NaoEncontrado("Pedido");
        if (pedido.Enfileirar() is { Sucesso: false } recusa) return recusa;
        await pedidos.GravarStatusAsync(pedido, ct);
        var itens = await pedidos.ItensAsync(c.Id, ct);
        var produtos = (await caixas.ListarAsync(null, true, ct)).ToDictionary(x => x.Id);
        await processo.GravarAsync(c.Id, [.. itens.Select(i => (produtos[i.CaixaId], i.Fardos))], ct);
        await servico.AtenderAsync([.. itens.Select(i => i.CaixaId)], ct);
        return Nada.Valor;
    }

    public async Task<Resultado<Nada>> Handle(TirarDaFila c, CancellationToken ct)
    {
        await servico.TravarAsync(ct);
        if (await pedidos.TravarAsync(c.Id, ct) is not { } pedido) return Erro.NaoEncontrado("Pedido");
        if ((await processos.ListarAsync([c.Id], ct)).Any(e => e.IniciadaEm is not null)) return Erro.Regra("producao_iniciada", "A produção deste pedido já começou. Desfaça os registros das etapas, ou cancele o pedido.");
        if (pedido.SairDaFila() is { Sucesso: false } recusa) return recusa;
        var separacoes = await pedidos.SeparacoesAsync(c.Id, ct);
        var lotes = await estoque.TravarAsync([.. separacoes.Select(s => s.LoteId)], ct);
        foreach (var s in separacoes) lotes.Single(l => l.Id == s.LoteId).Liberar(s.Quantidade);
        await estoque.GravarAsync([.. lotes], ct);
        await pedidos.GravarSeparacoesAsync(c.Id, [], ct);
        await processos.ApagarAsync(c.Id, ct);
        await pedidos.GravarStatusAsync(pedido, ct);
        await servico.AtenderAsync([.. separacoes.Select(s => s.CaixaId).Distinct()], ct);
        return Nada.Valor;
    }
}
