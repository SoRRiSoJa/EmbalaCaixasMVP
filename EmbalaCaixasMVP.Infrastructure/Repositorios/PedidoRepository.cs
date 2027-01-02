using EmbalaCaixasMVP.Application.Cadastros;
using EmbalaCaixasMVP.Application.Painel;
using EmbalaCaixasMVP.Application.Pedidos;
using EmbalaCaixasMVP.Domain.Cadastros;
using EmbalaCaixasMVP.Domain.Estoque;
using EmbalaCaixasMVP.Domain.Pedidos;

namespace EmbalaCaixasMVP.Infrastructure.Repositorios;

public sealed class PedidoRepository(SessaoDb db, IParametrosRepository parametros) : IPedidoRepository
{
    private const string Volume = "c.fardo_comprimento::numeric * c.fardo_largura * c.fardo_altura / 1000000000";

    public Task<Pagina<PedidoResumo>> ListarAsync(string? busca, StatusPedido? status, Paginacao pagina, CancellationToken ct) => db.PaginarAsync<PedidoResumo>(
        """
        p.id, cl.nome as cliente, cl.cidade, cl.uf, p.status, p.entregar_ate, p.criado_em, p.aviso_carga, p.urgente, vp.viagem_id, t.fardos, t.volume_m3, t.peso_kg,
        round((t.produtos - round(t.produtos * p.desconto_pct / 100, 2)) * (1 + p.ipi_pct / 100) + p.frete_cobrado, 2) as total,
        g.id is not null as tem_carga, coalesce(g.fardos_fora, 0) as fardos_fora,
        (select string_agg(v.descricao || ' (' || v.placa || ')', ', ' order by cv.ordem) from carga_veiculo cv join veiculo v on v.id = cv.veiculo_id where cv.carga_id = g.id) as veiculos
        """,
        "p",
        """
        from pedido p join cliente cl on cl.id = p.cliente_id
         where (@status::text is null or p.status = @status) and (@busca::text is null or cl.nome ilike @busca or cl.cidade ilike @busca or p.id = @numero)
        """,
        $"""
        join cliente cl on cl.id = p.cliente_id left join viagem_parada vp on vp.pedido_id = p.id left join carga g on g.pedido_id = p.id or g.viagem_id = vp.viagem_id
          cross join lateral (select coalesce(sum(i.fardos), 0)::int as fardos, round(coalesce(sum(i.fardos * {Volume}), 0), 1) as volume_m3, round(coalesce(sum(i.fardos * c.fardo_peso / 1000.0), 0), 0) as peso_kg,
                                     case when count(*) = count(i.preco_unitario) then sum(round(i.fardos * c.caixas_por_fardo * i.preco_unitario, 2)) end as produtos
                                from pedido_item i join caixa c on c.id = i.caixa_id where i.pedido_id = p.id) t
        """,
        "case p.status when 'CONFIRMADO' then 0 when 'NA_FILA' then 1 when 'RASCUNHO' then 2 when 'EXPEDIDO' then 3 else 4 end, p.urgente desc, p.entregar_ate nulls last, p.id desc",
        new DynamicParameters(new { status = status?.ToString(), busca = Sql.Contem(busca), numero = long.TryParse(busca, out var n) ? n : (long?)null }), pagina, ct);

    private sealed record Localizacao
    {
        public decimal? Latitude { get; init; }
        public decimal? Longitude { get; init; }
    }

