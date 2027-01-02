using EmbalaCaixasMVP.Application.Cadastros;
using EmbalaCaixasMVP.Domain.Cadastros;

namespace EmbalaCaixasMVP.Infrastructure.Repositorios;

public sealed class ClienteRepository(SessaoDb db, IParametrosRepository parametros) : IClienteRepository
{
    /// <summary>Colunas que <see cref="ComRecebimento"/> espera.</summary>
    internal const string Recebimento = "cl.recebe_de, cl.recebe_ate, cl.recebe_de2, cl.recebe_ate2, cl.recebe_dias::int as recebe_dias";

    private sealed record Linha : ComRecebimento
    {
        public long Id { get; init; }
        public string Nome { get; init; } = "";
        public string? Documento { get; init; }
        public string? Contato { get; init; }
        public string? Telefone { get; init; }
        public string? Email { get; init; }
        public string? Cep { get; init; }
        public string? Logradouro { get; init; }
        public string? Numero { get; init; }
        public string? Complemento { get; init; }
        public string? Bairro { get; init; }
        public string Cidade { get; init; } = "";
        public string Uf { get; init; } = "";
        public string? Observacao { get; init; }
        public bool Ativo { get; init; }
        public decimal? Latitude { get; init; }
        public decimal? Longitude { get; init; }
        public bool Anonimizado { get; init; }
    }

    public Task<Pagina<ClienteResumo>> ListarAsync(string? busca, bool inativos, Paginacao pagina, CancellationToken ct)
    {
        var p = new DynamicParameters(new { busca = Sql.Contem(busca), digitos = Documento.SoDigitos(busca) is { } d ? $"{d}%" : null, inativos });
        return db.PaginarAsync<ClienteResumo>(
            "c.id, c.nome, c.documento, c.telefone, c.cidade, c.uf, c.ativo, (select count(*)::int from pedido p where p.cliente_id = c.id) as pedidos",
            """
            from cliente c where (@inativos or c.ativo)
               and (@busca::text is null or c.nome ilike @busca or c.cidade ilike @busca or c.documento like @digitos)
            """, "lower(c.nome), c.id", p, pagina, ct);
    }

    public async Task<ClienteDto?> ObterAsync(long id, CancellationToken ct)
    {
        if (await db.ObterAsync<Linha>($"select cl.id, cl.nome, cl.documento, cl.contato, cl.telefone, cl.email, cl.cep, cl.logradouro, cl.numero, cl.complemento, cl.bairro, cl.cidade, cl.uf, cl.observacao, cl.ativo, cl.latitude, cl.longitude, cl.anonimizado_em is not null as anonimizado, {Recebimento} from cliente cl where cl.id = @id", new { id }, ct) is not { } c) return null;
        var fabrica = await parametros.ObterAsync(ct);
        return new(c.Id, new()
        {
            Nome = c.Nome, Documento = c.Documento, Contato = c.Contato, Telefone = c.Telefone, Email = c.Email, Cep = c.Cep, Logradouro = c.Logradouro, Numero = c.Numero,
            Complemento = c.Complemento, Bairro = c.Bairro, Cidade = c.Cidade, Uf = c.Uf, Observacao = c.Observacao, Recebimento = c.Horario(), Ativo = c.Ativo
        }, c.Latitude, c.Longitude, Frete.DistanciaKm(fabrica.Latitude, fabrica.Longitude, c.Latitude, c.Longitude), c.Anonimizado);
    }

    public Task<bool> DocumentoEmUsoAsync(string documento, long? excetoId, CancellationToken ct) => db.ValorAsync<bool>(
        "select exists (select 1 from cliente where documento = @documento and id is distinct from @excetoId)", new { documento, excetoId }, ct);

    public Task<long> InserirAsync(ClienteDados dados, decimal? latitude, decimal? longitude, CancellationToken ct) => db.ValorAsync<long>("""
        insert into cliente (nome, documento, contato, telefone, email, cep, logradouro, numero, complemento, bairro, cidade, uf, latitude, longitude, observacao, ativo, recebe_de, recebe_ate, recebe_de2, recebe_ate2, recebe_dias)
        values (@Nome, @Documento, @Contato, @Telefone, @Email, @Cep, @Logradouro, @Numero, @Complemento, @Bairro, @Cidade, @Uf, @latitude, @longitude, @Observacao, @Ativo, @De, @Ate, @De2, @Ate2, @dias) returning id
        """, Parametros(null, dados, latitude, longitude), ct);

