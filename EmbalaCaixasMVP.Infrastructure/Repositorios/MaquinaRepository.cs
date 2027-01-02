using EmbalaCaixasMVP.Application.Cadastros;
using EmbalaCaixasMVP.Application.Producao;
using EmbalaCaixasMVP.Domain.Producao;

namespace EmbalaCaixasMVP.Infrastructure.Repositorios;

public sealed class MaquinaRepository(SessaoDb db) : IMaquinaRepository
{
    private const string Consulta = """
        select m.id, m.codigo, m.nome, m.tipo, m.linha_id, l.nome as linha, m.fabricante, m.modelo, m.ano, m.operacoes, m.largura_min, m.largura_max, m.comprimento_min, m.comprimento_max, m.refile,
               m.ondas, m.cores, m.velocidade, m.preparo_minutos, m.preparo_parcial, m.lavagem_minutos, m.custo_hora, m.ficha::text as ficha, m.situacao, m.observacao, m.ativo
          from maquina m left join maquina l on l.id = m.linha_id
        """;

    public async Task<IReadOnlyList<MaquinaDto>> ListarAsync(bool inativas, CancellationToken ct)
    {
        var todas = await db.ListarAsync<MaquinaDto>($"{Consulta} where @inativas or m.ativo", new { inativas }, ct);
        var conjuntos = todas.Where(m => m.LinhaId is not null).OrderBy(m => m.Tipo).ThenBy(m => m.Codigo, StringComparer.OrdinalIgnoreCase).ToLookup(m => m.LinhaId!.Value);
        var linhas = todas.Where(m => m.LinhaId is null).OrderBy(m => m.Tipo).ThenBy(m => m.Codigo, StringComparer.OrdinalIgnoreCase).ToList();
        // Conjunto de uma linha inativa continua na lista, no fim.
        return [.. linhas.SelectMany(m => conjuntos[m.Id].Prepend(m)), .. conjuntos.Where(g => linhas.All(m => m.Id != g.Key)).SelectMany(g => g)];
    }

    public Task<MaquinaDto?> ObterAsync(long id, CancellationToken ct) => db.ObterAsync<MaquinaDto>($"{Consulta} where m.id = @id", new { id }, ct);

    public Task<bool> CodigoEmUsoAsync(string codigo, long? excetoId, CancellationToken ct) => db.ValorAsync<bool>(
        "select exists (select 1 from maquina where upper(codigo) = upper(@codigo) and id is distinct from @excetoId)", new { codigo, excetoId }, ct);

    public Task<long> InserirAsync(MaquinaDto maquina, CancellationToken ct) => db.ValorAsync<long>("""
        insert into maquina (codigo, nome, tipo, linha_id, fabricante, modelo, ano, operacoes, largura_min, largura_max, comprimento_min, comprimento_max, refile, ondas, cores, velocidade, preparo_minutos, preparo_parcial, lavagem_minutos, custo_hora, ficha, situacao, observacao, ativo)
        values (@Codigo, @Nome, @tipo, @LinhaId, @fabricante, @modelo, @Ano, @operacoes, @LarguraMin, @LarguraMax, @ComprimentoMin, @ComprimentoMax, @Refile, @ondas, @Cores, @Velocidade, @PreparoMinutos, @PreparoParcial, @LavagemMinutos, @CustoHora, @Ficha, @situacao, @observacao, @Ativo)
        returning id
        """, Parametros(maquina), ct);

    public async Task<bool> AtualizarAsync(MaquinaDto maquina, CancellationToken ct) => await db.ExecutarAsync("""
        update maquina set codigo = @Codigo, nome = @Nome, linha_id = @LinhaId, fabricante = @fabricante, modelo = @modelo, ano = @Ano, operacoes = @operacoes, largura_min = @LarguraMin, largura_max = @LarguraMax,
               comprimento_min = @ComprimentoMin, comprimento_max = @ComprimentoMax, refile = @Refile, ondas = @ondas, cores = @Cores, velocidade = @Velocidade, preparo_minutos = @PreparoMinutos, preparo_parcial = @PreparoParcial, lavagem_minutos = @LavagemMinutos,
               custo_hora = @CustoHora, ficha = @Ficha, situacao = @situacao, observacao = @observacao, ativo = @Ativo
         where id = @Id
        """, Parametros(maquina), ct) == 1;

    private static object Parametros(MaquinaDto m) => new
    {
        m.Id, m.Codigo, m.Nome, tipo = m.Tipo.ToString(), m.LinhaId, fabricante = Sql.Nulo(m.Fabricante), modelo = Sql.Nulo(m.Modelo), m.Ano, operacoes = (int)m.Operacoes, m.LarguraMin, m.LarguraMax, m.ComprimentoMin, m.ComprimentoMax,
        m.Refile, ondas = (int)m.Ondas, m.Cores, m.Velocidade, m.PreparoMinutos, m.PreparoParcial, m.LavagemMinutos, m.CustoHora, m.Ficha, situacao = m.Situacao.ToString(), observacao = Sql.Nulo(m.Observacao), m.Ativo
    };
}

