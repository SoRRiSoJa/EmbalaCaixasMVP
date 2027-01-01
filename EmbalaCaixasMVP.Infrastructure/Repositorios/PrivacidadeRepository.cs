using EmbalaCaixasMVP.Application.Privacidade;

namespace EmbalaCaixasMVP.Infrastructure.Repositorios;

public sealed class PrivacidadeRepository(SessaoDb db) : IPrivacidadeRepository
{
    public async Task<AvisoPrivacidade> AvisoAsync(CancellationToken ct) => (await db.ObterAsync<AvisoPrivacidade>("""
        select empresa, nullif(concat_ws(', ', logradouro, numero, bairro, case when cidade is not null then concat_ws(' - ', cidade, uf) end), '') as endereco,
               encarregado, privacidade_contato as contato, privacidade_complemento as complemento, retencao_meses from parametros
        """, null, ct))!;

    public Task SalvarAsync(SalvarPrivacidade c, CancellationToken ct) => db.ExecutarAsync(
        "update parametros set encarregado = @encarregado, privacidade_contato = @contato, privacidade_complemento = @complemento, retencao_meses = @RetencaoMeses",
        new { encarregado = Sql.Nulo(c.Encarregado), contato = Sql.Nulo(c.Contato), complemento = Sql.Nulo(c.Complemento), c.RetencaoMeses }, ct);

    private const int Mostrados = 100;

    public async Task<(IReadOnlyList<ClienteVencido> Lista, int Total)> VencidosAsync(int meses, CancellationToken ct)
    {
        const string Origem = """
            from cliente c left join (select cliente_id, count(*)::int as pedidos, bool_or(status in ('RASCUNHO', 'NA_FILA', 'CONFIRMADO', 'EXPEDIDO')) as aberto, max(greatest(criado_em, entregue_em, cancelado_em)) as ultimo
                                        from pedido group by cliente_id) p on p.cliente_id = c.id
             where c.anonimizado_em is null and p.aberto is not true and greatest(c.criado_em, p.ultimo) < now() - make_interval(months => @meses)
            """;
        return (await db.ListarAsync<ClienteVencido>($"select c.id, c.nome, c.cidade, c.uf, coalesce(p.pedidos, 0) as pedidos, greatest(c.criado_em, p.ultimo) as ultimo_movimento {Origem} order by ultimo_movimento, c.id limit {Mostrados}", new { meses }, ct),
            await db.ValorAsync<int>($"select count(*)::int {Origem}", new { meses }, ct));
    }

    public Task<IReadOnlyList<RegistroPrivacidade>> RegistrosAsync(CancellationToken ct) => db.ListarAsync<RegistroPrivacidade>(
        "select r.tipo, r.referencia, u.login as usuario, r.ocorrido_em from privacidade_registro r join usuario u on u.id = r.usuario_id order by r.id desc limit 100", null, ct);

    public async Task<SituacaoCliente?> TravarClienteAsync(long id, CancellationToken ct)
    {
        if (await db.ObterAsync<long?>("select id from cliente where id = @id for update", new { id }, ct) is null) return null;
        return await db.ObterAsync<SituacaoCliente>("""
            select c.criado_em, c.anonimizado_em is not null as anonimizado, count(p.id)::int as pedidos, count(p.id) filter (where p.status in ('RASCUNHO', 'NA_FILA', 'CONFIRMADO', 'EXPEDIDO'))::int as abertos
              from cliente c left join pedido p on p.cliente_id = c.id where c.id = @id group by c.id
            """, new { id }, ct);
    }

    public async Task<IReadOnlyList<PedidoCopiado>> PedidosAsync(long clienteId, CancellationToken ct)
    {
        var itens = (await db.ListarAsync<(long Pedido, string Codigo, string Descricao, int Fardos, int CaixasPorFardo, decimal? Preco)>("""
            select i.pedido_id, c.codigo, c.descricao, i.fardos, c.caixas_por_fardo, i.preco_unitario
              from pedido p join pedido_item i on i.pedido_id = p.id join caixa c on c.id = i.caixa_id where p.cliente_id = @clienteId order by upper(c.codigo)
            """, new { clienteId }, ct)).ToLookup(i => i.Pedido, i => new ItemCopiado(i.Codigo, i.Descricao, i.Fardos, i.CaixasPorFardo, i.Preco));
        return [.. (await db.ListarAsync<PedidoCopiado>("select id, status, criado_em, entregar_ate, expedido_em, entregue_em, observacao from pedido where cliente_id = @clienteId order by id", new { clienteId }, ct))
            .Select(p => p with { Itens = [.. itens[p.Id]] })];
    }

    public Task ExcluirClienteAsync(long id, CancellationToken ct) => db.ExecutarAsync("delete from cliente where id = @id", new { id }, ct);

    public async Task AnonimizarClienteAsync(long id, CancellationToken ct)
    {
        // Ficam a cidade e o estado, para as somas por região. O que localiza ou nomeia a pessoa sai.
        await db.ExecutarAsync("""
            update cliente set nome = 'Cliente anonimizado ' || id, documento = null, contato = null, telefone = null, email = null, cep = null, logradouro = null, numero = null, complemento = null, bairro = null,
                   latitude = null, longitude = null, observacao = null, recebe_de = null, recebe_ate = null, recebe_de2 = null, recebe_ate2 = null, ativo = false, anonimizado_em = now() where id = @id
            """, new { id }, ct);
        await db.ExecutarAsync("update pedido set observacao = null, aviso_carga = null where cliente_id = @id", new { id }, ct);
    }

    public async Task<bool> AnonimizarUsuarioAsync(long id, CancellationToken ct) => await db.ExecutarAsync(
        "update usuario set login = 'usuario-' || id, senha_hash = '-', anonimizado_em = now() where id = @id and not ativo and anonimizado_em is null", new { id }, ct) == 1;

    // Abrir a mesma cópia várias vezes seguidas é um atendimento só.
    public Task RegistrarAsync(TipoRegistroPrivacidade tipo, long referencia, long usuarioId, CancellationToken ct) => db.ExecutarAsync("""
        insert into privacidade_registro (tipo, referencia, usuario_id)
        select @tipo, @referencia, @usuarioId
         where @tipo <> 'COPIA' or not exists (select 1 from privacidade_registro where tipo = @tipo and referencia = @referencia and usuario_id = @usuarioId and ocorrido_em > now() - interval '1 hour')
        """, new { tipo = tipo.ToString(), referencia, usuarioId }, ct);
}