    public async Task<bool> AtualizarAsync(long id, ClienteDados dados, decimal? latitude, decimal? longitude, CancellationToken ct) => await db.ExecutarAsync("""
        update cliente set nome = @Nome, documento = @Documento, contato = @Contato, telefone = @Telefone, email = @Email, cep = @Cep, logradouro = @Logradouro, numero = @Numero,
               complemento = @Complemento, bairro = @Bairro, cidade = @Cidade, uf = @Uf, latitude = @latitude, longitude = @longitude, observacao = @Observacao, ativo = @Ativo,
               recebe_de = @De, recebe_ate = @Ate, recebe_de2 = @De2, recebe_ate2 = @Ate2, recebe_dias = @dias
         where id = @id
        """, Parametros(id, dados, latitude, longitude), ct) == 1;

    private static object Parametros(long? id, ClienteDados d, decimal? latitude, decimal? longitude) => new
    {
        id, Nome = d.Nome.Trim(), d.Documento, Contato = Sql.Nulo(d.Contato), d.Telefone, Email = Sql.Nulo(d.Email), d.Cep, Logradouro = Sql.Nulo(d.Logradouro), Numero = Sql.Nulo(d.Numero),
        Complemento = Sql.Nulo(d.Complemento), Bairro = Sql.Nulo(d.Bairro), Cidade = d.Cidade.Trim(), d.Uf, latitude, longitude, Observacao = Sql.Nulo(d.Observacao), d.Ativo,
        d.Recebimento.De, d.Recebimento.Ate, d.Recebimento.De2, d.Recebimento.Ate2, dias = (short)d.Recebimento.Dias
    };
}

public sealed class CaixaRepository(SessaoDb db) : ICaixaRepository
{
    internal const string Colunas = """
        c.id, c.codigo, c.descricao, c.onda, c.comprimento, c.largura, c.altura, c.gramatura, c.caixas_por_fardo, c.fardo_comprimento, c.fardo_largura, c.fardo_altura, c.fardo_peso,
        c.empilhamento_maximo::int as empilhamento_maximo, c.pode_tombar, c.ativo, c.modelo, c.cor, c.resina, c.preco,
        c.cores_impressao, c.fechamento, c.chapa_comprimento, c.chapa_largura, c.pecas_por_chapa, c.paletizar, c.estoque_minimo, c.reposicao_dias,
        c.composicao_id, (select k.codigo from composicao k where k.id = c.composicao_id) as composicao, (select p.largura from composicao_camada k join papel p on p.id = k.papel_id where k.composicao_id = c.composicao_id and k.ordem = 1) as papel_largura
        """;

    private sealed record Tinta(long Caixa, int Ordem, long TintaId, decimal CoberturaPct);

    private async Task<IReadOnlyList<CaixaDto>> ComTintasAsync(IReadOnlyList<CaixaDto> lista, CancellationToken ct)
    {
        var tintas = (await db.ListarAsync<Tinta>("select caixa_id as caixa, ordem, tinta_id, cobertura_pct from caixa_tinta where caixa_id = any(@ids) order by caixa_id, ordem", new { ids = lista.Select(c => c.Id).ToArray() }, ct)).ToLookup(t => t.Caixa);
        return tintas.Count == 0 ? lista : [.. lista.Select(c => tintas.Contains(c.Id) ? c with { Tintas = [.. tintas[c.Id].Select(t => new TintaDaCaixa(t.Ordem, t.TintaId, t.CoberturaPct))] } : c)];
    }

