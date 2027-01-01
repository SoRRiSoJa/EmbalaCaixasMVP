using EmbalaCaixasMVP.Application.Cadastros;
using EmbalaCaixasMVP.Application.Pedidos;
using EmbalaCaixasMVP.Arrumacao;
using EmbalaCaixasMVP.Domain.Viagens;

namespace EmbalaCaixasMVP.Application.Viagens;

public sealed record ViagemResumo
{
    public long Id { get; init; }
    public StatusViagem Status { get; init; }
    public string Veiculo { get; init; } = "";
    public string Placa { get; init; } = "";
    /// <summary>Clientes na ordem de entrega.</summary>
    public string Clientes { get; init; } = "";
    public int Paradas { get; init; }
    public int Pedidos { get; init; }
    public int Entregues { get; init; }
    public int Fardos { get; init; }
    public int Metros { get; init; }
    public int Segundos { get; init; }
    public decimal Custo { get; init; }
    public decimal VolumeOcupado { get; init; }
    public decimal PesoOcupado { get; init; }
    public DateOnly? EntregarAte { get; init; }
    public DateTime CriadoEm { get; init; }
    public DateTime? SaidaEm { get; init; }
}

public sealed record EntregaDto : ComRecebimento
{
    public int Ordem { get; init; }
    /// <summary>Pedidos do mesmo cliente, em sequência, têm a mesma parada.</summary>
    public int Parada { get; init; }
    public long PedidoId { get; init; }
    public string Cliente { get; init; } = "";
    public string? Endereco { get; init; }
    public string Cidade { get; init; } = "";
    public string? Observacao { get; init; }
    public decimal Latitude { get; init; }
    public decimal Longitude { get; init; }
    /// <summary>Distância desde a parada anterior.</summary>
    public int Metros { get; init; }
    /// <summary>Tempo desde a saída da fábrica até chegar.</summary>
    public int ChegadaSegundos { get; init; }
    /// <summary>Parada prevista até o cliente começar a receber.</summary>
    public int EsperaSegundos { get; init; }
    public DateOnly? EntregarAte { get; init; }
    public bool Urgente { get; init; }
    public int Fardos { get; init; }
    public decimal PesoKg { get; init; }
    /// <summary>Parte do custo da viagem que cabe a este pedido.</summary>
    public decimal Custo { get; init; }
    /// <summary>O que o pedido rende, sem IPI. Nulo quando falta preço em algum item.</summary>
    public decimal? Receita { get; init; }
    public DateTime? EntregueEm { get; init; }
}

public sealed record ViagemDto
{
    public long Id { get; init; }
    public StatusViagem Status { get; init; }
    public long VeiculoId { get; init; }
    public string Veiculo { get; init; } = "";
    public string Placa { get; init; } = "";
    public OrigemDistancias Distancias { get; init; }
    public int Metros { get; init; }
    public int Segundos { get; init; }
    public decimal Custo { get; init; }
    public Guid PlanoId { get; init; }
    public decimal PlanoCusto { get; init; }
    public decimal? PlanoMinimo { get; init; }
    public bool PlanoComprovado { get; init; }
    /// <summary>Viagens calculadas junto com esta.</summary>
    public int ViagensDoPlano { get; init; }
    public ModoCarga Modo { get; init; }
    public decimal VolumeOcupado { get; init; }
    public decimal PesoOcupado { get; init; }
    public DateTime CriadoEm { get; init; }
    /// <summary>Hora de saída que o plano considerou. Nula nas viagens anteriores ao horário de recebimento.</summary>
    public DateTime? SaidaPrevista { get; init; }
    public DateTime? SaidaEm { get; init; }
    public DateTime? ConcluidaEm { get; init; }
    public string Fabrica { get; init; } = "";
    public decimal FabricaLatitude { get; init; }
    public decimal FabricaLongitude { get; init; }
    public IReadOnlyList<EntregaDto> Entregas { get; init; } = [];

    /// <summary>Chegada a cada parada, pela saída registrada ou, antes dela, pela prevista. Vazio quando não há nenhuma das duas.</summary>
    /// <param name="local">Converte para a hora da fábrica, que é a do horário de recebimento.</param>
    public IReadOnlyDictionary<int, PrevisaoParada> Previsoes(Func<DateTime, DateTime> local)
    {
        var previsoes = new Dictionary<int, PrevisaoParada>();
        if ((SaidaEm ?? SaidaPrevista) is not { } saida) return previsoes;
        // Quem sai antes do previsto espera mais, e isso não é atraso.
        var adiantado = SaidaPrevista - saida is { } a && a > TimeSpan.Zero ? a : TimeSpan.Zero;
        var (agora, livre) = (local(saida), 0);
        foreach (var e in Entregas.DistinctBy(e => e.Parada))
        {
            agora += TimeSpan.FromSeconds(e.ChegadaSegundos - livre);
            var espera = e.Horario().Espera(agora);
            var fora = espera is null || espera > TimeSpan.FromSeconds(e.EsperaSegundos + 60) + adiantado;
            previsoes[e.Parada] = new(agora, fora ? TimeSpan.Zero : espera!.Value, fora);
            agora += previsoes[e.Parada].Espera;
            livre = e.ChegadaSegundos + e.EsperaSegundos;
        }
        return previsoes;
    }
}

/// <param name="ForaDoHorario">Chega com o cliente fechado, sem que o plano contasse com isso.</param>
public sealed record PrevisaoParada(DateTime Chegada, TimeSpan Espera, bool ForaDoHorario);

