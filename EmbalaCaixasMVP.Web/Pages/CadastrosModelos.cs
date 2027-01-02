using EmbalaCaixasMVP.Application.Cadastros;
using EmbalaCaixasMVP.Application.Comum;
using EmbalaCaixasMVP.Application.Estoque;
using EmbalaCaixasMVP.Application.Seguranca;
using EmbalaCaixasMVP.Domain.Cadastros;
using EmbalaCaixasMVP.Domain.Comum;
using EmbalaCaixasMVP.Web.Comum;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace EmbalaCaixasMVP.Web.Pages;

public static class Estados
{
    public static List<SelectListItem> Opcoes { get; } = [.. SalvarClienteValidator.Estados.Select(e => new SelectListItem(e, e))];
}

// ---------------------------------------------------------------- clientes
public sealed class ClientesModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    [BindProperty(SupportsGet = true)] public string? Busca { get; set; }
    [BindProperty(SupportsGet = true)] public bool Inativos { get; set; }
    [BindProperty(SupportsGet = true)] public int Pagina { get; set; } = 1;
    public Pagina<ClienteResumo> Lista { get; private set; } = null!;
    public async Task OnGetAsync(CancellationToken ct) => Lista = await Api.ClientesAsync(Busca, Inativos, Pagina, 30, ct);
}

public sealed class ClienteForm
{
    public string Nome { get; set; } = "";
    public string? Documento { get; set; }
    public string? Contato { get; set; }
    public string? Telefone { get; set; }
    public string? Email { get; set; }
    public string? Cep { get; set; }
    public string? Logradouro { get; set; }
    public string? Numero { get; set; }
    public string? Complemento { get; set; }
    public string? Bairro { get; set; }
    public string Cidade { get; set; } = "";
    public string Uf { get; set; } = "";
    public string? Observacao { get; set; }
    public TimeOnly? RecebeDe { get; set; }
    public TimeOnly? RecebeAte { get; set; }
    public TimeOnly? RecebeDe2 { get; set; }
    public TimeOnly? RecebeAte2 { get; set; }
    public int[] Dias { get; set; } = [(int)DiasSemana.TODOS];
    public bool Ativo { get; set; } = true;
    public bool Recebe(DiasSemana dia) => Dias.Any(d => (d & (int)dia) != 0);

    public static ClienteForm De(ClienteDados d) => new()
    {
        Nome = d.Nome, Documento = Formatos.MascararDocumento(d.Documento), Contato = d.Contato, Telefone = Formatos.Telefone(d.Telefone), Email = d.Email, Cep = Formatos.Cep(d.Cep), Logradouro = d.Logradouro,
        Numero = d.Numero, Complemento = d.Complemento, Bairro = d.Bairro, Cidade = d.Cidade, Uf = d.Uf, Observacao = d.Observacao, Ativo = d.Ativo,
        RecebeDe = d.Recebimento.De, RecebeAte = d.Recebimento.Ate, RecebeDe2 = d.Recebimento.De2, RecebeAte2 = d.Recebimento.Ate2, Dias = [(int)d.Recebimento.Dias]
    };

    public ClienteDados Dados() => new()
    {
        Nome = Nome ?? "", Documento = Documento, Contato = Contato, Telefone = Telefone, Email = Email, Cep = Cep, Logradouro = Logradouro, Numero = Numero, Complemento = Complemento, Bairro = Bairro,
        Cidade = Cidade ?? "", Uf = Uf ?? "", Observacao = Observacao, Ativo = Ativo, Recebimento = new(RecebeDe, RecebeAte, RecebeDe2, RecebeAte2, (DiasSemana)Dias.Aggregate(0, (a, d) => a | d))
    };
}

public sealed class ClienteEditarModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    [BindProperty] public ClienteForm Cliente { get; set; } = new();
    public long? Id { get; private set; }
    public decimal? DistanciaKm { get; private set; }
    public bool Anonimizado { get; private set; }

    public async Task<IActionResult> OnGetAsync(long? id, CancellationToken ct)
    {
        Id = id;
        if (id is not { } n) return Page();
        if (await OuNulo(Api.ClienteAsync(n, ct)) is not { } c) return NotFound();
        (Cliente, DistanciaKm, Anonimizado) = (ClienteForm.De(c.Dados), c.DistanciaKm, c.Anonimizado);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(long? id, CancellationToken ct)
    {
        Id = id;
        if (!ModelState.IsValid) return Page();
        if (!Aceitar(await Tentar(id is { } n ? Api.AlterarClienteAsync(n, Cliente.Dados(), ct) : Api.CriarClienteAsync(Cliente.Dados(), ct)))) return Page();
        Avisar("Cliente salvo.");
        return Redirect("/Clientes");
    }
}

