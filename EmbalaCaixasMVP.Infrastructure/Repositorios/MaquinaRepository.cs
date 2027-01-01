using EmbalaCaixasMVP.Application.Cadastros;
using EmbalaCaixasMVP.Application.Producao;
using EmbalaCaixasMVP.Domain.Producao;

namespace EmbalaCaixasMVP.Infrastructure.Repositorios;

public sealed class MaquinaRepository(SessaoDb db) : IMaquinaRepository
{
    private const string Consulta = """
        select m.id, m.codigo, m.nome, m.tipo, m.linha_id, l.nome as linha, m.fabricante, m.modelo, m.ano, m.operacoes, m.largura_min, m.largura_max, m.comprimento_min, m.comprimento_max, m.refile,
               m.ondas, m.cores, m.velocidade, m.preparo_minutos, m.custo_hora, m.ficha::text as ficha, m.situacao, m.observacao, m.ativo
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
        insert into maquina (codigo, nome, tipo, linha_id, fabricante, modelo, ano, operacoes, largura_min, largura_max, comprimento_min, comprimento_max, refile, ondas, cores, velocidade, preparo_minutos, custo_hora, ficha, situacao, observacao, ativo)
        values (@Codigo, @Nome, @tipo, @LinhaId, @fabricante, @modelo, @Ano, @operacoes, @LarguraMin, @LarguraMax, @ComprimentoMin, @ComprimentoMax, @Refile, @ondas, @Cores, @Velocidade, @PreparoMinutos, @CustoHora, @Ficha, @situacao, @observacao, @Ativo)
        returning id
        """, Parametros(maquina), ct);

    public async Task<bool> AtualizarAsync(MaquinaDto maquina, CancellationToken ct) => await db.ExecutarAsync("""
        update maquina set codigo = @Codigo, nome = @Nome, linha_id = @LinhaId, fabricante = @fabricante, modelo = @modelo, ano = @Ano, operacoes = @operacoes, largura_min = @LarguraMin, largura_max = @LarguraMax,
               comprimento_min = @ComprimentoMin, comprimento_max = @ComprimentoMax, refile = @Refile, ondas = @ondas, cores = @Cores, velocidade = @Velocidade, preparo_minutos = @PreparoMinutos,
               custo_hora = @CustoHora, ficha = @Ficha, situacao = @situacao, observacao = @observacao, ativo = @Ativo
         where id = @Id
        """, Parametros(maquina), ct) == 1;

    private static object Parametros(MaquinaDto m) => new
    {
        m.Id, m.Codigo, m.Nome, tipo = m.Tipo.ToString(), m.LinhaId, fabricante = Sql.Nulo(m.Fabricante), modelo = Sql.Nulo(m.Modelo), m.Ano, operacoes = (int)m.Operacoes, m.LarguraMin, m.LarguraMax, m.ComprimentoMin, m.ComprimentoMax,
        m.Refile, ondas = (int)m.Ondas, m.Cores, m.Velocidade, m.PreparoMinutos, m.CustoHora, m.Ficha, situacao = m.Situacao.ToString(), observacao = Sql.Nulo(m.Observacao), m.Ativo
    };
}

public sealed class ProcessoRepository(SessaoDb db) : IProcessoRepository
{
    private const string Chave = "pedido_id = @PedidoId and caixa_id = @CaixaId and rodada = @Rodada and ordem = @Ordem";

    public async Task<IReadOnlyList<EtapaGravada>> ListarAsync(IReadOnlyCollection<long> pedidos, CancellationToken ct) => pedidos.Count == 0 ? [] : await db.ListarAsync<EtapaGravada>("""
        select e.pedido_id, e.caixa_id, e.rodada, e.ordem, e.operacoes, e.maquina_id, e.escolhida, e.fardos, e.preparo_minutos, e.producao_minutos, e.iniciada_em, i.login as iniciada_por, e.concluida_em, f.login as concluida_por
          from pedido_etapa e left join usuario i on i.id = e.iniciada_por left join usuario f on f.id = e.concluida_por
         where e.pedido_id = any(@ids) order by e.pedido_id, e.caixa_id, e.rodada, e.ordem
        """, new { ids = pedidos.ToArray() }, ct);

