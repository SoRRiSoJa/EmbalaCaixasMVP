using EmbalaCaixasMVP.Application.Cadastros;
using EmbalaCaixasMVP.Application.Estoque;
using EmbalaCaixasMVP.Application.Pedidos;
using EmbalaCaixasMVP.Domain.Producao;

namespace EmbalaCaixasMVP.Application.Producao;

public sealed record Quantia(long Id, int Valor);

/// <summary>Papel e tinta que um produto de um pedido ainda vai usar.</summary>
/// <param name="ChapaComprada">A fábrica não tem onduladeira: não usa papel.</param>
/// <param name="ChapaPronta">A onduladeira já terminou este produto.</param>
/// <param name="Chapas">Com a perda prevista.</param>
/// <param name="Aproveitamento">Parte da largura da bobina que vira chapa, de 0 a 1.</param>
/// <param name="Problema">Por que o papel não pôde ser previsto.</param>
/// <param name="Papeis">Em quilos.</param>
/// <param name="Tintas">Em gramas. Só as que têm o gasto no cadastro.</param>
public sealed record MaterialDoProduto(long PedidoId, long CaixaId, string Codigo, int Fardos, string? Composicao, bool ChapaComprada, bool ChapaPronta, int Chapas, decimal Metros, int LadoALado, decimal Aproveitamento, bool Aproximada,
    string? Problema, IReadOnlyList<Quantia> Papeis, IReadOnlyList<Quantia> Tintas);

/// <summary>Um papel, em quilos, ou uma tinta, em gramas.</summary>
/// <param name="Disponivel">O que sobra do livre depois dos pedidos que estão na frente.</param>
/// <param name="Usado">O que já foi registrado neste pedido.</param>
public sealed record MaterialDoPedido(long Id, string Codigo, string Descricao, int Precisa, int Disponivel, int Usado)
{
    public int Falta => Math.Max(0, Precisa - Disponivel);
}

public sealed record MateriaisDoPedido(long PedidoId, IReadOnlyList<MaterialDoProduto> Produtos, IReadOnlyList<MaterialDoPedido> Papeis, IReadOnlyList<MaterialDoPedido> Tintas);

public sealed record PedidoComMaterial(long PedidoId, string Cliente, DateOnly? EntregarAte, bool Urgente, int Precisa, int Falta);

/// <param name="Pedidos">Na ordem da fila: é nela que o livre é repartido.</param>
public sealed record MaterialDaFila(long Id, string Codigo, string Descricao, int Precisa, int Livre, int Minimo, IReadOnlyList<PedidoComMaterial> Pedidos)
{
    public int Falta => Math.Max(0, Precisa - Livre);
}

/// <param name="Papeis">Em quilos.</param>
/// <param name="Tintas">Em gramas.</param>
/// <param name="SemPrevisao">Produtos da fila em que o papel não pôde ser previsto.</param>
public sealed record MateriaisDaFila(IReadOnlyList<MaterialDaFila> Papeis, IReadOnlyList<MaterialDaFila> Tintas, IReadOnlyList<MaterialDoProduto> SemPrevisao);

public sealed record ObterMateriaisDoPedido(long PedidoId) : IQuery<MateriaisDoPedido>;
public sealed record ObterMateriaisDaFila : IQuery<MateriaisDaFila>;

/// <summary>Prevê o papel e a tinta do que falta produzir, pela composição da chapa e pela largura da bobina.</summary>
public sealed class MateriaisServico(ProcessoServico servico, ICaixaRepository caixas, IComposicaoRepository composicoes, IPapelRepository papeis, ITintaRepository tintas, IFilaRepository fila, IProcessoRepository processos, IParametrosRepository parametros)
{
    /// <summary>O que não muda entre um produto e outro na mesma conta.</summary>
    private sealed record Base(IReadOnlyList<MaquinaProducao> Maquinas, Dictionary<long, CaixaDto> Produtos, Dictionary<long, ComposicaoDto> Composicoes, Dictionary<long, TintaDto> Tintas, ParametrosDto Parametros);

    private async Task<Base> CarregarAsync(CancellationToken ct) => new(await servico.MaquinasAsync(ct), (await caixas.ListarAsync(null, true, ct)).ToDictionary(c => c.Id), (await composicoes.ListarAsync(true, ct)).ToDictionary(c => c.Id),
        (await tintas.ListarAsync(true, ct)).ToDictionary(t => t.Id), await parametros.ObterAsync(ct));