// ---------------------------------------------------------------- caixas
public sealed class CaixasModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    [BindProperty(SupportsGet = true)] public string? Busca { get; set; }
    [BindProperty(SupportsGet = true)] public bool Inativas { get; set; }
    public IReadOnlyList<CaixaDto> Lista { get; private set; } = [];
    public async Task OnGetAsync(CancellationToken ct) => Lista = await Api.CaixasAsync(Busca, Inativas, ct);
}

/// <summary>Medidas em centímetros e peso em quilos.</summary>
public sealed class CaixaForm
{
    public string Codigo { get; set; } = "";
    public string Descricao { get; set; } = "";
    public ModeloCaixa Modelo { get; set; }
    public CorCapa Cor { get; set; }
    public bool Resina { get; set; }
    public decimal? Preco { get; set; }
    public TipoOnda Onda { get; set; } = TipoOnda.B;
    public decimal Comprimento { get; set; }
    public decimal Largura { get; set; }
    public decimal Altura { get; set; }
    public int Gramatura { get; set; }
    public int CaixasPorFardo { get; set; } = 25;
    public decimal FardoComprimento { get; set; }
    public decimal FardoLargura { get; set; }
    public decimal FardoAltura { get; set; }
    public decimal FardoPeso { get; set; }
    public int EmpilhamentoMaximo { get; set; } = 10;
    public bool PodeTombar { get; set; }
    public bool Ativo { get; set; } = true;
    public int CoresImpressao { get; set; }
    public Fechamento Fechamento { get; set; }
    public decimal? ChapaComprimento { get; set; }
    public decimal? ChapaLargura { get; set; }
    public int PecasPorChapa { get; set; } = 1;
    public bool Paletizar { get; set; }
    public int EstoqueMinimo { get; set; }
    public int ReposicaoDias { get; set; } = 5;
    public long? ComposicaoId { get; set; }
    /// <summary>Uma linha por cor. Linha sem tinta é ignorada.</summary>
    public List<TintaLinha> Tintas { get; set; } = [];
    public sealed class TintaLinha { public long? TintaId { get; set; } public decimal Cobertura { get; set; } = 10; }

    public static CaixaForm De(CaixaDto c) => new()
    {
        Codigo = c.Codigo, Descricao = c.Descricao, Onda = c.Onda, Comprimento = c.Comprimento / 10m, Largura = c.Largura / 10m, Altura = c.Altura / 10m, Gramatura = c.Gramatura, CaixasPorFardo = c.CaixasPorFardo,
        FardoComprimento = c.FardoComprimento / 10m, FardoLargura = c.FardoLargura / 10m, FardoAltura = c.FardoAltura / 10m, FardoPeso = c.FardoPeso / 1000m,
        EmpilhamentoMaximo = c.EmpilhamentoMaximo, PodeTombar = c.PodeTombar, Ativo = c.Ativo, Modelo = c.Modelo, Cor = c.Cor, Resina = c.Resina, Preco = c.Preco,
        CoresImpressao = c.CoresImpressao, Fechamento = c.Fechamento, ChapaComprimento = c.ChapaComprimento / 10m, ChapaLargura = c.ChapaLargura / 10m, PecasPorChapa = c.PecasPorChapa, Paletizar = c.Paletizar,
        EstoqueMinimo = c.EstoqueMinimo, ReposicaoDias = c.ReposicaoDias, ComposicaoId = c.ComposicaoId, Tintas = [.. c.Tintas.Select(t => new TintaLinha { TintaId = t.TintaId, Cobertura = t.CoberturaPct })]
    };

