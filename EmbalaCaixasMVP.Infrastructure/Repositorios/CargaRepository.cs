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
        await db.ExecutarAsync("delete from carga where pedido_id = @PedidoId", carga, ct);
        var plano = carga.Plano;
        var id = await db.ValorAsync<long>("""
            insert into carga (pedido_id, modo, distancia_km, custo, fardos, fardos_fora, duracao_ms, combinacoes, sobras)
            values (@PedidoId, @modo, @DistanciaKm, @custo, @fardos, @fora, @duracao, @combinacoes::jsonb, @sobras::jsonb) returning id
            """, new
        {
            carga.PedidoId, modo = carga.Modo.ToString(), carga.DistanciaKm, custo = plano.Custo, fardos = plano.Veiculos.Sum(v => v.Fardos.Count), fora = plano.Sobras.Sum(s => s.Quantidade),
            duracao = (int)plano.Duracao.TotalMilliseconds, combinacoes = JsonSerializer.Serialize(carga.Combinacoes, Json), sobras = JsonSerializer.Serialize(carga.Sobras, Json)
        }, ct);

        for (var i = 0; i < plano.Veiculos.Count; i++)
        {
            var v = plano.Veiculos[i];
            var veiculo = await db.ValorAsync<long>("""
                insert into carga_veiculo (carga_id, veiculo_id, ordem, comprimento, largura, altura, capacidade_kg, custo, peso, volume_ocupado, peso_ocupado, comprimento_usado, paredes, centro_x, centro_z)
                values (@id, @VeiculoId, @ordem, @Comprimento, @Largura, @Altura, @CapacidadeKg, @Custo, @PesoGramas, @volume, @pesoOcupado, @ComprimentoUsado, @Paredes, @x, @z) returning id
                """, new
            {
                id, VeiculoId = v.Veiculo.Id, ordem = i + 1, v.Veiculo.Interno.Comprimento, v.Veiculo.Interno.Largura, v.Veiculo.Interno.Altura, v.Veiculo.CapacidadeKg, v.Veiculo.Custo, v.PesoGramas,
                volume = (decimal)v.VolumeOcupado, pesoOcupado = (decimal)v.PesoOcupado, v.ComprimentoUsado, v.Paredes, x = (decimal)v.CentroX, z = (decimal)v.CentroZ
            }, ct);

            foreach (var p in v.Paletes)
                await db.ExecutarAsync("""
                    insert into carga_palete (carga_veiculo_id, numero, parede, x, z, tamanho_x, tamanho_z, altura, altura_base, peso, fardos)
                    values (@veiculo, @Numero, @Parede, @X, @Z, @TamanhoX, @TamanhoZ, @Altura, @AlturaBasePalete, @PesoGramas, @Fardos)
                    """, new { veiculo, p.Numero, p.Parede, p.X, p.Z, p.TamanhoX, p.TamanhoZ, p.Altura, carga.AlturaBasePalete, p.PesoGramas, p.Fardos }, ct);

            // Uma carreta passa de mil fardos: vai tudo em um comando só.
            var f = v.Fardos;
            await db.ExecutarAsync("""
                insert into carga_fardo (carga_veiculo_id, sequencia, caixa_id, lote_id, parede, nivel, palete, x, y, z, tamanho_x, tamanho_y, tamanho_z)
                select @veiculo, * from unnest(@sequencia, @caixa, @lote, @parede, @nivel, @palete, @x, @y, @z, @tx, @ty, @tz)
                """, new
            {
                veiculo, sequencia = f.Select(a => a.Sequencia).ToArray(), caixa = f.Select(a => a.FardoId).ToArray(), lote = carga.LotesPorVeiculo[i].ToArray(), parede = f.Select(a => a.Parede).ToArray(),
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

    public async Task<CargaDto?> ObterDoPedidoAsync(long pedidoId, CancellationToken ct)
    {
        var carga = await db.ObterAsync<CargaDto>("""
            select g.id, g.pedido_id, cl.nome as cliente, concat_ws(', ', cl.logradouro, cl.numero, cl.bairro, cl.cidade || ' - ' || cl.uf) as destino, p.status as status_pedido, p.entregar_ate,
                   g.modo, g.distancia_km, g.custo, g.fardos as fardos_alocados, g.fardos_fora, g.duracao_ms, g.criado_em
              from carga g join pedido p on p.id = g.pedido_id join cliente cl on cl.id = p.cliente_id where g.pedido_id = @pedidoId
            """, new { pedidoId }, ct);
        if (carga is null) return null;
        var extras = (await db.ObterAsync<Extras>("select sobras::text as sobras, combinacoes::text as combinacoes from carga where id = @Id", new { carga.Id }, ct))!;
        var veiculos = await db.ListarAsync<CargaVeiculoDto>("""
            select cv.id, cv.veiculo_id, cv.ordem::int as ordem, v.placa, v.descricao, v.tipo, cv.comprimento, cv.largura, cv.altura, cv.capacidade_kg, cv.custo, cv.peso, cv.volume_ocupado, cv.peso_ocupado,
                   cv.comprimento_usado, cv.paredes::int as paredes, cv.centro_x, cv.centro_z
              from carga_veiculo cv join veiculo v on v.id = cv.veiculo_id where cv.carga_id = @Id order by cv.ordem
            """, new { carga.Id }, ct);
        for (var i = 0; i < veiculos.Count; i++)
        {
            var id = veiculos[i].Id;
            ((IList<CargaVeiculoDto>)veiculos)[i] = veiculos[i] with
            {
                Paletes = await db.ListarAsync<CargaPaleteDto>("""
                    select numero::int as numero, parede::int as parede, x, z, tamanho_x, tamanho_z, altura, altura_base, peso, fardos from carga_palete where carga_veiculo_id = @id order by numero
                    """, new { id }, ct),
                Fardos = await db.ListarAsync<CargaFardoDto>("""
                    select f.sequencia, f.caixa_id, l.numero as lote, f.parede::int as parede, f.nivel::int as nivel, f.palete::int as palete, f.x, f.y, f.z, f.tamanho_x, f.tamanho_y, f.tamanho_z
                      from carga_fardo f join lote l on l.id = f.lote_id where f.carga_veiculo_id = @id order by f.sequencia
                    """, new { id }, ct)
            };
        }
        return carga with
        {
            Sobras = JsonSerializer.Deserialize<List<SobraDto>>(extras.Sobras, Json)!, Combinacoes = JsonSerializer.Deserialize<List<CombinacaoDto>>(extras.Combinacoes, Json)!, Veiculos = veiculos,
            Caixas = await db.ListarAsync<CargaCaixaDto>(
                "select c.id, c.codigo, c.descricao, c.caixas_por_fardo, i.fardos, c.fardo_peso from pedido_item i join caixa c on c.id = i.caixa_id where i.pedido_id = @pedidoId order by upper(c.codigo)", new { pedidoId }, ct)
        };
    }
}
