using System.Text.Json;
using System.Text.Json.Serialization;
using EmbalaCaixasMVP.Application.Cadastros;
using EmbalaCaixasMVP.Application.Cargas;

namespace EmbalaCaixasMVP.Infrastructure.Repositorios;

public sealed class CargaRepository(SessaoDb db) : ICargaRepository
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    public Task<IReadOnlyList<CaixaDto>> CaixasDoPedidoAsync(long pedidoId, CancellationToken ct) => db.ListarAsync<CaixaDto>(
        $"select {CaixaRepository.Colunas} from caixa c join pedido_item i on i.caixa_id = c.id where i.pedido_id = @pedidoId", new { pedidoId }, ct);

    public async Task<long> SubstituirAsync(NovaCarga carga, CancellationToken ct)
    {
        await db.ExecutarAsync("delete from carga where pedido_id = @PedidoId or viagem_id = @ViagemId", new { carga.PedidoId, carga.ViagemId }, ct);
        var plano = carga.Plano;
        var id = await db.ValorAsync<long>("""
            insert into carga (pedido_id, viagem_id, custo_minimo, modo, distancia_km, custo, fardos, fardos_fora, duracao_ms, combinacoes, sobras)
            values (@PedidoId, @ViagemId, @CustoMinimo, @modo, @DistanciaKm, @custo, @fardos, @fora, @duracao, @combinacoes::jsonb, @sobras::jsonb) returning id
            """, new
        {
            carga.PedidoId, carga.ViagemId, CustoMinimo = carga.PedidoId is null ? null : plano.CustoMinimo, modo = carga.Modo.ToString(), carga.DistanciaKm, custo = plano.Custo, fardos = plano.Veiculos.Sum(v => v.Fardos.Count), fora = plano.Sobras.Sum(s => s.Quantidade),
            duracao = (int)plano.Duracao.TotalMilliseconds, combinacoes = JsonSerializer.Serialize(carga.Combinacoes, Json), sobras = JsonSerializer.Serialize(carga.Sobras, Json)
        }, ct);

        for (var i = 0; i < plano.Veiculos.Count; i++)
        {
            var v = plano.Veiculos[i];
            var veiculo = await db.ValorAsync<long>("""
                insert into carga_veiculo (carga_id, veiculo_id, ordem, comprimento, largura, altura, capacidade_kg, custo, peso, volume_ocupado, peso_ocupado, comprimento_usado, paredes, centro_x, centro_z, recuo_frontal, eixos)
                values (@id, @VeiculoId, @ordem, @Comprimento, @Largura, @Altura, @CapacidadeKg, @Custo, @PesoGramas, @volume, @pesoOcupado, @ComprimentoUsado, @Paredes, @x, @z, @RecuoFrontal, @eixos::jsonb) returning id
                """, new
            {
                id, VeiculoId = v.Veiculo.Id, ordem = i + 1, v.Veiculo.Interno.Comprimento, v.Veiculo.Interno.Largura, v.Veiculo.Interno.Altura, v.Veiculo.CapacidadeKg, v.Veiculo.Custo, v.PesoGramas,
                volume = (decimal)v.VolumeOcupado, pesoOcupado = (decimal)v.PesoOcupado, v.ComprimentoUsado, v.Paredes, x = (decimal)v.CentroX, z = (decimal)v.CentroZ, v.RecuoFrontal,
                eixos = v.Veiculo.Eixos is { } e ? JsonSerializer.Serialize(new EixosDto(e.LimiteDianteiroKg, e.LimiteTraseiroKg, v.PesoPorTrecho), Json) : null
            }, ct);

            foreach (var p in v.Paletes)
                await db.ExecutarAsync("""
                    insert into carga_palete (carga_veiculo_id, numero, parede, x, z, tamanho_x, tamanho_z, altura, altura_base, peso, fardos)
                    values (@veiculo, @Numero, @Parede, @X, @Z, @TamanhoX, @TamanhoZ, @Altura, @AlturaBasePalete, @PesoGramas, @Fardos)
                    """, new { veiculo, p.Numero, p.Parede, p.X, p.Z, p.TamanhoX, p.TamanhoZ, p.Altura, carga.AlturaBasePalete, p.PesoGramas, p.Fardos }, ct);

            // Uma carreta passa de mil fardos: vai tudo em um comando só.
            var f = v.Fardos;
            await db.ExecutarAsync("""
                insert into carga_fardo (carga_veiculo_id, sequencia, caixa_id, pedido_id, parada, lote_id, parede, nivel, palete, x, y, z, tamanho_x, tamanho_y, tamanho_z)
                select @veiculo, * from unnest(@sequencia, @caixa, @pedido, @parada, @lote, @parede, @nivel, @palete, @x, @y, @z, @tx, @ty, @tz)
                """, new
            {
                veiculo, sequencia = f.Select(a => a.Sequencia).ToArray(), caixa = f.Select(a => carga.Origens[a.FardoId].CaixaId).ToArray(), pedido = f.Select(a => carga.Origens[a.FardoId].PedidoId).ToArray(),
                parada = f.Select(a => carga.Origens[a.FardoId].Parada).ToArray(), lote = carga.LotesPorVeiculo[i].ToArray(), parede = f.Select(a => a.Parede).ToArray(),
                nivel = f.Select(a => a.Nivel).ToArray(), palete = f.Select(a => a.Palete).ToArray(), x = f.Select(a => a.X).ToArray(), y = f.Select(a => a.Y).ToArray(), z = f.Select(a => a.Z).ToArray(),
                tx = f.Select(a => a.TamanhoX).ToArray(), ty = f.Select(a => a.TamanhoY).ToArray(), tz = f.Select(a => a.TamanhoZ).ToArray()
            }, ct);
        }
        return id;
    }

    private sealed class Extras
    {
        public string Sobras { get; init; } = "[]";
        public string Combinacoes { get; init; } = "[]";
    }

    private sealed class LinhaEixos
    {
        public long Id { get; init; }
        public string Eixos { get; init; } = "";
    }

    public Task RemoverDosPedidosAsync(IReadOnlyCollection<long> pedidos, CancellationToken ct) => db.ExecutarAsync("delete from carga where pedido_id = any(@pedidos)", new { pedidos = pedidos.ToArray() }, ct);

    public Task<CargaDto?> ObterDoPedidoAsync(long pedidoId, CancellationToken ct) => ObterAsync("g.pedido_id", pedidoId, ct);
    public Task<CargaDto?> ObterDaViagemAsync(long viagemId, CancellationToken ct) => ObterAsync("g.viagem_id", viagemId, ct);

    private async Task<CargaDto?> ObterAsync(string dono, long donoId, CancellationToken ct)
    {
        var carga = await db.ObterAsync<CargaDto>($"""
            select g.id, g.pedido_id, g.viagem_id, g.custo_minimo, exists (select 1 from pedido p where p.id = g.pedido_id and p.status = 'CANCELADO') as cancelado, g.modo, g.distancia_km, g.custo, g.fardos as fardos_alocados, g.fardos_fora, g.duracao_ms, g.criado_em, (select vg.saida_prevista from viagem vg where vg.id = g.viagem_id) as saida_prevista from carga g where {dono} = @donoId
            """, new { donoId }, ct);
        if (carga is null) return null;
        // O pedido sozinho é uma viagem de uma parada.
        const string Pedidos = "(select @PedidoId::bigint as pedido_id, 1::smallint as parada, null::timestamptz as chegada where @PedidoId::bigint is not null union all select vp.pedido_id, vp.parada, vg.saida_prevista + vp.chegada_segundos * interval '1 second' from viagem_parada vp join viagem vg on vg.id = vp.viagem_id where vp.viagem_id = @ViagemId)";
        var chave = new { carga.PedidoId, carga.ViagemId };
        var eixos = (await db.ListarAsync<LinhaEixos>("select id, eixos::text as eixos from carga_veiculo where carga_id = @Id and eixos is not null", new { carga.Id }, ct)).ToDictionary(x => x.Id, x => JsonSerializer.Deserialize<EixosDto>(x.Eixos, Json));
        var extras = (await db.ObterAsync<Extras>("select sobras::text as sobras, combinacoes::text as combinacoes from carga where id = @Id", new { carga.Id }, ct))!;
        var veiculos = await db.ListarAsync<CargaVeiculoDto>("""
            select cv.id, cv.veiculo_id, cv.ordem::int as ordem, v.placa, v.descricao, v.tipo, cv.comprimento, cv.largura, cv.altura, cv.capacidade_kg, cv.custo, cv.peso, cv.volume_ocupado, cv.peso_ocupado,
                   cv.comprimento_usado, cv.paredes::int as paredes, cv.centro_x, cv.centro_z, cv.recuo_frontal
              from carga_veiculo cv join veiculo v on v.id = cv.veiculo_id where cv.carga_id = @Id order by cv.ordem
            """, new { carga.Id }, ct);
        for (var i = 0; i < veiculos.Count; i++)
        {
            var id = veiculos[i].Id;
            ((IList<CargaVeiculoDto>)veiculos)[i] = veiculos[i] with
            {
                Eixos = eixos.GetValueOrDefault(id),
                Paletes = await db.ListarAsync<CargaPaleteDto>("""
                    select numero::int as numero, parede::int as parede, x, z, tamanho_x, tamanho_z, altura, altura_base, peso, fardos from carga_palete where carga_veiculo_id = @id order by numero
                    """, new { id }, ct),
                Fardos = await db.ListarAsync<CargaFardoDto>("""
                    select f.sequencia, f.caixa_id, f.pedido_id, f.parada::int as parada, l.numero as lote, f.parede::int as parede, f.nivel::int as nivel, f.palete::int as palete, f.x, f.y, f.z, f.tamanho_x, f.tamanho_y, f.tamanho_z
                      from carga_fardo f join lote l on l.id = f.lote_id where f.carga_veiculo_id = @id order by f.sequencia
                    """, new { id }, ct)
            };
        }
        return carga with
        {
            Sobras = JsonSerializer.Deserialize<List<SobraDto>>(extras.Sobras, Json)!, Combinacoes = JsonSerializer.Deserialize<List<CombinacaoDto>>(extras.Combinacoes, Json)!, Veiculos = veiculos,
            Caixas = await db.ListarAsync<CargaCaixaDto>(
                $"select c.id, c.codigo, c.descricao, c.caixas_por_fardo, sum(i.fardos)::int as fardos, c.fardo_peso from {Pedidos} d join pedido_item i on i.pedido_id = d.pedido_id join caixa c on c.id = i.caixa_id group by c.id order by upper(c.codigo)", chave, ct),
            Paradas = await db.ListarAsync<CargaParadaDto>($"""
                select d.parada::int as parada, cl.nome as cliente, concat_ws(', ', cl.logradouro, cl.numero, cl.bairro, cl.cidade || ' - ' || cl.uf) as destino, array_agg(p.id order by p.id) as pedidos, min(p.entregar_ate) as entregar_ate, min(d.chegada) as chegada, {ClienteRepository.Recebimento},
                       sum((select sum(i.fardos) from pedido_item i where i.pedido_id = p.id))::int as fardos
                  from {Pedidos} d join pedido p on p.id = d.pedido_id join cliente cl on cl.id = p.cliente_id group by d.parada, cl.id order by d.parada
                """, chave, ct)
        };
    }
}