public sealed class ProcessoRepository(SessaoDb db) : IProcessoRepository
{
    private const string Chave = "pedido_id = @PedidoId and caixa_id = @CaixaId and rodada = @Rodada and ordem = @Ordem";

    private sealed class PausaLida
    {
        public long Id { get; init; }
        public long PedidoId { get; init; }
        public long CaixaId { get; init; }
        public int Rodada { get; init; }
        public int Ordem { get; init; }
        public MotivoPausa Motivo { get; init; }
        public string? Observacao { get; init; }
        public DateTime IniciadaEm { get; init; }
        public string IniciadaPor { get; init; } = "";
        public DateTime? EncerradaEm { get; init; }
    }

    public async Task<IReadOnlyList<EtapaGravada>> ListarAsync(IReadOnlyCollection<long> pedidos, CancellationToken ct)
    {
        if (pedidos.Count == 0) return [];
        var ids = new { ids = pedidos.ToArray() };
        var pausas = (await db.ListarAsync<PausaLida>("""
            select p.id, p.pedido_id, p.caixa_id, p.rodada, p.ordem, p.motivo, p.observacao, p.iniciada_em, u.login as iniciada_por, p.encerrada_em
              from etapa_pausa p join usuario u on u.id = p.iniciada_por where p.pedido_id = any(@ids) order by p.id
            """, ids, ct)).ToLookup(p => (p.PedidoId, p.CaixaId, p.Rodada, p.Ordem), p => new PausaEtapa { Id = p.Id, Motivo = p.Motivo, Observacao = p.Observacao, IniciadaEm = p.IniciadaEm, IniciadaPor = p.IniciadaPor, EncerradaEm = p.EncerradaEm });
        return [.. (await EtapasAsync(ids, ct)).Select(e => e with { Pausas = [.. pausas[(e.PedidoId, e.CaixaId, e.Rodada, e.Ordem)]] })];
    }

    private Task<IReadOnlyList<EtapaGravada>> EtapasAsync(object ids, CancellationToken ct) => db.ListarAsync<EtapaGravada>("""
        select e.pedido_id, e.caixa_id, e.rodada, e.ordem, e.operacoes, e.maquina_id, e.escolhida, e.fardos, e.preparo_minutos, e.producao_minutos, e.iniciada_em, i.login as iniciada_por, e.concluida_em, f.login as concluida_por, e.maquina_livre, e.sequencia,
               exists (select 1 from etapa_correcao x where (x.pedido_id, x.caixa_id, x.rodada, x.ordem) = (e.pedido_id, e.caixa_id, e.rodada, e.ordem)) as corrigida
          from pedido_etapa e left join usuario i on i.id = e.iniciada_por left join usuario f on f.id = e.concluida_por
         where e.pedido_id = any(@ids) order by e.pedido_id, e.caixa_id, e.rodada, e.ordem
        """, ids, ct);

    public async Task GravarAsync(long pedidoId, long caixaId, int rodada, int manter, IReadOnlyList<Etapa> etapas, CancellationToken ct)
    {
        await db.ExecutarAsync("delete from pedido_etapa where pedido_id = @pedidoId and caixa_id = @caixaId and rodada = @rodada and ordem > @manter", new { pedidoId, caixaId, rodada, manter }, ct);
        for (var i = 0; i < etapas.Count; i++)
            await db.ExecutarAsync("insert into pedido_etapa (pedido_id, caixa_id, rodada, ordem, operacoes, maquina_id, escolhida) values (@pedidoId, @caixaId, @rodada, @ordem, @operacoes, @MaquinaId, @escolhida)",
                new { pedidoId, caixaId, rodada, ordem = manter + i + 1, operacoes = (int)etapas[i].Operacoes, etapas[i].MaquinaId, escolhida = (int)etapas[i].Escolhida }, ct);
    }

    public async Task<IReadOnlyList<EtapaAberta>> AbertasAsync(CancellationToken ct) => await db.ListarAsync<EtapaAberta>("""
        select e.pedido_id, e.caixa_id, e.ordem, e.maquina_id, e.maquina_livre, exists (select 1 from etapa_pausa x where (x.pedido_id, x.caixa_id, x.rodada, x.ordem) = (e.pedido_id, e.caixa_id, e.rodada, e.ordem) and x.encerrada_em is null) as em_pausa, c.nome as cliente, p.entregar_ate, p.urgente
          from pedido_etapa e join pedido p on p.id = e.pedido_id join cliente c on c.id = p.cliente_id
         where e.iniciada_em is not null and e.concluida_em is null order by e.maquina_id, e.maquina_livre, e.iniciada_em
        """, null, ct);

