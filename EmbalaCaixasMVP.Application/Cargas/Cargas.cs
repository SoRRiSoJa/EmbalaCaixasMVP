using EmbalaCaixasMVP.Application.Cadastros;
using EmbalaCaixasMVP.Application.Pedidos;
using EmbalaCaixasMVP.Arrumacao;
using EmbalaCaixasMVP.Domain.Cadastros;
using EmbalaCaixasMVP.Domain.Estoque;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EmbalaCaixasMVP.Application.Cargas;

public sealed record SobraDto(string Codigo, int Fardos, MotivoSobra Motivo);
public sealed record CombinacaoDto(IReadOnlyList<string> Veiculos, decimal Custo, int FardosDeFora, bool Escolhida);

public sealed record CargaCaixaDto
{
    public long Id { get; init; }
    public string Codigo { get; init; } = "";
    public string Descricao { get; init; } = "";
    public int CaixasPorFardo { get; init; }
    public int Fardos { get; init; }
    public int FardoPeso { get; init; }
}

/// <summary>Posição em milímetros: X da frente para a porta, Y do piso para o teto, Z da esquerda para a direita.</summary>
public sealed record CargaFardoDto
{
    public int Sequencia { get; init; }
    public long CaixaId { get; init; }
    public string Lote { get; init; } = "";
    public long PedidoId { get; init; }
    /// <summary>Em que parada da viagem o fardo desce.</summary>
    public int Parada { get; init; } = 1;
    public int Parede { get; init; }
    public int Nivel { get; init; }
    public int? Palete { get; init; }
    public int X { get; init; }
    public int Y { get; init; }
    public int Z { get; init; }
    public int TamanhoX { get; init; }
    public int TamanhoY { get; init; }
    public int TamanhoZ { get; init; }
}

public sealed record CargaPaleteDto
{
    public int Numero { get; init; }
    public int Parede { get; init; }
    public int X { get; init; }
    public int Z { get; init; }
    public int TamanhoX { get; init; }
    public int TamanhoZ { get; init; }
    public int Altura { get; init; }
    public int AlturaBase { get; init; }
    public int Peso { get; init; }
    public int Fardos { get; init; }
}

public sealed record CargaVeiculoDto
{
    public long Id { get; init; }
    public long VeiculoId { get; init; }
    public int Ordem { get; init; }
    public string Placa { get; init; } = "";
    public string Descricao { get; init; } = "";
    public TipoVeiculo Tipo { get; init; }
    public int Comprimento { get; init; }
    public int Largura { get; init; }
    public int Altura { get; init; }
    public int CapacidadeKg { get; init; }
    public decimal Custo { get; init; }
    public long Peso { get; init; }
    public decimal VolumeOcupado { get; init; }
    public decimal PesoOcupado { get; init; }
    public int ComprimentoUsado { get; init; }
    public int Paredes { get; init; }
    public decimal CentroX { get; init; }
    public decimal CentroZ { get; init; }
    /// <summary>Espaço livre junto da cabine, para aliviar o eixo dianteiro. Precisa ser travado.</summary>
    public int RecuoFrontal { get; init; }
    /// <summary>Nulo quando o veículo não tem os eixos cadastrados.</summary>
    public EixosDto? Eixos { get; init; }
    public IReadOnlyList<CargaPaleteDto> Paletes { get; init; } = [];
    public IReadOnlyList<CargaFardoDto> Fardos { get; init; } = [];
}

/// <summary>Limites do veículo e peso em cada eixo, em kg, na saída (trecho 0) e depois de cada parada.</summary>
public sealed record EixosDto(int LimiteDianteiroKg, int LimiteTraseiroKg, IReadOnlyList<PesoNosEixos> Trechos);

