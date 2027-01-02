using EmbalaCaixasMVP.Application.Estoque;
using EmbalaCaixasMVP.Domain.Estoque;

namespace EmbalaCaixasMVP.Infrastructure.Repositorios;

public sealed class PapelRepository(SessaoDb db) : IPapelRepository
{
    private const string Consulta = """
        select p.id, p.codigo, p.descricao, p.uso, p.gramatura, p.largura, p.estoque_minimo_kg, p.reposicao_dias, p.ativo, coalesce(b.bobinas, 0) as bobinas, coalesce(b.saldo, 0) as saldo_kg, coalesce(b.bloqueado, 0) as bloqueado_kg
          from papel p left join (select papel_id, count(*)::int as bobinas, sum(saldo_kg)::int as saldo, coalesce(sum(saldo_kg) filter (where bloqueado), 0)::int as bloqueado from bobina where saldo_kg > 0 group by papel_id) b on b.papel_id = p.id
        """;

    public Task<IReadOnlyList<PapelDto>> ListarAsync(string? busca, bool inativos, CancellationToken ct) => db.ListarAsync<PapelDto>(
        $"{Consulta} where (@inativos or p.ativo or b.papel_id is not null) and (@busca::text is null or p.codigo ilike @busca or p.descricao ilike @busca) order by upper(p.codigo)", new { inativos, busca = Sql.Contem(busca) }, ct);

    public Task<PapelDto?> ObterAsync(long id, CancellationToken ct) => db.ObterAsync<PapelDto>($"{Consulta} where p.id = @id", new { id }, ct);

    public Task<bool> CodigoEmUsoAsync(string codigo, long? excetoId, CancellationToken ct) => db.ValorAsync<bool>(
        "select exists (select 1 from papel where upper(codigo) = upper(@codigo) and id is distinct from @excetoId)", new { codigo, excetoId }, ct);

    public Task<long> InserirAsync(PapelDto papel, CancellationToken ct) => db.ValorAsync<long>("""
        insert into papel (codigo, descricao, uso, gramatura, largura, estoque_minimo_kg, reposicao_dias, ativo)
        values (@Codigo, @Descricao, @uso, @Gramatura, @Largura, @EstoqueMinimoKg, @ReposicaoDias, @Ativo) returning id
        """, Parametros(papel), ct);

    public async Task<bool> AtualizarAsync(PapelDto papel, CancellationToken ct) => await db.ExecutarAsync("""
        update papel set codigo = @Codigo, descricao = @Descricao, uso = @uso, gramatura = @Gramatura, largura = @Largura, estoque_minimo_kg = @EstoqueMinimoKg, reposicao_dias = @ReposicaoDias, ativo = @Ativo where id = @Id
        """, Parametros(papel), ct) == 1;

    private static object Parametros(PapelDto p) => new { p.Id, p.Codigo, p.Descricao, uso = p.Uso.ToString(), p.Gramatura, p.Largura, p.EstoqueMinimoKg, p.ReposicaoDias, p.Ativo };

    public Task<bool> EmComposicaoAsync(long id, CancellationToken ct) => db.ValorAsync<bool>("select exists (select 1 from composicao_camada where papel_id = @id)", new { id }, ct);

    public async Task<IReadOnlyDictionary<long, int>> UsadoNoPedidoAsync(long pedidoId, CancellationToken ct) => (await db.ListarAsync<(long Id, int Kg)>(
        "select b.papel_id, -sum(m.kg)::int from movimento_bobina m join bobina b on b.id = m.bobina_id where m.pedido_id = @pedidoId and m.tipo = 'CONSUMO' group by b.papel_id", new { pedidoId }, ct)).ToDictionary(x => x.Id, x => x.Kg);

    private const string ColunasBobina = """
        b.id, b.papel_id, p.codigo as papel, p.descricao, p.gramatura, p.largura, b.codigo, b.lote_fornecedor, b.recebida_em, b.peso_kg, b.saldo_kg, b.endereco,
        (select x.motivo from estoque_bloqueio x where x.bobina_id = b.id and x.liberado_em is null) as bloqueio,
        b.saldo_kg > 0 and not b.bloqueado and not exists (select 1 from bobina o where o.papel_id = b.papel_id and o.saldo_kg > 0 and not o.bloqueado and (o.recebida_em, o.id) < (b.recebida_em, b.id)) as proxima
        """;

    public Task<Pagina<BobinaDto>> BobinasAsync(long? papelId, string? busca, bool vazias, Paginacao pagina, CancellationToken ct) => db.PaginarAsync<BobinaDto>(ColunasBobina, """
        from bobina b join papel p on p.id = b.papel_id
         where (@vazias or b.saldo_kg > 0) and (@papelId::bigint is null or b.papel_id = @papelId)
           and (@busca::text is null or b.codigo ilike @busca or b.lote_fornecedor ilike @busca or b.endereco ilike @busca or p.codigo ilike @busca or p.descricao ilike @busca)
        """, "upper(p.codigo), b.recebida_em, b.id", new DynamicParameters(new { papelId, vazias, busca = Sql.Contem(busca) }), pagina, ct);