    private async Task GravarTintasAsync(long id, IReadOnlyList<TintaDaCaixa> tintas, CancellationToken ct)
    {
        await db.ExecutarAsync("delete from caixa_tinta where caixa_id = @id", new { id }, ct);
        await db.ExecutarAsync("insert into caixa_tinta (caixa_id, ordem, tinta_id, cobertura_pct) select @id, n.ordem, n.tinta, n.cobertura from unnest(@ordens, @tintas, @coberturas) as n (ordem, tinta, cobertura)",
            new { id, ordens = tintas.Select(t => t.Ordem).ToArray(), tintas = tintas.Select(t => t.TintaId).ToArray(), coberturas = tintas.Select(t => t.CoberturaPct).ToArray() }, ct);
    }

    public async Task<IReadOnlyList<CaixaDto>> ListarAsync(string? busca, bool inativas, CancellationToken ct) => await ComTintasAsync(await db.ListarAsync<CaixaDto>(
        $"select {Colunas} from caixa c where (@inativas or c.ativo) and (@busca::text is null or c.codigo ilike @busca or c.descricao ilike @busca) order by upper(c.codigo)", new { busca = Sql.Contem(busca), inativas }, ct), ct);

    public async Task<CaixaDto?> ObterAsync(long id, CancellationToken ct) => (await ComTintasAsync(await db.ListarAsync<CaixaDto>($"select {Colunas} from caixa c where c.id = @id", new { id }, ct), ct)).FirstOrDefault();

    public Task<bool> CodigoEmUsoAsync(string codigo, long? excetoId, CancellationToken ct) => db.ValorAsync<bool>(
        "select exists (select 1 from caixa where upper(codigo) = upper(@codigo) and id is distinct from @excetoId)", new { codigo, excetoId }, ct);

    public async Task<long> InserirAsync(CaixaDto caixa, CancellationToken ct)
    {
        var id = await db.ValorAsync<long>("""
        insert into caixa (codigo, descricao, onda, comprimento, largura, altura, gramatura, caixas_por_fardo, fardo_comprimento, fardo_largura, fardo_altura, fardo_peso, empilhamento_maximo, pode_tombar, ativo, modelo, cor, resina, preco,
                           cores_impressao, fechamento, chapa_comprimento, chapa_largura, pecas_por_chapa, paletizar, estoque_minimo, reposicao_dias, composicao_id)
        values (@Codigo, @Descricao, @onda, @Comprimento, @Largura, @Altura, @Gramatura, @CaixasPorFardo, @FardoComprimento, @FardoLargura, @FardoAltura, @FardoPeso, @EmpilhamentoMaximo, @PodeTombar, @Ativo, @modelo, @cor, @Resina, @Preco,
                @CoresImpressao, @fechamento, @ChapaComprimento, @ChapaLargura, @PecasPorChapa, @Paletizar, @EstoqueMinimo, @ReposicaoDias, @ComposicaoId) returning id
        """, Parametros(caixa), ct);
        await GravarTintasAsync(id, caixa.Tintas, ct);
        return id;
    }

    public async Task<bool> AtualizarAsync(CaixaDto caixa, CancellationToken ct)
    {
        if (await db.ExecutarAsync("""
        update caixa set codigo = @Codigo, descricao = @Descricao, onda = @onda, comprimento = @Comprimento, largura = @Largura, altura = @Altura, gramatura = @Gramatura, caixas_por_fardo = @CaixasPorFardo,
               fardo_comprimento = @FardoComprimento, fardo_largura = @FardoLargura, fardo_altura = @FardoAltura, fardo_peso = @FardoPeso, empilhamento_maximo = @EmpilhamentoMaximo, pode_tombar = @PodeTombar, ativo = @Ativo,
               modelo = @modelo, cor = @cor, resina = @Resina, preco = @Preco,
               cores_impressao = @CoresImpressao, fechamento = @fechamento, chapa_comprimento = @ChapaComprimento, chapa_largura = @ChapaLargura, pecas_por_chapa = @PecasPorChapa, paletizar = @Paletizar, estoque_minimo = @EstoqueMinimo, reposicao_dias = @ReposicaoDias, composicao_id = @ComposicaoId
         where id = @Id
        """, Parametros(caixa), ct) != 1) return false;
        await GravarTintasAsync(caixa.Id, caixa.Tintas, ct);
        return true;
    }