    public async Task<PedidoDto?> ObterAsync(long id, CancellationToken ct)
    {
        var pedido = await db.ObterAsync<PedidoDto>($"""
            select p.id, p.cliente_id, cl.nome as cliente, p.status, p.entregar_ate, p.observacao, p.aviso_carga, p.criado_em, p.confirmado_em, p.expedido_em, p.entregue_em, p.cancelado_em,
                   p.urgente, p.na_fila_em, p.desconto_pct, p.frete_cobrado, p.ipi_pct, (select vp.viagem_id from viagem_parada vp where vp.pedido_id = p.id) as viagem_id,
                   exists (select 1 from carga g where g.pedido_id = p.id) as tem_carga,
                   concat_ws(', ', cl.logradouro, cl.numero, cl.bairro, cl.cidade || ' - ' || cl.uf) as endereco, {ClienteRepository.Recebimento}
              from pedido p join cliente cl on cl.id = p.cliente_id where p.id = @id
            """, new { id }, ct);
        if (pedido is null) return null;
        var local = (await db.ObterAsync<Localizacao>("select latitude, longitude from cliente where id = @ClienteId", new { pedido.ClienteId }, ct))!;
        var fabrica = await parametros.ObterAsync(ct);
        return pedido with
        {
            DistanciaKm = Frete.DistanciaKm(fabrica.Latitude, fabrica.Longitude, local.Latitude, local.Longitude),
            Itens = await db.ListarAsync<PedidoItemDto>($"""
                select i.caixa_id, c.codigo, c.descricao, c.caixas_por_fardo, i.fardos, round(i.fardos * {Volume}, 2) as volume_m3, round(i.fardos * c.fardo_peso / 1000.0, 1) as peso_kg, i.preco_unitario,
                       coalesce((select sum(s.fardos) from pedido_lote s join lote l on l.id = s.lote_id where s.pedido_id = i.pedido_id and l.caixa_id = c.id), 0)::int as reservado,
                       coalesce((select sum(l.saldo - l.reservado) from lote l where l.caixa_id = c.id and not l.bloqueado), 0)::int as livre
                  from pedido_item i join caixa c on c.id = i.caixa_id where i.pedido_id = @id order by upper(c.codigo)
                """, new { id }, ct),
            Lotes = await db.ListarAsync<PedidoLoteDto>("""
                select l.id as lote_id, l.numero, c.codigo, l.fabricado_em, s.fardos, l.endereco, l.bloqueado
                  from pedido_lote s join lote l on l.id = s.lote_id join caixa c on c.id = l.caixa_id where s.pedido_id = @id order by upper(c.codigo), l.fabricado_em, l.id
                """, new { id }, ct)
        };
    }

    public Task<Pedido?> TravarAsync(long id, CancellationToken ct) => db.ObterAsync<Pedido>("select id, cliente_id, status from pedido where id = @id for update", new { id }, ct);

    public Task<IReadOnlyList<(long CaixaId, string Codigo, int Fardos)>> ItensAsync(long id, CancellationToken ct) => db.ListarAsync<(long, string, int)>(
        "select i.caixa_id, c.codigo, i.fardos from pedido_item i join caixa c on c.id = i.caixa_id where i.pedido_id = @id order by i.caixa_id", new { id }, ct);

    public async Task<IReadOnlyList<Separacao>> SeparacoesAsync(long id, CancellationToken ct) => [.. (await db.ListarAsync<(long Lote, long Caixa, int Fardos)>(
        "select s.lote_id, l.caixa_id, s.fardos from pedido_lote s join lote l on l.id = s.lote_id where s.pedido_id = @id order by l.fabricado_em, l.id", new { id }, ct))
        .Select(s => new Separacao(s.Lote, s.Caixa, s.Fardos))];

    public async Task<long> InserirAsync(SalvarPedido pedido, decimal ipiPct, long usuarioId, CancellationToken ct)
    {
        var id = await db.ValorAsync<long>("insert into pedido (cliente_id, entregar_ate, observacao, usuario_id, urgente, desconto_pct, frete_cobrado, ipi_pct) values (@ClienteId, @EntregarAte, @observacao, @usuarioId, @Urgente, @DescontoPct, @FreteCobrado, @ipiPct) returning id",
            new { pedido.ClienteId, pedido.EntregarAte, pedido.Urgente, pedido.DescontoPct, pedido.FreteCobrado, ipiPct, observacao = Sql.Nulo(pedido.Observacao), usuarioId }, ct);
        await GravarItensAsync(id, pedido.Itens, ct);
        return id;
    }

    public async Task AtualizarAsync(long id, SalvarPedido pedido, decimal ipiPct, CancellationToken ct)
    {
        await db.ExecutarAsync("update pedido set cliente_id = @ClienteId, entregar_ate = @EntregarAte, observacao = @observacao, urgente = @Urgente, desconto_pct = @DescontoPct, frete_cobrado = @FreteCobrado, ipi_pct = @ipiPct where id = @id",
            new { id, pedido.ClienteId, pedido.EntregarAte, pedido.Urgente, pedido.DescontoPct, pedido.FreteCobrado, ipiPct, observacao = Sql.Nulo(pedido.Observacao) }, ct);
        await db.ExecutarAsync("delete from pedido_item where pedido_id = @id", new { id }, ct);
        await GravarItensAsync(id, pedido.Itens, ct);
    }

    private Task GravarItensAsync(long id, IReadOnlyList<ItemPedido> itens, CancellationToken ct) => db.ExecutarAsync(
        "insert into pedido_item (pedido_id, caixa_id, fardos, preco_unitario) select @id, i.caixa, i.fardos, i.preco from unnest(@caixas, @fardos, @precos) as i (caixa, fardos, preco)",
        new { id, caixas = itens.Select(i => i.CaixaId).ToArray(), fardos = itens.Select(i => i.Fardos).ToArray(), precos = itens.Select(i => i.PrecoUnitario).ToArray() }, ct);