/// <summary>Um cliente atendido pela carga. Pode receber mais de um pedido.</summary>
public sealed record CargaParadaDto : ComRecebimento
{
    public int Parada { get; init; }
    public string Cliente { get; init; } = "";
    public string? Destino { get; init; }
    public long[] Pedidos { get; init; } = [];
    public DateOnly? EntregarAte { get; init; }
    public int Fardos { get; init; }
    /// <summary>Hora em que o plano chega a este cliente. Só em viagem.</summary>
    public DateTime? Chegada { get; init; }
}

/// <summary>Carga de um pedido sozinho ou de uma viagem: um dos dois está preenchido.</summary>
public sealed record CargaDto
{
    public long Id { get; init; }
    public long? PedidoId { get; init; }
    public long? ViagemId { get; init; }
    public bool Cancelado { get; init; }
    public DateTime? SaidaPrevista { get; init; }
    /// <summary>Na ordem de entrega.</summary>
    public IReadOnlyList<CargaParadaDto> Paradas { get; init; } = [];
    /// <summary>Menor custo que os limites de volume, peso e medida não descartam. Nulo quando não se aplica.</summary>
    public decimal? CustoMinimo { get; init; }
    public bool Comprovado => FardosFora == 0 && CustoMinimo == Custo;
    public ModoCarga Modo { get; init; }
    public decimal? DistanciaKm { get; init; }
    public decimal Custo { get; init; }
    public int FardosAlocados { get; init; }
    public int FardosFora { get; init; }
    public int DuracaoMs { get; init; }
    public DateTime CriadoEm { get; init; }
    public IReadOnlyList<SobraDto> Sobras { get; init; } = [];
    public IReadOnlyList<CombinacaoDto> Combinacoes { get; init; } = [];
    public IReadOnlyList<CargaCaixaDto> Caixas { get; init; } = [];
    public IReadOnlyList<CargaVeiculoDto> Veiculos { get; init; } = [];
}

/// <summary>De que caixa e pedido é cada tipo de fardo do plano, e em que parada desce.</summary>
public readonly record struct OrigemFardo(long CaixaId, long PedidoId, int Parada);

/// <param name="Origens">Pelo id do fardo no plano.</param>
/// <param name="LotesPorVeiculo">Lote de onde sai cada fardo de um veículo, na ordem de carregamento.</param>
public sealed record NovaCarga(long? PedidoId, long? ViagemId, ModoCarga Modo, decimal? DistanciaKm, int AlturaBasePalete, Plano Plano,
    IReadOnlyList<SobraDto> Sobras, IReadOnlyList<CombinacaoDto> Combinacoes, IReadOnlyDictionary<long, OrigemFardo> Origens, IReadOnlyList<IReadOnlyList<long>> LotesPorVeiculo);

public interface ICargaRepository
{
    Task<IReadOnlyList<CaixaDto>> CaixasDoPedidoAsync(long pedidoId, CancellationToken ct);
    /// <summary>Troca a carga do pedido pela nova.</summary>
    Task<long> SubstituirAsync(NovaCarga carga, CancellationToken ct);
    Task RemoverDosPedidosAsync(IReadOnlyCollection<long> pedidos, CancellationToken ct);
    Task<CargaDto?> ObterDoPedidoAsync(long pedidoId, CancellationToken ct);
    Task<CargaDto?> ObterDaViagemAsync(long viagemId, CancellationToken ct);
}

/// <summary>Calcula agora. Sem veículos escolhidos, considera os disponíveis que nenhum outro pedido confirmado está usando.</summary>
public sealed record CalcularCarga(long PedidoId, ModoCarga Modo, IReadOnlyList<long>? VeiculoIds = null) : ICommand<long>;
public sealed record ObterCarga(long PedidoId) : IQuery<CargaDto>;

public sealed class CalcularCargaValidator : AbstractValidator<CalcularCarga>
{
    public CalcularCargaValidator() => RuleFor(c => c.Modo).IsInEnum().WithName("Modo");
}