    public async Task GravarAsync(long pedidoId, long caixaId, int rodada, int manter, IReadOnlyList<Etapa> etapas, CancellationToken ct)
    {
        await db.ExecutarAsync("delete from pedido_etapa where pedido_id = @pedidoId and caixa_id = @caixaId and rodada = @rodada and ordem > @manter", new { pedidoId, caixaId, rodada, manter }, ct);
        for (var i = 0; i < etapas.Count; i++)
            await db.ExecutarAsync("insert into pedido_etapa (pedido_id, caixa_id, rodada, ordem, operacoes, maquina_id, escolhida) values (@pedidoId, @caixaId, @rodada, @ordem, @operacoes, @MaquinaId, @escolhida)",
                new { pedidoId, caixaId, rodada, ordem = manter + i + 1, operacoes = (int)etapas[i].Operacoes, etapas[i].MaquinaId, escolhida = (int)etapas[i].Escolhida }, ct);
    }

    public async Task<IReadOnlyList<EtapaAberta>> AbertasAsync(CancellationToken ct) => await db.ListarAsync<EtapaAberta>("""
        select e.pedido_id, e.caixa_id, e.ordem, e.maquina_id, c.nome as cliente, p.entregar_ate, p.urgente
          from pedido_etapa e join pedido p on p.id = e.pedido_id join cliente c on c.id = p.cliente_id
         where e.iniciada_em is not null and e.concluida_em is null order by e.maquina_id
        """, null, ct);

    public async Task<IReadOnlyList<HistoricoMaquina>> HistoricoAsync(int dias, CancellationToken ct) => await db.ListarAsync<HistoricoMaquina>("""
        select maquina_id, count(*)::int as etapas, sum(preparo_minutos + producao_minutos) as previsto_minutos, sum(extract(epoch from concluida_em - iniciada_em) / 60) as real_minutos
          from pedido_etapa where concluida_em >= now() - make_interval(days => @dias) group by maquina_id
        """, new { dias }, ct);

    public Task TravarMaquinaAsync(long maquinaId, CancellationToken ct) => db.ExecutarAsync("select id from maquina where id = @maquinaId for no key update", new { maquinaId }, ct);

    public Task IniciarAsync(EtapaGravada e, int fardos, decimal preparoMinutos, decimal producaoMinutos, long usuario, CancellationToken ct) => db.ExecutarAsync(
        $"update pedido_etapa set iniciada_em = now(), iniciada_por = @usuario, fardos = @fardos, preparo_minutos = @preparoMinutos, producao_minutos = @producaoMinutos where {Chave}",
        new { e.PedidoId, e.CaixaId, e.Rodada, e.Ordem, usuario, fardos, preparoMinutos, producaoMinutos }, ct);

    public Task ConcluirAsync(EtapaGravada e, long usuario, CancellationToken ct) => db.ExecutarAsync($"update pedido_etapa set concluida_em = now(), concluida_por = @usuario where {Chave}", new { e.PedidoId, e.CaixaId, e.Rodada, e.Ordem, usuario }, ct);

    public Task DesfazerAsync(EtapaGravada e, CancellationToken ct) => db.ExecutarAsync(e.Aberta
        ? $"update pedido_etapa set iniciada_em = null, iniciada_por = null, fardos = null, preparo_minutos = null, producao_minutos = null where {Chave}"
        : $"update pedido_etapa set concluida_em = null, concluida_por = null where {Chave}", new { e.PedidoId, e.CaixaId, e.Rodada, e.Ordem }, ct);

    public Task ApagarAsync(long pedidoId, CancellationToken ct) => db.ExecutarAsync("delete from pedido_etapa where pedido_id = @pedidoId", new { pedidoId }, ct);
}
