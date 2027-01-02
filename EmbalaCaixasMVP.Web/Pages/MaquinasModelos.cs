using EmbalaCaixasMVP.Application.Cadastros;
using EmbalaCaixasMVP.Application.Producao;
using EmbalaCaixasMVP.Domain.Comum;
using EmbalaCaixasMVP.Domain.Producao;
using EmbalaCaixasMVP.Web.Comum;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace EmbalaCaixasMVP.Web.Pages;

public sealed class MaquinasModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    [BindProperty(SupportsGet = true)] public bool Inativas { get; set; }
    public IReadOnlyList<MaquinaDto> Lista { get; private set; } = [];
    public async Task OnGetAsync(CancellationToken ct) => Lista = await Api.MaquinasAsync(Inativas, ct);
}

/// <summary>Medidas em centímetros.</summary>
public sealed class MaquinaForm
{
    public TipoMaquina Tipo { get; set; }
    public string Codigo { get; set; } = "";
    public string Nome { get; set; } = "";
    public long? LinhaId { get; set; }
    public string? Fabricante { get; set; }
    public string? Modelo { get; set; }
    public int? Ano { get; set; }
    /// <summary>Operações que só alguns modelos deste tipo fazem.</summary>
    public List<Operacao> Extras { get; set; } = [];
    public List<OndasAceitas> Ondas { get; set; } = [];
    public decimal? LarguraMin { get; set; }
    public decimal? LarguraMax { get; set; }
    public decimal? ComprimentoMin { get; set; }
    public decimal? ComprimentoMax { get; set; }
    public decimal Refile { get; set; }
    public int Cores { get; set; }
    public int? Velocidade { get; set; }
    public int Preparo { get; set; }
    public int? PreparoParcial { get; set; }
    public int Lavagem { get; set; }
    public decimal CustoHora { get; set; }
    public Dictionary<string, decimal?> Ficha { get; set; } = [];
    public SituacaoMaquina Situacao { get; set; }
    public string? Observacao { get; set; }
    public bool Ativo { get; set; } = true;

    public static MaquinaForm De(MaquinaDto m) => new()
    {
        Tipo = m.Tipo, Codigo = m.Codigo, Nome = m.Nome, LinhaId = m.LinhaId, Fabricante = m.Fabricante, Modelo = m.Modelo, Ano = m.Ano, Extras = [.. m.Operacoes.Separar()],
        Ondas = [.. OpcoesOndas.Where(o => m.Ondas.HasFlag(o))], LarguraMin = m.LarguraMin / 10m, LarguraMax = m.LarguraMax / 10m, ComprimentoMin = m.ComprimentoMin / 10m, ComprimentoMax = m.ComprimentoMax / 10m,
        Refile = m.Refile / 10m, Cores = m.Cores, Velocidade = m.Velocidade, Preparo = m.PreparoMinutos, PreparoParcial = m.PreparoParcial, Lavagem = m.LavagemMinutos, CustoHora = m.CustoHora, Ficha = m.Ficha.ToDictionary(f => f.Key, f => (decimal?)f.Value),
        Situacao = m.Situacao, Observacao = m.Observacao, Ativo = m.Ativo
    };

    public static readonly OndasAceitas[] OpcoesOndas = [OndasAceitas.E, OndasAceitas.B, OndasAceitas.C, OndasAceitas.BC];

    public MaquinaDto Dto()
    {
        var info = CatalogoMaquinas.De(Tipo);
        return new()
        {
            Tipo = Tipo, Codigo = Codigo ?? "", Nome = Nome ?? "", LinhaId = info.Conjunto ? LinhaId : null, Fabricante = Fabricante, Modelo = Modelo, Ano = Ano,
            Operacoes = info.Padrao | (Extras.Aggregate(Operacao.NENHUMA, (a, b) => a | b) & info.Opcionais), Ondas = info.UsaOndas ? Ondas.Aggregate(OndasAceitas.NENHUMA, (a, b) => a | b) : OndasAceitas.TODAS,
            LarguraMin = Mm(LarguraMin), LarguraMax = Mm(LarguraMax), ComprimentoMin = Mm(ComprimentoMin), ComprimentoMax = Mm(ComprimentoMax), Refile = Medida.Mm(Refile), Cores = Cores, Velocidade = Velocidade, PreparoMinutos = Preparo, PreparoParcial = PreparoParcial, LavagemMinutos = Lavagem,
            CustoHora = CustoHora, Ficha = Ficha.Where(f => f.Value is not null).ToDictionary(f => f.Key, f => f.Value!.Value), Situacao = Situacao, Observacao = Observacao, Ativo = Ativo
        };
    }

    private static int? Mm(decimal? cm) => cm is > 0 ? Medida.Mm(cm.Value) : null;
}