    // O Dapper gravaria o enum como número.
    private static DynamicParameters Parametros(CaixaDto c)
    {
        var p = new DynamicParameters(c with { Tintas = [] });
        p.Add("onda", c.Onda.ToString());
        p.Add("modelo", c.Modelo.ToString());
        p.Add("cor", c.Cor.ToString());
        p.Add("fechamento", c.Fechamento.ToString());
        return p;
    }
}

public sealed class VeiculoRepository(SessaoDb db) : IVeiculoRepository
{
    private const string Consulta = """
        select v.id, v.placa, v.descricao, v.tipo, v.comprimento, v.largura, v.altura, v.porta_largura, v.porta_altura, v.capacidade_kg, v.custo_saida, v.custo_km, v.custo_hora, v.situacao, v.ativo,
               v.eixo_dianteiro, v.eixo_traseiro, v.tara_dianteira_kg, v.tara_traseira_kg, v.limite_dianteiro_kg, v.limite_traseiro_kg,
               (select max(g.id) from viagem g where g.veiculo_id = v.id and g.status in ('PLANEJADA', 'EM_ROTA')) as viagem_id,
               (select max(p.id) from carga_veiculo cv join carga c on c.id = cv.carga_id join pedido p on p.id = c.pedido_id where cv.veiculo_id = v.id and p.status in ('CONFIRMADO', 'EXPEDIDO')) as pedido_id
          from veiculo v
        """;

    public Task<IReadOnlyList<VeiculoDto>> ListarAsync(bool inativos, CancellationToken ct) =>
        db.ListarAsync<VeiculoDto>($"{Consulta} where @inativos or v.ativo order by v.comprimento::bigint * v.largura * v.altura, v.placa", new { inativos }, ct);

    public Task<VeiculoDto?> ObterAsync(long id, CancellationToken ct) => db.ObterAsync<VeiculoDto>($"{Consulta} where v.id = @id", new { id }, ct);

    public Task<bool> PlacaEmUsoAsync(string placa, long? excetoId, CancellationToken ct) => db.ValorAsync<bool>(
        "select exists (select 1 from veiculo where placa = @placa and id is distinct from @excetoId)", new { placa, excetoId }, ct);

    public Task<long> InserirAsync(VeiculoDto veiculo, CancellationToken ct) => db.ValorAsync<long>("""
        insert into veiculo (placa, descricao, tipo, comprimento, largura, altura, porta_largura, porta_altura, capacidade_kg, custo_saida, custo_km, situacao, ativo,
                             custo_hora, eixo_dianteiro, eixo_traseiro, tara_dianteira_kg, tara_traseira_kg, limite_dianteiro_kg, limite_traseiro_kg)
        values (@Placa, @Descricao, @tipo, @Comprimento, @Largura, @Altura, @PortaLargura, @PortaAltura, @CapacidadeKg, @CustoSaida, @CustoKm, @situacao, @Ativo,
                @CustoHora, @EixoDianteiro, @EixoTraseiro, @TaraDianteiraKg, @TaraTraseiraKg, @LimiteDianteiroKg, @LimiteTraseiroKg) returning id
        """, Parametros(veiculo), ct);

    public async Task<bool> AtualizarAsync(VeiculoDto veiculo, CancellationToken ct) => await db.ExecutarAsync("""
        update veiculo set placa = @Placa, descricao = @Descricao, tipo = @tipo, comprimento = @Comprimento, largura = @Largura, altura = @Altura, porta_largura = @PortaLargura, porta_altura = @PortaAltura,
               capacidade_kg = @CapacidadeKg, custo_saida = @CustoSaida, custo_km = @CustoKm, situacao = @situacao, ativo = @Ativo,
               custo_hora = @CustoHora, eixo_dianteiro = @EixoDianteiro, eixo_traseiro = @EixoTraseiro, tara_dianteira_kg = @TaraDianteiraKg, tara_traseira_kg = @TaraTraseiraKg,
               limite_dianteiro_kg = @LimiteDianteiroKg, limite_traseiro_kg = @LimiteTraseiroKg
         where id = @Id
        """, Parametros(veiculo), ct) == 1;

