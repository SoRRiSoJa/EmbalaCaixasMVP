using EmbalaCaixasMVP.Application.Cadastros;
using EmbalaCaixasMVP.Application.Pedidos;
using EmbalaCaixasMVP.Domain.Producao;

namespace EmbalaCaixasMVP.Application.Producao;

public enum RegistroCorrigido { INICIO, PAUSA, VOLTA, FIM }

/// <summary>Uma hora trocada. Horas em UTC.</summary>
public sealed record CorrecaoHora
{
    public RegistroCorrigido Registro { get; init; }
    /// <summary>Motivo da pausa que teve a hora trocada.</summary>
    public MotivoPausa? Pausa { get; init; }
    public DateTime Antes { get; init; }
    public DateTime Depois { get; init; }
    public string Motivo { get; init; } = "";
    public DateTime CorrigidaEm { get; init; }
    public string CorrigidaPor { get; init; } = "";
}

/// <param name="Correcoes">Da mais nova para a mais antiga.</param>
public sealed record HorariosEtapa(long PedidoId, string Cliente, string Codigo, int Ordem, Operacao Operacoes, long MaquinaId, string Maquina, RegistroEtapa Registro, IReadOnlyList<CorrecaoHora> Correcoes);

public sealed record HorasPausa(long Id, DateTime Inicio, DateTime? Volta);

public sealed record ObterHorarios(long PedidoId, long CaixaId, int Ordem) : IQuery<HorariosEtapa>;

/// <summary>Troca as horas registradas de uma etapa. Não cria nem apaga registro: o que está em aberto continua em aberto.</summary>
/// <param name="Inicio">As horas são as do relógio da fábrica. Quem fica no mesmo minuto não muda.</param>
/// <param name="Motivo">Por que as horas estavam erradas.</param>
public sealed record CorrigirHorarios(long PedidoId, long CaixaId, int Ordem, DateTime Inicio, DateTime? Fim, IReadOnlyList<HorasPausa> Pausas, string Motivo) : ICommand<Nada>;

public sealed class CorrigirHorariosValidator : AbstractValidator<CorrigirHorarios>
{
    public CorrigirHorariosValidator()
    {
        RuleFor(c => c.Inicio).Must(Plausivel).WithName("Início").WithMessage("Informe a data e a hora do início.");
        RuleFor(c => c.Fim).Must(f => f is not { } h || Plausivel(h)).WithName("Fim").WithMessage("Informe a data e a hora do fim.");
        RuleFor(c => c.Pausas).NotNull().WithName("Pausas");
        RuleForEach(c => c.Pausas).Must(p => p is not null && Plausivel(p.Inicio) && (p.Volta is not { } v || Plausivel(v))).WithName("Pausas").WithMessage("Informe a data e a hora de cada pausa.");
        RuleFor(c => c.Motivo).NotEmpty().WithName("Motivo").WithMessage("Diga por que o horário precisa ser corrigido.").MaximumLength(200).WithName("Motivo");
    }

    private static bool Plausivel(DateTime hora) => hora.Year is >= 2000 and < 2200;
}