/// <summary>O que o roteirizador precisa saber de um pedido.</summary>
public sealed record PedidoParaRota : ComRecebimento
{
    public long Id { get; init; }
    public long ClienteId { get; init; }
    public string Cliente { get; init; } = "";
    public bool Urgente { get; init; }
    public decimal? Latitude { get; init; }
    public decimal? Longitude { get; init; }
}

public sealed record NovaViagem(long VeiculoId, OrigemDistancias Distancias, int Metros, int Segundos, decimal Custo, Guid PlanoId, decimal PlanoCusto, decimal? PlanoMinimo, bool PlanoComprovado, long UsuarioId, DateTimeOffset SaidaPrevista,
    IReadOnlyList<NovaEntrega> Entregas);
public sealed record NovaEntrega(long PedidoId, int Parada, int Metros, int ChegadaSegundos, int EsperaSegundos, decimal Custo);

/// <summary>Distância e tempo de cada ponto a cada ponto.</summary>
public sealed record MatrizRotas(int[,] Metros, int[,] Segundos, OrigemDistancias Origem);

public interface IMatrizRotas
{
    /// <param name="velocidadeKmh">Só é usada quando não há mapa.</param>
    Task<MatrizRotas> CalcularAsync(IReadOnlyList<(decimal Latitude, decimal Longitude)> pontos, int velocidadeKmh, CancellationToken ct);
}

public interface IViagemRepository
{
    Task<Pagina<ViagemResumo>> ListarAsync(StatusViagem? status, Paginacao pagina, CancellationToken ct);
    Task<ViagemDto?> ObterAsync(long id, CancellationToken ct);
    Task<Viagem?> TravarAsync(long id, CancellationToken ct);
    Task<IReadOnlyList<PedidoParaRota>> PedidosParaRotaAsync(IReadOnlyCollection<long> pedidos, CancellationToken ct);
    /// <summary>Pedidos da viagem e se já foram entregues, em ordem de id.</summary>
    Task<IReadOnlyList<(long PedidoId, bool Entregue)>> PedidosAsync(long id, CancellationToken ct);
    Task<long> InserirAsync(NovaViagem viagem, CancellationToken ct);
    Task GravarStatusAsync(Viagem viagem, CancellationToken ct);
    Task EntregarAsync(long id, long pedidoId, CancellationToken ct);
    Task ExcluirAsync(long id, CancellationToken ct);
}

public enum MotivoSemViagem { SEM_LOCALIZACAO, NAO_CABE, LONGE_DEMAIS, FORA_DO_HORARIO, SEM_VEICULO }

public sealed record PedidoSemViagem(long PedidoId, string Cliente, MotivoSemViagem Motivo);

/// <param name="CustoMinimo">Nenhum plano que atenda os mesmos pedidos sai por menos. Nulo quando não há como afirmar.</param>
/// <param name="Comprovado">Está provado que não há plano mais barato para estes pedidos.</param>
public sealed record PlanoDeViagens(IReadOnlyList<long> Viagens, IReadOnlyList<PedidoSemViagem> DeFora, decimal Custo, decimal? CustoMinimo, bool Comprovado, OrigemDistancias Distancias, int CargasTestadas, int DuracaoMs);

public sealed record ListarViagens(StatusViagem? Status, Paginacao Paginacao) : IQuery<Pagina<ViagemResumo>>;
public sealed record ObterViagem(long Id) : IQuery<ViagemDto>;
public sealed record ObterCargaDaViagem(long Id) : IQuery<Cargas.CargaDto>;

/// <summary>Divide os pedidos entre os veículos e define a ordem de entrega. Sem veículos escolhidos, considera os disponíveis.</summary>
/// <param name="Dia">Dia da saída. Sem ele, hoje, se a primeira saída ainda não passou, ou o próximo dia que não seja domingo.</param>
/// <param name="SaidaDe">Primeira saída. Sem ela, vale a dos ajustes.</param>
public sealed record PlanejarViagens(IReadOnlyList<long> PedidoIds, IReadOnlyList<long>? VeiculoIds = null, ModoCarga Modo = ModoCarga.SOLTA, Guid? ChaveIdempotencia = null, DateOnly? Dia = null, TimeOnly? SaidaDe = null) : ICommand<PlanoDeViagens>, IIdempotente
{
    public static DateOnly DiaPadrao(DateTime agora, TimeOnly saidaDe)
    {
        var dia = DateOnly.FromDateTime(agora).AddDays(TimeOnly.FromDateTime(agora) <= saidaDe ? 0 : 1);
        return dia.DayOfWeek == DayOfWeek.Sunday ? dia.AddDays(1) : dia;
    }
}
/// <summary>Apaga a viagem planejada e devolve os pedidos para nova programação.</summary>
public sealed record DesfazerViagem(long Id) : ICommand<Nada>;
/// <summary>Baixa o estoque de todos os pedidos e põe o veículo em rota.</summary>
public sealed record SairViagem(long Id) : ICommand<Nada>;
/// <summary>Registra a entrega de um pedido. A última conclui a viagem e libera o veículo.</summary>
public sealed record EntregarNaViagem(long Id, long PedidoId) : ICommand<Nada>;

public sealed class PlanejarViagensValidator : AbstractValidator<PlanejarViagens>
{
    public const int MaximoDePedidos = 100;

    public PlanejarViagensValidator(IRelogio relogio)
    {
        RuleFor(c => c.Dia).Must(d => d is null || d >= relogio.Hoje).WithMessage("O dia da saída já passou.");
        RuleFor(c => c.Modo).IsInEnum().WithName("Modo");
        RuleFor(c => c.PedidoIds).NotEmpty().WithMessage("Escolha ao menos um pedido.").Must(p => p is null || p.Count <= MaximoDePedidos).WithMessage($"Escolha no máximo {MaximoDePedidos} pedidos por vez.");
    }
}