    public Task<IReadOnlyList<VeiculoDto>> TravarDaCargaAsync(long pedidoId, CancellationToken ct) => db.ListarAsync<VeiculoDto>("""
        select v.id, v.placa, v.situacao, v.ativo from veiculo v
         where v.id in (select cv.veiculo_id from carga_veiculo cv join carga c on c.id = cv.carga_id where c.pedido_id = @pedidoId) order by v.id for update
        """, new { pedidoId }, ct);

    public Task<VeiculoDto?> TravarAsync(long id, CancellationToken ct) => db.ObterAsync<VeiculoDto>("select id, placa, situacao, ativo from veiculo where id = @id for update", new { id }, ct);

    public Task MudarSituacaoAsync(IReadOnlyCollection<long> ids, SituacaoVeiculo situacao, CancellationToken ct) =>
        db.ExecutarAsync("update veiculo set situacao = @situacao where id = any(@ids)", new { ids = ids.ToArray(), situacao = situacao.ToString() }, ct);

    private static DynamicParameters Parametros(VeiculoDto v)
    {
        var p = new DynamicParameters(v);
        p.Add("tipo", v.Tipo.ToString());
        p.Add("situacao", v.Situacao.ToString());
        return p;
    }
}

public sealed class ParametrosRepository(SessaoDb db) : IParametrosRepository
{
    public async Task<ParametrosDto> ObterAsync(CancellationToken ct) => (await db.ObterAsync<ParametrosDto>("""
        select empresa, cep, logradouro, numero, bairro, cidade, uf, latitude, longitude, apoio_minimo_pct::int as apoio_minimo_pct,
               palete_comprimento, palete_largura, palete_altura_base, palete_altura_maxima, palete_peso_kg, palete_carga_kg, ipi_pct, velocidade_media, minutos_parada, minutos_cem_fardos, jornada_horas, saida_de, saida_ate,
               endereco_sistema, fator_e, fator_b, fator_c, perda_papel_pct, producao_inicio, producao_horas, producao_dias::int as producao_dias from parametros
        """, null, ct))! with
    {
        Precos = [.. (await db.ListarAsync<(string Onda, decimal? Preco)>("select onda, preco_m2 from preco_onda", null, ct)).Select(p => new PrecoOnda(Enum.Parse<TipoOnda>(p.Onda), p.Preco)).OrderBy(p => p.Onda)]
    };

    public async Task SalvarAsync(ParametrosDto p, CancellationToken ct)
    {
        foreach (var preco in p.Precos) await db.ExecutarAsync("update preco_onda set preco_m2 = @PrecoM2 where onda = @onda", new { preco.PrecoM2, onda = preco.Onda.ToString() }, ct);
        await db.ExecutarAsync("""
        update parametros set empresa = @Empresa, cep = @Cep, logradouro = @Logradouro, numero = @Numero, bairro = @Bairro, cidade = @Cidade, uf = @Uf, latitude = @Latitude, longitude = @Longitude,
               apoio_minimo_pct = @ApoioMinimoPct, palete_comprimento = @PaleteComprimento, palete_largura = @PaleteLargura, palete_altura_base = @PaleteAlturaBase,
               palete_altura_maxima = @PaleteAlturaMaxima, palete_peso_kg = @PaletePesoKg, palete_carga_kg = @PaleteCargaKg,
               ipi_pct = @IpiPct, velocidade_media = @VelocidadeMedia, minutos_parada = @MinutosParada, minutos_cem_fardos = @MinutosCemFardos, jornada_horas = @JornadaHoras, saida_de = @SaidaDe, saida_ate = @SaidaAte,
               endereco_sistema = @EnderecoSistema, fator_e = @FatorE, fator_b = @FatorB, fator_c = @FatorC, perda_papel_pct = @PerdaPapelPct, producao_inicio = @ProducaoInicio, producao_horas = @ProducaoHoras, producao_dias = @ProducaoDias
        """, p with { Empresa = p.Empresa.Trim(), Logradouro = Sql.Nulo(p.Logradouro), Numero = Sql.Nulo(p.Numero), Bairro = Sql.Nulo(p.Bairro), Cidade = Sql.Nulo(p.Cidade), Uf = Sql.Nulo(p.Uf), EnderecoSistema = Sql.Nulo(p.EnderecoSistema) }, ct);
    }
}
