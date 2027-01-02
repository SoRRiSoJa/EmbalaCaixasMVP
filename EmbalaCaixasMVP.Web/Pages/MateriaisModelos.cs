using EmbalaCaixasMVP.Application.Cadastros;
using EmbalaCaixasMVP.Application.Estoque;
using EmbalaCaixasMVP.Application.Producao;
using EmbalaCaixasMVP.Domain.Comum;
using EmbalaCaixasMVP.Web.Comum;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace EmbalaCaixasMVP.Web.Pages;

// ---------------------------------------------------------------- etiquetas
public enum FormatoEtiqueta { ROLO, FOLHA }

/// <param name="Titulo">A linha maior: é o que se lê de longe.</param>
public sealed record Etiqueta(string Titulo, string Descricao, string Numero, IReadOnlyList<(string Nome, string Valor)> Dados, string Volta);

public sealed class EtiquetasModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    public const int Maximo = 500;
    [BindProperty(SupportsGet = true)] public TipoEtiqueta Tipo { get; set; }
    [BindProperty(SupportsGet = true)] public long Id { get; set; }
    [BindProperty(SupportsGet = true)] public int? Quantidade { get; set; }
    [BindProperty(SupportsGet = true)] public FormatoEtiqueta Formato { get; set; }
    public Etiqueta Etiqueta { get; private set; } = null!;
    public string Empresa { get; private set; } = "";
    public string Codigo => CodigoEtiqueta.De(Tipo, Id);
    /// <summary>O que o QR Code abre.</summary>
    public string Endereco { get; private set; } = "";
    /// <summary>O endereço só funciona neste computador.</summary>
    public bool SoAqui { get; private set; }
    public int Copias { get; private set; }

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid || !Enum.IsDefined(Tipo) || !Enum.IsDefined(Formato)) return NotFound();
        var (etiqueta, copias) = await MontarAsync(ct);
        if (etiqueta is null) return NotFound();
        var p = await Api.ParametrosAsync(ct);
        (Etiqueta, Empresa, Copias) = (etiqueta, p.Empresa, Math.Clamp(Quantidade ?? copias, 1, Maximo));
        var raiz = p.EnderecoSistema?.TrimEnd('/') ?? $"{Request.Scheme}://{Request.Host}";
        Endereco = $"{raiz}/e/{Codigo}";
        SoAqui = Uri.TryCreate(raiz, UriKind.Absolute, out var u) && u.IsLoopback;
        return Page();
    }

    private async Task<(Etiqueta? Etiqueta, int Copias)> MontarAsync(CancellationToken ct)
    {
        switch (Tipo)
        {
            case TipoEtiqueta.LOTE:
                if (await OuNulo(Api.LoteAsync(Id, ct)) is not { Lote: var l } || await OuNulo(Api.CaixaAsync(l.CaixaId, ct)) is not { } c) return default;
                // Uma por fardo que está no galpão.
                return (new(l.Codigo, l.Descricao, $"Lote {l.Numero}", [("Fabricado em", l.FabricadoEm.Dia()), ("Peças no fardo", c.CaixasPorFardo.Qtd()), ("Peso do fardo", c.FardoPeso.Kg())], $"/Estoque/Lote/{Id}"), l.Saldo);
            case TipoEtiqueta.BOBINA:
                if (await OuNulo(Api.BobinaAsync(Id, ct)) is not { Bobina: var b } || await OuNulo(Api.PapelAsync(b.PapelId, ct)) is not { } papel) return default;
                return (new(b.Papel, b.Descricao, $"Bobina {b.Codigo}", [("Chegou em", b.RecebidaEm.Dia()), ("Largura", $"{papel.Largura.Cm()} cm"), ("Peso na chegada", b.PesoKg.Quilos())], $"/Estoque/Papel/Bobina/{Id}"), 1);
            case TipoEtiqueta.FERRAMENTA:
                if (await OuNulo(Api.FerramentaAsync(Id, ct)) is not { } f) return default;
                return (new(f.Codigo, f.Descricao, f.Tipo.Rotulo(), [("Guardar em", f.Endereco ?? "–"), ("Produtos", f.Codigos.Count == 0 ? "–" : string.Join(", ", f.Codigos.Take(3)) + (f.Codigos.Count > 3 ? $" e mais {f.Codigos.Count - 3}" : ""))], $"/Producao/Ferramentas/{Id}"), 1);
            case TipoEtiqueta.TINTA:
                if (await OuNulo(Api.TintaAsync(Id, ct)) is not { Tinta: var t }) return default;
                return (new(t.Codigo, t.Nome, "Tinta", [("Guardar em", t.Endereco ?? "–"), ("Tom", $"{t.Tom} de 9")], $"/Estoque/Tintas/{Id}"), 1);
            default:
                if (await OuNulo(Api.CaixaAsync(Id, ct)) is not { } x) return default;
                return (new(x.Codigo, x.Descricao, "Produto", [("Medidas internas", $"{x.Comprimento.Cm()} × {x.Largura.Cm()} × {x.Altura.Cm()} cm"), ("Peças no fardo", x.CaixasPorFardo.Qtd())], $"/Estoque/Lotes?caixa={Id}"), 1);
        }
    }
}

