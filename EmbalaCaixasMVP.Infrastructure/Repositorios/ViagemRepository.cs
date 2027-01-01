using EmbalaCaixasMVP.Application.Producao;
using EmbalaCaixasMVP.Application.Viagens;
using EmbalaCaixasMVP.Domain.Viagens;

namespace EmbalaCaixasMVP.Infrastructure.Repositorios;

public sealed class ViagemRepository(SessaoDb db) : IViagemRepository
{
    public Task<Pagina<ViagemResumo>> ListarAsync(StatusViagem? status, Paginacao pagina, CancellationToken ct) => db.PaginarAsync<ViagemResumo>(
        "g.id, g.status, v.descricao as veiculo, v.placa, t.clientes, t.paradas, t.pedidos, t.entregues, t.fardos, g.metros, g.segundos, g.custo, cv.volume_ocupado, cv.peso_ocupado, t.entregar_ate, g.criado_em, g.saida_em",
        "g", "from viagem g where @status::text is null or g.status = @status",
        """
        join veiculo v on v.id = g.veiculo_id join carga c on c.viagem_id = g.id join carga_veiculo cv on cv.carga_id = c.id
          cross join lateral (select count(distinct vp.parada)::int as paradas, count(*)::int as pedidos, count(vp.entregue_em)::int as entregues, min(p.entregar_ate) as entregar_ate,
                                     sum((select sum(i.fardos) from pedido_item i where i.pedido_id = p.id))::int as fardos,
                                     (select string_agg(x.nome, ', ' order by x.parada) from (select distinct vq.parada, cl.nome from viagem_parada vq join pedido q on q.id = vq.pedido_id join cliente cl on cl.id = q.cliente_id where vq.viagem_id = g.id) x) as clientes
                                from viagem_parada vp join pedido p on p.id = vp.pedido_id where vp.viagem_id = g.id) t
        """, "case g.status when 'EM_ROTA' then 0 when 'PLANEJADA' then 1 else 2 end, g.id desc", new DynamicParameters(new { status = status?.ToString() }), pagina, ct);

    public async Task<ViagemDto?> ObterAsync(long id, CancellationToken ct)
    {
        var viagem = await db.ObterAsync<ViagemDto>("""
            select g.id, g.status, g.veiculo_id, v.descricao as veiculo, v.placa, g.distancias, g.metros, g.segundos, g.custo, g.plano_id, g.plano_custo, g.plano_minimo, g.plano_comprovado,
                   (select count(*)::int from viagem o where o.plano_id = g.plano_id) as viagens_do_plano, c.modo, cv.volume_ocupado, cv.peso_ocupado, g.criado_em, g.saida_prevista, g.saida_em, g.concluida_em,
                   f.empresa as fabrica, coalesce(f.latitude, 0) as fabrica_latitude, coalesce(f.longitude, 0) as fabrica_longitude
              from viagem g join veiculo v on v.id = g.veiculo_id join carga c on c.viagem_id = g.id join carga_veiculo cv on cv.carga_id = c.id cross join parametros f where g.id = @id
            """, new { id }, ct);
        return viagem is null ? null : viagem with
        {
            Entregas = await db.ListarAsync<EntregaDto>($"""
                select vp.ordem::int as ordem, vp.parada::int as parada, vp.pedido_id, cl.nome as cliente, concat_ws(', ', cl.logradouro, cl.numero, cl.bairro, cl.cidade || ' - ' || cl.uf) as endereco, cl.cidade || ' - ' || cl.uf as cidade,
                       p.observacao, coalesce(cl.latitude, 0) as latitude, coalesce(cl.longitude, 0) as longitude, vp.metros, vp.chegada_segundos, vp.espera_segundos, {ClienteRepository.Recebimento}, p.entregar_ate, p.urgente, t.fardos, t.peso_kg, vp.custo, vp.entregue_em,
                       t.produtos - round(t.produtos * p.desconto_pct / 100, 2) + p.frete_cobrado as receita
                  from viagem_parada vp join pedido p on p.id = vp.pedido_id join cliente cl on cl.id = p.cliente_id
                  cross join lateral (select sum(i.fardos)::int as fardos, round(sum(i.fardos * c.fardo_peso / 1000.0), 0) as peso_kg,
                                             case when count(*) = count(i.preco_unitario) then sum(round(i.fardos * c.caixas_por_fardo * i.preco_unitario, 2)) end as produtos
                                        from pedido_item i join caixa c on c.id = i.caixa_id where i.pedido_id = p.id) t
                 where vp.viagem_id = @id order by vp.ordem
                """, new { id }, ct)
        };
    }

    public Task<Viagem?> TravarAsync(long id, CancellationToken ct) => db.ObterAsync<Viagem>("select id, veiculo_id, status from viagem where id = @id for update", new { id }, ct);