    private static MaterialDoProduto Calcular(long pedidoId, CaixaDto c, int fardos, Base b, IReadOnlyCollection<EtapaGravada> gravadas)
    {
        var etapas = ProcessoServico.Descrever(c, fardos, b.Maquinas, gravadas, true).Etapas;
        EtapaDto? Da(Operacao o) => etapas.FirstOrDefault(e => e.Operacoes.HasFlag(o));
        var vazio = new MaterialDoProduto(pedidoId, c.Id, c.Codigo, fardos, c.Composicao, false, false, 0, 0, 0, 0, false, null, [], Impressao());
        var chapa = Da(Operacao.ONDULAR)!;
        if (chapa.ChapaComprada) return vazio with { ChapaComprada = true };
        if (chapa.Registro?.ConcluidaEm is not null) return vazio with { ChapaPronta = true };
        if (c.ComposicaoId is not { } id) return vazio with { Problema = "o produto está sem a composição da chapa" };
        var composicao = b.Composicoes[id];
        // Sem máquina escolhida, a conta usa a primeira linha que aceitar.
        foreach (var linha in b.Maquinas.Where(m => m.Id == chapa.MaquinaId || (chapa.MaquinaId is null && m.Ativa && m.Operacoes.HasFlag(Operacao.ONDULAR))))
            if (Composicao.Prever(ProcessoServico.Produto(c), chapa.Registro?.Fardos ?? fardos, linha, [.. composicao.Camadas.Select(x => x.Camada)], b.Parametros.Fatores, b.Parametros.PerdaPapelPct) is { } p)
                return vazio with { Chapas = p.Chapas, Metros = p.Metros, LadoALado = p.LadoALado, Aproveitamento = p.Aproveitamento, Aproximada = p.Aproximada,
                    Papeis = Somar(composicao.Camadas.Select((x, i) => (x.PapelId, p.Kg[i]))) };
        return vazio with { Problema = $"a chapa não cabe no papel da composição {composicao.Codigo}, ou o papel não cabe na linha" };

        IReadOnlyList<Quantia> Impressao() => Da(Operacao.IMPRIMIR) is { } e && e.Registro?.ConcluidaEm is null
            ? Somar(c.Tintas.Where(t => b.Tintas[t.TintaId].GastoGM2 is not null).Select(t => (t.TintaId, (e.Registro?.Fardos ?? fardos) * c.CaixasPorFardo * c.AreaM2 * t.CoberturaPct / 100 * b.Tintas[t.TintaId].GastoGM2!.Value))) : [];
    }

    private static IReadOnlyList<Quantia> Somar(IEnumerable<(long Id, decimal Valor)> partes) => [.. partes.GroupBy(p => p.Id, p => p.Valor).Select(g => new Quantia(g.Key, (int)Math.Ceiling(g.Sum())))];

    private async Task<IReadOnlyList<(PedidoNaFila Pedido, MaterialDoProduto Material)>> NaFilaAsync(Base b, CancellationToken ct)
    {
        var naFila = await fila.PedidosAsync(ct);
        var faltas = (await fila.FaltasAsync(ct)).Where(f => f.Fardos > f.Reservado).ToLookup(f => f.PedidoId);
        var gravadas = (await processos.ListarAsync([.. naFila.Select(p => p.Id)], ct)).ToLookup(e => (e.PedidoId, e.CaixaId));
        return [.. naFila.SelectMany(p => faltas[p.Id].Select(f => (p, Calcular(p.Id, b.Produtos[f.CaixaId], f.Fardos - f.Reservado, b, [.. gravadas[(p.Id, f.CaixaId)]]))))];
    }

