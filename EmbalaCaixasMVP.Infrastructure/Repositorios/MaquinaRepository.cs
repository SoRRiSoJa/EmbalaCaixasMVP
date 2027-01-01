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
    public async Task<IReadOnlyList<EtapaGravada>> ListarAsync(IReadOnlyCollection<long> pedidos, CancellationToken ct) => pedidos.Count == 0 ? [] : [.. (await db.ListarAsync<(long Pedido, long Caixa, int Ordem, int Operacoes, long? Maquina, int Escolhida)>(
        "select pedido_id, caixa_id, ordem, operacoes, maquina_id, escolhida from pedido_etapa where pedido_id = any(@ids) order by pedido_id, caixa_id, ordem", new { ids = pedidos.ToArray() }, ct))
        .Select(e => new EtapaGravada(e.Pedido, e.Caixa, e.Ordem, (Operacao)e.Operacoes, e.Maquina, (Operacao)e.Escolhida))];

    public async Task GravarAsync(long pedidoId, long caixaId, IReadOnlyList<Etapa> etapas, CancellationToken ct)
    {
        await db.ExecutarAsync("delete from pedido_etapa where pedido_id = @pedidoId and caixa_id = @caixaId", new { pedidoId, caixaId }, ct);
        for (var i = 0; i < etapas.Count; i++)
            await db.ExecutarAsync("insert into pedido_etapa (pedido_id, caixa_id, ordem, operacoes, maquina_id, escolhida) values (@pedidoId, @caixaId, @ordem, @operacoes, @MaquinaId, @escolhida)",
                new { pedidoId, caixaId, ordem = i + 1, operacoes = (int)etapas[i].Operacoes, etapas[i].MaquinaId, escolhida = (int)etapas[i].Escolhida }, ct);
    }

    public Task ApagarAsync(long pedidoId, CancellationToken ct) => db.ExecutarAsync("delete from pedido_etapa where pedido_id = @pedidoId", new { pedidoId }, ct);
}
