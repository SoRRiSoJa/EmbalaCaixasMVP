using EmbalaCaixasMVP.Application.Cadastros;
using EmbalaCaixasMVP.Application.Cargas;
using EmbalaCaixasMVP.Application.Comum;
using EmbalaCaixasMVP.Application.Pedidos;
using EmbalaCaixasMVP.Application.Producao;
using EmbalaCaixasMVP.Application.Viagens;
using EmbalaCaixasMVP.Arrumacao;
using EmbalaCaixasMVP.Domain.Comum;
using EmbalaCaixasMVP.Web.Comum;
using Microsoft.AspNetCore.Mvc;

namespace EmbalaCaixasMVP.Web.Pages;

public sealed class ProducaoModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    public FilaDto Fila { get; private set; } = null!;
    public async Task OnGetAsync(CancellationToken ct) => Fila = await Api.FilaAsync(ct);
}

public sealed class ViagensModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    [BindProperty(SupportsGet = true)] public StatusViagem? Status { get; set; }
    [BindProperty(SupportsGet = true)] public int Pagina { get; set; } = 1;
    public Pagina<ViagemResumo> Lista { get; private set; } = null!;
    public async Task OnGetAsync(CancellationToken ct) => Lista = await Api.ViagensAsync(Status, Pagina, 30, ct);
}

public sealed class PlanejarModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    [BindProperty(SupportsGet = true)] public long? Pedido { get; set; }
    [BindProperty] public long[] Pedidos { get; set; } = [];
    [BindProperty] public long[] Veiculos { get; set; } = [];
    [BindProperty] public ModoCarga Modo { get; set; }
    [BindProperty] public DateOnly Dia { get; set; }
    [BindProperty] public TimeOnly SaidaDe { get; set; }
    [BindProperty] public Guid Chave { get; set; } = Guid.NewGuid();
    public IReadOnlyList<PedidoResumo> Lista { get; private set; } = [];
    public IReadOnlyList<VeiculoDto> Frota { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken ct)
    {
        await CarregarAsync(ct);
        SaidaDe = (await Api.ParametrosAsync(ct)).SaidaDe;
        Dia = PlanejarViagens.DiaPadrao(DateTime.UtcNow.Local(), SaidaDe);
        Pedidos = Pedido is { } p ? [p] : [.. Lista.Take(PlanejarViagensValidator.MaximoDePedidos).Select(x => x.Id)];
        Veiculos = [.. Frota.Where(v => v.PedidoId is null || Lista.Any(p => p.Id == v.PedidoId)).Select(v => v.Id)];
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (Veiculos.Length == 0) ModelState.AddModelError("", "Escolha ao menos um veículo.");
        if (ModelState.IsValid)
        {
            var r = await Tentar(Api.PlanejarViagensAsync(new(Pedidos, Veiculos, Modo, Chave, Dia, SaidaDe), ct));
            if (Aceitar(r))
            {
                var p = r.Valor;
                if (p.DeFora.Count > 0) TempData["Erro"] = "Ficaram sem viagem: " + string.Join("; ", p.DeFora.Select(f => $"pedido {f.PedidoId}, de {f.Cliente}, porque {f.Motivo.Rotulo()}")) + ".";
                if (p.Viagens.Count > 0) Avisar($"{(p.Viagens.Count == 1 ? "1 viagem planejada" : $"{p.Viagens.Count} viagens planejadas")}, com custo total de {p.Custo.Moeda()}.");
                return Redirect(p.Viagens.Count == 1 ? $"/Viagens/{p.Viagens[0]}" : "/Viagens");
            }
        }
        Chave = Guid.NewGuid();
        ModelState.Remove(nameof(Chave));
        await CarregarAsync(ct);
        return Page();
    }

    private async Task CarregarAsync(CancellationToken ct)
    {
        Lista = [.. (await Api.PedidosAsync(null, StatusPedido.CONFIRMADO, 1, 200, ct)).Itens.Where(p => p.ViagemId is null)];
        Frota = [.. (await Api.VeiculosAsync(false, ct)).Where(v => v.Situacao == SituacaoVeiculo.DISPONIVEL && v.ViagemId is null)];
    }
}

public sealed class ViagemVerModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    public ViagemDto Viagem { get; private set; } = null!;
    public CargaDto Carga { get; private set; } = null!;
    public CargaVeiculoDto Veiculo => Carga.Veiculos[0];

    /// <summary>Só abre quando a pessoa clica: leva as coordenadas dos clientes para o Google. Ele aceita até nove pontos no meio do caminho.</summary>
    public string? Mapa
    {
        get
        {
            static string Ponto(decimal lat, decimal lon) => FormattableString.Invariant($"{lat},{lon}");
            var paradas = Viagem.Entregas.DistinctBy(e => e.Parada).ToList();
            var fabrica = Ponto(Viagem.FabricaLatitude, Viagem.FabricaLongitude);
            return paradas.Count > 9 ? null : $"https://www.google.com/maps/dir/?api=1&travelmode=driving&origin={Uri.EscapeDataString(fabrica)}&destination={Uri.EscapeDataString(fabrica)}&waypoints={Uri.EscapeDataString(string.Join('|', paradas.Select(p => Ponto(p.Latitude, p.Longitude))))}";
        }
    }

    public async Task<IActionResult> OnGetAsync(long id, CancellationToken ct)
    {
        if (await OuNulo(Api.ViagemAsync(id, ct)) is not { } v) return NotFound();
        Viagem = v;
        Carga = await Api.CargaDaViagemAsync(id, ct);
        return Page();
    }

    public async Task<IActionResult> OnPostSairAsync(long id, CancellationToken ct) => Concluir(await Tentar(Api.SairViagemAsync(id, ct)), "Viagem em rota. O estoque dos pedidos foi baixado.", $"/Viagens/{id}");
    public async Task<IActionResult> OnPostEntregarAsync(long id, long pedido, CancellationToken ct) => Concluir(await Tentar(Api.EntregarNaViagemAsync(id, pedido, ct)), $"Entrega do pedido {pedido} registrada.", $"/Viagens/{id}");
    public async Task<IActionResult> OnPostDesfazerAsync(long id, CancellationToken ct)
    {
        var r = await Tentar(Api.DesfazerViagemAsync(id, ct));
        return Concluir(r, "Viagem desfeita. Os pedidos continuam confirmados.", r.Sucesso ? "/Viagens" : $"/Viagens/{id}");
    }
}

public sealed class ViagemCargaModel(IEmbalaCaixasMVPApi api) : CargaModel(api)
{
    protected override Task<CargaDto> BuscarAsync(long id, CancellationToken ct) => Api.CargaDaViagemAsync(id, ct);
}

public sealed class ViagemRelatorioModel(IEmbalaCaixasMVPApi api) : CargaModel(api)
{
    protected override Task<CargaDto> BuscarAsync(long id, CancellationToken ct) => Api.CargaDaViagemAsync(id, ct);
}

/// <summary>Peso nos eixos de um veículo, com o nome de quem recebe em cada parada.</summary>
public sealed record EixosTela(EixosDto Eixos, IReadOnlyList<CargaParadaDto> Paradas);
