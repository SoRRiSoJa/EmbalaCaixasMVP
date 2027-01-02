using EmbalaCaixasMVP.Application.Comum;
using EmbalaCaixasMVP.Application.Estoque;
using EmbalaCaixasMVP.Domain.Comum;
using EmbalaCaixasMVP.Web.Comum;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace EmbalaCaixasMVP.Web.Pages;

/// <summary>Endereço e bloqueio, iguais no lote e na bobina.</summary>
public sealed record CuidadoEstoque(string? Endereco, string? Bloqueio, bool TemSaldo, bool Administra);

// ---------------------------------------------------------------- lote
public sealed class LoteModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    public LoteDetalhe Detalhe { get; private set; } = null!;

    public async Task<IActionResult> OnGetAsync(long id, CancellationToken ct)
    {
        if (await OuNulo(Api.LoteAsync(id, ct)) is not { } d) return NotFound();
        Detalhe = d;
        return Page();
    }

    private static string Aqui(long id) => $"/Estoque/Lote/{id}";
    public async Task<IActionResult> OnPostAjustarAsync(long id, int? saldo, string? motivo, CancellationToken ct) => Concluir(await Tentar(Api.AjustarLoteAsync(id, new(id, saldo ?? -1, motivo ?? ""), ct)), "Saldo do lote ajustado.", Aqui(id));
    public async Task<IActionResult> OnPostEnderecarAsync(long id, string? endereco, CancellationToken ct) => Concluir(await Tentar(Api.EnderecarLoteAsync(id, new(id, endereco), ct)), "Endereço salvo.", Aqui(id));
    public async Task<IActionResult> OnPostBloquearAsync(long id, string? motivo, CancellationToken ct) => Concluir(await Tentar(Api.BloquearLoteAsync(id, new(id, motivo ?? ""), ct)), "Lote bloqueado.", Aqui(id));
    public async Task<IActionResult> OnPostLiberarAsync(long id, string? decisao, CancellationToken ct) => Concluir(await Tentar(Api.LiberarLoteAsync(id, new(id, decisao ?? ""), ct)), "Lote liberado.", Aqui(id));
}

// ---------------------------------------------------------------- papel
public sealed class PapeisModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    [BindProperty(SupportsGet = true)] public string? Busca { get; set; }
    [BindProperty(SupportsGet = true)] public bool Inativos { get; set; }
    public IReadOnlyList<PapelDto> Lista { get; private set; } = [];
    public async Task OnGetAsync(CancellationToken ct) => Lista = await Api.PapeisAsync(Busca, Inativos, ct);
}

/// <summary>Largura em centímetros.</summary>
public sealed class PapelForm
{
    public string Codigo { get; set; } = "";
    public string Descricao { get; set; } = "";
    public UsoPapel Uso { get; set; }
    public int Gramatura { get; set; }
    public decimal Largura { get; set; }
    public int EstoqueMinimoKg { get; set; }
    public int ReposicaoDias { get; set; } = 20;
    public bool Ativo { get; set; } = true;

    public static PapelForm De(PapelDto p) => new() { Codigo = p.Codigo, Descricao = p.Descricao, Uso = p.Uso, Gramatura = p.Gramatura, Largura = p.Largura / 10m, EstoqueMinimoKg = p.EstoqueMinimoKg, ReposicaoDias = p.ReposicaoDias, Ativo = p.Ativo };
    public PapelDto Dto() => new() { Codigo = Codigo ?? "", Descricao = Descricao ?? "", Uso = Uso, Gramatura = Gramatura, Largura = Medida.Mm(Largura), EstoqueMinimoKg = EstoqueMinimoKg, ReposicaoDias = ReposicaoDias, Ativo = Ativo };
}

public sealed class PapelEditarModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    [BindProperty] public PapelForm Papel { get; set; } = new();
    public long? Id { get; private set; }

    public async Task<IActionResult> OnGetAsync(long? id, CancellationToken ct)
    {
        Id = id;
        if (id is not { } n) return Page();
        if (await OuNulo(Api.PapelAsync(n, ct)) is not { } p) return NotFound();
        Papel = PapelForm.De(p);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(long? id, CancellationToken ct)
    {
        Id = id;
        if (!ModelState.IsValid) return Page();
        if (!Aceitar(await Tentar(id is { } n ? Api.AlterarPapelAsync(n, Papel.Dto(), ct) : Api.CriarPapelAsync(Papel.Dto(), ct)))) return Page();
        Avisar("Papel salvo.");
        return Redirect("/Estoque/Papel");
    }
}