    public Task<BobinaDto?> BobinaAsync(long id, CancellationToken ct) => db.ObterAsync<BobinaDto>($"select {ColunasBobina} from bobina b join papel p on p.id = b.papel_id where b.id = @id", new { id }, ct);

    public Task<IReadOnlyList<MovimentoBobinaDto>> MovimentosAsync(long bobinaId, CancellationToken ct) => db.ListarAsync<MovimentoBobinaDto>("""
        select m.ocorrido_em, m.tipo, m.kg, m.saldo_kg, m.pedido_id, m.motivo, u.login as usuario
          from movimento_bobina m join usuario u on u.id = m.usuario_id where m.bobina_id = @bobinaId order by m.id desc limit 100
        """, new { bobinaId }, ct);

    public Task<bool> BobinaExisteAsync(string codigo, CancellationToken ct) => db.ValorAsync<bool>("select exists (select 1 from bobina where upper(codigo) = upper(@codigo))", new { codigo }, ct);

    public Task<long> ReceberAsync(ReceberBobina b, CancellationToken ct) => db.ValorAsync<long>(
        "insert into bobina (papel_id, codigo, lote_fornecedor, recebida_em, peso_kg, saldo_kg, endereco) values (@PapelId, @Codigo, @lote, @RecebidaEm, @PesoKg, @PesoKg, @endereco) returning id",
        new { b.PapelId, b.Codigo, lote = Sql.Nulo(b.LoteFornecedor), b.RecebidaEm, b.PesoKg, endereco = EnderecoGalpao.Normalizar(b.Endereco) }, ct);

    public Task<IReadOnlyList<Bobina>> TravarAsync(IReadOnlyCollection<long> ids, CancellationToken ct) =>
        db.ListarAsync<Bobina>("select id, papel_id, codigo, saldo_kg, bloqueado from bobina where id = any(@ids) order by id for update", new { ids = ids.ToArray() }, ct);

    public Task GravarAsync(Bobina b, CancellationToken ct) => db.ExecutarAsync("update bobina set saldo_kg = @SaldoKg, bloqueado = @Bloqueado where id = @Id", new { b.Id, b.SaldoKg, b.Bloqueado }, ct);

    public async Task<bool> EnderecarAsync(long id, string? endereco, CancellationToken ct) => await db.ExecutarAsync("update bobina set endereco = @endereco where id = @id", new { id, endereco }, ct) == 1;

    public Task MovimentarAsync(NovoMovimentoBobina m, CancellationToken ct) => db.ExecutarAsync(
        "insert into movimento_bobina (bobina_id, tipo, kg, saldo_kg, pedido_id, motivo, usuario_id) values (@BobinaId, @tipo, @Kg, @SaldoKg, @PedidoId, @Motivo, @UsuarioId)",
        new { m.BobinaId, tipo = m.Tipo.ToString(), m.Kg, m.SaldoKg, m.PedidoId, m.Motivo, m.UsuarioId }, ct);
}

public sealed class BloqueioRepository(SessaoDb db) : IBloqueioRepository
{
    private const string DoItem = "b.lote_id is not distinct from @LoteId::bigint and b.bobina_id is not distinct from @BobinaId::bigint";

    public Task<IReadOnlyList<BloqueioDto>> ListarAsync(ItemEstoque item, CancellationToken ct) => db.ListarAsync<BloqueioDto>($"""
        select b.motivo, q.login as bloqueado_por, b.bloqueado_em, b.liberacao, l.login as liberado_por, b.liberado_em
          from estoque_bloqueio b join usuario q on q.id = b.bloqueado_por left join usuario l on l.id = b.liberado_por
         where {(item.LoteId is null ? "b.bobina_id = @BobinaId" : "b.lote_id = @LoteId")} order by b.id desc
        """, new { item.LoteId, item.BobinaId }, ct);

    public Task AbrirAsync(ItemEstoque item, string motivo, long usuarioId, CancellationToken ct) => db.ExecutarAsync(
        "insert into estoque_bloqueio (lote_id, bobina_id, motivo, bloqueado_por) values (@LoteId, @BobinaId, @motivo, @usuarioId)", new { item.LoteId, item.BobinaId, motivo, usuarioId }, ct);

    public Task EncerrarAsync(ItemEstoque item, string liberacao, long usuarioId, CancellationToken ct) => db.ExecutarAsync(
        $"update estoque_bloqueio b set liberacao = @liberacao, liberado_por = @usuarioId, liberado_em = now() where {DoItem} and b.liberado_em is null", new { item.LoteId, item.BobinaId, liberacao, usuarioId }, ct);
}
