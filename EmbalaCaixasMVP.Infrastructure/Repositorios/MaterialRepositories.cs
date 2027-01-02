using EmbalaCaixasMVP.Application.Estoque;
using EmbalaCaixasMVP.Application.Producao;
using EmbalaCaixasMVP.Domain.Estoque;

namespace EmbalaCaixasMVP.Infrastructure.Repositorios;

public sealed class ComposicaoRepository(SessaoDb db) : IComposicaoRepository
{
    private const string Consulta = "select c.id, c.codigo, c.descricao, c.onda, c.ativo, (select count(*)::int from caixa x where x.composicao_id = c.id) as produtos from composicao c";

    public async Task<IReadOnlyList<ComposicaoDto>> ListarAsync(bool inativas, CancellationToken ct) => await ComCamadasAsync(await db.ListarAsync<ComposicaoDto>($"{Consulta} where @inativas or c.ativo order by upper(c.codigo)", new { inativas }, ct), ct);

    public async Task<ComposicaoDto?> ObterAsync(long id, CancellationToken ct) => (await ComCamadasAsync(await db.ListarAsync<ComposicaoDto>($"{Consulta} where c.id = @id", new { id }, ct), ct)).FirstOrDefault();

    private async Task<IReadOnlyList<ComposicaoDto>> ComCamadasAsync(IReadOnlyList<ComposicaoDto> lista, CancellationToken ct)
    {
        var camadas = (await db.ListarAsync<CamadaDto>("""
            select k.composicao_id, k.papel_id, p.codigo, p.descricao, p.uso, p.gramatura, p.largura from composicao_camada k join papel p on p.id = k.papel_id where k.composicao_id = any(@ids) order by k.composicao_id, k.ordem
            """, new { ids = lista.Select(c => c.Id).ToArray() }, ct)).ToLookup(k => k.ComposicaoId);
        return [.. lista.Select(c => c with { Camadas = [.. camadas[c.Id]], Papeis = [.. camadas[c.Id].Select(k => k.PapelId)] })];
    }

    public Task<bool> CodigoEmUsoAsync(string codigo, long? excetoId, CancellationToken ct) => db.ValorAsync<bool>(
        "select exists (select 1 from composicao where upper(codigo) = upper(@codigo) and id is distinct from @excetoId)", new { codigo, excetoId }, ct);

    public async Task<long?> SalvarAsync(ComposicaoDto c, CancellationToken ct)
    {
        var p = new { c.Id, c.Codigo, c.Descricao, onda = c.Onda.ToString(), c.Ativo };
        var id = await db.ObterAsync<long?>(c.Id == 0 ? "insert into composicao (codigo, descricao, onda, ativo) values (@Codigo, @Descricao, @onda, @Ativo) returning id"
            : "update composicao set codigo = @Codigo, descricao = @Descricao, onda = @onda, ativo = @Ativo where id = @Id returning id", p, ct);
        if (id is null) return null;
        await db.ExecutarAsync("delete from composicao_camada where composicao_id = @id", new { id }, ct);
        await db.ExecutarAsync("insert into composicao_camada (composicao_id, ordem, papel_id) select @id, n.ordem, n.papel from unnest(@papeis) with ordinality as n (papel, ordem)", new { id, papeis = c.Papeis.ToArray() }, ct);
        return id;
    }
}

public sealed class TintaRepository(SessaoDb db) : ITintaRepository
{
    private const string Consulta = """
        select t.id, t.codigo, t.nome, t.tom, t.gasto_g_m2 as gasto_gm2, t.saldo_g, t.estoque_minimo_g, t.endereco, t.ativo, (select count(distinct x.caixa_id)::int from caixa_tinta x where x.tinta_id = t.id) as produtos from tinta t
        """;

    public Task<IReadOnlyList<TintaDto>> ListarAsync(bool inativas, CancellationToken ct) => db.ListarAsync<TintaDto>($"{Consulta} where @inativas or t.ativo or t.saldo_g > 0 order by upper(t.codigo)", new { inativas }, ct);
    public Task<TintaDto?> ObterAsync(long id, CancellationToken ct) => db.ObterAsync<TintaDto>($"{Consulta} where t.id = @id", new { id }, ct);