    public Task<IReadOnlyList<PedidoParaRota>> PedidosParaRotaAsync(IReadOnlyCollection<long> pedidos, CancellationToken ct) => db.ListarAsync<PedidoParaRota>(
        $"select p.id, p.cliente_id, cl.nome as cliente, p.urgente, cl.latitude, cl.longitude, {ClienteRepository.Recebimento} from pedido p join cliente cl on cl.id = p.cliente_id where p.id = any(@pedidos) order by p.id", new { pedidos = pedidos.ToArray() }, ct);

    public Task<IReadOnlyList<(long PedidoId, bool Entregue)>> PedidosAsync(long id, CancellationToken ct) =>
        db.ListarAsync<(long, bool)>("select pedido_id, entregue_em is not null from viagem_parada where viagem_id = @id order by pedido_id", new { id }, ct);

    public async Task<long> InserirAsync(NovaViagem v, CancellationToken ct)
    {
        var id = await db.ValorAsync<long>("""
            insert into viagem (veiculo_id, distancias, metros, segundos, custo, plano_id, plano_custo, plano_minimo, plano_comprovado, usuario_id, saida_prevista)
            values (@VeiculoId, @distancias, @Metros, @Segundos, @Custo, @PlanoId, @PlanoCusto, @PlanoMinimo, @PlanoComprovado, @UsuarioId, @saida) returning id
            """, new { v.VeiculoId, distancias = v.Distancias.ToString(), v.Metros, v.Segundos, v.Custo, v.PlanoId, v.PlanoCusto, v.PlanoMinimo, v.PlanoComprovado, v.UsuarioId, saida = v.SaidaPrevista.UtcDateTime }, ct);
        for (var i = 0; i < v.Entregas.Count; i++)
        {
            var e = v.Entregas[i];
            await db.ExecutarAsync("insert into viagem_parada (viagem_id, ordem, pedido_id, parada, metros, chegada_segundos, espera_segundos, custo) values (@id, @ordem, @PedidoId, @Parada, @Metros, @ChegadaSegundos, @EsperaSegundos, @Custo)",
                new { id, ordem = i + 1, e.PedidoId, e.Parada, e.Metros, e.ChegadaSegundos, e.EsperaSegundos, e.Custo }, ct);
        }
        return id;
    }

    public Task GravarStatusAsync(Viagem viagem, CancellationToken ct) => db.ExecutarAsync("""
        update viagem set status = @status, saida_em = case when @status = 'EM_ROTA' then now() else saida_em end, concluida_em = case when @status = 'CONCLUIDA' then now() else concluida_em end where id = @Id
        """, new { viagem.Id, status = viagem.Status.ToString() }, ct);

    public Task EntregarAsync(long id, long pedidoId, CancellationToken ct) => db.ExecutarAsync("update viagem_parada set entregue_em = now() where viagem_id = @id and pedido_id = @pedidoId", new { id, pedidoId }, ct);

    public Task ExcluirAsync(long id, CancellationToken ct) => db.ExecutarAsync("delete from viagem where id = @id", new { id }, ct);
}

public sealed class FilaRepository(SessaoDb db) : IFilaRepository
{
    private const long ChaveTrava = 7_203_110_539;

    public Task TravarAsync(CancellationToken ct) => db.ExecutarAsync("select pg_advisory_xact_lock(@ChaveTrava)", new { ChaveTrava }, ct);

    public Task<IReadOnlyList<PedidoNaFila>> PedidosAsync(CancellationToken ct) => db.ListarAsync<PedidoNaFila>("""
        select p.id, cl.nome as cliente, cl.cidade, cl.uf, p.entregar_ate, p.urgente, p.na_fila_em, (select sum(i.fardos)::int from pedido_item i where i.pedido_id = p.id) as fardos,
               coalesce((select sum(s.fardos)::int from pedido_lote s where s.pedido_id = p.id), 0) as reservado
          from pedido p join cliente cl on cl.id = p.cliente_id where p.status = 'NA_FILA' order by p.urgente desc, p.entregar_ate nulls last, p.na_fila_em, p.id
        """, null, ct);

    public async Task<IReadOnlyList<FaltaNaFila>> FaltasAsync(CancellationToken ct) => [.. (await db.ListarAsync<(long Pedido, long Caixa, int Fardos, int Reservado)>("""
        select i.pedido_id, i.caixa_id, i.fardos, coalesce((select sum(s.fardos) from pedido_lote s join lote l on l.id = s.lote_id where s.pedido_id = i.pedido_id and l.caixa_id = i.caixa_id), 0)::int
          from pedido_item i join pedido p on p.id = i.pedido_id where p.status = 'NA_FILA' order by i.pedido_id, i.caixa_id
        """, null, ct)).Select(f => new FaltaNaFila(f.Pedido, f.Caixa, f.Fardos, f.Reservado))];
}