public sealed class LerModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    public string? Codigo { get; private set; }
    public IReadOnlyList<ItemEtiquetado> Achados { get; private set; } = [];

    /// <summary>Atende a tela de leitura e o endereço do QR Code.</summary>
    public async Task<IActionResult> OnGetAsync(string? codigo, CancellationToken ct)
    {
        Codigo = codigo?.Trim();
        if (string.IsNullOrEmpty(Codigo)) return Page();
        var r = await Tentar(Api.LerEtiquetaAsync(Codigo, ct));
        if (!Aceitar(r)) return Page();
        Achados = r.Valor!;
        return Achados.Count == 1 ? LocalRedirect(Abrir(Achados[0])) : Page();
    }

    public static string Abrir(ItemEtiquetado i) => i.Tipo switch
    {
        TipoEtiqueta.LOTE => $"/Estoque/Lote/{i.Id}", TipoEtiqueta.BOBINA => $"/Estoque/Papel/Bobina/{i.Id}", TipoEtiqueta.FERRAMENTA => $"/Producao/Ferramentas/{i.Id}", TipoEtiqueta.TINTA => $"/Estoque/Tintas/{i.Id}", _ => $"/Estoque/Lotes?caixa={i.Id}"
    };
}

// ---------------------------------------------------------------- composição da chapa
public sealed class ComposicoesModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    [BindProperty(SupportsGet = true)] public bool Inativas { get; set; }
    public IReadOnlyList<ComposicaoDto> Lista { get; private set; } = [];
    public async Task OnGetAsync(CancellationToken ct) => Lista = await Api.ComposicoesAsync(Inativas, ct);
}

public sealed class ComposicaoForm
{
    public string Codigo { get; set; } = "";
    public string Descricao { get; set; } = "";
    public TipoOnda Onda { get; set; } = TipoOnda.B;
    /// <summary>De fora para dentro. Os dois últimos só na parede dupla.</summary>
    public long?[] Papeis { get; set; } = new long?[5];
    public bool Ativo { get; set; } = true;
}

public sealed class ComposicaoEditarModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    public static readonly string[] Camadas = ["Capa de fora", "Miolo", "Capa do outro lado (na parede dupla, a do meio)", "Segundo miolo", "Capa de dentro"];
    [BindProperty] public ComposicaoForm Chapa { get; set; } = new();
    public long? Id { get; private set; }
    public ComposicaoDto? Salva { get; private set; }
    public List<SelectListItem> Capas { get; private set; } = [];
    public List<SelectListItem> Miolos { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync(long? id, CancellationToken ct)
    {
        if (!await PrepararAsync(id, ct)) return NotFound();
        if (Salva is { } c) Chapa = new() { Codigo = c.Codigo, Descricao = c.Descricao, Onda = c.Onda, Papeis = [.. Enumerable.Range(0, 5).Select(i => i < c.Papeis.Count ? c.Papeis[i] : (long?)null)], Ativo = c.Ativo };
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(long? id, CancellationToken ct)
    {
        if (!await PrepararAsync(id, ct)) return NotFound();
        if (Chapa.Papeis.Length != 5) Chapa.Papeis = [.. Chapa.Papeis.Concat(new long?[5]).Take(5)];
        if (!ModelState.IsValid) return Page();
        var dto = new ComposicaoDto { Codigo = Chapa.Codigo ?? "", Descricao = Chapa.Descricao ?? "", Onda = Chapa.Onda, Papeis = [.. Chapa.Papeis.Where(p => p is not null).Select(p => p!.Value)], Ativo = Chapa.Ativo };
        // Uma camada vazia no meio mudaria as outras de lugar sem aviso.
        if (Chapa.Papeis.SkipWhile(p => p is not null).Any(p => p is not null)) { ModelState.AddModelError("", "Há uma camada sem papel antes de outra escolhida."); return Page(); }
        if (!Aceitar(await Tentar(id is { } n ? Api.AlterarComposicaoAsync(n, dto, ct) : Api.CriarComposicaoAsync(dto, ct)))) return Page();
        Avisar("Composição salva.");
        return Redirect("/Estoque/Papel/Composicoes");
    }

    private async Task<bool> PrepararAsync(long? id, CancellationToken ct)
    {
        Id = id;
        if (id is { } n && (Salva = await OuNulo(Api.ComposicaoAsync(n, ct))) is null) return false;
        var papeis = (await Api.PapeisAsync(null, true, ct)).Where(p => p.Ativo || Salva?.Papeis.Contains(p.Id) == true).ToList();
        List<SelectListItem> De(UsoPapel uso) => Opcoes(papeis.Where(p => p.Uso == uso), p => p.Id, p => $"{p.Codigo}, {p.Gramatura} g/m², {p.Largura.Cm()} cm");
        (Capas, Miolos) = (De(UsoPapel.CAPA), De(UsoPapel.MIOLO));
        return true;
    }
}

// ---------------------------------------------------------------- tintas
public sealed class TintasModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    [BindProperty(SupportsGet = true)] public bool Inativas { get; set; }
    public IReadOnlyList<TintaDto> Lista { get; private set; } = [];
    public async Task OnGetAsync(CancellationToken ct) => Lista = await Api.TintasAsync(Inativas, ct);
}