    public Task GravarStatusAsync(Pedido pedido, CancellationToken ct) => db.ExecutarAsync("""
        update pedido set status = @status, na_fila_em = case when @status = 'NA_FILA' then now() when @status = 'RASCUNHO' then null else na_fila_em end,
               confirmado_em = case when @status = 'CONFIRMADO' then now() else confirmado_em end, expedido_em = case when @status = 'EXPEDIDO' then now() else expedido_em end,
               entregue_em = case when @status = 'ENTREGUE' then now() else entregue_em end, cancelado_em = case when @status = 'CANCELADO' then now() else cancelado_em end
         where id = @Id
        """, new { pedido.Id, status = pedido.Status.ToString() }, ct);

    public async Task GravarSeparacoesAsync(long id, IReadOnlyCollection<Separacao> separacoes, CancellationToken ct)
    {
        await db.ExecutarAsync("delete from pedido_lote where pedido_id = @id", new { id }, ct);
        await db.ExecutarAsync("insert into pedido_lote (pedido_id, lote_id, fardos) select @id, s.lote, s.fardos from unnest(@lotes, @fardos) as s (lote, fardos)",
            new { id, lotes = separacoes.Select(s => s.LoteId).ToArray(), fardos = separacoes.Select(s => s.Quantidade).ToArray() }, ct);
    }

    public Task<int?> FardosForaAsync(long id, CancellationToken ct) => db.ObterAsync<int?>("select fardos_fora from carga where pedido_id = @id", new { id }, ct);

    public Task<long?> ViagemAsync(long id, CancellationToken ct) => db.ObterAsync<long?>("select viagem_id from viagem_parada where pedido_id = @id", new { id }, ct);

    public Task AvisarCargaAsync(long id, string? aviso, CancellationToken ct) => db.ExecutarAsync("update pedido set aviso_carga = left(@aviso, 500) where id = @id", new { id, aviso }, ct);
}

public sealed class PainelRepository(SessaoDb db) : IPainelRepository
{
    public async Task<PainelNumeros> NumerosAsync(DateOnly hoje, CancellationToken ct) => (await db.ObterAsync<PainelNumeros>("""
        select p.*, l.*, m.*, v.*, o.*, g.*
          from (select count(*) filter (where status = 'RASCUNHO')::int as rascunhos, count(*) filter (where status = 'NA_FILA')::int as na_fila, count(*) filter (where status = 'CONFIRMADO')::int as confirmados, count(*) filter (where status = 'EXPEDIDO')::int as expedidos,
                       count(*) filter (where status in ('NA_FILA', 'CONFIRMADO') and entregar_ate < @hoje)::int as atrasados,
                       count(*) filter (where expedido_em >= now() - interval '30 days')::int as expedidos30_dias from pedido) p,
               (select coalesce(sum(saldo), 0)::int as fardos_no_galpao, coalesce(sum(reservado), 0)::int as fardos_reservados, coalesce(sum(saldo - reservado) filter (where bloqueado), 0)::int as fardos_bloqueados from lote where saldo > 0) l,
               (select (select count(*) from caixa c where c.ativo and c.estoque_minimo > 0 and c.estoque_minimo > coalesce((select sum(x.saldo - x.reservado) from lote x where x.caixa_id = c.id and x.saldo > 0 and not x.bloqueado), 0))::int
                     + (select count(*) from papel k where k.ativo and k.estoque_minimo_kg > 0 and k.estoque_minimo_kg > coalesce((select sum(b.saldo_kg) from bobina b where b.papel_id = k.id and b.saldo_kg > 0 and not b.bloqueado), 0))::int as abaixo_do_minimo) m,
               (select count(*) filter (where situacao = 'DISPONIVEL')::int as veiculos_disponiveis, count(*) filter (where situacao = 'EM_VIAGEM')::int as veiculos_em_viagem,
                       count(*) filter (where situacao = 'MANUTENCAO')::int as veiculos_em_manutencao from veiculo where ativo) v,
               (select round(avg(cv.volume_ocupado), 4) as ocupacao_media from carga_veiculo cv join carga c on c.id = cv.carga_id left join pedido x on x.id = c.pedido_id left join viagem g on g.id = c.viagem_id
                 where coalesce(x.expedido_em, g.saida_em) >= now() - interval '30 days') o,
               (select count(*) filter (where status = 'PLANEJADA')::int as viagens_planejadas, count(*) filter (where status = 'EM_ROTA')::int as viagens_em_rota from viagem) g
        """, new { hoje }, ct))!;
}