public sealed class BobinaForm
{
    public long PapelId { get; set; }
    public string Codigo { get; set; } = "";
    public string? LoteFornecedor { get; set; }
    public DateOnly RecebidaEm { get; set; } = Formatos.Hoje;
    public int PesoKg { get; set; }
    public string? Endereco { get; set; }
}

public sealed class BobinasModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    [BindProperty(SupportsGet = true)] public string? Busca { get; set; }
    [BindProperty(SupportsGet = true)] public long? Papel { get; set; }
    [BindProperty(SupportsGet = true)] public bool Vazias { get; set; }
    [BindProperty(SupportsGet = true)] public int Pagina { get; set; } = 1;
    [BindProperty] public BobinaForm Bobina { get; set; } = new();
    public Pagina<BobinaDto> Lista { get; private set; } = null!;
    public List<SelectListItem> Papeis { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken ct)
    {
        Bobina.PapelId = Papel ?? 0;
        await CarregarAsync(ct);
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (ModelState.IsValid && Aceitar(await Tentar(Api.ReceberBobinaAsync(new(Bobina.PapelId, Bobina.Codigo ?? "", Bobina.LoteFornecedor, Bobina.RecebidaEm, Bobina.PesoKg, Bobina.Endereco), ct))))
        {
            Avisar($"Bobina {Bobina.Codigo} recebida com {Bobina.PesoKg.Quilos()}.");
            return Redirect($"/Estoque/Papel/Bobinas?papel={Bobina.PapelId}");
        }
        await CarregarAsync(ct);
        return Page();
    }

    private async Task CarregarAsync(CancellationToken ct)
    {
        Lista = await Api.BobinasAsync(Papel, Busca, Vazias, Pagina, 30, ct);
        Papeis = Opcoes(await Api.PapeisAsync(null, false, ct), p => p.Id, p => $"{p.Codigo}, {p.Descricao}");
    }
}

public sealed class BobinaModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    public BobinaDetalhe Detalhe { get; private set; } = null!;

    public async Task<IActionResult> OnGetAsync(long id, CancellationToken ct)
    {
        if (await OuNulo(Api.BobinaAsync(id, ct)) is not { } d) return NotFound();
        Detalhe = d;
        return Page();
    }

    private static string Aqui(long id) => $"/Estoque/Papel/Bobina/{id}";
    // Campo vazio não pode virar zero: zero é que a bobina acabou.
    public async Task<IActionResult> OnPostConsumirAsync(long id, int? sobra, long? pedido, CancellationToken ct) => Concluir(await Tentar(Api.ConsumirBobinaAsync(id, new(id, sobra ?? -1, pedido), ct)), sobra == 0 ? "Uso registrado. A bobina acabou." : "Uso registrado.", Aqui(id));
    public async Task<IActionResult> OnPostAjustarAsync(long id, int? saldo, string? motivo, CancellationToken ct) => Concluir(await Tentar(Api.AjustarBobinaAsync(id, new(id, saldo ?? -1, motivo ?? ""), ct)), "Peso da bobina ajustado.", Aqui(id));
    public async Task<IActionResult> OnPostEnderecarAsync(long id, string? endereco, CancellationToken ct) => Concluir(await Tentar(Api.EnderecarBobinaAsync(id, new(id, endereco), ct)), "Endereço salvo.", Aqui(id));
    public async Task<IActionResult> OnPostBloquearAsync(long id, string? motivo, CancellationToken ct) => Concluir(await Tentar(Api.BloquearBobinaAsync(id, new(id, motivo ?? ""), ct)), "Bobina bloqueada.", Aqui(id));
    public async Task<IActionResult> OnPostLiberarAsync(long id, string? decisao, CancellationToken ct) => Concluir(await Tentar(Api.LiberarBobinaAsync(id, new(id, decisao ?? ""), ct)), "Bobina liberada.", Aqui(id));
}

// ---------------------------------------------------------------- análise
/// <summary>Uma tabela de produtos ou de papéis.</summary>
public sealed record QuadroAnalise(string Titulo, IReadOnlyList<ItemAnalise> Itens, bool Papel, bool Administra)
{
    public string Qtd(int n) => Papel ? n.Quilos() : n.Qtd();
    public string Link(ItemAnalise i) => Papel ? $"/Estoque/Papel/Bobinas?papel={i.Id}" : $"/Estoque/Lotes?caixa={i.Id}";
    public string Editar(ItemAnalise i) => Papel ? $"/Estoque/Papel/Editar/{i.Id}" : $"/Caixas/Editar/{i.Id}";
}