/// <summary>Mínimo em quilos.</summary>
public sealed class TintaForm
{
    public string Codigo { get; set; } = "";
    public string Nome { get; set; } = "";
    public int Tom { get; set; } = 5;
    public decimal? Gasto { get; set; }
    public decimal Minimo { get; set; }
    public string? Endereco { get; set; }
    public bool Ativo { get; set; } = true;
    public TintaDto Dto() => new() { Codigo = Codigo ?? "", Nome = Nome ?? "", Tom = Tom, GastoGM2 = Gasto, EstoqueMinimoG = Medida.Gramas(Minimo), Endereco = Endereco, Ativo = Ativo };
}

public sealed class TintaEditarModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    public static readonly string[] Tons = ["1, branca", "2, amarela clara", "3, amarela", "4, laranja", "5, vermelha", "6, verde", "7, azul", "8, marrom ou roxa", "9, preta"];
    [BindProperty] public TintaForm Tinta { get; set; } = new();
    public long? Id { get; private set; }
    public static List<SelectListItem> OpcoesTom => [.. Tons.Select((t, i) => new SelectListItem(t, $"{i + 1}"))];

    public async Task<IActionResult> OnGetAsync(long? id, CancellationToken ct)
    {
        Id = id;
        if (id is not { } n) return Page();
        if (await OuNulo(Api.TintaAsync(n, ct)) is not { Tinta: var t }) return NotFound();
        Tinta = new() { Codigo = t.Codigo, Nome = t.Nome, Tom = t.Tom, Gasto = t.GastoGM2, Minimo = t.EstoqueMinimoG / 1000m, Endereco = t.Endereco, Ativo = t.Ativo };
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(long? id, CancellationToken ct)
    {
        Id = id;
        if (!ModelState.IsValid) return Page();
        if (!Aceitar(await Tentar(id is { } n ? Api.AlterarTintaAsync(n, Tinta.Dto(), ct) : Api.CriarTintaAsync(Tinta.Dto(), ct)))) return Page();
        Avisar("Tinta salva.");
        return Redirect("/Estoque/Tintas");
    }
}

public sealed class TintaVerModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    public TintaDetalhe Detalhe { get; private set; } = null!;

    public async Task<IActionResult> OnGetAsync(long id, CancellationToken ct)
    {
        if (await OuNulo(Api.TintaAsync(id, ct)) is not { } d) return NotFound();
        Detalhe = d;
        return Page();
    }

    /// <summary>Campo vazio ou que não é número não pode virar zero: zero é que a tinta acabou.</summary>
    public async Task<IActionResult> OnPostMovimentarAsync(long id, TipoMovimentoPapel tipo, decimal? kg, long? pedido, string? motivo, CancellationToken ct)
    {
        if (!ModelState.IsValid || kg is not >= 0) return Concluir(Resultado<Nada>.Falhar(Erro.Regra("peso", "Informe o peso em quilos, como 12,5.")), "", $"/Estoque/Tintas/{id}");
        return Concluir(await Tentar(Api.MovimentarTintaAsync(id, new(id, tipo, Medida.Gramas(kg.Value), pedido, motivo), ct)), tipo switch { TipoMovimentoPapel.ENTRADA => "Chegada registrada.", TipoMovimentoPapel.CONSUMO => "Uso registrado.", _ => "Saldo ajustado." }, $"/Estoque/Tintas/{id}");
    }
}

