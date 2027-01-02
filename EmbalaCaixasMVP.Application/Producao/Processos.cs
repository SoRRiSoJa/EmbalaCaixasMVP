using EmbalaCaixasMVP.Application.Cadastros;
using EmbalaCaixasMVP.Application.Pedidos;
using EmbalaCaixasMVP.Domain.Producao;

namespace EmbalaCaixasMVP.Application.Producao;

/// <param name="MaquinaId">Nulo na chapa comprada e quando nenhuma máquina serve.</param>
/// <param name="Escolhida">A máquina foi escolhida por uma pessoa.</param>
/// <param name="Problema">Por que a etapa não pode ser feita assim.</param>
/// <param name="Trocas">Outras máquinas que fazem a primeira operação desta etapa.</param>
/// <param name="Registro">Preenchido quando a etapa começou. Preparo e produção passam a ser os previstos naquela hora.</param>
public sealed record EtapaDto(int Ordem, Operacao Operacoes, long? MaquinaId, string? Maquina, TipoMaquina? Tipo, int Quantidade, UnidadeProduto Unidade, decimal PreparoMinutos, decimal ProducaoMinutos, decimal Custo,
    bool ChapaComprada, bool Escolhida, string? Problema, IReadOnlyList<OpcaoMaquina> Trocas, RegistroEtapa? Registro, AcoesEtapa Acoes)
{
    public decimal Minutos => PreparoMinutos + ProducaoMinutos;
}

/// <summary>Quando a etapa começou e terminou. Horas em UTC.</summary>
/// <param name="Pausas">Na ordem em que aconteceram.</param>
/// <param name="Corrigida">Um administrador trocou alguma destas horas.</param>
public sealed record RegistroEtapa(int Fardos, DateTime IniciadaEm, string IniciadaPor, DateTime? ConcluidaEm, string? ConcluidaPor, IReadOnlyList<PausaEtapa> Pausas, bool Corrigida)
{
    /// <summary>A pausa de agora. Nula quando a etapa está rodando ou terminou.</summary>
    public PausaEtapa? Pausa => Pausas.FirstOrDefault(p => p.EncerradaEm is null);
    /// <summary>Tempo entre início e fim, sem as pausas. Nulo enquanto a etapa está em andamento.</summary>
    public decimal? Minutos => ConcluidaEm is { } fim ? Ate(fim) : null;
    public decimal PausaMinutos(DateTime agora) => Pausas.Sum(p => p.Minutos(agora));
    /// <summary>Tempo trabalhado até esta hora.</summary>
    public decimal Ate(DateTime hora) => Math.Max(0, (decimal)(hora - IniciadaEm).TotalMinutes - PausaMinutos(hora));
}

/// <summary>Uma parada dentro da etapa. Horas em UTC.</summary>
public sealed record PausaEtapa
{
    public long Id { get; init; }
    public MotivoPausa Motivo { get; init; }
    public string? Observacao { get; init; }
    public DateTime IniciadaEm { get; init; }
    public string IniciadaPor { get; init; } = "";
    public DateTime? EncerradaEm { get; init; }
    public decimal Minutos(DateTime agora) => (decimal)((EncerradaEm ?? agora) - IniciadaEm).TotalMinutes;
}

[Flags] public enum AcoesEtapa { NENHUMA = 0, INICIAR = 1, CONCLUIR = 2, DESFAZER = 4, PAUSAR = 8, RETOMAR = 16 }

public sealed record OpcaoMaquina(long Id, string Nome);

/// <param name="Produzir">Fardos que faltam produzir. Zero quando o estoque atende.</param>
/// <param name="Rodada">Passa de 1 quando foi preciso produzir de novo o que faltou.</param>
/// <param name="SemMedida">Falta a medida da chapa no cadastro: o tamanho não foi conferido e o tempo é aproximado.</param>
public sealed record ProcessoProduto(long CaixaId, string Codigo, string Descricao, int Produzir, int Pecas, int Rodada, bool SemMedida, IReadOnlyList<EtapaDto> Etapas)
{
    public bool Completo => Etapas.All(e => e.Problema is null);
    public decimal Minutos => Etapas.Sum(e => e.Minutos);
    /// <summary>Todas as etapas com máquina foram concluídas.</summary>
    public bool Concluido => Etapas.Any(e => e.MaquinaId is not null) && Etapas.All(e => e.ChapaComprada || e.Registro?.ConcluidaEm is not null);
}

/// <param name="Gravado">O processo foi guardado na entrada na fila. Falso é uma prévia com as máquinas de agora.</param>
public sealed record ProcessoPedido(long PedidoId, bool Gravado, IReadOnlyList<ProcessoProduto> Produtos);

/// <param name="DecorridoMinutos">Trabalhado desde o início, sem as pausas, quando a etapa está em andamento.</param>
public sealed record TarefaMaquina(long PedidoId, string Cliente, DateOnly? EntregarAte, bool Urgente, long CaixaId, string Codigo, Operacao Operacoes, int Ordem, int Quantidade, UnidadeProduto Unidade, decimal PreparoMinutos, decimal ProducaoMinutos, RegistroEtapa? Registro, decimal DecorridoMinutos, AcoesEtapa Acoes, int? Sequencia = null)
{
    /// <summary>O que falta: o previsto, menos o que já passou.</summary>
    public decimal Minutos => Math.Max(0, PreparoMinutos + ProducaoMinutos - DecorridoMinutos);
}

/// <summary>Quanto uma máquina ficou parada por um motivo, nos últimos 30 dias. Não inclui a pausa para outro pedido, em que ela trabalha.</summary>
public sealed record ParadaMaquina(long MaquinaId, MotivoPausa Motivo, int Vezes, decimal Minutos);

