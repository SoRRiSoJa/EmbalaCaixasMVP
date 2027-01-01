using System.Collections.Concurrent;
using System.ComponentModel.DataAnnotations;
using EmbalaCaixasMVP.Application.Cadastros;
using EmbalaCaixasMVP.Application.Cargas;
using EmbalaCaixasMVP.Application.Pedidos;
using EmbalaCaixasMVP.Arrumacao;
using EmbalaCaixasMVP.Domain.Pedidos;
using EmbalaCaixasMVP.Roteirizacao;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EmbalaCaixasMVP.Application.Viagens;

public sealed class RotasOpcoes
{
    public const string Secao = "Rotas";
    /// <summary>Endereço do OSRM da fábrica. Vazio usa a distância estimada, sem sair para a rede.</summary>
    public string? Url { get; set; }
    /// <summary>O OSRM calcula o tempo de um carro. Caminhão demora mais.</summary>
    [Range(1, 3)] public double FatorTempoCaminhao { get; set; } = 1.25;
    /// <summary>Tempo para procurar o melhor plano.</summary>
    [Range(1, 30)] public int SegundosBusca { get; set; } = 12;
}

/// <summary>
/// Junta os dois módulos: o roteirizador propõe quem vai em cada veículo e em que ordem; a arrumação diz se cabe, com a descarga livre e os eixos dentro do limite.
/// </summary>
public sealed class PlanoServico(IViagemRepository viagens, IPedidoRepository pedidos, ICargaRepository cargas, IVeiculoRepository veiculos, IParametrosRepository parametros, IMatrizRotas rotas,
    IOptions<ArrumacaoOpcoes> arrumacao, IOptions<RotasOpcoes> opcoesRota, IUsuarioAtual usuario, IRelogio relogio, ILogger<PlanoServico> log)
{
    private sealed record Item(long PedidoId, CaixaDto Caixa, int Fardos);
    private sealed record Carregado(Plano Plano, List<Fardo> Fardos, Dictionary<long, OrigemFardo> Origens);

    public async Task<Resultado<PlanoDeViagens>> PlanejarAsync(PlanejarViagens c, CancellationToken ct)
    {
        long[] ids = [.. c.PedidoIds.Distinct().Order()];
        foreach (var id in ids)
        {
            if (await pedidos.TravarAsync(id, ct) is not { } pedido) return Erro.NaoEncontrado($"Pedido {id}");
            if (pedido.PodePlanejar() is { Sucesso: false } recusa) return Erro.Conflito(recusa.Erro!.Codigo, $"Pedido {id}: {recusa.Erro.Mensagem}");
            if (await pedidos.ViagemAsync(id, ct) is { } viagem) return PedidosHandler.NaViagem(viagem);
        }

        var p = await parametros.ObterAsync(ct);
        if (p.Latitude is not { } lat || p.Longitude is not { } lon) return Erro.Regra("fabrica_sem_localizacao", "Informe o CEP da fábrica em Ajustes. Sem ele, não há como calcular a rota.");

        // Veículo de um pedido confirmado fora desta lista já está prometido.
        var disponiveis = (await veiculos.ListarAsync(false, ct)).Where(v => v.Situacao == SituacaoVeiculo.DISPONIVEL && v.ViagemId is null).ToList();
        var frota = c.VeiculoIds is { Count: > 0 } escolhidos ? disponiveis.Where(v => escolhidos.Contains(v.Id)).ToList() : disponiveis.Where(v => v.PedidoId is null || ids.Contains(v.PedidoId.Value)).ToList();
        if (frota.Count == 0) return Erro.Regra("sem_veiculos", "Não há veículo disponível para estas entregas. Libere ou cadastre um veículo e calcule de novo.");

        var todos = await viagens.PedidosParaRotaAsync(ids, ct);
        var deFora = todos.Where(x => x.Latitude is null).Select(x => new PedidoSemViagem(x.Id, x.Cliente, MotivoSemViagem.SEM_LOCALIZACAO)).ToList();
        var entregas = todos.Where(x => x.Latitude is not null).ToList();
        if (entregas.Count == 0) return Erro.Regra("clientes_sem_localizacao", "Nenhum destes clientes tem a localização no cadastro. Informe o CEP de cada um.");

        var itens = new List<Item>[entregas.Count];
        for (var i = 0; i < itens.Length; i++)
        {
            var caixas = (await cargas.CaixasDoPedidoAsync(entregas[i].Id, ct)).ToDictionary(x => x.Id);
            itens[i] = [.. (await pedidos.ItensAsync(entregas[i].Id, ct)).Select(x => new Item(entregas[i].Id, caixas[x.CaixaId], x.Fardos))];
        }

        var matriz = await rotas.CalcularAsync([(lat, lon), .. entregas.Select(e => (e.Latitude!.Value, e.Longitude!.Value))], p.VelocidadeMedia, ct);
        var modelos = frota.ToDictionary(v => v.Id, v => Conversoes.Veiculo(v, 0));
        var opcoes = Conversoes.Opcoes(p, c.Modo, arrumacao.Value.LimiteNucleos) with { TempoLimite = TimeSpan.FromSeconds(5), SoCompleto = true };
        Fardo[] tipos = [.. itens.SelectMany(x => x).Select((x, i) => Conversoes.Fardo(i, x.Caixa, x.Fardos))];

        // Ninguém sai no passado: para hoje, a primeira saída é, no mínimo, agora.
        var (agora, saidaDe) = (relogio.Agora.DateTime, c.SaidaDe ?? p.SaidaDe);
        var primeira = (c.Dia ?? PlanejarViagens.DiaPadrao(agora, saidaDe)).ToDateTime(saidaDe);
        if (primeira < agora) primeira = agora.Date.AddMinutes(Math.Ceiling(agora.TimeOfDay.TotalMinutes));
        var ultimaSaida = Math.Max(0, (int)(DateOnly.FromDateTime(primeira).ToDateTime(p.SaidaAte) - primeira).TotalSeconds);
        var jornada = (int)(p.JornadaHoras * 3600);

        var problema = new Problema(
            [.. entregas.Select((e, i) => new Entrega(e.Id, e.ClienteId, itens[i].Sum(x => Volume(x.Caixa) * x.Fardos), itens[i].Sum(x => (long)x.Caixa.FardoPeso * x.Fardos),
                (int)Math.Ceiling(itens[i].Sum(x => x.Fardos) * p.MinutosCemFardos * 60 / 100d), e.Urgente ? 20 : 1) { Janelas = e.Horario().Periodos(primeira, ultimaSaida + jornada) is { } periodos ? [.. periodos.Select(x => new Janela(x.Inicio, x.Fim))] : null })],
            [.. frota.Select(v => new Transporte(v.Id, Limites.VolumeUtil(modelos[v.Id], tipos), v.CapacidadeKg * 1000L, v.CustoSaida, v.CustoKm, v.CustoHora, $"{modelos[v.Id] with { Id = 0, Nome = "" }}", (double)v.Comprimento * v.Largura))],
            new(matriz.Metros, matriz.Segundos))
        {
            PisoMinimo = conjunto => Limites.PisoMinimo([.. conjunto.SelectMany(e => itens[e]).Select((x, i) => Conversoes.Fardo(i, x.Caixa, x.Fardos))]),
            JornadaSegundos = jornada, UltimaSaidaSegundos = ultimaSaida, SegundosPorParada = p.MinutosParada * 60, TempoLimite = TimeSpan.FromSeconds(opcoesRota.Value.SegundosBusca),
            LimiteNucleos = arrumacao.Value.LimiteNucleos
        };

        // A carga aprovada na busca é a mesma que vai para o papel: não é calculada de novo.
        var prontas = new ConcurrentDictionary<string, Carregado>();
        static string Chave(Transporte v, IReadOnlyList<int> ordem) => $"{v.Forma}|{string.Join(',', ordem)}";
        var solucao = Roteirizador.Planejar(problema, (v, ordem, livre, esforco, nucleos) =>
        {
            var carga = Carregar(modelos[v.Id], ordem, livre, entregas, itens, opcoes with { TempoInsistencia = Insistencia[esforco], LimiteNucleos = nucleos }, ct);
            if (!carga.Plano.Completo) return false;
            if (!livre) prontas[Chave(v, ordem)] = carga;
            return true;
        }, ct);

        deFora.AddRange(solucao.DeFora.Select(d => new PedidoSemViagem(entregas[d.Entrega].Id, entregas[d.Entrega].Cliente, d.Motivo switch
        {
            MotivoFora.NAO_CABE => MotivoSemViagem.NAO_CABE, MotivoFora.LONGE_DEMAIS => MotivoSemViagem.LONGE_DEMAIS, MotivoFora.FORA_DO_HORARIO => MotivoSemViagem.FORA_DO_HORARIO, _ => MotivoSemViagem.SEM_VEICULO
        })));
        // Outra pessoa pode ter programado o mesmo veículo durante o cálculo.
        foreach (var id in solucao.Rotas.Select(r => r.Veiculo.Id).Order())
        {
            await veiculos.TravarAsync(id, ct);
            if (await veiculos.ObterAsync(id, ct) is not { Situacao: SituacaoVeiculo.DISPONIVEL, ViagemId: null }) return Erro.Conflito("veiculo_ocupado", "Um dos veículos entrou em outra viagem durante o cálculo. Planeje de novo.");
        }
        await cargas.RemoverDosPedidosAsync([.. solucao.Rotas.SelectMany(r => r.Entregas).Select(e => entregas[e].Id)], ct);

        var planoId = Guid.NewGuid();
        var criadas = new List<long>();
        foreach (var r in solucao.Rotas)
        {
            var carga = prontas[Chave(r.Veiculo, r.Entregas)];
            var veiculo = modelos[r.Veiculo.Id] with { Custo = r.Custo };
            var plano = carga.Plano with { Veiculos = [carga.Plano.Veiculos[0] with { Veiculo = veiculo }], Combinacoes = [] };
            var problemas = Verificador.Conferir(plano, carga.Fardos, opcoes);
            if (problemas.Count > 0)
            {
                log.LogError("Viagem do veículo {Veiculo} reprovada na conferência: {Problemas}", r.Veiculo.Id, problemas.Take(10));
                return Erro.Regra("carga_reprovada", "O cálculo gerou uma arrumação que não passou na conferência. Tente outro modo ou outros veículos.");
            }

            var partes = Preco.Ratear(r.Custo, [.. r.Entregas.Select(e => (Math.Max(problema.Entregas[e].Volume / (double)veiculo.Interno.Volume, problema.Entregas[e].PesoGramas / (double)r.Veiculo.CapacidadeGramas), matriz.Metros[0, e + 1]))]);
            var paradas = Paradas(r.Entregas, entregas);
            var viagem = await viagens.InserirAsync(new(r.Veiculo.Id, matriz.Origem, r.Metros, r.Segundos, r.Custo, planoId, solucao.Custo, solucao.CustoMinimo, solucao.Comprovada, usuario.Id, relogio.NoFuso(primeira.AddSeconds(r.Saida)),
                [.. r.Entregas.Select((e, i) => new NovaEntrega(entregas[e].Id, paradas[i], matriz.Metros[i == 0 ? 0 : r.Entregas[i - 1] + 1, e + 1], r.Chegadas[i], r.Esperas[i], partes[i]))]), ct);
            await cargas.SubstituirAsync(new(null, viagem, c.Modo, Math.Round(r.Metros / 1000m, 1), p.PaleteAlturaBase, plano, [], [], carga.Origens, await LotesAsync(plano, carga.Origens, ct)), ct);
            foreach (var e in r.Entregas) await pedidos.AvisarCargaAsync(entregas[e].Id, null, ct);
            criadas.Add(viagem);
        }
        log.LogInformation("Plano {Plano}: {Pedidos} pedidos em {Viagens} viagens, {Fora} de fora, {Cargas} cargas testadas em {Duracao} ms", planoId, entregas.Count, criadas.Count, deFora.Count, solucao.CargasTestadas, (int)solucao.Duracao.TotalMilliseconds);
        return new PlanoDeViagens(criadas, deFora, solucao.Custo, solucao.CustoMinimo, solucao.Comprovada, matriz.Origem, solucao.CargasTestadas, (int)solucao.Duracao.TotalMilliseconds);
    }

    /// <summary>Tempo por carga em cada nível de esforço do roteirizador.</summary>
    private static readonly TimeSpan[] Insistencia = [TimeSpan.Zero, TimeSpan.FromMilliseconds(250), TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(3)];

    private static long Volume(CaixaDto c) => (long)c.FardoComprimento * c.FardoLargura * c.FardoAltura;

    /// <summary>Pedidos seguidos do mesmo cliente descem juntos, sem ordem entre eles.</summary>
    private static int[] Paradas(IReadOnlyList<int> ordem, List<PedidoParaRota> entregas)
    {
        var paradas = new int[ordem.Count];
        for (var i = 0; i < paradas.Length; i++) paradas[i] = i == 0 ? 1 : paradas[i - 1] + (entregas[ordem[i]].ClienteId == entregas[ordem[i - 1]].ClienteId ? 0 : 1);
        return paradas;
    }

    private static Carregado Carregar(Veiculo veiculo, IReadOnlyList<int> ordem, bool livre, List<PedidoParaRota> entregas, List<Item>[] itens, Opcoes opcoes, CancellationToken ct)
    {
        var paradas = Paradas(ordem, entregas);
        var fardos = new List<Fardo>();
        var origens = new Dictionary<long, OrigemFardo>();
        for (var i = 0; i < ordem.Count; i++)
            foreach (var x in itens[ordem[i]])
            {
                var id = fardos.Count + 1;
                fardos.Add(Conversoes.Fardo(id, x.Caixa, x.Fardos, livre ? 1 : paradas[i]));
                origens[id] = new(x.Caixa.Id, x.PedidoId, paradas[i]);
            }
        return new(Planejador.Planejar([veiculo], fardos, opcoes, ct), fardos, origens);
    }

    private async Task<IReadOnlyList<IReadOnlyList<long>>> LotesAsync(Plano plano, Dictionary<long, OrigemFardo> origens, CancellationToken ct)
    {
        var filas = new Dictionary<(long, long), Queue<long>>();
        foreach (var pedido in origens.Values.Select(o => o.PedidoId).Distinct())
            foreach (var g in (await pedidos.SeparacoesAsync(pedido, ct)).GroupBy(s => s.CaixaId))
                filas[(pedido, g.Key)] = new(g.SelectMany(s => Enumerable.Repeat(s.LoteId, s.Quantidade)));
        return [.. plano.Veiculos.Select(v => (IReadOnlyList<long>)[.. v.Fardos.Select(f => origens[f.FardoId]).Select(o => filas[(o.PedidoId, o.CaixaId)].Dequeue())])];
    }
}
