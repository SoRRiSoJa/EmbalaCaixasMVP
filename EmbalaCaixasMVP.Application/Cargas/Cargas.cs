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
    public IReadOnlyList<CargaPaleteDto> Paletes { get; init; } = [];
    public IReadOnlyList<CargaFardoDto> Fardos { get; init; } = [];
}

public sealed record CargaDto
{
    public long Id { get; init; }
    public long PedidoId { get; init; }
    public string Cliente { get; init; } = "";
    public string? Destino { get; init; }
    public StatusPedido StatusPedido { get; init; }
    public DateOnly? EntregarAte { get; init; }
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

/// <summary>Lote de onde sai cada fardo de um veículo, na ordem de carregamento.</summary>
public sealed record NovaCarga(long PedidoId, ModoCarga Modo, decimal? DistanciaKm, int AlturaBasePalete, Plano Plano,
    IReadOnlyList<SobraDto> Sobras, IReadOnlyList<CombinacaoDto> Combinacoes, IReadOnlyList<IReadOnlyList<long>> LotesPorVeiculo);

public interface ICargaRepository
{
    Task<IReadOnlyList<CaixaDto>> CaixasDoPedidoAsync(long pedidoId, CancellationToken ct);
    /// <summary>Troca a carga do pedido pela nova.</summary>
    Task<long> SubstituirAsync(NovaCarga carga, CancellationToken ct);
    Task<CargaDto?> ObterDoPedidoAsync(long pedidoId, CancellationToken ct);
}

/// <summary>Calcula agora. Sem veículos escolhidos, considera os disponíveis que nenhum outro pedido confirmado está usando.</summary>
public sealed record CalcularCarga(long PedidoId, ModoCarga Modo, IReadOnlyList<long>? VeiculoIds = null) : ICommand<long>;
public sealed record ObterCarga(long PedidoId) : IQuery<CargaDto>;

public sealed class CalcularCargaValidator : AbstractValidator<CalcularCarga>
{
    public CalcularCargaValidator() => RuleFor(c => c.Modo).IsInEnum().WithName("Modo");
}

public sealed class CargaServico(IPedidoRepository pedidos, ICargaRepository cargas, IVeiculoRepository veiculos, IClienteRepository clientes, IParametrosRepository parametros,
    IOptions<ArrumacaoOpcoes> arrumacao, ILogger<CargaServico> log)
{
    public async Task<Resultado<long>> CalcularAsync(CalcularCarga c, CancellationToken ct)
    {
        if (await pedidos.TravarAsync(c.PedidoId, ct) is not { } pedido) return Erro.NaoEncontrado("Pedido");
        if (pedido.PodePlanejar() is { Sucesso: false } recusa) return recusa.Erro!;

        var disponiveis = (await veiculos.ListarAsync(false, ct)).Where(v => v.Situacao == SituacaoVeiculo.DISPONIVEL).ToList();
        var frota = c.VeiculoIds is { Count: > 0 } ids
            ? disponiveis.Where(v => ids.Contains(v.Id)).ToList()
            : disponiveis.Where(v => v.PedidoId is null || v.PedidoId == c.PedidoId).ToList();
        if (frota.Count == 0) return Erro.Regra("sem_veiculos", "Não há veículo disponível para esta carga. Libere ou cadastre um veículo e calcule de novo.");

        var p = await parametros.ObterAsync(ct);
        var distancia = (await clientes.ObterAsync(pedido.ClienteId, ct))?.DistanciaKm;
        var caixas = (await cargas.CaixasDoPedidoAsync(c.PedidoId, ct)).ToDictionary(x => x.Id);
        var itens = await pedidos.ItensAsync(c.PedidoId, ct);
        var fardos = itens.Select(i => (Item: i, Caixa: caixas[i.CaixaId])).Select(x => new Fardo(x.Caixa.Id, x.Caixa.Codigo,
            new(x.Caixa.FardoComprimento, x.Caixa.FardoLargura, x.Caixa.FardoAltura), x.Caixa.FardoPeso, x.Item.Fardos, x.Caixa.EmpilhamentoMaximo, x.Caixa.PodeTombar)).ToList();
        var opcoes = new Opcoes
        {
            Modo = c.Modo, ApoioMinimo = p.ApoioMinimoPct / 100d, LimiteNucleos = arrumacao.Value.LimiteNucleos,
            Palete = new(p.PaleteComprimento, p.PaleteLargura, p.PaleteAlturaBase, (int)(p.PaletePesoKg * 1000), p.PaleteAlturaMaxima, p.PaleteCargaKg)
        };
        var plano = Planejador.Planejar([.. frota.Select(v => new Veiculo(v.Id, $"{v.Descricao} ({v.Placa})", new(v.Comprimento, v.Largura, v.Altura), v.CapacidadeKg,
            Frete.Custo(v.CustoSaida, v.CustoKm, distancia), v.PortaLargura ?? 0, v.PortaAltura ?? 0))], fardos, opcoes, ct);

        // Um plano errado no papel vira acidente no pátio: nada é gravado sem passar pela conferência.
        var problemas = Verificador.Conferir(plano, fardos, opcoes);
        if (problemas.Count > 0)
        {
            log.LogError("Carga do pedido {Pedido} reprovada na conferência: {Problemas}", c.PedidoId, problemas.Take(10));
            return Erro.Regra("carga_reprovada", "O cálculo gerou uma arrumação que não passou na conferência. Tente outro modo ou outros veículos.");
        }

        var nomes = frota.ToDictionary(v => v.Id, v => $"{v.Descricao} ({v.Placa})");
        var nova = new NovaCarga(c.PedidoId, c.Modo, distancia, p.PaleteAlturaBase, plano,
            [.. plano.Sobras.Select(s => new SobraDto(caixas[s.FardoId].Codigo, s.Quantidade, s.Motivo))],
            [.. plano.Combinacoes.Select(x => new CombinacaoDto([.. x.VeiculoIds.Select(id => nomes[id])], x.Custo, x.FardosDeFora, x.Escolhida))],
            DistribuirLotes(plano, await pedidos.SeparacoesAsync(c.PedidoId, ct)));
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
        if (await pedidos.FardosForaAsync(e.PedidoId, ct) is not null) return;
        var resultado = await servico.CalcularAsync(new(e.PedidoId, ModoCarga.SOLTA), ct);
        if (resultado.Sucesso) return;
        // Repetir não resolve uma recusa de negócio: fica o aviso no pedido, para alguém decidir.
        log.LogWarning("Pedido {Pedido} sem carga: {Motivo}", e.PedidoId, resultado.Erro!.Mensagem);
        await pedidos.AvisarCargaAsync(e.PedidoId, resultado.Erro.Mensagem, ct);
    }
}