/// <summary>Etapas concluídas nos últimos 30 dias: o tempo previsto e o real, sem as pausas.</summary>
public sealed record HistoricoMaquina(long MaquinaId, int Etapas, decimal PrevistoMinutos, decimal RealMinutos);

/// <param name="Aviso">Por que a máquina não pode trabalhar agora.</param>
/// <param name="Tarefas">A que está em andamento vem primeiro.</param>
public sealed record CargaMaquina(long Id, string Nome, TipoMaquina Tipo, string? Aviso, IReadOnlyList<TarefaMaquina> Tarefas, HistoricoMaquina? Historico, IReadOnlyList<ParadaMaquina> Paradas)
{
    public decimal Minutos => Tarefas.Sum(t => t.Minutos);
}

public sealed record PendenciaProcesso(long PedidoId, string Cliente, string Codigo, Operacao Operacoes, string Problema);

/// <param name="Maquinas">Na ordem do processo. As tarefas seguem a sequência adotada ou, sem ela, a ordem da fila.</param>
/// <param name="SequenciaEm">Quando alguém adotou a sequência sugerida. Nulo segue a fila.</param>
public sealed record CargaDasMaquinas(IReadOnlyList<CargaMaquina> Maquinas, IReadOnlyList<PendenciaProcesso> Pendencias, DateTime? SequenciaEm = null);

public sealed record EtapaGravada
{
    public long PedidoId { get; init; }
    public long CaixaId { get; init; }
    public int Rodada { get; init; }
    public int Ordem { get; init; }
    public Operacao Operacoes { get; init; }
    public long? MaquinaId { get; init; }
    public Operacao Escolhida { get; init; }
    public int? Fardos { get; init; }
    public decimal? PreparoMinutos { get; init; }
    public decimal? ProducaoMinutos { get; init; }
    public DateTime? IniciadaEm { get; init; }
    public string? IniciadaPor { get; init; }
    public DateTime? ConcluidaEm { get; init; }
    public string? ConcluidaPor { get; init; }
    /// <summary>Em pausa para outro pedido passar na frente.</summary>
    public bool MaquinaLivre { get; init; }
    /// <summary>Lugar na máquina, quando a sequência sugerida foi adotada.</summary>
    public int? Sequencia { get; init; }
    public bool Corrigida { get; init; }
    public IReadOnlyList<PausaEtapa> Pausas { get; init; } = [];
    public bool Aberta => IniciadaEm is not null && ConcluidaEm is null;
    public RegistroEtapa? Registro => IniciadaEm is { } inicio ? new(Fardos!.Value, inicio, IniciadaPor!, ConcluidaEm, ConcluidaPor, Pausas, Corrigida) : null;
}

/// <summary>Etapa em andamento, de qualquer pedido, com o que a tela da máquina mostra.</summary>
public sealed record EtapaAberta
{
    public long PedidoId { get; init; }
    public long CaixaId { get; init; }
    public int Ordem { get; init; }
    public long MaquinaId { get; init; }
    public bool MaquinaLivre { get; init; }
    public bool EmPausa { get; init; }
    public string Cliente { get; init; } = "";
    public DateOnly? EntregarAte { get; init; }
    public bool Urgente { get; init; }
}

public interface IProcessoRepository
{
    Task<IReadOnlyList<EtapaGravada>> ListarAsync(IReadOnlyCollection<long> pedidos, CancellationToken ct);
    /// <summary>Troca as etapas de um produto do pedido, depois das primeiras <paramref name="manter"/>.</summary>
    Task GravarAsync(long pedidoId, long caixaId, int rodada, int manter, IReadOnlyList<Etapa> etapas, CancellationToken ct);
    /// <summary>Em cada máquina, a que a ocupa vem antes das que esperam.</summary>
    Task<IReadOnlyList<EtapaAberta>> AbertasAsync(CancellationToken ct);
    Task<IReadOnlyList<HistoricoMaquina>> HistoricoAsync(int dias, CancellationToken ct);
    Task<IReadOnlyList<ParadaMaquina>> ParadasAsync(int dias, CancellationToken ct);
    /// <summary>Um registro por vez em cada máquina, até o fim da transação.</summary>
    Task TravarMaquinaAsync(long maquinaId, CancellationToken ct);
    Task IniciarAsync(EtapaGravada etapa, int fardos, decimal preparoMinutos, decimal producaoMinutos, long usuario, CancellationToken ct);
    Task ConcluirAsync(EtapaGravada etapa, long usuario, CancellationToken ct);
    Task PausarAsync(EtapaGravada etapa, MotivoPausa motivo, string? observacao, long usuario, CancellationToken ct);
    Task RetomarAsync(EtapaGravada etapa, long usuario, CancellationToken ct);
    /// <summary>Apaga o último registro da etapa: o fim, a pausa de agora ou o início, com as pausas e correções que teve.</summary>
    Task DesfazerAsync(EtapaGravada etapa, CancellationToken ct);
    Task ApagarAsync(long pedidoId, CancellationToken ct);
    /// <summary>Troca a sequência de todas as máquinas, da primeira etapa para a última. Vazia volta à ordem da fila.</summary>
    Task SequenciarAsync(IReadOnlyList<(long PedidoId, long CaixaId, int Ordem)> etapas, CancellationToken ct);
    Task<DateTime?> SequenciaEmAsync(CancellationToken ct);
    /// <summary>Etapas que ocuparam a máquina em algum momento deste intervalo, de qualquer pedido.</summary>
    Task<IReadOnlyList<EtapaGravada>> DaMaquinaAsync(long maquinaId, DateTime de, DateTime ate, CancellationToken ct);
    /// <summary>Grava as horas novas da etapa e das pausas.</summary>
    Task CorrigirAsync(EtapaGravada etapa, RegistroEtapa horas, CancellationToken ct);
    Task GuardarCorrecaoAsync(EtapaGravada etapa, CorrecaoHora correcao, long usuario, CancellationToken ct);
    Task<IReadOnlyList<CorrecaoHora>> CorrecoesAsync(EtapaGravada etapa, CancellationToken ct);
}