/// <summary>Do cadastro para os tipos do módulo de arrumação.</summary>
internal static class Conversoes
{
    public static Veiculo Veiculo(VeiculoDto v, decimal custo) => new(v.Id, $"{v.Descricao} ({v.Placa})", new(v.Comprimento, v.Largura, v.Altura), v.CapacidadeKg, custo, v.PortaLargura ?? 0, v.PortaAltura ?? 0,
        v is { EixoDianteiro: { } d, EixoTraseiro: { } t, TaraDianteiraKg: { } td, TaraTraseiraKg: { } tt, LimiteDianteiroKg: { } ld, LimiteTraseiroKg: { } lt } ? new(d, t, td, tt, ld, lt) : null);

    public static Fardo Fardo(long id, CaixaDto c, int quantidade, int entrega = 1) =>
        new(id, c.Codigo, new(c.FardoComprimento, c.FardoLargura, c.FardoAltura), c.FardoPeso, quantidade, c.EmpilhamentoMaximo, c.PodeTombar, entrega);

    public static Opcoes Opcoes(ParametrosDto p, ModoCarga modo, int nucleos) => new()
    {
        Modo = modo, ApoioMinimo = p.ApoioMinimoPct / 100d, LimiteNucleos = nucleos,
        Palete = new(p.PaleteComprimento, p.PaleteLargura, p.PaleteAlturaBase, (int)(p.PaletePesoKg * 1000), p.PaleteAlturaMaxima, p.PaleteCargaKg)
    };
}

public sealed class CargaServico(IPedidoRepository pedidos, ICargaRepository cargas, IVeiculoRepository veiculos, IClienteRepository clientes, IParametrosRepository parametros,
    IOptions<ArrumacaoOpcoes> arrumacao, ILogger<CargaServico> log)
{
    public async Task<Resultado<long>> CalcularAsync(CalcularCarga c, CancellationToken ct)
    {
        if (await pedidos.TravarAsync(c.PedidoId, ct) is not { } pedido) return Erro.NaoEncontrado("Pedido");
        if (pedido.PodePlanejar() is { Sucesso: false } recusa) return recusa.Erro!;
        if (await pedidos.ViagemAsync(c.PedidoId, ct) is { } viagem) return PedidosHandler.NaViagem(viagem);

        var disponiveis = (await veiculos.ListarAsync(false, ct)).Where(v => v.Situacao == SituacaoVeiculo.DISPONIVEL).ToList();
        var frota = c.VeiculoIds is { Count: > 0 } ids
            ? disponiveis.Where(v => ids.Contains(v.Id)).ToList()
            : disponiveis.Where(v => v.ViagemId is null && (v.PedidoId is null || v.PedidoId == c.PedidoId)).ToList();
        if (frota.Count == 0) return Erro.Regra("sem_veiculos", "Não há veículo disponível para esta carga. Libere ou cadastre um veículo e calcule de novo.");

        var p = await parametros.ObterAsync(ct);
        var distancia = (await clientes.ObterAsync(pedido.ClienteId, ct))?.DistanciaKm;
        var caixas = (await cargas.CaixasDoPedidoAsync(c.PedidoId, ct)).ToDictionary(x => x.Id);
        var itens = await pedidos.ItensAsync(c.PedidoId, ct);
        var fardos = itens.Select(i => (Item: i, Caixa: caixas[i.CaixaId])).Select(x => Conversoes.Fardo(x.Caixa.Id, x.Caixa, x.Item.Fardos)).ToList();
        var opcoes = Conversoes.Opcoes(p, c.Modo, arrumacao.Value.LimiteNucleos) with { TempoInsistencia = arrumacao.Value.Insistencia };
        var plano = Planejador.Planejar([.. frota.Select(v => Conversoes.Veiculo(v, Frete.Custo(v.CustoSaida, v.CustoKm, distancia, v.CustoHora, p.VelocidadeMedia)))], fardos, opcoes, ct);

        // Um plano errado no papel vira acidente no pátio: nada é gravado sem passar pela conferência.
        var problemas = Verificador.Conferir(plano, fardos, opcoes);
        if (problemas.Count > 0)
        {
            log.LogError("Carga do pedido {Pedido} reprovada na conferência: {Problemas}", c.PedidoId, problemas.Take(10));
            return Erro.Regra("carga_reprovada", "O cálculo gerou uma arrumação que não passou na conferência. Tente outro modo ou outros veículos.");
        }

        var nomes = frota.ToDictionary(v => v.Id, v => $"{v.Descricao} ({v.Placa})");
        var nova = new NovaCarga(c.PedidoId, null, c.Modo, distancia, p.PaleteAlturaBase, plano,
            [.. plano.Sobras.Select(s => new SobraDto(caixas[s.FardoId].Codigo, s.Quantidade, s.Motivo))],
            [.. plano.Combinacoes.Select(x => new CombinacaoDto([.. x.VeiculoIds.Select(id => nomes[id])], x.Custo, x.FardosDeFora, x.Escolhida))],
            fardos.ToDictionary(f => f.Id, f => new OrigemFardo(f.Id, c.PedidoId, 1)), DistribuirLotes(plano, await pedidos.SeparacoesAsync(c.PedidoId, ct)));
        var carga = await cargas.SubstituirAsync(nova, ct);
        await pedidos.AvisarCargaAsync(c.PedidoId, null, ct);
        log.LogInformation("Carga {Carga} do pedido {Pedido}: {Veiculos} veículos, {Fora} fardos de fora, {Duracao} ms",
            carga, c.PedidoId, plano.Veiculos.Count, plano.Sobras.Sum(s => s.Quantidade), (int)plano.Duracao.TotalMilliseconds);
        return carga;
    }

    /// <summary>Os lotes reservados são consumidos na ordem de carregamento, para cada fardo ter origem conhecida.</summary>
    private static List<IReadOnlyList<long>> DistribuirLotes(Plano plano, IReadOnlyList<Separacao> separacoes)
    {
        var filas = separacoes.GroupBy(s => s.CaixaId).ToDictionary(g => g.Key, g => new Queue<long>(g.SelectMany(s => Enumerable.Repeat(s.LoteId, s.Quantidade))));
        return [.. plano.Veiculos.Select(v => (IReadOnlyList<long>)[.. v.Fardos.Select(f => filas[f.FardoId].Dequeue())])];
    }
}