public sealed class MaquinaEditarModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    [BindProperty] public MaquinaForm Maquina { get; set; } = new();
    public long? Id { get; private set; }
    /// <summary>Nulo enquanto o tipo não foi escolhido.</summary>
    public InfoMaquina? Info { get; private set; }
    public List<SelectListItem> Linhas { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync(long? id, TipoMaquina? tipo, CancellationToken ct)
    {
        Id = id;
        if (id is { } n)
        {
            if (await OuNulo(Api.MaquinaAsync(n, ct)) is not { } m) return NotFound();
            Maquina = MaquinaForm.De(m);
        }
        else if (tipo is { } t && Enum.IsDefined(t)) Maquina = new() { Tipo = t, Ondas = [.. MaquinaForm.OpcoesOndas], Nome = CatalogoMaquinas.De(t).Conjunto ? CatalogoMaquinas.De(t).Nome : "" };
        else return Page();
        await PrepararAsync(ct);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(long? id, CancellationToken ct)
    {
        Id = id;
        if (!Enum.IsDefined(Maquina.Tipo)) return BadRequest();
        if (ModelState.IsValid && Aceitar(await Tentar(id is { } n ? Api.AlterarMaquinaAsync(n, Maquina.Dto(), ct) : Api.CriarMaquinaAsync(Maquina.Dto(), ct))))
        {
            Avisar("Máquina salva.");
            return Redirect("/Maquinas");
        }
        await PrepararAsync(ct);
        return Page();
    }

    private async Task PrepararAsync(CancellationToken ct)
    {
        Info = CatalogoMaquinas.De(Maquina.Tipo);
        foreach (var c in Info.Ficha) Maquina.Ficha.TryAdd(c.Chave, null);
        if (Info.Conjunto) Linhas = Opcoes((await Api.MaquinasAsync(true, ct)).Where(m => m.Tipo == TipoMaquina.ONDULADEIRA && (m.Ativo || m.Id == Maquina.LinhaId)), m => m.Id, m => m.Nome);
    }
}

public sealed class CargaDasMaquinasModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    public CargaDasMaquinas Carga { get; private set; } = null!;
    public async Task OnGetAsync(CancellationToken ct) => Carga = await Api.CargaDasMaquinasAsync(ct);
    public async Task<IActionResult> OnPostEtapaAsync(long pedido, long caixa, int ordem, long maquina, AcoesEtapa acao, MotivoPausa? motivo, string? observacao, CancellationToken ct) =>
        Concluir(await Tentar(Api.RegistrarEtapaAsync(pedido, new(pedido, caixa, ordem, maquina, acao, motivo, observacao), ct)), RegistroVisivel.Mensagem(acao), $"/Producao/Maquinas#m{maquina}");
}

/// <param name="Pedido">Preenchido quando o processo é de um pedido.</param>
/// <param name="NaFila">O pedido espera a produção.</param>
public sealed record ProcessoVisivel(ProcessoProduto Produto, long? Pedido, bool NaFila = false, bool ComTitulo = true);

/// <summary>Os botões de uma etapa: iniciar, pausar, retomar, concluir e desfazer.</summary>
/// <param name="Destino">Página que recebe o registro.</param>
public sealed record RegistroVisivel(string Destino, long Pedido, long Caixa, string Codigo, int Ordem, long Maquina, AcoesEtapa Acoes, RegistroEtapa? Registro)
{
    /// <summary>O que o botão de desfazer apaga.</summary>
    public string Ultimo => Registro switch { { ConcluidaEm: not null } => "fim", { Pausa: not null } => "pausa", _ => "início" };
    public static string Mensagem(AcoesEtapa acao) => acao switch { AcoesEtapa.INICIAR => "Etapa iniciada.", AcoesEtapa.CONCLUIR => "Etapa concluída.", AcoesEtapa.PAUSAR => "Etapa em pausa.", AcoesEtapa.RETOMAR => "Etapa retomada.", _ => "Registro desfeito." };
}

/// <summary>Horas do relógio da fábrica, em minutos.</summary>
public sealed class HorariosForm
{
    public DateTime? Inicio { get; set; }
    public DateTime? Fim { get; set; }
    public List<PausaForm> Pausas { get; set; } = [];
    public string? Motivo { get; set; }

    public sealed class PausaForm
    {
        public long Id { get; set; }
        public DateTime? Inicio { get; set; }
        public DateTime? Volta { get; set; }
    }

    public static HorariosForm De(RegistroEtapa r) => new() { Inicio = r.IniciadaEm.Local(), Fim = r.ConcluidaEm?.Local(), Pausas = [.. r.Pausas.Select(p => new PausaForm { Id = p.Id, Inicio = p.IniciadaEm.Local(), Volta = p.EncerradaEm?.Local() })] };
}

public sealed class HorariosModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    [BindProperty] public HorariosForm Horas { get; set; } = new();
    /// <summary>Veio da tela Por máquina, e volta para ela.</summary>
    [BindProperty(SupportsGet = true)] public bool PorMaquina { get; set; }
    public HorariosEtapa Etapa { get; private set; } = null!;
    public string Volta => PorMaquina ? $"/Producao/Maquinas#m{Etapa.MaquinaId}" : $"/Pedidos/{Etapa.PedidoId}#processo";

    public async Task<IActionResult> OnGetAsync(long pedido, long caixa, int ordem, CancellationToken ct)
    {
        if (await OuNulo(Api.HorariosAsync(pedido, caixa, ordem, ct)) is not { } e) return NotFound();
        Etapa = e;
        Horas = HorariosForm.De(e.Registro);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(long pedido, long caixa, int ordem, CancellationToken ct)
    {
        if (await OuNulo(Api.HorariosAsync(pedido, caixa, ordem, ct)) is not { } e) return NotFound();
        Etapa = e;
        if (ModelState.IsValid && Aceitar(await Tentar(Api.CorrigirHorariosAsync(pedido, new(pedido, caixa, ordem, Horas.Inicio ?? default, Horas.Fim, [.. Horas.Pausas.Select(p => new HorasPausa(p.Id, p.Inicio ?? default, p.Volta))], Horas.Motivo ?? ""), ct))))
        {
            Avisar("Horários corrigidos. Os anteriores ficaram guardados.");
            return LocalRedirect(Volta);
        }
        // Se a etapa mudou no meio, as pausas enviadas não são mais as da tela.
        if (!Horas.Pausas.Select(p => p.Id).SequenceEqual(e.Registro.Pausas.Select(p => p.Id))) Horas.Pausas = HorariosForm.De(e.Registro).Pausas;
        return Page();
    }
}