// ---------------------------------------------------------------- facas e clichês
public sealed class FerramentasModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    [BindProperty(SupportsGet = true)] public string? Busca { get; set; }
    [BindProperty(SupportsGet = true)] public bool Inativas { get; set; }
    public IReadOnlyList<FerramentaDto> Lista { get; private set; } = [];
    public async Task OnGetAsync(CancellationToken ct) => Lista = await Api.FerramentasAsync(Busca, Inativas, ct);
}

public sealed class FerramentaVerModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    public FerramentaDto Ferramenta { get; private set; } = null!;

    public async Task<IActionResult> OnGetAsync(long id, CancellationToken ct)
    {
        if (await OuNulo(Api.FerramentaAsync(id, ct)) is not { } f) return NotFound();
        Ferramenta = f;
        return Page();
    }

    private static string Aqui(long id) => $"/Producao/Ferramentas/{id}";
    public async Task<IActionResult> OnPostSituacaoAsync(long id, SituacaoFerramenta situacao, CancellationToken ct) =>
        Concluir(await Tentar(Api.MudarSituacaoFerramentaAsync(id, new(id, situacao), ct)), situacao == SituacaoFerramenta.MANUTENCAO ? "Em manutenção. Os produtos dela saem da sequência sugerida." : "Disponível de novo.", Aqui(id));
    public async Task<IActionResult> OnPostRevisarAsync(long id, CancellationToken ct) => Concluir(await Tentar(Api.RevisarFerramentaAsync(id, ct)), "Revisão registrada. A contagem de batidas recomeçou.", Aqui(id));
}

public sealed class FerramentaForm
{
    public string Codigo { get; set; } = "";
    public string Descricao { get; set; } = "";
    public TipoFerramenta Tipo { get; set; }
    public string? Endereco { get; set; }
    public SituacaoFerramenta Situacao { get; set; }
    public int? Vida { get; set; }
    public int Antes { get; set; }
    public string? Observacao { get; set; }
    public bool Ativo { get; set; } = true;
    public List<long> Produtos { get; set; } = [];
    public FerramentaDto Dto() => new() { Codigo = Codigo ?? "", Descricao = Descricao ?? "", Tipo = Tipo, Endereco = Endereco, Situacao = Situacao, VidaBatidas = Vida, BatidasAntes = Antes, Observacao = Observacao, Ativo = Ativo, Produtos = Produtos };
}