    public async Task<IReadOnlyList<HistoricoMaquina>> HistoricoAsync(int dias, CancellationToken ct) => await db.ListarAsync<HistoricoMaquina>("""
        select maquina_id, count(*)::int as etapas, sum(preparo_minutos + producao_minutos) as previsto_minutos, sum(greatest(0, extract(epoch from concluida_em - iniciada_em - coalesce(p.tempo, interval '0')) / 60)) as real_minutos
          from pedido_etapa e left join lateral (select sum(x.encerrada_em - x.iniciada_em) as tempo from etapa_pausa x where (x.pedido_id, x.caixa_id, x.rodada, x.ordem) = (e.pedido_id, e.caixa_id, e.rodada, e.ordem)) p on true
         where concluida_em >= now() - make_interval(days => @dias) group by maquina_id
        """, new { dias }, ct);

    public async Task<IReadOnlyList<ParadaMaquina>> ParadasAsync(int dias, CancellationToken ct) => [.. (await db.ListarAsync<(long Maquina, string Motivo, int Vezes, decimal Minutos)>("""
        select e.maquina_id, p.motivo, count(*)::int, sum(extract(epoch from coalesce(p.encerrada_em, now()) - p.iniciada_em) / 60)
          from etapa_pausa p join pedido_etapa e using (pedido_id, caixa_id, rodada, ordem)
         where p.iniciada_em >= now() - make_interval(days => @dias) and p.motivo <> 'OUTRO_PEDIDO' group by e.maquina_id, p.motivo
        """, new { dias }, ct)).Select(p => new ParadaMaquina(p.Maquina, Enum.Parse<MotivoPausa>(p.Motivo), p.Vezes, p.Minutos))];

    public Task TravarMaquinaAsync(long maquinaId, CancellationToken ct) => db.ExecutarAsync("select id from maquina where id = @maquinaId for no key update", new { maquinaId }, ct);

    public Task IniciarAsync(EtapaGravada e, int fardos, decimal preparoMinutos, decimal producaoMinutos, long usuario, CancellationToken ct) => db.ExecutarAsync(
        $"update pedido_etapa set iniciada_em = now(), iniciada_por = @usuario, fardos = @fardos, preparo_minutos = @preparoMinutos, producao_minutos = @producaoMinutos where {Chave}",
        new { e.PedidoId, e.CaixaId, e.Rodada, e.Ordem, usuario, fardos, preparoMinutos, producaoMinutos }, ct);

    public Task ConcluirAsync(EtapaGravada e, long usuario, CancellationToken ct) => db.ExecutarAsync($"update pedido_etapa set concluida_em = now(), concluida_por = @usuario where {Chave}", new { e.PedidoId, e.CaixaId, e.Rodada, e.Ordem, usuario }, ct);

    public async Task PausarAsync(EtapaGravada e, MotivoPausa motivo, string? observacao, long usuario, CancellationToken ct)
    {
        await db.ExecutarAsync("insert into etapa_pausa (pedido_id, caixa_id, rodada, ordem, motivo, observacao, iniciada_por) values (@PedidoId, @CaixaId, @Rodada, @Ordem, @motivo, @observacao, @usuario)",
            new { e.PedidoId, e.CaixaId, e.Rodada, e.Ordem, motivo = motivo.ToString(), observacao, usuario }, ct);
        if (motivo == MotivoPausa.OUTRO_PEDIDO) await db.ExecutarAsync($"update pedido_etapa set maquina_livre = true where {Chave}", new { e.PedidoId, e.CaixaId, e.Rodada, e.Ordem }, ct);
    }

    public async Task RetomarAsync(EtapaGravada e, long usuario, CancellationToken ct)
    {
        await db.ExecutarAsync($"update etapa_pausa set encerrada_em = now(), encerrada_por = @usuario where {Chave} and encerrada_em is null", new { e.PedidoId, e.CaixaId, e.Rodada, e.Ordem, usuario }, ct);
        await OcuparAsync(e, ct);
    }

    private Task OcuparAsync(EtapaGravada e, CancellationToken ct) => db.ExecutarAsync($"update pedido_etapa set maquina_livre = false where {Chave} and maquina_livre", new { e.PedidoId, e.CaixaId, e.Rodada, e.Ordem }, ct);

    public async Task DesfazerAsync(EtapaGravada e, CancellationToken ct)
    {
        var emPausa = e.Registro?.Pausa is not null;
        // O início desfeito leva junto as pausas e as correções que a etapa teve.
        if (e.Aberta) await db.ExecutarAsync($"delete from etapa_pausa where {Chave}{(emPausa ? " and encerrada_em is null" : "")}", new { e.PedidoId, e.CaixaId, e.Rodada, e.Ordem }, ct);
        if (e.Aberta && !emPausa) await db.ExecutarAsync($"delete from etapa_correcao where {Chave}", new { e.PedidoId, e.CaixaId, e.Rodada, e.Ordem }, ct);
        if (emPausa) await OcuparAsync(e, ct);
        else await DesfazerMarcaAsync(e, ct);
    }