public sealed class CorrecoesHandler(IProcessoRepository processos, IPedidoRepository pedidos, ICaixaRepository caixas, IMaquinaRepository maquinas, IUsuarioAtual usuario, IRelogio relogio) :
    IRequestHandler<ObterHorarios, Resultado<HorariosEtapa>>, IRequestHandler<CorrigirHorarios, Resultado<Nada>>
{
    /// <summary>A tela trabalha em minutos: diferença menor que isso não é conflito.</summary>
    private static readonly TimeSpan Minuto = TimeSpan.FromMinutes(1);
    private const int DiasMaximos = 30;

    public async Task<Resultado<HorariosEtapa>> Handle(ObterHorarios q, CancellationToken ct)
    {
        if (await pedidos.ObterAsync(q.PedidoId, ct) is not { } pedido) return Erro.NaoEncontrado("Pedido");
        if ((await EtapasAsync(q.PedidoId, q.CaixaId, ct)).FirstOrDefault(e => e.Ordem == q.Ordem) is not { Registro: { } registro, MaquinaId: { } maquina } e) return Erro.NaoEncontrado("Etapa iniciada");
        return new HorariosEtapa(pedido.Id, pedido.Cliente, (await caixas.ObterAsync(q.CaixaId, ct))!.Codigo, e.Ordem, e.Operacoes, maquina, await NomeAsync(maquina, ct), registro, await processos.CorrecoesAsync(e, ct));
    }

    public async Task<Resultado<Nada>> Handle(CorrigirHorarios c, CancellationToken ct)
    {
        if (await pedidos.TravarAsync(c.PedidoId, ct) is null) return Erro.NaoEncontrado("Pedido");
        var etapas = await EtapasAsync(c.PedidoId, c.CaixaId, ct);
        if (etapas.FirstOrDefault(e => e.Ordem == c.Ordem) is not { MaquinaId: { } maquina }) return Erro.NaoEncontrado("Etapa iniciada");
        await processos.TravarMaquinaAsync(maquina, ct);
        if ((await EtapasAsync(c.PedidoId, c.CaixaId, ct)).FirstOrDefault(e => e.Ordem == c.Ordem) is not { Registro: { } antes } etapa) return Erro.NaoEncontrado("Etapa iniciada");

        // Alguém registrou ou desfez algo enquanto a tela estava aberta.
        if ((c.Fim is null) != (antes.ConcluidaEm is null) || c.Pausas.Count != antes.Pausas.Count || antes.Pausas.Any(p => c.Pausas.Count(n => n.Id == p.Id && (n.Volta is null) == (p.EncerradaEm is null)) != 1))
            return Erro.Regra("registro_mudou", "Os registros desta etapa mudaram. Abra a correção de novo.");

        var marcas = Marcas(c, antes);
        var agora = relogio.Agora.UtcDateTime;
        for (var i = 0; i < marcas.Count; i++)
        {
            var m = marcas[i];
            if (m.Depois > agora) return Recusa($"{m.Nome}: esta hora ainda não chegou.");
            if (m.Mudou && (m.Depois - m.Antes).Duration() > TimeSpan.FromDays(DiasMaximos)) return Recusa($"{m.Nome}: a hora nova fica a mais de {DiasMaximos} dias da registrada. Confira a data.");
            if (i == 0 || m.Depois >= marcas[i - 1].Depois) continue;
            // No mesmo minuto, os segundos que a tela não mostra não podem inverter a ordem.
            if (Cheio(m.Depois) != Cheio(marcas[i - 1].Depois)) return Recusa($"{m.Nome} não pode ser antes d{char.ToLowerInvariant(marcas[i - 1].Nome[0])}{marcas[i - 1].Nome[1..]}.");
            marcas[i] = m with { Depois = marcas[i - 1].Depois };
        }
        var mudancas = marcas.Where(m => m.Mudou).ToList();
        if (mudancas.Count == 0) return Erro.Regra("nada_mudou", "Nenhum horário foi alterado.");

        DateTime inicio = marcas[0].Depois;
        DateTime? fim = antes.ConcluidaEm is null ? null : marcas[^1].Depois;
        if (Vizinhas(etapas, c.Ordem, inicio, fim) is { } ordem) return Recusa(ordem);

        var pausas = antes.Pausas.Select(p => p with { IniciadaEm = De(p.Id, RegistroCorrigido.PAUSA)!.Value, EncerradaEm = De(p.Id, RegistroCorrigido.VOLTA) }).ToList();
        var depois = antes with { IniciadaEm = inicio, ConcluidaEm = fim, Pausas = pausas };
        foreach (var outra in await processos.DaMaquinaAsync(maquina, inicio < antes.IniciadaEm ? inicio : antes.IniciadaEm, agora, ct))
        {
            if ((outra.PedidoId, outra.CaixaId, outra.Rodada, outra.Ordem) == (etapa.PedidoId, etapa.CaixaId, etapa.Rodada, etapa.Ordem)) continue;
            // Uma etapa reaberta já pode cruzar com outra: só se recusa o que a correção piora.
            if (Juntas(depois, outra.Registro!, agora) - Juntas(antes, outra.Registro!, agora) >= Minuto)
                return Recusa($"Neste horário, {await NomeAsync(maquina, ct)} estava com o pedido {outra.PedidoId}. Corrija antes os registros dele.");
        }

        await processos.CorrigirAsync(etapa, depois, ct);
        foreach (var m in mudancas) await processos.GuardarCorrecaoAsync(etapa, new() { Registro = m.Registro, Pausa = m.Pausa?.Motivo, Antes = m.Antes, Depois = m.Depois, Motivo = c.Motivo.Trim() }, usuario.Id, ct);
        return Nada.Valor;

        DateTime? De(long pausa, RegistroCorrigido registro) => marcas.FirstOrDefault(m => m.Pausa?.Id == pausa && m.Registro == registro)?.Depois;
        static Erro Recusa(string mensagem) => Erro.Regra("horario_invalido", mensagem);
    }

    private sealed record Marca(RegistroCorrigido Registro, PausaEtapa? Pausa, string Nome, DateTime Antes, DateTime Depois)
    {
        public bool Mudou => Antes != Depois;
    }

    /// <summary>Todas as horas da etapa, na ordem em que aconteceram.</summary>
    private List<Marca> Marcas(CorrigirHorarios c, RegistroEtapa antes)
    {
        var marcas = new List<Marca> { Nova(RegistroCorrigido.INICIO, null, "O início", antes.IniciadaEm, c.Inicio) };
        for (var i = 0; i < antes.Pausas.Count; i++)
        {
            var p = antes.Pausas[i];
            var n = c.Pausas.Single(x => x.Id == p.Id);
            var qual = antes.Pausas.Count == 1 ? "pausa" : $"{i + 1}ª pausa";
            marcas.Add(Nova(RegistroCorrigido.PAUSA, p, $"O início da {qual}", p.IniciadaEm, n.Inicio));
            if (p.EncerradaEm is { } volta) marcas.Add(Nova(RegistroCorrigido.VOLTA, p, $"A volta da {qual}", volta, n.Volta!.Value));
        }
        if (antes.ConcluidaEm is { } fim) marcas.Add(Nova(RegistroCorrigido.FIM, null, "O fim", fim, c.Fim!.Value));
        return marcas;

        Marca Nova(RegistroCorrigido registro, PausaEtapa? pausa, string nome, DateTime era, DateTime digitada)
        {
            var nova = digitada.Kind == DateTimeKind.Unspecified ? relogio.NoFuso(digitada).UtcDateTime : digitada.ToUniversalTime();
            return new(registro, pausa, nome, era, Cheio(nova) == Cheio(era) ? era : nova);
        }
    }

    private static DateTime Cheio(DateTime hora) => new(hora.Ticks - hora.Ticks % TimeSpan.TicksPerMinute, hora.Kind);

    /// <summary>Cada etapa começa depois do início da anterior e termina depois do fim dela.</summary>
    private static string? Vizinhas(IReadOnlyList<EtapaGravada> etapas, int ordem, DateTime inicio, DateTime? fim)
    {
        var (antes, depois) = (etapas.LastOrDefault(e => e.Ordem < ordem && e.IniciadaEm is not null), etapas.FirstOrDefault(e => e.Ordem > ordem && e.IniciadaEm is not null));
        if (antes is not null && inicio <= antes.IniciadaEm - Minuto) return $"A etapa não pode começar antes da etapa {antes.Ordem}. Corrija primeiro a outra, se for o caso.";
        if (fim <= antes?.ConcluidaEm - Minuto) return $"A etapa não pode terminar antes da etapa {antes!.Ordem}. Corrija primeiro a outra, se for o caso.";
        if (depois is not null && inicio >= depois.IniciadaEm + Minuto) return $"A etapa não pode começar depois da etapa {depois.Ordem}. Corrija primeiro a outra, se for o caso.";
        return fim >= depois?.ConcluidaEm + Minuto ? $"A etapa não pode terminar depois da etapa {depois!.Ordem}. Corrija primeiro a outra, se for o caso." : null;
    }

    /// <summary>Quanto tempo duas etapas ocupam a máquina ao mesmo tempo.</summary>
    private static TimeSpan Juntas(RegistroEtapa a, RegistroEtapa b, DateTime agora) => TimeSpan.FromTicks((from x in Ocupacao(a, agora) from y in Ocupacao(b, agora)
        select Math.Max(0, Math.Min(x.Ate.Ticks, y.Ate.Ticks) - Math.Max(x.De.Ticks, y.De.Ticks))).Sum());

    /// <summary>A pausa por outro pedido deixa a máquina livre; as outras, não.</summary>
    private static IEnumerable<(DateTime De, DateTime Ate)> Ocupacao(RegistroEtapa r, DateTime agora)
    {
        var de = r.IniciadaEm;
        foreach (var p in r.Pausas.Where(p => p.Motivo == MotivoPausa.OUTRO_PEDIDO))
        {
            yield return (de, p.IniciadaEm);
            if (p.EncerradaEm is not { } volta) yield break;
            de = volta;
        }
        yield return (de, r.ConcluidaEm ?? agora);
    }

    private async Task<IReadOnlyList<EtapaGravada>> EtapasAsync(long pedido, long caixa, CancellationToken ct) => ProcessoServico.Atuais((await processos.ListarAsync([pedido], ct)).Where(e => e.CaixaId == caixa));

    private async Task<string> NomeAsync(long maquina, CancellationToken ct) => (await maquinas.ListarAsync(true, ct)).Single(m => m.Id == maquina).Nome;
}