    public CaixaDto Dto() => new()
    {
        Codigo = Codigo ?? "", Descricao = Descricao ?? "", Onda = Onda, Comprimento = Medida.Mm(Comprimento), Largura = Medida.Mm(Largura), Altura = Medida.Mm(Altura), Gramatura = Gramatura, CaixasPorFardo = CaixasPorFardo,
        FardoComprimento = Medida.Mm(FardoComprimento), FardoLargura = Medida.Mm(FardoLargura), FardoAltura = Medida.Mm(FardoAltura), FardoPeso = Medida.Gramas(FardoPeso),
        EmpilhamentoMaximo = EmpilhamentoMaximo, PodeTombar = PodeTombar, Ativo = Ativo, Modelo = Modelo, Cor = Cor, Resina = Resina, Preco = Preco,
        CoresImpressao = CoresImpressao, Fechamento = Fechamento, ChapaComprimento = ChapaComprimento is > 0 ? Medida.Mm(ChapaComprimento.Value) : null, ChapaLargura = ChapaLargura is > 0 ? Medida.Mm(ChapaLargura.Value) : null,
        PecasPorChapa = PecasPorChapa, Paletizar = Paletizar, EstoqueMinimo = EstoqueMinimo, ReposicaoDias = ReposicaoDias,
        ComposicaoId = ComposicaoId, Tintas = [.. Tintas.Where(t => t.TintaId is not null).Select((t, i) => new TintaDaCaixa(i + 1, t.TintaId!.Value, t.Cobertura))]
    };
}

public sealed class CaixaEditarModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    [BindProperty] public CaixaForm Caixa { get; set; } = new();
    public Application.Producao.ProcessoProduto? Processo { get; private set; }
    public long? Id { get; private set; }
    public List<SelectListItem> Composicoes { get; private set; } = [];
    public List<SelectListItem> Tintas { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync(long? id, CancellationToken ct)
    {
        Id = id;
        if (id is { } n)
        {
            if (await OuNulo(Api.CaixaAsync(n, ct)) is not { } c) return NotFound();
            Caixa = CaixaForm.De(c);
            Processo = await Api.ProcessoDoProdutoAsync(n, 100, ct);
        }
        await PrepararAsync(ct);
        return Page();
    }

    private async Task<IActionResult> DeNovoAsync(CancellationToken ct)
    {
        await PrepararAsync(ct);
        return Page();
    }

    private async Task PrepararAsync(CancellationToken ct)
    {
        Composicoes = Opcoes((await Api.ComposicoesAsync(true, ct)).Where(c => c.Ativo || c.Id == Caixa.ComposicaoId), c => c.Id, c => $"{c.Codigo}, onda {c.Onda}, {c.Gramatura} g/m²");
        Tintas = Opcoes((await Api.TintasAsync(true, ct)).Where(t => t.Ativo || Caixa.Tintas.Any(x => x.TintaId == t.Id)), t => t.Id, t => $"{t.Codigo}, {t.Nome}");
        // Uma linha por cor, e nunca menos de quatro.
        for (var n = Math.Clamp(Math.Max(4, Math.Max(Caixa.CoresImpressao, Caixa.Tintas.Count)), 4, 12); Caixa.Tintas.Count < n;) Caixa.Tintas.Add(new());
    }

    public async Task<IActionResult> OnPostAsync(long? id, CancellationToken ct)
    {
        Id = id;
        if (!ModelState.IsValid) return await DeNovoAsync(ct);
        if (!Aceitar(await Tentar(id is { } n ? Api.AlterarCaixaAsync(n, Caixa.Dto(), ct) : Api.CriarCaixaAsync(Caixa.Dto(), ct)))) return await DeNovoAsync(ct);
        Avisar("Produto salvo.");
        return Redirect("/Caixas");
    }
}

// ---------------------------------------------------------------- veículos
public sealed class VeiculosModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    [BindProperty(SupportsGet = true)] public bool Inativos { get; set; }
    public IReadOnlyList<VeiculoDto> Lista { get; private set; } = [];
    public async Task OnGetAsync(CancellationToken ct) => Lista = await Api.VeiculosAsync(Inativos, ct);
}

/// <summary>Medidas em metros.</summary>
public sealed class VeiculoForm
{
    public string Placa { get; set; } = "";
    public string Descricao { get; set; } = "";
    public TipoVeiculo Tipo { get; set; } = TipoVeiculo.VUC;
    public decimal Comprimento { get; set; }
    public decimal Largura { get; set; }
    public decimal Altura { get; set; }
    public decimal? PortaLargura { get; set; }
    public decimal? PortaAltura { get; set; }
    public int CapacidadeKg { get; set; }
    public decimal CustoSaida { get; set; }
    public decimal CustoKm { get; set; }
    public decimal CustoHora { get; set; }
    /// <summary>Da parede da frente do baú até o eixo. Antes dela, é negativo.</summary>
    public decimal? EixoDianteiro { get; set; }
    public decimal? EixoTraseiro { get; set; }
    public int? TaraDianteira { get; set; }
    public int? TaraTraseira { get; set; }
    public int? LimiteDianteiro { get; set; }
    public int? LimiteTraseiro { get; set; }
    public SituacaoVeiculo Situacao { get; set; }
    public bool Ativo { get; set; } = true;

