using EmbalaCaixasMVP.Application.Estoque;
using EmbalaCaixasMVP.Domain.Estoque;

namespace EmbalaCaixasMVP.Infrastructure.Repositorios;

public sealed class AnaliseRepository(SessaoDb db) : IAnaliseRepository
{
    public Task<IReadOnlyList<ItemAnalise>> ItensAsync(AlvoContagem alvo, DateOnly hoje, CancellationToken ct) => db.ListarAsync<ItemAnalise>(alvo == AlvoContagem.LOTES ? """
        select c.id, c.codigo, c.descricao, c.estoque_minimo as minimo, c.reposicao_dias as prazo_dias, coalesce(l.saldo, 0) as saldo, coalesce(l.livre, 0) as livre, coalesce(f.falta, 0) as falta,
               coalesce(l.ate30, 0) as ate30, coalesce(l.de31a90, 0) as de31a90, coalesce(l.mais90, 0) as mais90, l.mais_antigo, u.quando as ultima_saida
          from caixa c
          left join (select caixa_id, sum(saldo)::int as saldo, coalesce(sum(saldo - reservado) filter (where not bloqueado), 0)::int as livre, min(fabricado_em) as mais_antigo,
                            coalesce(sum(saldo) filter (where @hoje - fabricado_em <= 30), 0)::int as ate30, coalesce(sum(saldo) filter (where @hoje - fabricado_em between 31 and 90), 0)::int as de31a90,
                            coalesce(sum(saldo) filter (where @hoje - fabricado_em > 90), 0)::int as mais90
                       from lote where saldo > 0 group by caixa_id) l on l.caixa_id = c.id
          left join (select i.caixa_id, sum(i.fardos - coalesce(r.fardos, 0))::int as falta
                       from pedido p join pedido_item i on i.pedido_id = p.id
                       left join (select s.pedido_id, x.caixa_id, sum(s.fardos) as fardos from pedido_lote s join lote x on x.id = s.lote_id group by s.pedido_id, x.caixa_id) r on r.pedido_id = p.id and r.caixa_id = i.caixa_id
                      where p.status = 'NA_FILA' group by i.caixa_id) f on f.caixa_id = c.id
          left join (select x.caixa_id, max(m.ocorrido_em) as quando from movimento_estoque m join lote x on x.id = m.lote_id where m.tipo = 'EXPEDICAO' group by x.caixa_id) u on u.caixa_id = c.id
         where c.ativo or l.caixa_id is not null order by upper(c.codigo)
        """ : """
        select p.id, p.codigo, p.descricao, p.estoque_minimo_kg as minimo, p.reposicao_dias as prazo_dias, coalesce(b.saldo, 0) as saldo, coalesce(b.livre, 0) as livre, 0 as falta,
               coalesce(b.ate30, 0) as ate30, coalesce(b.de31a90, 0) as de31a90, coalesce(b.mais90, 0) as mais90, b.mais_antigo, u.quando as ultima_saida
          from papel p
          left join (select papel_id, sum(saldo_kg)::int as saldo, coalesce(sum(saldo_kg) filter (where not bloqueado), 0)::int as livre, min(recebida_em) as mais_antigo,
                            coalesce(sum(saldo_kg) filter (where @hoje - recebida_em <= 30), 0)::int as ate30, coalesce(sum(saldo_kg) filter (where @hoje - recebida_em between 31 and 90), 0)::int as de31a90,
                            coalesce(sum(saldo_kg) filter (where @hoje - recebida_em > 90), 0)::int as mais90
                       from bobina where saldo_kg > 0 group by papel_id) b on b.papel_id = p.id
          left join (select x.papel_id, max(m.ocorrido_em) as quando from movimento_bobina m join bobina x on x.id = m.bobina_id where m.tipo = 'CONSUMO' group by x.papel_id) u on u.papel_id = p.id
         where p.ativo or b.papel_id is not null order by upper(p.codigo)
        """, new { hoje }, ct);

    public Task<IReadOnlyList<SaidaItem>> SaidasAsync(AlvoContagem alvo, DateTimeOffset desde, CancellationToken ct) => db.ListarAsync<SaidaItem>(alvo == AlvoContagem.LOTES ? """
        select d.caixa_id as id, sum(d.saiu)::bigint as soma, sum(d.saiu * d.saiu)::numeric as quadrados, count(*)::int as dias, sum(d.saiu) * min(c.fardo_peso) / 1000.0 as peso
          from (select l.caixa_id, sum(-m.fardos) as saiu from movimento_estoque m join lote l on l.id = m.lote_id
                 where m.tipo = 'EXPEDICAO' and m.ocorrido_em >= @desde group by l.caixa_id, m.ocorrido_em::date) d join caixa c on c.id = d.caixa_id group by d.caixa_id
        """ : """
        select d.papel_id as id, sum(d.saiu)::bigint as soma, sum(d.saiu * d.saiu)::numeric as quadrados, count(*)::int as dias, sum(d.saiu)::numeric as peso
          from (select b.papel_id, sum(-m.kg) as saiu from movimento_bobina m join bobina b on b.id = m.bobina_id
                 where m.tipo = 'CONSUMO' and m.ocorrido_em >= @desde group by b.papel_id, m.ocorrido_em::date) d group by d.papel_id
        """, new { desde = desde.UtcDateTime }, ct);
}

public sealed class ContagemRepository(SessaoDb db) : IContagemRepository
{
    private const string Colunas = """
        g.id, g.alvo, g.situacao, g.criada_em, q.login as criada_por, g.encerrada_em, e.login as encerrada_por, t.itens, t.contados, case when g.situacao <> 'ABERTA' then t.diferencas end as diferencas
        """;
    private const string Detalhes = """
        join usuario q on q.id = g.criada_por left join usuario e on e.id = g.encerrada_por
        cross join lateral (select count(*)::int as itens, count(i.contado)::int as contados, count(*) filter (where i.contado <> i.sistema)::int as diferencas from contagem_item i where i.contagem_id = g.id) t
        """;