public sealed class FerramentaEditarModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    [BindProperty] public FerramentaForm Ferramenta { get; set; } = new();
    public long? Id { get; private set; }
    public IReadOnlyList<CaixaDto> Facas { get; private set; } = [];
    public IReadOnlyList<CaixaDto> Impressos { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync(long? id, CancellationToken ct)
    {
        Id = id;
        if (id is { } n)
        {
            if (await OuNulo(Api.FerramentaAsync(n, ct)) is not { } f) return NotFound();
            Ferramenta = new() { Codigo = f.Codigo, Descricao = f.Descricao, Tipo = f.Tipo, Endereco = f.Endereco, Situacao = f.Situacao, Vida = f.VidaBatidas, Antes = f.BatidasAntes, Observacao = f.Observacao, Ativo = f.Ativo, Produtos = [.. f.Produtos] };
        }
        await PrepararAsync(ct);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(long? id, CancellationToken ct)
    {
        Id = id;
        if (ModelState.IsValid && Aceitar(await Tentar(id is { } n ? Api.AlterarFerramentaAsync(n, Ferramenta.Dto(), ct) : Api.CriarFerramentaAsync(Ferramenta.Dto(), ct))))
        {
            Avisar("Ferramenta salva.");
            return Redirect("/Producao/Ferramentas");
        }
        await PrepararAsync(ct);
        return Page();
    }

    private async Task PrepararAsync(CancellationToken ct)
    {
        var produtos = (await Api.CaixasAsync(null, true, ct)).Where(c => c.Ativo || Ferramenta.Produtos.Contains(c.Id)).ToList();
        (Facas, Impressos) = ([.. produtos.Where(c => c.Modelo == ModeloCaixa.CORTE_VINCO)], [.. produtos.Where(c => c.CoresImpressao > 0)]);
    }
}

// ---------------------------------------------------------------- aparas
public sealed class AparaForm
{
    public DateOnly Data { get; set; } = Formatos.Hoje;
    public int? Kg { get; set; }
    /// <summary>Vazio é retirada para a reciclagem.</summary>
    public OrigemApara? Origem { get; set; }
    public long? MaquinaId { get; set; }
    public long? PedidoId { get; set; }
    public string? Observacao { get; set; }
}

public sealed class AparasModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    [BindProperty(SupportsGet = true)] public int Dias { get; set; } = 30;
    [BindProperty(SupportsGet = true)] public int Pagina { get; set; } = 1;
    [BindProperty] public AparaForm Apara { get; set; } = new();
    public PainelAparas Painel { get; private set; } = null!;
    public List<SelectListItem> Maquinas { get; private set; } = [];
    public static List<SelectListItem> Periodos => [new("7 dias", "7"), new("30 dias", "30"), new("90 dias", "90"), new("Um ano", "365")];

    public async Task OnGetAsync(CancellationToken ct)
    {
        Painel = await Api.AparasAsync(Math.Clamp(Dias, 1, 366), Pagina, 30, ct);
        Maquinas = Opcoes((await Api.MaquinasAsync(false, ct)).Where(m => m.LinhaId is null), m => m.Id, m => m.Nome);
    }

    public Task<IActionResult> OnPostAsync(CancellationToken ct) => RegistrarAsync(new(TipoApara.GERADA, Apara.Data, Apara.Kg ?? 0, Apara.Origem, Apara.MaquinaId, Apara.PedidoId, Apara.Observacao), "Aparas registradas.", ct);
    public Task<IActionResult> OnPostRetirarAsync(CancellationToken ct) => RegistrarAsync(new(TipoApara.RETIRADA, Apara.Data, Apara.Kg ?? 0, null, null, null, Apara.Observacao), "Retirada registrada.", ct);

    private async Task<IActionResult> RegistrarAsync(RegistrarApara comando, string aviso, CancellationToken ct)
    {
        if (ModelState.IsValid && Aceitar(await Tentar(Api.RegistrarAparaAsync(comando, ct)))) { Avisar(aviso); return Redirect("/Producao/Aparas"); }
        await OnGetAsync(ct);
        return Page();
    }

    public async Task<IActionResult> OnPostExcluirAsync(long id, CancellationToken ct) => Concluir(await Tentar(Api.ExcluirAparaAsync(id, ct)), "Registro apagado.", "/Producao/Aparas");
}

// ---------------------------------------------------------------- previsão e sequência
/// <summary>Papel, em quilos, ou tinta, em gramas.</summary>
public sealed record QuadroMaterial(string Titulo, IReadOnlyList<MaterialDaFila> Itens, bool Papel)
{
    public string Qtd(int n) => Papel ? n.Quilos() : n.Kg();
    public string Link(long id) => Papel ? $"/Estoque/Papel/Bobinas?papel={id}" : $"/Estoque/Tintas/{id}";
}

public sealed class MateriaisModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    public MateriaisDaFila Materiais { get; private set; } = null!;
    public QuadroMaterial[] Quadros => [new("Papel", Materiais.Papeis, true), new("Tinta", Materiais.Tintas, false)];
    public async Task OnGetAsync(CancellationToken ct) => Materiais = await Api.MateriaisDaFilaAsync(ct);
}

public sealed class ProgramacaoModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    public ProgramacaoDto Plano { get; private set; } = null!;
    public async Task OnGetAsync(CancellationToken ct) => Plano = await Api.ProgramacaoAsync(ct);
    public async Task<IActionResult> OnPostAdotarAsync(CancellationToken ct) => Concluir(await Tentar(Api.AdotarSequenciaAsync(ct)), "Sequência adotada. A tela Por máquina já segue esta ordem.", "/Producao/Maquinas");
    public async Task<IActionResult> OnPostVoltarAsync(CancellationToken ct) => Concluir(await Tentar(Api.VoltarParaFilaAsync(ct)), "As máquinas voltaram a seguir a ordem da fila.", "/Producao/Maquinas");
}