public sealed record ObterProcesso(long PedidoId) : IQuery<ProcessoPedido>;
/// <summary>Como um produto seria fabricado com as máquinas de agora.</summary>
public sealed record SimularProcesso(long CaixaId, int Fardos) : IQuery<ProcessoProduto>;
public sealed record ObterCargaDasMaquinas : IQuery<CargaDasMaquinas>;
/// <summary>Escolhe a máquina de uma operação e refaz o resto do caminho em volta dela.</summary>
public sealed record TrocarMaquina(long PedidoId, long CaixaId, Operacao Operacao, long MaquinaId) : ICommand<Nada>;
/// <summary>Esquece as trocas e escolhe de novo, com as máquinas de agora. O que já começou fica como está.</summary>
public sealed record RefazerProcesso(long PedidoId) : ICommand<Nada>;
/// <summary>Registra o início, a pausa, a volta ou o fim de uma etapa, ou desfaz o último registro dela.</summary>
/// <param name="Motivo">Só na pausa.</param>
/// <param name="Observacao">Só na pausa. Obrigatória no motivo OUTRO.</param>
/// <param name="MaquinaId">A máquina que a pessoa viu na tela: se o processo mudou, o registro é recusado.</param>
public sealed record RegistrarEtapa(long PedidoId, long CaixaId, int Ordem, long MaquinaId, AcoesEtapa Acao, MotivoPausa? Motivo = null, string? Observacao = null) : ICommand<Nada>;
/// <summary>Recomeça o processo de um produto, para o que ainda falta depois de todas as etapas concluídas.</summary>
public sealed record NovaPassada(long PedidoId, long CaixaId) : ICommand<Nada>;

public sealed class SimularProcessoValidator : AbstractValidator<SimularProcesso>
{
    public SimularProcessoValidator() => RuleFor(c => c.Fardos).InclusiveBetween(1, 100_000).WithName("Fardos");
}

public sealed class TrocarMaquinaValidator : AbstractValidator<TrocarMaquina>
{
    public TrocarMaquinaValidator() => RuleFor(c => c.Operacao).Must(o => o.Separar().Count() == 1 && Enum.IsDefined(o)).WithName("Operação").WithMessage("Informe uma operação só.");
}

public sealed class RegistrarEtapaValidator : AbstractValidator<RegistrarEtapa>
{
    public RegistrarEtapaValidator()
    {
        RuleFor(c => c.Acao).Must(a => a != AcoesEtapa.NENHUMA && Enum.IsDefined(a)).WithName("Ação").WithMessage("Informe iniciar, pausar, retomar, concluir ou desfazer.");
        When(c => c.Acao == AcoesEtapa.PAUSAR, () =>
        {
            RuleFor(c => c.Motivo).Must(m => m is { } v && Enum.IsDefined(v)).WithName("Motivo").WithMessage("Escolha o motivo da pausa.");
            RuleFor(c => c.Observacao).MaximumLength(200).WithName("Observação");
            RuleFor(c => c.Observacao).NotEmpty().When(c => c.Motivo == MotivoPausa.OUTRO).WithName("Observação").WithMessage("Diga qual foi o motivo da pausa.");
        });
    }
}

/// <summary>Monta, guarda e confere por quais máquinas cada pedido passa.</summary>
public sealed class ProcessoServico(IMaquinaRepository maquinas, IProcessoRepository processos)
{
    public async Task<IReadOnlyList<MaquinaProducao>> MaquinasAsync(CancellationToken ct) => MaquinaDto.Etapas(await maquinas.ListarAsync(true, ct));

    /// <summary>Máquina inativa só serve para mostrar o que já foi gravado.</summary>
    private static IReadOnlyList<MaquinaProducao> Ativas(IReadOnlyList<MaquinaProducao> todas) => [.. todas.Where(m => m.Ativa)];

    public static ProdutoFabricado Produto(CaixaDto c)
    {
        (int, int)? chapa = c.Modelo switch
        {
            ModeloCaixa.MALETA => Domain.Cadastros.FardoPadrao.ChapaAberta(c.Comprimento, c.Largura, c.Altura),
            ModeloCaixa.CHAPA => (c.Comprimento, c.Largura),
            _ => c is { ChapaComprimento: { } x, ChapaLargura: { } y } ? (x, y) : null
        };
        return new(ProdutoFabricado.OperacoesDe(c.Modelo, c.CoresImpressao, c.Fechamento, c.Paletizar), c.Onda, chapa?.Item1, chapa?.Item2, c.Modelo != ModeloCaixa.MALETA,
            c.Modelo == ModeloCaixa.CORTE_VINCO ? c.PecasPorChapa : 1, c.CoresImpressao, c.CaixasPorFardo, c.FardoComprimento, c.FardoLargura, c.AreaM2, c.PapelLargura);
    }