    public Task<bool> CodigoEmUsoAsync(string codigo, long? excetoId, CancellationToken ct) => db.ValorAsync<bool>(
        "select exists (select 1 from tinta where upper(codigo) = upper(@codigo) and id is distinct from @excetoId)", new { codigo, excetoId }, ct);

    public Task<long?> SalvarAsync(TintaDto t, CancellationToken ct) => db.ObterAsync<long?>(t.Id == 0
        ? "insert into tinta (codigo, nome, tom, gasto_g_m2, estoque_minimo_g, endereco, ativo) values (@Codigo, @Nome, @Tom, @GastoGM2, @EstoqueMinimoG, @Endereco, @Ativo) returning id"
        : "update tinta set codigo = @Codigo, nome = @Nome, tom = @Tom, gasto_g_m2 = @GastoGM2, estoque_minimo_g = @EstoqueMinimoG, endereco = @Endereco, ativo = @Ativo where id = @Id returning id",
        new { t.Id, t.Codigo, t.Nome, t.Tom, t.GastoGM2, t.EstoqueMinimoG, t.Endereco, t.Ativo }, ct);

    public Task<IReadOnlyList<MovimentoTintaDto>> MovimentosAsync(long id, CancellationToken ct) => db.ListarAsync<MovimentoTintaDto>("""
        select m.ocorrido_em, m.tipo, m.gramas, m.saldo_g, m.pedido_id, m.motivo, u.login as usuario from movimento_tinta m join usuario u on u.id = m.usuario_id where m.tinta_id = @id order by m.id desc limit 100
        """, new { id }, ct);

    public async Task<IReadOnlyDictionary<long, int>> UsadoNoPedidoAsync(long pedidoId, CancellationToken ct) => (await db.ListarAsync<(long Id, int Gramas)>(
        "select tinta_id, -sum(gramas)::int from movimento_tinta where pedido_id = @pedidoId and tipo = 'CONSUMO' group by tinta_id", new { pedidoId }, ct)).ToDictionary(x => x.Id, x => x.Gramas);

    public Task<int?> TravarAsync(long id, CancellationToken ct) => db.ObterAsync<int?>("select saldo_g from tinta where id = @id for update", new { id }, ct);

    public async Task MovimentarAsync(long id, TipoMovimentoPapel tipo, int gramas, int saldo, long? pedidoId, string? motivo, long usuarioId, CancellationToken ct)
    {
        await db.ExecutarAsync("update tinta set saldo_g = @saldo where id = @id", new { id, saldo }, ct);
        await db.ExecutarAsync("insert into movimento_tinta (tinta_id, tipo, gramas, saldo_g, pedido_id, motivo, usuario_id) values (@id, @tipo, @gramas, @saldo, @pedidoId, @motivo, @usuarioId)",
            new { id, tipo = tipo.ToString(), gramas, saldo, pedidoId, motivo, usuarioId }, ct);
    }
}

public sealed class FerramentaRepository(SessaoDb db) : IFerramentaRepository
{
    // Cada chapa que passa pela etapa é uma batida. Etapa desfeita deixa de contar sozinha.
    private const string Consulta = """
        select f.id, f.codigo, f.descricao, f.tipo, f.endereco, f.situacao, f.vida_batidas, f.batidas_antes, f.revisada_em, f.observacao, f.ativo,
               f.batidas_antes + coalesce((select sum(ceil(e.fardos::numeric * c.caixas_por_fardo / c.pecas_por_chapa)) from ferramenta_caixa x join caixa c on c.id = x.caixa_id join pedido_etapa e on e.caixa_id = x.caixa_id
                                            where x.ferramenta_id = f.id and e.concluida_em > f.revisada_em and e.operacoes & case f.tipo when 'FACA' then 8 else 2 end <> 0), 0)::int as batidas
          from ferramenta f
        """;

    private sealed record Ligacao(long Ferramenta, long Caixa, string Codigo);