    public Task<Pagina<ContagemResumo>> ListarAsync(Paginacao pagina, CancellationToken ct) => db.PaginarAsync<ContagemResumo>(Colunas, "g", "from contagem g", Detalhes, "g.id desc", new DynamicParameters(), pagina, ct);

    public Task<ContagemResumo?> ObterAsync(long id, CancellationToken ct) => db.ObterAsync<ContagemResumo>($"select {Colunas} from contagem g {Detalhes} where g.id = @id", new { id }, ct);

    public async Task<AcertoContagem> AcertoAsync(DateTimeOffset desde, CancellationToken ct) => (await db.ObterAsync<AcertoContagem>("""
        select count(*)::int as contados, count(*) filter (where i.contado = i.sistema)::int as certos
          from contagem g join contagem_item i on i.contagem_id = g.id where g.situacao = 'FECHADA' and g.encerrada_em >= @desde and i.contado is not null
        """, new { desde = desde.UtcDateTime }, ct))!;

    public Task<IReadOnlyList<ContagemItemDto>> ItensAsync(long id, CancellationToken ct) => db.ListarAsync<ContagemItemDto>("""
        select i.id, i.lote_id, i.bobina_id, coalesce(l.numero, b.codigo) as numero, coalesce(c.codigo, p.codigo) as codigo, coalesce(c.descricao, p.descricao) as descricao, coalesce(l.endereco, b.endereco) as endereco,
               i.classe, i.sistema, i.contado, u.login as contado_por, i.contado_em, i.ajustado
          from contagem_item i left join lote l on l.id = i.lote_id left join caixa c on c.id = l.caixa_id left join bobina b on b.id = i.bobina_id left join papel p on p.id = b.papel_id left join usuario u on u.id = i.contado_por
         where i.contagem_id = @id order by coalesce(l.endereco, b.endereco) nulls last, i.id
        """, new { id }, ct);

    public Task<IReadOnlyList<CandidatoContagem>> CandidatosAsync(AlvoContagem alvo, string? endereco, CancellationToken ct)
    {
        var (tabela, chave, item, saldo) = alvo == AlvoContagem.LOTES ? ("lote", "lote_id", "caixa_id", "saldo") : ("bobina", "bobina_id", "papel_id", "saldo_kg");
        return db.ListarAsync<CandidatoContagem>($"""
            select x.id, x.{item} as item_id, coalesce((select max(i.contado_em) from contagem_item i join contagem g on g.id = i.contagem_id where i.{chave} = x.id and g.situacao = 'FECHADA'), x.criado_em) as desde
              from {tabela} x
             where x.{saldo} > 0 and (@endereco::text is null or starts_with(x.endereco, @endereco))
               and not exists (select 1 from contagem_item i join contagem g on g.id = i.contagem_id where i.{chave} = x.id and g.situacao = 'ABERTA')
            """, new { endereco }, ct);
    }

    public async Task<long> CriarAsync(AlvoContagem alvo, IReadOnlyCollection<(long Id, ClasseGiro Classe)> itens, long usuarioId, CancellationToken ct)
    {
        var id = await db.ValorAsync<long>("insert into contagem (alvo, criada_por) values (@alvo, @usuarioId) returning id", new { alvo = alvo.ToString(), usuarioId }, ct);
        await db.ExecutarAsync($"insert into contagem_item (contagem_id, {(alvo == AlvoContagem.LOTES ? "lote_id" : "bobina_id")}, classe) select @id, n.item, n.classe from unnest(@itens, @classes) as n (item, classe)",
            new { id, itens = itens.Select(i => i.Id).ToArray(), classes = itens.Select(i => i.Classe.ToString()).ToArray() }, ct);
        return id;
    }

    public async Task<(AlvoContagem Alvo, SituacaoContagem Situacao)?> TravarAsync(long id, CancellationToken ct) =>
        await db.ObterAsync<Travada>("select alvo, situacao from contagem where id = @id for update", new { id }, ct) is { } t ? (t.Alvo, t.Situacao) : null;

    private sealed record Travada { public AlvoContagem Alvo { get; init; } public SituacaoContagem Situacao { get; init; } }

    public Task<int> AnotarAsync(long id, IReadOnlyCollection<ItemContado> itens, long usuarioId, CancellationToken ct) => db.ExecutarAsync("""
        update contagem_item i set contado = n.contado, sistema = coalesce((select l.saldo from lote l where l.id = i.lote_id), (select b.saldo_kg from bobina b where b.id = i.bobina_id)), contado_por = @usuarioId, contado_em = now()
          from unnest(@ids, @contados) as n (id, contado) where i.id = n.id and i.contagem_id = @id
        """, new { id, usuarioId, ids = itens.Select(i => i.ItemId).ToArray(), contados = itens.Select(i => i.Contado).ToArray() }, ct);

    public Task MarcarAjustadosAsync(IReadOnlyCollection<long> itens, CancellationToken ct) => db.ExecutarAsync("update contagem_item set ajustado = true where id = any(@ids)", new { ids = itens.ToArray() }, ct);

    public Task EncerrarAsync(long id, SituacaoContagem situacao, long usuarioId, CancellationToken ct) => db.ExecutarAsync(
        "update contagem set situacao = @situacao, encerrada_por = @usuarioId, encerrada_em = now() where id = @id", new { id, situacao = situacao.ToString(), usuarioId }, ct);
}