    public static VeiculoForm De(VeiculoDto v) => new()
    {
        Placa = Formatos.Placa(v.Placa), Descricao = v.Descricao, Tipo = v.Tipo, Comprimento = v.Comprimento / 1000m, Largura = v.Largura / 1000m, Altura = v.Altura / 1000m,
        PortaLargura = v.PortaLargura / 1000m, PortaAltura = v.PortaAltura / 1000m, CapacidadeKg = v.CapacidadeKg, CustoSaida = v.CustoSaida, CustoKm = v.CustoKm, Situacao = v.Situacao, Ativo = v.Ativo, CustoHora = v.CustoHora,
        EixoDianteiro = v.EixoDianteiro / 1000m, EixoTraseiro = v.EixoTraseiro / 1000m, TaraDianteira = v.TaraDianteiraKg, TaraTraseira = v.TaraTraseiraKg, LimiteDianteiro = v.LimiteDianteiroKg, LimiteTraseiro = v.LimiteTraseiroKg
    };

    public VeiculoDto Dto() => new()
    {
        Placa = Placa ?? "", Descricao = Descricao ?? "", Tipo = Tipo, Comprimento = Medida.MmDeMetros(Comprimento), Largura = Medida.MmDeMetros(Largura), Altura = Medida.MmDeMetros(Altura),
        PortaLargura = PortaLargura is > 0 ? Medida.MmDeMetros(PortaLargura.Value) : null, PortaAltura = PortaAltura is > 0 ? Medida.MmDeMetros(PortaAltura.Value) : null,
        CapacidadeKg = CapacidadeKg, CustoSaida = CustoSaida, CustoKm = CustoKm, Situacao = Situacao, Ativo = Ativo, CustoHora = CustoHora,
        EixoDianteiro = Medida.MmComSinal(EixoDianteiro), EixoTraseiro = Medida.MmComSinal(EixoTraseiro), TaraDianteiraKg = TaraDianteira, TaraTraseiraKg = TaraTraseira, LimiteDianteiroKg = LimiteDianteiro, LimiteTraseiroKg = LimiteTraseiro
    };
}

public sealed class VeiculoEditarModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    [BindProperty] public VeiculoForm Veiculo { get; set; } = new();
    public long? Id { get; private set; }

    public async Task<IActionResult> OnGetAsync(long? id, CancellationToken ct)
    {
        Id = id;
        if (id is not { } n) return Page();
        if (await OuNulo(Api.VeiculoAsync(n, ct)) is not { } v) return NotFound();
        Veiculo = VeiculoForm.De(v);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(long? id, CancellationToken ct)
    {
        Id = id;
        if (!ModelState.IsValid) return Page();
        if (!Aceitar(await Tentar(id is { } n ? Api.AlterarVeiculoAsync(n, Veiculo.Dto(), ct) : Api.CriarVeiculoAsync(Veiculo.Dto(), ct)))) return Page();
        Avisar("Veículo salvo.");
        return Redirect("/Veiculos");
    }
}

// ---------------------------------------------------------------- estoque
public sealed class EstoqueModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    [BindProperty(SupportsGet = true)] public string? Busca { get; set; }
    public IReadOnlyList<SaldoCaixa> Lista { get; private set; } = [];
    public async Task OnGetAsync(CancellationToken ct) => Lista = await Api.SaldosAsync(Busca, ct);
}

public sealed class LoteForm
{
    public long CaixaId { get; set; }
    public string Numero { get; set; } = "";
    public DateOnly FabricadoEm { get; set; } = Formatos.Hoje;
    public int Fardos { get; set; }
    public string? Observacao { get; set; }
    public string? Endereco { get; set; }
}