    public async Task<MateriaisDaFila> FilaAsync(CancellationToken ct)
    {
        var b = await CarregarAsync(ct);
        var itens = await NaFilaAsync(b, ct);
        var cadastro = (await papeis.ListarAsync(null, true, ct)).ToDictionary(p => p.Id);
        return new(Repartir(x => x.Papeis, id => (cadastro[id].Codigo, cadastro[id].Descricao, cadastro[id].LivreKg, cadastro[id].EstoqueMinimoKg)),
            Repartir(x => x.Tintas, id => (b.Tintas[id].Codigo, b.Tintas[id].Nome, b.Tintas[id].SaldoG, b.Tintas[id].EstoqueMinimoG)), [.. itens.Select(i => i.Material).Where(m => m.Problema is not null)]);

        IReadOnlyList<MaterialDaFila> Repartir(Func<MaterialDoProduto, IReadOnlyList<Quantia>> parte, Func<long, (string Codigo, string Descricao, int Livre, int Minimo)> de) =>
            [.. itens.SelectMany(i => parte(i.Material).Select(q => (i.Pedido, Quantia: q))).GroupBy(x => x.Quantia.Id).Select(g =>
            {
                var m = de(g.Key);
                var resta = m.Livre;
                var pedidos = g.GroupBy(x => x.Pedido.Id).Select(p =>
                {
                    var (pedido, precisa) = (p.First().Pedido, p.Sum(x => x.Quantia.Valor));
                    var falta = Math.Max(0, precisa - Math.Max(0, resta));
                    resta -= precisa;
                    return new PedidoComMaterial(pedido.Id, pedido.Cliente, pedido.EntregarAte, pedido.Urgente, precisa, falta);
                }).ToList();
                return new MaterialDaFila(g.Key, m.Codigo, m.Descricao, pedidos.Sum(p => p.Precisa), m.Livre, m.Minimo, pedidos);
            }).OrderByDescending(m => m.Falta > 0).ThenBy(m => m.Codigo)];
    }

    /// <summary>Pedido na fila disputa o papel com quem está na frente; rascunho, com a fila inteira.</summary>
    public async Task<MateriaisDoPedido> PedidoAsync(PedidoDto pedido, CancellationToken ct)
    {
        var b = await CarregarAsync(ct);
        var itens = await NaFilaAsync(b, ct);
        var frente = itens.TakeWhile(i => i.Pedido.Id != pedido.Id).Select(i => i.Material).ToList();
        IReadOnlyList<MaterialDoProduto> dele = pedido.Status == StatusPedido.RASCUNHO
            ? [.. pedido.Itens.Where(i => i.Fardos > i.Livre).Select(i => Calcular(pedido.Id, b.Produtos[i.CaixaId], i.Fardos - Math.Max(0, i.Livre), b, []))]
            : [.. itens.Where(i => i.Pedido.Id == pedido.Id).Select(i => i.Material)];
        var (usado, gasta) = (await papeis.UsadoNoPedidoAsync(pedido.Id, ct), await tintas.UsadoNoPedidoAsync(pedido.Id, ct));
        var cadastro = (await papeis.ListarAsync(null, true, ct)).ToDictionary(p => p.Id);
        return new(pedido.Id, dele, Juntar(x => x.Papeis, usado, id => (cadastro[id].Codigo, cadastro[id].Descricao, cadastro[id].LivreKg)), Juntar(x => x.Tintas, gasta, id => (b.Tintas[id].Codigo, b.Tintas[id].Nome, b.Tintas[id].SaldoG)));

        IReadOnlyList<MaterialDoPedido> Juntar(Func<MaterialDoProduto, IReadOnlyList<Quantia>> parte, IReadOnlyDictionary<long, int> usados, Func<long, (string Codigo, string Descricao, int Livre)> de)
        {
            var precisa = dele.SelectMany(parte).ToLookup(q => q.Id, q => q.Valor);
            var antes = frente.SelectMany(parte).ToLookup(q => q.Id, q => q.Valor);
            return [.. precisa.Select(g => g.Key).Union(usados.Keys).Select(id => (Id: id, M: de(id))).Select(x =>
                new MaterialDoPedido(x.Id, x.M.Codigo, x.M.Descricao, precisa[x.Id].Sum(), Math.Max(0, x.M.Livre - antes[x.Id].Sum()), usados.GetValueOrDefault(x.Id))).OrderBy(m => m.Codigo)];
        }
    }
}

public sealed class MateriaisHandler(MateriaisServico servico, IPedidoRepository pedidos) : IRequestHandler<ObterMateriaisDoPedido, Resultado<MateriaisDoPedido>>, IRequestHandler<ObterMateriaisDaFila, Resultado<MateriaisDaFila>>
{
    public async Task<Resultado<MateriaisDoPedido>> Handle(ObterMateriaisDoPedido q, CancellationToken ct) => await pedidos.ObterAsync(q.PedidoId, ct) is { } p ? await servico.PedidoAsync(p, ct) : Erro.NaoEncontrado("Pedido");
    public async Task<Resultado<MateriaisDaFila>> Handle(ObterMateriaisDaFila q, CancellationToken ct) => await servico.FilaAsync(ct);
}