public sealed class CargasHandler(CargaServico servico, ICargaRepository cargas, IPedidoRepository pedidos, ILogger<CargasHandler> log) :
    IRequestHandler<CalcularCarga, Resultado<long>>, IRequestHandler<ObterCarga, Resultado<CargaDto>>, INotificationHandler<PedidoConfirmado>
{
    public Task<Resultado<long>> Handle(CalcularCarga c, CancellationToken ct) => servico.CalcularAsync(c, ct);

    public async Task<Resultado<CargaDto>> Handle(ObterCarga q, CancellationToken ct) => await cargas.ObterDoPedidoAsync(q.PedidoId, ct) is { } c ? c : Erro.NaoEncontrado("Carga");

    public async Task Handle(PedidoConfirmado e, CancellationToken ct)
    {
        // Quem calculou à mão antes da mensagem chegar já fez a escolha: não é desfeita.
        if (await pedidos.FardosForaAsync(e.PedidoId, ct) is not null || await pedidos.ViagemAsync(e.PedidoId, ct) is not null) return;
        var resultado = await servico.CalcularAsync(new(e.PedidoId, ModoCarga.SOLTA), ct);
        if (resultado.Sucesso) return;
        // Repetir não resolve uma recusa de negócio: fica o aviso no pedido, para alguém decidir.
        log.LogWarning("Pedido {Pedido} sem carga: {Motivo}", e.PedidoId, resultado.Erro!.Mensagem);
        await pedidos.AvisarCargaAsync(e.PedidoId, resultado.Erro.Mensagem, ct);
    }
}