    public async Task<IReadOnlyList<FerramentaDto>> ListarAsync(string? busca, bool inativas, CancellationToken ct) => await ComProdutosAsync(await db.ListarAsync<FerramentaDto>($"""
        {Consulta} where (@inativas or f.ativo) and (@busca::text is null or f.codigo ilike @busca or f.descricao ilike @busca or f.endereco ilike @busca
            or exists (select 1 from ferramenta_caixa x join caixa c on c.id = x.caixa_id where x.ferramenta_id = f.id and c.codigo ilike @busca)) order by f.tipo desc, upper(f.codigo)
        """, new { inativas, busca = Sql.Contem(busca) }, ct), ct);

    public async Task<FerramentaDto?> ObterAsync(long id, CancellationToken ct) => (await ComProdutosAsync(await db.ListarAsync<FerramentaDto>($"{Consulta} where f.id = @id", new { id }, ct), ct)).FirstOrDefault();

    private async Task<IReadOnlyList<FerramentaDto>> ComProdutosAsync(IReadOnlyList<FerramentaDto> lista, CancellationToken ct)
    {
        var produtos = (await db.ListarAsync<Ligacao>("select x.ferramenta_id as ferramenta, x.caixa_id as caixa, c.codigo from ferramenta_caixa x join caixa c on c.id = x.caixa_id where x.ferramenta_id = any(@ids) order by upper(c.codigo)",
            new { ids = lista.Select(f => f.Id).ToArray() }, ct)).ToLookup(l => l.Ferramenta);
        return [.. lista.Select(f => f with { Produtos = [.. produtos[f.Id].Select(l => l.Caixa)], Codigos = [.. produtos[f.Id].Select(l => l.Codigo)] })];
    }

    public Task<bool> CodigoEmUsoAsync(string codigo, long? excetoId, CancellationToken ct) => db.ValorAsync<bool>(
        "select exists (select 1 from ferramenta where upper(codigo) = upper(@codigo) and id is distinct from @excetoId)", new { codigo, excetoId }, ct);

    public async Task<long?> SalvarAsync(FerramentaDto f, CancellationToken ct)
    {
        // Corrigir as batidas iniciais não pode apagar a data da revisão.
        var id = await db.ObterAsync<long?>(f.Id == 0 ? """
            insert into ferramenta (codigo, descricao, tipo, endereco, situacao, vida_batidas, batidas_antes, observacao, ativo) values (@Codigo, @Descricao, @tipo, @Endereco, @situacao, @VidaBatidas, @BatidasAntes, @observacao, @Ativo) returning id
            """ : """
            update ferramenta set codigo = @Codigo, descricao = @Descricao, tipo = @tipo, endereco = @Endereco, situacao = @situacao, vida_batidas = @VidaBatidas, batidas_antes = @BatidasAntes, observacao = @observacao, ativo = @Ativo where id = @Id returning id
            """, new { f.Id, f.Codigo, f.Descricao, tipo = f.Tipo.ToString(), f.Endereco, situacao = f.Situacao.ToString(), f.VidaBatidas, f.BatidasAntes, observacao = Sql.Nulo(f.Observacao), f.Ativo }, ct);
        if (id is null) return null;
        await db.ExecutarAsync("delete from ferramenta_caixa where ferramenta_id = @id", new { id }, ct);
        await db.ExecutarAsync("insert into ferramenta_caixa (ferramenta_id, caixa_id) select @id, unnest(@produtos)", new { id, produtos = f.Produtos.ToArray() }, ct);
        return id;
    }

    public async Task<bool> MudarSituacaoAsync(long id, SituacaoFerramenta situacao, CancellationToken ct) => await db.ExecutarAsync("update ferramenta set situacao = @situacao where id = @id", new { id, situacao = situacao.ToString() }, ct) == 1;
    public async Task<bool> RevisarAsync(long id, CancellationToken ct) => await db.ExecutarAsync("update ferramenta set revisada_em = now(), batidas_antes = 0, situacao = 'DISPONIVEL' where id = @id", new { id }, ct) == 1;
}