    /// <summary>Guarda o processo de cada produto do pedido, quando ele entra na fila.</summary>
    public async Task GravarAsync(long pedidoId, IEnumerable<(CaixaDto Caixa, int Fardos)> itens, CancellationToken ct)
    {
        var disponiveis = Ativas(await MaquinasAsync(ct));
        await processos.ApagarAsync(pedidoId, ct);
        foreach (var (caixa, fardos) in itens) await processos.GravarAsync(pedidoId, caixa.Id, 1, 0, Processo.Montar(Produto(caixa), fardos, disponiveis), ct);
    }

    /// <summary>As etapas da passada mais nova, na ordem.</summary>
    public static IReadOnlyList<EtapaGravada> Atuais(IEnumerable<EtapaGravada> gravadas) => [.. gravadas.GroupBy(e => e.Rodada).OrderByDescending(g => g.Key).FirstOrDefault()?.OrderBy(e => e.Ordem) ?? Enumerable.Empty<EtapaGravada>()];

    /// <summary>Quantas etapas, do começo, não podem mais mudar: até a última que começou.</summary>
    private static int Fixas(IReadOnlyList<EtapaGravada> atuais) => atuais.LastOrDefault(e => e.IniciadaEm is not null)?.Ordem ?? 0;

    private static ProdutoFabricado Resto(ProdutoFabricado produto, IEnumerable<EtapaGravada> feitas)
    {
        var ja = feitas.Aggregate(Operacao.NENHUMA, (o, e) => o | e.Operacoes);
        return produto with { Operacoes = [.. produto.Operacoes.Where(o => !ja.HasFlag(o))] };
    }

    /// <summary>Escolhe de novo as máquinas do que ainda não começou.</summary>
    public async Task RefazerAsync(long pedidoId, CaixaDto caixa, int fardos, IReadOnlyList<EtapaGravada> atuais, CancellationToken ct)
    {
        var fixas = Fixas(atuais);
        await processos.GravarAsync(pedidoId, caixa.Id, atuais is [var e, ..] ? e.Rodada : 1, fixas, Processo.Montar(Resto(Produto(caixa), atuais.Take(fixas)), fardos, Ativas(await MaquinasAsync(ct))), ct);
    }

    /// <summary>Outros caminhos para o que não começou, trocando uma máquina por vez. O que uma pessoa escolheu fica.</summary>
    public static IReadOnlyList<IReadOnlyList<Etapa>> Alternativas(CaixaDto caixa, int fardos, IReadOnlyList<MaquinaProducao> todas, IReadOnlyList<EtapaGravada> atuais, IReadOnlyList<long?> agora)
    {
        var (inicio, disponiveis) = (Fixas(atuais), Ativas(todas));
        var resto = Resto(Produto(caixa), atuais.Take(inicio));
        var escolhidas = atuais.Skip(inicio).Where(e => e.MaquinaId is not null).SelectMany(e => e.Escolhida.Separar().Select(o => (o, e.MaquinaId!.Value))).ToDictionary(x => x.o, x => x.Value);
        var (caminhos, vistos) = (new List<IReadOnlyList<Etapa>>(), new HashSet<string> { string.Join(',', agora) });
        foreach (var o in resto.Operacoes.Where(o => !escolhidas.ContainsKey(o)))
            foreach (var m in disponiveis.Where(m => m.Operacoes.HasFlag(o)))
            {
                var etapas = Processo.Montar(resto, fardos, disponiveis, new Dictionary<Operacao, long>(escolhidas) { [o] = m.Id });
                if (etapas.Any(e => e.Problema is not null) || !vistos.Add(string.Join(',', etapas.Select(e => e.MaquinaId)))) continue;
                caminhos.Add([.. etapas.Select(e => e with { Escolhida = escolhidas.Keys.Where(k => e.Operacoes.HasFlag(k)).Aggregate(Operacao.NENHUMA, (a, k) => a | k) })]);
            }
        return caminhos;
    }

    public Task GravarCaminhoAsync(long pedidoId, long caixaId, IReadOnlyList<EtapaGravada> atuais, IReadOnlyList<Etapa> etapas, CancellationToken ct) =>
        processos.GravarAsync(pedidoId, caixaId, atuais is [var e, ..] ? e.Rodada : 1, Fixas(atuais), etapas, ct);

    public async Task NovaPassadaAsync(long pedidoId, CaixaDto caixa, int fardos, int rodada, CancellationToken ct) =>
        await processos.GravarAsync(pedidoId, caixa.Id, rodada, 0, Processo.Montar(Produto(caixa), fardos, Ativas(await MaquinasAsync(ct))), ct);

    public async Task<Resultado<Nada>> TrocarAsync(TrocarMaquina c, CaixaDto caixa, int fardos, CancellationToken ct)
    {
        var disponiveis = Ativas(await MaquinasAsync(ct));
        if (disponiveis.FirstOrDefault(m => m.Id == c.MaquinaId) is not { } maquina) return Erro.NaoEncontrado("Máquina");
        var produto = Produto(caixa);
        if (!produto.Operacoes.Contains(c.Operacao)) return Erro.Regra("operacao_invalida", $"{caixa.Codigo} não precisa da etapa \"{c.Operacao.Nome()}\".");
        var atuais = Atuais((await processos.ListarAsync([c.PedidoId], ct)).Where(e => e.CaixaId == c.CaixaId));
        var inicio = Fixas(atuais);
        produto = Resto(produto, atuais.Take(inicio));
        if (!produto.Operacoes.Contains(c.Operacao)) return Erro.Regra("etapa_iniciada", "Esta etapa já começou. Desfaça o início para trocar a máquina.");
        if (Processo.Recusa(maquina, c.Operacao, produto, fardos) is { } motivo) return Erro.Regra("maquina_nao_serve", $"{maquina.Nome} não faz esta etapa: {motivo}.");
        // A escolha de agora vale mais: uma anterior que não sirva mais é esquecida.
        var fixas = new Dictionary<Operacao, long>();
        foreach (var e in atuais.Skip(inicio).Where(e => e.MaquinaId is not null))
            foreach (var o in e.Escolhida.Separar())
                if (disponiveis.FirstOrDefault(m => m.Id == e.MaquinaId) is { } m && produto.Operacoes.Contains(o) && Processo.Recusa(m, o, produto, fardos) is null) fixas[o] = m.Id;
        fixas[c.Operacao] = maquina.Id;
        var etapas = Processo.Montar(produto, fardos, disponiveis, fixas);
        // Uma escolha antiga pode impedir a nova: a FFG, por exemplo, precisa ficar também com o entalhe.
        if (etapas.Any(e => e.Problema is not null)) etapas = Processo.Montar(produto, fardos, disponiveis, new Dictionary<Operacao, long> { [c.Operacao] = maquina.Id });
        await processos.GravarAsync(c.PedidoId, c.CaixaId, atuais is [var a, ..] ? a.Rodada : 1, inicio, etapas, ct);
        return Nada.Valor;
    }