public sealed class LotesModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    [BindProperty(SupportsGet = true)] public string? Busca { get; set; }
    [BindProperty(SupportsGet = true)] public long? Caixa { get; set; }
    [BindProperty(SupportsGet = true)] public bool Zerados { get; set; }
    [BindProperty(SupportsGet = true)] public int Pagina { get; set; } = 1;
    [BindProperty] public LoteForm Lote { get; set; } = new();
    public Pagina<LoteDto> Lista { get; private set; } = null!;
    public List<SelectListItem> Caixas { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken ct)
    {
        Lote.CaixaId = Caixa ?? 0;
        await CarregarAsync(ct);
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (ModelState.IsValid && Aceitar(await Tentar(Api.RegistrarLoteAsync(new(Lote.CaixaId, Lote.Numero ?? "", Lote.FabricadoEm, Lote.Fardos, Lote.Observacao, Lote.Endereco), ct))))
        {
            Avisar($"Lote {Lote.Numero} registrado com {Lote.Fardos.Fardos()}.");
            return Redirect("/Estoque/Lotes");
        }
        await CarregarAsync(ct);
        return Page();
    }

    private async Task CarregarAsync(CancellationToken ct)
    {
        Lista = await Api.LotesAsync(Caixa, Busca, Zerados, Pagina, 30, ct);
        Caixas = Opcoes(await Api.CaixasAsync(null, false, ct), c => c.Id, c => $"{c.Codigo}, {c.Descricao}");
    }
}

public sealed class MovimentosModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    [BindProperty(SupportsGet = true)] public long? Caixa { get; set; }
    [BindProperty(SupportsGet = true)] public int Pagina { get; set; } = 1;
    public Pagina<MovimentoDto> Lista { get; private set; } = null!;
    public List<SelectListItem> Caixas { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken ct)
    {
        Lista = await Api.MovimentosAsync(Caixa, Pagina, 50, ct);
        Caixas = Opcoes(await Api.CaixasAsync(null, true, ct), c => c.Id, c => c.Codigo);
    }
}

// ---------------------------------------------------------------- ajustes
/// <summary>Medidas do palete em centímetros.</summary>
public sealed class AjustesForm
{
    public string Empresa { get; set; } = "";
    public string? Cep { get; set; }
    public string? Logradouro { get; set; }
    public string? Numero { get; set; }
    public string? Bairro { get; set; }
    public string? Cidade { get; set; }
    public string? Uf { get; set; }
    public int ApoioMinimo { get; set; }
    public decimal PaleteComprimento { get; set; }
    public decimal PaleteLargura { get; set; }
    public decimal PaleteAlturaBase { get; set; }
    public decimal PaleteAlturaMaxima { get; set; }
    public decimal PaletePeso { get; set; }
    public int PaleteCarga { get; set; }
    public decimal? PrecoE { get; set; }
    public decimal? PrecoB { get; set; }
    public decimal? PrecoC { get; set; }
    public decimal? PrecoBC { get; set; }
    public decimal Ipi { get; set; }
    public int VelocidadeMedia { get; set; }
    public int MinutosParada { get; set; }
    public int MinutosCemFardos { get; set; }
    public decimal JornadaHoras { get; set; }
    public TimeOnly SaidaDe { get; set; }
    public TimeOnly SaidaAte { get; set; }
    public string? EnderecoSistema { get; set; }
    public decimal FatorE { get; set; }
    public decimal FatorB { get; set; }
    public decimal FatorC { get; set; }
    public decimal PerdaPapel { get; set; }
    public TimeOnly ProducaoInicio { get; set; }
    public decimal ProducaoHoras { get; set; }
    public int[] ProducaoDias { get; set; } = [];
    public bool Trabalha(DiasSemana dia) => ProducaoDias.Any(d => (d & (int)dia) != 0);
}