public sealed class AparaRepository(SessaoDb db) : IAparaRepository
{
    private const long ChaveTrava = 7_203_110_540;
    private const string Patio = "select coalesce(sum(case tipo when 'GERADA' then kg else -kg end), 0)::int from apara";

    public Task<Pagina<AparaDto>> ListarAsync(Paginacao pagina, CancellationToken ct) => db.PaginarAsync<AparaDto>("a.id, a.tipo, a.data, a.kg, a.origem, m.nome as maquina, a.pedido_id, a.observacao, u.login as usuario",
        "from apara a join usuario u on u.id = a.usuario_id left join maquina m on m.id = a.maquina_id", "a.data desc, a.id desc", new DynamicParameters(), pagina, ct);

    public async Task<(int PapelKg, int NoPatioKg, IReadOnlyList<AparasPorOrigem> Origens)> ResumirAsync(DateOnly desde, CancellationToken ct) => (
        await db.ValorAsync<int>("select coalesce(-sum(kg), 0)::int from movimento_bobina where tipo = 'CONSUMO' and ocorrido_em >= @desde::date", new { desde }, ct), await db.ValorAsync<int>(Patio, null, ct),
        [.. (await db.ListarAsync<(string Origem, int Kg)>("select origem, sum(kg)::int from apara where tipo = 'GERADA' and data >= @desde group by origem order by sum(kg) desc, origem", new { desde }, ct)).Select(x => new AparasPorOrigem(Enum.Parse<OrigemApara>(x.Origem), x.Kg))]);

    public async Task<int> TravarPatioAsync(CancellationToken ct)
    {
        await db.ExecutarAsync("select pg_advisory_xact_lock(@ChaveTrava)", new { ChaveTrava }, ct);
        return await db.ValorAsync<int>(Patio, null, ct);
    }

    public Task<long> InserirAsync(RegistrarApara a, long usuarioId, CancellationToken ct) => db.ValorAsync<long>(
        "insert into apara (tipo, data, kg, origem, maquina_id, pedido_id, observacao, usuario_id) values (@tipo, @Data, @Kg, @origem, @MaquinaId, @PedidoId, @observacao, @usuarioId) returning id",
        new { tipo = a.Tipo.ToString(), a.Data, a.Kg, origem = a.Origem?.ToString(), a.MaquinaId, a.PedidoId, observacao = Sql.Nulo(a.Observacao), usuarioId }, ct);

    public async Task<bool> ExcluirAsync(long id, CancellationToken ct) => await db.ExecutarAsync("delete from apara where id = @id", new { id }, ct) == 1;
}

public sealed class EtiquetaRepository(SessaoDb db) : IEtiquetaRepository
{
    public Task<IReadOnlyList<ItemEtiquetado>> BuscarAsync(TipoEtiqueta? tipo, long? id, string texto, CancellationToken ct) => db.ListarAsync<ItemEtiquetado>("""
        select * from (
            select 'LOTE' as tipo, l.id, l.numero as codigo, c.codigo || ', ' || c.descricao as descricao from lote l join caixa c on c.id = l.caixa_id where (@tipo = 'LOTE' and l.id = @id) or upper(l.numero) = upper(@texto)
            union all select 'BOBINA', b.id, b.codigo, p.codigo || ', ' || p.descricao from bobina b join papel p on p.id = b.papel_id where (@tipo = 'BOBINA' and b.id = @id) or upper(b.codigo) = upper(@texto)
            union all select 'FERRAMENTA', f.id, f.codigo, f.descricao from ferramenta f where (@tipo = 'FERRAMENTA' and f.id = @id) or upper(f.codigo) = upper(@texto)
            union all select 'TINTA', t.id, t.codigo, t.nome from tinta t where (@tipo = 'TINTA' and t.id = @id) or upper(t.codigo) = upper(@texto)
            union all select 'PRODUTO', c.id, c.codigo, c.descricao from caixa c where (@tipo = 'PRODUTO' and c.id = @id) or upper(c.codigo) = upper(@texto)) x
         order by x.tipo = @tipo and x.id = @id desc nulls last, x.tipo, x.id limit 20
        """, new { tipo = tipo?.ToString(), id, texto }, ct);
}