    private Task DesfazerMarcaAsync(EtapaGravada e, CancellationToken ct) => db.ExecutarAsync(e.Aberta
        ? $"update pedido_etapa set iniciada_em = null, iniciada_por = null, fardos = null, preparo_minutos = null, producao_minutos = null where {Chave}"
        : $"update pedido_etapa set concluida_em = null, concluida_por = null where {Chave}", new { e.PedidoId, e.CaixaId, e.Rodada, e.Ordem }, ct);

    public async Task<IReadOnlyList<EtapaGravada>> DaMaquinaAsync(long maquinaId, DateTime de, DateTime ate, CancellationToken ct)
    {
        var pedidos = await db.ListarAsync<long>("select distinct pedido_id from pedido_etapa where maquina_id = @maquinaId and iniciada_em < @ate and (concluida_em is null or concluida_em > @de)", new { maquinaId, de, ate }, ct);
        return [.. (await ListarAsync(pedidos, ct)).Where(e => e.MaquinaId == maquinaId && e.IniciadaEm < ate && (e.ConcluidaEm is null || e.ConcluidaEm > de))];
    }

    public async Task CorrigirAsync(EtapaGravada e, RegistroEtapa horas, CancellationToken ct)
    {
        await db.ExecutarAsync($"update pedido_etapa set iniciada_em = @IniciadaEm, concluida_em = @ConcluidaEm where {Chave}", new { e.PedidoId, e.CaixaId, e.Rodada, e.Ordem, horas.IniciadaEm, horas.ConcluidaEm }, ct);
        foreach (var p in horas.Pausas) await db.ExecutarAsync("update etapa_pausa set iniciada_em = @IniciadaEm, encerrada_em = @EncerradaEm where id = @Id", new { p.Id, p.IniciadaEm, p.EncerradaEm }, ct);
    }

    public Task GuardarCorrecaoAsync(EtapaGravada e, CorrecaoHora c, long usuario, CancellationToken ct) => db.ExecutarAsync(
        "insert into etapa_correcao (pedido_id, caixa_id, rodada, ordem, registro, pausa, antes, depois, motivo, corrigida_por) values (@PedidoId, @CaixaId, @Rodada, @Ordem, @registro, @pausa, @Antes, @Depois, @Motivo, @usuario)",
        new { e.PedidoId, e.CaixaId, e.Rodada, e.Ordem, registro = c.Registro.ToString(), pausa = c.Pausa?.ToString(), c.Antes, c.Depois, c.Motivo, usuario }, ct);

    public Task<IReadOnlyList<CorrecaoHora>> CorrecoesAsync(EtapaGravada e, CancellationToken ct) => db.ListarAsync<CorrecaoHora>($"""
        select c.registro, c.pausa, c.antes, c.depois, c.motivo, c.corrigida_em, u.login as corrigida_por
          from etapa_correcao c join usuario u on u.id = c.corrigida_por where {Chave} order by c.corrigida_em desc, c.id
        """, new { e.PedidoId, e.CaixaId, e.Rodada, e.Ordem }, ct);

    public async Task SequenciarAsync(IReadOnlyList<(long PedidoId, long CaixaId, int Ordem)> etapas, CancellationToken ct)
    {
        await db.ExecutarAsync("update pedido_etapa set sequencia = null where sequencia is not null", null, ct);
        await db.ExecutarAsync("""
            update pedido_etapa e set sequencia = n.lugar from unnest(@pedidos, @caixas, @ordens) with ordinality as n (pedido, caixa, ordem, lugar)
             where (e.pedido_id, e.caixa_id, e.ordem) = (n.pedido, n.caixa, n.ordem) and e.rodada = (select max(x.rodada) from pedido_etapa x where x.pedido_id = e.pedido_id and x.caixa_id = e.caixa_id)
            """, new { pedidos = etapas.Select(e => e.PedidoId).ToArray(), caixas = etapas.Select(e => e.CaixaId).ToArray(), ordens = etapas.Select(e => e.Ordem).ToArray() }, ct);
        await db.ExecutarAsync("update parametros set sequencia_em = case when @tem then now() end", new { tem = etapas.Count > 0 }, ct);
    }

    public Task<DateTime?> SequenciaEmAsync(CancellationToken ct) => db.ObterAsync<DateTime?>("select sequencia_em from parametros", null, ct);

    public Task ApagarAsync(long pedidoId, CancellationToken ct) => db.ExecutarAsync("delete from pedido_etapa where pedido_id = @pedidoId", new { pedidoId }, ct);
}