    /// <param name="gravadas">Nulo ou vazio monta uma prévia.</param>
    /// <param name="naFila">O pedido espera estes fardos: dá para iniciar etapas e trocar máquinas.</param>
    public static ProcessoProduto Descrever(CaixaDto caixa, int fardos, IReadOnlyList<MaquinaProducao> todas, IReadOnlyCollection<EtapaGravada>? gravadas, bool naFila)
    {
        var (produto, disponiveis) = (Produto(caixa), Ativas(todas));
        // Sem nada a produzir, um fardo basta para conferir as máquinas; o tempo não é mostrado.
        var quantidade = Math.Max(fardos, 1);
        var atuais = Atuais(gravadas ?? []);
        var (inicio, resto) = (Fixas(atuais), Resto(produto, atuais.Take(Fixas(atuais))));
        var etapas = atuais.Count > 0
            ? [.. atuais.Select(g => g.Registro is not null ? Registrada(g) : (todas.FirstOrDefault(m => m.Id == g.MaquinaId) is { } m
                ? Processo.Avaliar(m, g.Operacoes, produto, quantidade) : Processo.SemEtapa(produto, quantidade, g.Operacoes, disponiveis)) with { Escolhida = g.Escolhida })]
            : Processo.Montar(produto, quantidade, disponiveis);
        return new(caixa.Id, caixa.Codigo, caixa.Descricao, fardos, fardos * caixa.CaixasPorFardo, atuais is [var x0, ..] ? x0.Rodada : 1, produto.ChapaComprimento is null, [.. etapas.Select((e, i) =>
        {
            var m = todas.FirstOrDefault(x => x.Id == e.MaquinaId);
            var registro = atuais.ElementAtOrDefault(i)?.Registro;
            OpcaoMaquina[] outras = naFila && i >= inicio ? [.. disponiveis.Where(x => x.Id != e.MaquinaId && Processo.Recusa(x, e.Operacoes.Separar().First(), resto, quantidade) is null).Select(x => new OpcaoMaquina(x.Id, x.Nome))] : [];
            return new EtapaDto(i + 1, e.Operacoes, e.MaquinaId, m?.Nome, m?.Tipo, semProducao(0, e.Quantidade), e.Unidade, semProducao(0, e.PreparoMinutos), semProducao(0, e.ProducaoMinutos), semProducao(0, e.Custo),
                e.ChapaComprada, e.Escolhida != Operacao.NENHUMA, e.Problema, outras, registro, Acoes(etapas, atuais, i, naFila));
            T semProducao<T>(T zero, T valor) => fardos == 0 && registro is null ? zero : valor;
        })]);

        // O que já começou mostra o que foi previsto na hora, mesmo que o cadastro tenha mudado.
        Etapa Registrada(EtapaGravada g)
        {
            var (q, unidade) = Processo.Quantidade(g.Operacoes, produto, g.Fardos!.Value);
            var m = todas.FirstOrDefault(x => x.Id == g.MaquinaId);
            return new(g.Operacoes, g.MaquinaId, q, unidade, g.PreparoMinutos!.Value, g.ProducaoMinutos!.Value, Math.Round((g.PreparoMinutos.Value + g.ProducaoMinutos.Value) / 60 * (m?.CustoHora ?? 0), 2), Escolhida: g.Escolhida, Problema: g.Aberta ? m?.Parada : null);
        }
    }

    /// <summary>Começa depois que a anterior começou, termina depois que ela terminou, e só se desfaz o que nada depois usou. Chapa comprada não conta.</summary>
    private static AcoesEtapa Acoes(IReadOnlyList<Etapa> etapas, IReadOnlyList<EtapaGravada> atuais, int i, bool naFila)
    {
        if (etapas[i].MaquinaId is null) return AcoesEtapa.NENHUMA;
        RegistroEtapa? Registro(int? j) => j is { } n ? atuais.ElementAtOrDefault(n)?.Registro : null;
        int? Vizinha(int passo) { var j = i + passo; while (j >= 0 && j < etapas.Count && etapas[j].ChapaComprada) j += passo; return j >= 0 && j < etapas.Count ? j : null; }
        var (antes, depois, esta) = (Vizinha(-1), Registro(Vizinha(1)), Registro(i));
        if (esta is null) return naFila && etapas[i].Problema is null && (antes is null || Registro(antes) is not null) ? AcoesEtapa.INICIAR : AcoesEtapa.NENHUMA;
        if (esta.Pausa is not null) return AcoesEtapa.RETOMAR | AcoesEtapa.DESFAZER;
        if (esta.ConcluidaEm is not null) return naFila && depois?.ConcluidaEm is null ? AcoesEtapa.DESFAZER : AcoesEtapa.NENHUMA;
        return AcoesEtapa.PAUSAR | (antes is null || Registro(antes)?.ConcluidaEm is not null ? AcoesEtapa.CONCLUIR : AcoesEtapa.NENHUMA) | (naFila && depois is null ? AcoesEtapa.DESFAZER : AcoesEtapa.NENHUMA);
    }
}