public sealed class ReposicaoModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    [BindProperty(SupportsGet = true)] public bool Tudo { get; set; }
    public QuadroAnalise[] Quadros { get; private set; } = [];
    public int SemMinimo { get; private set; }

    public async Task OnGetAsync(CancellationToken ct)
    {
        var a = await Api.AnaliseAsync(ct);
        SemMinimo = a.Produtos.Concat(a.Papeis).Count(i => i is { Minimo: 0, Sugerido: > 0 });
        Quadros = [new("Produtos", Escolher(a.Produtos), false, Administra), new("Papel", Escolher(a.Papeis), true, Administra)];
    }

    private IReadOnlyList<ItemAnalise> Escolher(IReadOnlyList<ItemAnalise> itens) => [.. itens.Where(i => Tudo || i.Repor > 0).OrderByDescending(i => i.Repor > 0).ThenBy(i => i.Classe).ThenBy(i => i.Codigo)];
}

public sealed class GiroModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    public QuadroAnalise[] Quadros { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken ct)
    {
        var a = await Api.AnaliseAsync(ct);
        Quadros = [new("Produtos", Ordenar(a.Produtos), false, Administra), new("Papel", Ordenar(a.Papeis), true, Administra)];
    }

    private static IReadOnlyList<ItemAnalise> Ordenar(IReadOnlyList<ItemAnalise> itens) => [.. itens.Where(i => i.Saldo > 0 || i.Saida > 0).OrderBy(i => i.Classe).ThenByDescending(i => i.Saida).ThenBy(i => i.Codigo)];
}

// ---------------------------------------------------------------- contagem
public sealed class ContagemForm
{
    public AlvoContagem Alvo { get; set; }
    public int Quantidade { get; set; } = 10;
    public string? Endereco { get; set; }
}

public sealed class ContagensModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    [BindProperty(SupportsGet = true)] public int Pagina { get; set; } = 1;
    [BindProperty] public ContagemForm Nova { get; set; } = new();
    public PainelContagens Painel { get; private set; } = null!;

    public async Task OnGetAsync(CancellationToken ct) => Painel = await Api.ContagensAsync(Pagina, 30, ct);

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (ModelState.IsValid)
        {
            var criada = await Tentar(Api.CriarContagemAsync(new(Nova.Alvo, Nova.Quantidade, Nova.Endereco), ct));
            if (Aceitar(criada)) return Redirect($"/Estoque/Contagens/{criada.Valor}");
        }
        await OnGetAsync(ct);
        return Page();
    }
}

public sealed class ContagemModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    [BindProperty] public Dictionary<long, int?> Contado { get; set; } = [];
    public ContagemDto Contagem { get; private set; } = null!;

    public async Task<IActionResult> OnGetAsync(long id, CancellationToken ct)
    {
        if (await OuNulo(Api.ContagemAsync(id, ct)) is not { } c) return NotFound();
        Contagem = c;
        return Page();
    }

    private static string Aqui(long id) => $"/Estoque/Contagens/{id}";

    public async Task<IActionResult> OnPostAnotarAsync(long id, CancellationToken ct)
    {
        if (!ModelState.IsValid) return Concluir(Resultado<Nada>.Falhar(Erro.Regra("quantidade", "Informe só números inteiros.")), "", Aqui(id));
        // Só o que mudou: gravar de novo trocaria a hora e o saldo de quem já foi contado.
        var antes = await OuNulo(Api.ContagemAsync(id, ct));
        if (antes is null) return NotFound();
        var gravados = antes.Itens.ToDictionary(i => i.Id, i => i.Contado);
        var mudou = Contado.Where(c => c.Value is not null && gravados.GetValueOrDefault(c.Key) != c.Value).Select(c => new ItemContado(c.Key, c.Value!.Value)).ToList();
        if (mudou.Count == 0) return Concluir(Resultado<Nada>.Falhar(Erro.Regra("sem_mudanca", "Nenhuma quantidade nova para salvar.")), "", Aqui(id));
        return Concluir(await Tentar(Api.AnotarContagemAsync(id, new(id, mudou), ct)), mudou.Count == 1 ? "1 item salvo." : $"{mudou.Count} itens salvos.", Aqui(id));
    }

    public async Task<IActionResult> OnPostFecharAsync(long id, long[]? ajustar, CancellationToken ct) => Concluir(await Tentar(Api.FecharContagemAsync(id, new(id, ajustar ?? []), ct)), "Contagem encerrada.", Aqui(id));
    public async Task<IActionResult> OnPostCancelarAsync(long id, CancellationToken ct) => Concluir(await Tentar(Api.CancelarContagemAsync(id, ct)), "Contagem cancelada.", "/Estoque/Contagens");
}