public sealed class AjustesModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    [BindProperty] public AjustesForm Fabrica { get; set; } = new();
    public bool Localizada { get; private set; }

    public async Task OnGetAsync(CancellationToken ct)
    {
        var p = await Api.ParametrosAsync(ct);
        Localizada = p.Latitude is not null;
        decimal? Preco(TipoOnda onda) => p.Precos.FirstOrDefault(x => x.Onda == onda)?.PrecoM2;
        Fabrica = new()
        {
            Empresa = p.Empresa, Cep = Formatos.Cep(p.Cep), Logradouro = p.Logradouro, Numero = p.Numero, Bairro = p.Bairro, Cidade = p.Cidade, Uf = p.Uf, ApoioMinimo = p.ApoioMinimoPct,
            PaleteComprimento = p.PaleteComprimento / 10m, PaleteLargura = p.PaleteLargura / 10m, PaleteAlturaBase = p.PaleteAlturaBase / 10m, PaleteAlturaMaxima = p.PaleteAlturaMaxima / 10m,
            PaletePeso = p.PaletePesoKg, PaleteCarga = p.PaleteCargaKg,
            PrecoE = Preco(TipoOnda.E), PrecoB = Preco(TipoOnda.B), PrecoC = Preco(TipoOnda.C), PrecoBC = Preco(TipoOnda.BC), Ipi = p.IpiPct,
            VelocidadeMedia = p.VelocidadeMedia, MinutosParada = p.MinutosParada, MinutosCemFardos = p.MinutosCemFardos, JornadaHoras = p.JornadaHoras, SaidaDe = p.SaidaDe, SaidaAte = p.SaidaAte,
            EnderecoSistema = p.EnderecoSistema, FatorE = p.FatorE, FatorB = p.FatorB, FatorC = p.FatorC, PerdaPapel = p.PerdaPapelPct, ProducaoInicio = p.ProducaoInicio, ProducaoHoras = p.ProducaoHoras, ProducaoDias = [(int)p.ProducaoDias]
        };
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        var f = Fabrica;
        if (!ModelState.IsValid || !Aceitar(await Tentar(Api.SalvarParametrosAsync(new()
        {
            Empresa = f.Empresa ?? "", Cep = f.Cep, Logradouro = f.Logradouro, Numero = f.Numero, Bairro = f.Bairro, Cidade = f.Cidade, Uf = f.Uf, ApoioMinimoPct = f.ApoioMinimo,
            PaleteComprimento = Medida.Mm(f.PaleteComprimento), PaleteLargura = Medida.Mm(f.PaleteLargura), PaleteAlturaBase = Medida.Mm(f.PaleteAlturaBase), PaleteAlturaMaxima = Medida.Mm(f.PaleteAlturaMaxima),
            PaletePesoKg = f.PaletePeso, PaleteCargaKg = f.PaleteCarga,
            Precos = [new(TipoOnda.E, f.PrecoE), new(TipoOnda.B, f.PrecoB), new(TipoOnda.C, f.PrecoC), new(TipoOnda.BC, f.PrecoBC)], IpiPct = f.Ipi,
            VelocidadeMedia = f.VelocidadeMedia, MinutosParada = f.MinutosParada, MinutosCemFardos = f.MinutosCemFardos, JornadaHoras = f.JornadaHoras, SaidaDe = f.SaidaDe, SaidaAte = f.SaidaAte,
            EnderecoSistema = f.EnderecoSistema, FatorE = f.FatorE, FatorB = f.FatorB, FatorC = f.FatorC, PerdaPapelPct = f.PerdaPapel, ProducaoInicio = f.ProducaoInicio, ProducaoHoras = f.ProducaoHoras, ProducaoDias = (DiasSemana)f.ProducaoDias.Aggregate(0, (a, d) => a | d)
        }, ct)))) return Page();
        Avisar("Ajustes salvos. Valem para os próximos pedidos e cargas.");
        return Redirect("/Ajustes");
    }
}

public sealed class UsuarioForm
{
    public long? Id { get; set; }
    public string Login { get; set; } = "";
    public string? Senha { get; set; }
    public NivelAcesso Nivel { get; set; } = NivelAcesso.OPERADOR;
    public bool Ativo { get; set; } = true;
}

public sealed class UsuariosModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    [BindProperty] public UsuarioForm Usuario { get; set; } = new();
    public IReadOnlyList<UsuarioDto> Lista { get; private set; } = [];

    public async Task OnGetAsync(long? id, CancellationToken ct)
    {
        Lista = await Api.UsuariosAsync(ct);
        if (Lista.FirstOrDefault(u => u.Id == id && !u.Anonimizado) is { } u) Usuario = new() { Id = u.Id, Login = u.Login, Nivel = u.Nivel, Ativo = u.Ativo };
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        var comando = new SalvarUsuario(Usuario.Id, Usuario.Login ?? "", Usuario.Senha, Usuario.Nivel, Usuario.Ativo);
        if (ModelState.IsValid && Aceitar(await Tentar(Usuario.Id is { } id ? Api.AlterarUsuarioAsync(id, comando, ct) : Api.CriarUsuarioAsync(comando, ct))))
        {
            Avisar("Usuário salvo.");
            return Redirect("/Ajustes/Usuarios");
        }
        Lista = await Api.UsuariosAsync(ct);
        return Page();
    }

    public async Task<IActionResult> OnPostAnonimizarAsync(long id, CancellationToken ct) => Concluir(await Tentar(Api.AnonimizarUsuarioAsync(id, ct)), "Login trocado por um número, inclusive no histórico.", "/Ajustes/Usuarios");
}