public sealed class ProcessosHandler(ProcessoServico servico, IProcessoRepository processos, IPedidoRepository pedidos, ICaixaRepository caixas, IFilaRepository fila, IUsuarioAtual usuario, IRelogio relogio) :
    IRequestHandler<ObterProcesso, Resultado<ProcessoPedido>>, IRequestHandler<SimularProcesso, Resultado<ProcessoProduto>>, IRequestHandler<ObterCargaDasMaquinas, Resultado<CargaDasMaquinas>>,
    IRequestHandler<TrocarMaquina, Resultado<Nada>>, IRequestHandler<RefazerProcesso, Resultado<Nada>>, IRequestHandler<RegistrarEtapa, Resultado<Nada>>, IRequestHandler<NovaPassada, Resultado<Nada>>
{
    public async Task<Resultado<ProcessoPedido>> Handle(ObterProcesso q, CancellationToken ct)
    {
        if (await pedidos.ObterAsync(q.PedidoId, ct) is not { } p) return Erro.NaoEncontrado("Pedido");
        var produtos = await ProdutosAsync(ct);
        var todas = await servico.MaquinasAsync(ct);
        var gravadas = (await processos.ListarAsync([p.Id], ct)).ToLookup(e => e.CaixaId);
        return new ProcessoPedido(p.Id, gravadas.Count > 0, [.. p.Itens.Select(i => ProcessoServico.Descrever(produtos[i.CaixaId], p.Status switch
        {
            StatusPedido.RASCUNHO => Math.Max(0, i.Fardos - i.Livre), StatusPedido.NA_FILA => i.Fardos - i.Reservado, _ => 0
        }, todas, [.. gravadas[i.CaixaId]], p.Status == StatusPedido.NA_FILA && i.Fardos > i.Reservado))]);
    }

    public async Task<Resultado<ProcessoProduto>> Handle(SimularProcesso q, CancellationToken ct) => await caixas.ObterAsync(q.CaixaId, ct) is { } c
        ? ProcessoServico.Descrever(c, q.Fardos, await servico.MaquinasAsync(ct), null, false) : Erro.NaoEncontrado("Produto");

    public async Task<Resultado<CargaDasMaquinas>> Handle(ObterCargaDasMaquinas q, CancellationToken ct)
    {
        var (naFila, produtos, todas) = (await fila.PedidosAsync(ct), await ProdutosAsync(ct), await servico.MaquinasAsync(ct));
        var faltas = (await fila.FaltasAsync(ct)).Where(f => f.Fardos > f.Reservado).ToLookup(f => f.PedidoId);
        var gravadas = (await processos.ListarAsync([.. naFila.Select(p => p.Id)], ct)).ToLookup(e => (e.PedidoId, e.CaixaId));
        var tarefas = new Dictionary<long, List<TarefaMaquina>>();
        var pendencias = new List<PendenciaProcesso>();
        var preparos = new Dictionary<(long Maquina, long Pedido, long Caixa, int Ordem), decimal>();
        // O que está em andamento vem primeiro, mesmo de um pedido que já saiu da fila: a máquina continua ocupada.
        var abertas = await processos.AbertasAsync(ct);
        var dasAbertas = (await processos.ListarAsync([.. abertas.Select(a => a.PedidoId).Distinct()], ct)).ToLookup(e => (e.PedidoId, e.CaixaId));
        var ocupadas = abertas.Where(a => !a.MaquinaLivre).Select(a => a.MaquinaId).ToHashSet();
        foreach (var a in abertas)
        {
            var falta = faltas[a.PedidoId].FirstOrDefault(f => f.CaixaId == a.CaixaId);
            var x = ProcessoServico.Descrever(produtos[a.CaixaId], falta is null ? 0 : falta.Fardos - falta.Reservado, todas, [.. dasAbertas[(a.PedidoId, a.CaixaId)]], falta is not null);
            var e = x.Etapas.Single(e => e.Ordem == a.Ordem);
            if (!tarefas.TryGetValue(a.MaquinaId, out var lista)) tarefas[a.MaquinaId] = lista = [];
            lista.Add(new(a.PedidoId, a.Cliente, a.EntregarAte, a.Urgente, x.CaixaId, x.Codigo, e.Operacoes, e.Ordem, e.Quantidade, e.Unidade, e.PreparoMinutos, e.ProducaoMinutos, e.Registro, e.Registro!.Ate(relogio.Agora.UtcDateTime), a.MaquinaLivre && ocupadas.Contains(a.MaquinaId) ? AcoesEtapa.NENHUMA : e.Acoes));
        }
        foreach (var p in naFila)
            foreach (var f in faltas[p.Id])
            {
                var x = ProcessoServico.Descrever(produtos[f.CaixaId], f.Fardos - f.Reservado, todas, [.. gravadas[(p.Id, f.CaixaId)]], true);
                foreach (var e in x.Etapas)
                {
                    if (e.Problema is not null) pendencias.Add(new(p.Id, p.Cliente, x.Codigo, e.Operacoes, e.Maquina is null ? e.Problema : $"{e.Maquina}: {e.Problema}"));
                    if (e.MaquinaId is not { } id || e.Problema is not null || e.Registro is not null) continue;
                    if (!tarefas.TryGetValue(id, out var lista)) tarefas[id] = lista = [];
                    var lugar = ProcessoServico.Atuais(gravadas[(p.Id, f.CaixaId)]).ElementAtOrDefault(e.Ordem - 1)?.Sequencia;
                    // O mesmo produto para vários pedidos sai em uma preparação só.
                    lista.Add(new(p.Id, p.Cliente, p.EntregarAte, p.Urgente, x.CaixaId, x.Codigo, e.Operacoes, e.Ordem, e.Quantidade, e.Unidade, lista.Any(t => t.CaixaId == x.CaixaId && t.Operacoes == e.Operacoes && t.Registro?.Pausa?.Motivo != MotivoPausa.OUTRO_PEDIDO) ? 0 : e.PreparoMinutos, e.ProducaoMinutos, null, 0, ocupadas.Contains(id) ? AcoesEtapa.NENHUMA : e.Acoes, lugar));
                    preparos[(id, p.Id, x.CaixaId, e.Ordem)] = e.PreparoMinutos;
                }
            }
        var sequencia = await processos.SequenciaEmAsync(ct);
        if (sequencia is not null) foreach (var (id, lista) in tarefas) tarefas[id] = EmSequencia(id, lista);
        var historico = (await processos.HistoricoAsync(30, ct)).ToDictionary(h => h.MaquinaId);
        var paradas = (await processos.ParadasAsync(30, ct)).ToLookup(p => p.MaquinaId);
        return new CargaDasMaquinas([.. todas.Where(m => m.Ativa || tarefas.ContainsKey(m.Id) || historico.ContainsKey(m.Id) || paradas.Contains(m.Id)).OrderBy(m => m.Tipo).ThenBy(m => m.Nome).Select(m => new CargaMaquina(m.Id, m.Nome, m.Tipo, m.Parada, tarefas.GetValueOrDefault(m.Id) ?? [], historico.GetValueOrDefault(m.Id), [.. paradas[m.Id].OrderByDescending(p => p.Minutos)]))], pendencias, sequencia);

        // Urgente que entrou depois da sequência vem na frente dela; o resto do que é novo, no fim.
        List<TarefaMaquina> EmSequencia(long maquina, List<TarefaMaquina> lista)
        {
            List<TarefaMaquina> ordem = [.. lista.OrderBy(t => t.Registro is not null ? 0 : t.Sequencia is not null ? 2 : t.Urgente ? 1 : 3).ThenBy(t => t.Sequencia ?? 0)];
            for (var i = 0; i < ordem.Count; i++)
                if (ordem[i].Registro is null)
                    ordem[i] = ordem[i] with { PreparoMinutos = i > 0 && ordem[i - 1].CaixaId == ordem[i].CaixaId && ordem[i - 1].Operacoes == ordem[i].Operacoes ? 0 : preparos[(maquina, ordem[i].PedidoId, ordem[i].CaixaId, ordem[i].Ordem)] };
            return ordem;
        }
    }

    public async Task<Resultado<Nada>> Handle(TrocarMaquina c, CancellationToken ct)
    {
        if (await NaFilaAsync(c.PedidoId, ct) is { Sucesso: false } recusa) return recusa;
        if ((await fila.FaltasAsync(ct)).FirstOrDefault(f => f.PedidoId == c.PedidoId && f.CaixaId == c.CaixaId) is not { } falta) return Erro.NaoEncontrado("Produto no pedido");
        return await servico.TrocarAsync(c, (await caixas.ObterAsync(c.CaixaId, ct))!, Math.Max(1, falta.Fardos - falta.Reservado), ct);
    }

    public async Task<Resultado<Nada>> Handle(RefazerProcesso c, CancellationToken ct)
    {
        if (await NaFilaAsync(c.PedidoId, ct) is { Sucesso: false } recusa) return recusa;
        var produtos = await ProdutosAsync(ct);
        var gravadas = (await processos.ListarAsync([c.PedidoId], ct)).ToLookup(e => e.CaixaId);
        foreach (var f in (await fila.FaltasAsync(ct)).Where(f => f.PedidoId == c.PedidoId))
            await servico.RefazerAsync(c.PedidoId, produtos[f.CaixaId], Math.Max(1, f.Fardos - f.Reservado), ProcessoServico.Atuais(gravadas[f.CaixaId]), ct);
        return Nada.Valor;
    }

    public async Task<Resultado<Nada>> Handle(RegistrarEtapa c, CancellationToken ct)
    {
        if (await pedidos.TravarAsync(c.PedidoId, ct) is not { } pedido) return Erro.NaoEncontrado("Pedido");
        if (await caixas.ObterAsync(c.CaixaId, ct) is not { } caixa) return Erro.NaoEncontrado("Produto");
        await processos.TravarMaquinaAsync(c.MaquinaId, ct);
        var falta = pedido.Status == StatusPedido.NA_FILA ? (await fila.FaltasAsync(ct)).Where(f => f.PedidoId == c.PedidoId && f.CaixaId == c.CaixaId).Sum(f => f.Fardos - f.Reservado) : 0;
        var atuais = await AtuaisAsync(c.PedidoId, c.CaixaId, ct);
        // Pedido que entrou na fila antes de existir o processo: grava o que a tela mostrava.
        if (atuais.Count == 0 && falta > 0)
        {
            await servico.RefazerAsync(c.PedidoId, caixa, falta, [], ct);
            atuais = await AtuaisAsync(c.PedidoId, c.CaixaId, ct);
        }
        var x = ProcessoServico.Descrever(caixa, falta, await servico.MaquinasAsync(ct), atuais, falta > 0);
        if (x.Etapas.FirstOrDefault(e => e.Ordem == c.Ordem) is not { } etapa || etapa.MaquinaId != c.MaquinaId) return Erro.Regra("processo_mudou", "O processo deste pedido mudou. Confira as etapas e registre de novo.");
        if (!etapa.Acoes.HasFlag(c.Acao)) return Erro.Regra("registro_invalido", Motivo(c.Acao, etapa, falta));
        var gravada = atuais.Single(e => e.Ordem == c.Ordem);
        var ocupa = c.Acao == AcoesEtapa.INICIAR || gravada.MaquinaLivre || (c.Acao == AcoesEtapa.DESFAZER && !gravada.Aberta);
        if (ocupa && (await processos.AbertasAsync(ct)).FirstOrDefault(a => a.MaquinaId == c.MaquinaId && !a.MaquinaLivre) is { } outra)
            return Erro.Regra("maquina_ocupada", $"{etapa.Maquina} está com o pedido {outra.PedidoId}, {outra.Cliente}{(outra.EmPausa ? ", em pausa" : "")}. Conclua essa etapa antes, ou pause com o motivo \"Outro pedido na frente\".");
        switch (c.Acao)
        {
            case AcoesEtapa.INICIAR: await processos.IniciarAsync(gravada, falta, etapa.PreparoMinutos, etapa.ProducaoMinutos, usuario.Id, ct); break;
            case AcoesEtapa.CONCLUIR: await processos.ConcluirAsync(gravada, usuario.Id, ct); break;
            case AcoesEtapa.PAUSAR: await processos.PausarAsync(gravada, c.Motivo!.Value, string.IsNullOrWhiteSpace(c.Observacao) ? null : c.Observacao.Trim(), usuario.Id, ct); break;
            case AcoesEtapa.RETOMAR: await processos.RetomarAsync(gravada, usuario.Id, ct); break;
            default: await processos.DesfazerAsync(gravada, ct); break;
        }
        return Nada.Valor;
    }

    private static string Motivo(AcoesEtapa acao, EtapaDto e, int falta) => acao switch
    {
        AcoesEtapa.INICIAR when e.Registro is not null => "Esta etapa já foi iniciada.",
        AcoesEtapa.INICIAR when falta == 0 => "Só dá para iniciar etapas do que ainda falta produzir, com o pedido na fila.",
        AcoesEtapa.INICIAR when e.Problema is { } p => $"A etapa não pode começar: {p}.",
        AcoesEtapa.INICIAR => "Inicie antes a etapa anterior.",
        AcoesEtapa.CONCLUIR or AcoesEtapa.PAUSAR or AcoesEtapa.RETOMAR when e.Registro is null => "Esta etapa ainda não começou.",
        AcoesEtapa.CONCLUIR or AcoesEtapa.PAUSAR or AcoesEtapa.RETOMAR when e.Registro.ConcluidaEm is not null => "Esta etapa já foi concluída.",
        AcoesEtapa.PAUSAR => "Esta etapa já está em pausa.",
        AcoesEtapa.RETOMAR => "Esta etapa não está em pausa.",
        AcoesEtapa.CONCLUIR when e.Registro.Pausa is not null => "A etapa está em pausa. Retome antes de concluir.",
        AcoesEtapa.CONCLUIR => "Conclua antes a etapa anterior.",
        _ when e.Registro is null => "Esta etapa não tem registro para desfazer.",
        _ when falta == 0 => "O registro não pode mais ser desfeito: os fardos já entraram no estoque ou o pedido saiu da fila.",
        _ => "Desfaça antes o registro da etapa seguinte."
    };

    public async Task<Resultado<Nada>> Handle(NovaPassada c, CancellationToken ct)
    {
        if (await NaFilaAsync(c.PedidoId, ct) is { Sucesso: false } recusa) return recusa;
        if (await caixas.ObterAsync(c.CaixaId, ct) is not { } caixa) return Erro.NaoEncontrado("Produto");
        var falta = (await fila.FaltasAsync(ct)).Where(f => f.PedidoId == c.PedidoId && f.CaixaId == c.CaixaId).Sum(f => f.Fardos - f.Reservado);
        var atuais = await AtuaisAsync(c.PedidoId, c.CaixaId, ct);
        if (falta == 0 || !ProcessoServico.Descrever(caixa, falta, await servico.MaquinasAsync(ct), atuais, true).Concluido) return Erro.Regra("passada_em_andamento", "Só dá para produzir de novo quando todas as etapas foram concluídas e ainda faltam fardos.");
        await servico.NovaPassadaAsync(c.PedidoId, caixa, falta, atuais[0].Rodada + 1, ct);
        return Nada.Valor;
    }

    private async Task<IReadOnlyList<EtapaGravada>> AtuaisAsync(long pedido, long caixa, CancellationToken ct) => ProcessoServico.Atuais((await processos.ListarAsync([pedido], ct)).Where(e => e.CaixaId == caixa));

    private async Task<Dictionary<long, CaixaDto>> ProdutosAsync(CancellationToken ct) => (await caixas.ListarAsync(null, true, ct)).ToDictionary(c => c.Id);

    private async Task<Resultado<Nada>> NaFilaAsync(long id, CancellationToken ct)
    {
        if (await pedidos.TravarAsync(id, ct) is not { } pedido) return Erro.NaoEncontrado("Pedido");
        return pedido.Status == StatusPedido.NA_FILA ? Nada.Valor : Erro.Regra("pedido_fora_da_fila", "O processo só pode ser mudado enquanto o pedido está na fila de produção.");
    }
}
