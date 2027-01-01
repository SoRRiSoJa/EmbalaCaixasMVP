using EmbalaCaixasMVP.Application.Estoque;
using EmbalaCaixasMVP.Domain.Estoque;

namespace EmbalaCaixasMVP.Infrastructure.Repositorios;

public sealed class EstoqueRepository(SessaoDb db) : IEstoqueRepository
{
    public Task<IReadOnlyList<SaldoCaixa>> SaldosAsync(string? busca, CancellationToken ct) => db.ListarAsync<SaldoCaixa>("""
        select c.id as caixa_id, c.codigo, c.descricao, c.caixas_por_fardo, coalesce(sum(l.saldo), 0)::int as saldo, coalesce(sum(l.reservado), 0)::int as reservado,
               coalesce(sum(l.saldo - l.reservado) filter (where l.bloqueado), 0)::int as bloqueado, c.estoque_minimo as minimo,
               count(l.id)::int as lotes, min(l.fabricado_em) as mais_antigo
          from caixa c left join lote l on l.caixa_id = c.id and l.saldo > 0
         where (c.ativo or l.id is not null) and (@busca::text is null or c.codigo ilike @busca or c.descricao ilike @busca)
         group by c.id order by upper(c.codigo)
        """, new { busca = Sql.Contem(busca) }, ct);

    private const string ColunasLote = """
        l.id, l.caixa_id, c.codigo, c.descricao, l.numero, l.fabricado_em, l.produzido, l.saldo, l.reservado, l.observacao, l.endereco,
        (select b.motivo from estoque_bloqueio b where b.lote_id = l.id and b.liberado_em is null) as bloqueio
        """;

    public Task<LoteDto?> LoteAsync(long id, CancellationToken ct) => db.ObterAsync<LoteDto>($"select {ColunasLote} from lote l join caixa c on c.id = l.caixa_id where l.id = @id", new { id }, ct);

    public Task<IReadOnlyList<PedidoDoLote>> PedidosDoLoteAsync(long id, CancellationToken ct) => db.ListarAsync<PedidoDoLote>("""
        select p.id as pedido_id, c.nome as cliente, p.status, s.fardos from pedido_lote s join pedido p on p.id = s.pedido_id join cliente c on c.id = p.cliente_id
         where s.lote_id = @id and p.status in ('NA_FILA', 'CONFIRMADO') order by p.id
        """, new { id }, ct);

    public async Task<bool> EnderecarAsync(long id, string? endereco, CancellationToken ct) => await db.ExecutarAsync("update lote set endereco = @endereco where id = @id", new { id, endereco }, ct) == 1;

    public Task<Pagina<LoteDto>> LotesAsync(long? caixaId, string? busca, bool zerados, Paginacao pagina, CancellationToken ct) => db.PaginarAsync<LoteDto>(
        ColunasLote,
        """
        from lote l join caixa c on c.id = l.caixa_id
         where (@zerados or l.saldo > 0) and (@caixaId::bigint is null or l.caixa_id = @caixaId) and (@busca::text is null or l.numero ilike @busca or l.endereco ilike @busca or c.codigo ilike @busca or c.descricao ilike @busca)
        """, "l.fabricado_em desc, l.id desc", new DynamicParameters(new { caixaId, busca = Sql.Contem(busca), zerados }), pagina, ct);

    public Task<Pagina<MovimentoDto>> MovimentosAsync(long? caixaId, long? loteId, Paginacao pagina, CancellationToken ct) => db.PaginarAsync<MovimentoDto>(
        "m.id, m.ocorrido_em, m.tipo, c.codigo, l.numero as lote, m.fardos, m.saldo, m.pedido_id, m.motivo, u.login as usuario",
        """
        from movimento_estoque m join lote l on l.id = m.lote_id join caixa c on c.id = l.caixa_id join usuario u on u.id = m.usuario_id
         where (@caixaId::bigint is null or l.caixa_id = @caixaId) and (@loteId::bigint is null or m.lote_id = @loteId)
        """, "m.id desc", new DynamicParameters(new { caixaId, loteId }), pagina, ct);

    public Task<bool> LoteExisteAsync(long caixaId, string numero, CancellationToken ct) =>
        db.ValorAsync<bool>("select exists (select 1 from lote where caixa_id = @caixaId and upper(numero) = upper(@numero))", new { caixaId, numero }, ct);

    public Task<long> InserirLoteAsync(RegistrarLote lote, CancellationToken ct) => db.ValorAsync<long>(
        "insert into lote (caixa_id, numero, fabricado_em, produzido, saldo, observacao, endereco) values (@CaixaId, @Numero, @FabricadoEm, @Fardos, @Fardos, @observacao, @endereco) returning id",
        new { lote.CaixaId, lote.Numero, lote.FabricadoEm, lote.Fardos, observacao = Sql.Nulo(lote.Observacao), endereco = EnderecoGalpao.Normalizar(lote.Endereco) }, ct);

    private const string Trava = "select id, caixa_id, numero, fabricado_em, saldo, reservado, bloqueado from lote where";

    public Task<IReadOnlyList<Lote>> TravarPorCaixaAsync(IReadOnlyCollection<long> caixas, CancellationToken ct) =>
        db.ListarAsync<Lote>($"{Trava} caixa_id = any(@ids) and saldo > 0 order by id for update", new { ids = caixas.ToArray() }, ct);

    public Task<IReadOnlyList<Lote>> TravarAsync(IReadOnlyCollection<long> lotes, CancellationToken ct) =>
        db.ListarAsync<Lote>($"{Trava} id = any(@ids) order by id for update", new { ids = lotes.ToArray() }, ct);

    public Task GravarAsync(IReadOnlyCollection<Lote> lotes, CancellationToken ct) => db.ExecutarAsync("""
        update lote l set saldo = n.saldo, reservado = n.reservado, bloqueado = n.bloqueado
          from unnest(@ids, @saldos, @reservados, @bloqueados) as n (id, saldo, reservado, bloqueado) where l.id = n.id
        """, new { ids = lotes.Select(l => l.Id).ToArray(), saldos = lotes.Select(l => l.Saldo).ToArray(), reservados = lotes.Select(l => l.Reservado).ToArray(), bloqueados = lotes.Select(l => l.Bloqueado).ToArray() }, ct);

    public Task MovimentarAsync(IReadOnlyCollection<NovoMovimento> movimentos, CancellationToken ct) => db.ExecutarAsync("""
        insert into movimento_estoque (lote_id, tipo, fardos, saldo, pedido_id, motivo, usuario_id)
        select * from unnest(@lotes, @tipos, @fardos, @saldos, @pedidos, @motivos, @usuarios)
        """, new
    {
        lotes = movimentos.Select(m => m.LoteId).ToArray(), tipos = movimentos.Select(m => m.Tipo.ToString()).ToArray(), fardos = movimentos.Select(m => m.Fardos).ToArray(), saldos = movimentos.Select(m => m.Saldo).ToArray(),
        pedidos = movimentos.Select(m => m.PedidoId).ToArray(), motivos = movimentos.Select(m => m.Motivo).ToArray(), usuarios = movimentos.Select(m => m.UsuarioId).ToArray()
    }, ct);
}
