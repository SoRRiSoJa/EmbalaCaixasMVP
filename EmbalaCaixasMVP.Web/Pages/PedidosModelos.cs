using EmbalaCaixasMVP.Application.Cadastros;
using EmbalaCaixasMVP.Application.Cargas;
using EmbalaCaixasMVP.Application.Comum;
using EmbalaCaixasMVP.Application.Estoque;
using EmbalaCaixasMVP.Application.Pedidos;
using EmbalaCaixasMVP.Application.Producao;
using EmbalaCaixasMVP.Arrumacao;
using EmbalaCaixasMVP.Domain.Comum;
using EmbalaCaixasMVP.Domain.Pedidos;
using EmbalaCaixasMVP.Web.Comum;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace EmbalaCaixasMVP.Web.Pages;

public sealed class PedidosModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    [BindProperty(SupportsGet = true)] public string? Busca { get; set; }
    [BindProperty(SupportsGet = true)] public StatusPedido? Status { get; set; }
    [BindProperty(SupportsGet = true)] public int Pagina { get; set; } = 1;
    public Pagina<PedidoResumo> Lista { get; private set; } = null!;

    public async Task OnGetAsync(CancellationToken ct) => Lista = await Api.PedidosAsync(Busca, Status, Pagina, 30, ct);
}

public sealed class PedidoForm
{
    public long ClienteId { get; set; }
    public DateOnly? EntregarAte { get; set; }
    public string? Observacao { get; set; }
    public Guid Chave { get; set; } = Guid.NewGuid();
    /// <summary>Fardos por caixa. Linha com zero ou vazia não entra no pedido.</summary>
    public Dictionary<long, int?> Fardos { get; set; } = [];
    /// <summary>Por peça. Vazio usa o preço do produto ou a tabela.</summary>
    public Dictionary<long, decimal?> Precos { get; set; } = [];
    public bool Urgente { get; set; }
    public decimal Desconto { get; set; }
    public decimal Frete { get; set; }
}

public sealed class PedidoEditarModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    [BindProperty] public PedidoForm Pedido { get; set; } = new();
    public long? Id { get; private set; }
    public List<SelectListItem> Clientes { get; private set; } = [];
    public IReadOnlyList<(CaixaDto Caixa, int Livre, decimal? Tabela)> Caixas { get; private set; } = [];
    public decimal IpiPct { get; private set; }

    public async Task<IActionResult> OnGetAsync(long? id, long? cliente, CancellationToken ct)
    {
        Id = id;
        if (cliente is { } c) Pedido.ClienteId = c;
        if (id is { } n)
        {
            if (await OuNulo(Api.PedidoAsync(n, ct)) is not { } p) return NotFound();
            if (p.Status != StatusPedido.RASCUNHO) return Redirect($"/Pedidos/{n}");
            Pedido = new() { ClienteId = p.ClienteId, EntregarAte = p.EntregarAte, Observacao = p.Observacao, Fardos = p.Itens.ToDictionary(i => i.CaixaId, i => (int?)i.Fardos),
                Precos = p.Itens.ToDictionary(i => i.CaixaId, i => i.PrecoUnitario), Urgente = p.Urgente, Desconto = p.DescontoPct, Frete = p.FreteCobrado };
        }
        await CarregarAsync(ct);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(long? id, CancellationToken ct)
    {
        Id = id;
        if (ModelState.IsValid)
        {
            var comando = new SalvarPedido(id, Pedido.ClienteId, Pedido.EntregarAte, Pedido.Observacao,
                [.. Pedido.Fardos.Where(f => f.Value is > 0).Select(f => new ItemPedido(f.Key, f.Value!.Value, Pedido.Precos.GetValueOrDefault(f.Key)))], id is null ? Pedido.Chave : null, Pedido.Urgente, Pedido.Desconto, Pedido.Frete);
            var r = await Tentar(id is { } n ? Api.AlterarPedidoAsync(n, comando, ct) : Api.CriarPedidoAsync(comando, ct));
            if (Aceitar(r))
            {
                Avisar("Pedido salvo. Confira e confirme para reservar o estoque e calcular a carga.");
                return Redirect($"/Pedidos/{r.Valor}");
            }
        }
        await CarregarAsync(ct);
        return Page();
    }

    private async Task CarregarAsync(CancellationToken ct)
    {
        var saldos = (await Api.SaldosAsync(null, ct)).ToDictionary(s => s.CaixaId, s => s.Livre);
        var fabrica = await Api.ParametrosAsync(ct);
        IpiPct = fabrica.IpiPct;
        Caixas = [.. (await Api.CaixasAsync(null, false, ct)).Select(c => (c, saldos.GetValueOrDefault(c.Id), Preco.PorPeca(c.Preco, fabrica.Precos.FirstOrDefault(p => p.Onda == c.Onda)?.PrecoM2, c.AreaM2)))];
        for (var pagina = 1; ; pagina++)
        {
            var parte = await Api.ClientesAsync(null, false, pagina, 200, ct);
            Clientes.AddRange(Opcoes(parte.Itens, c => c.Id, c => $"{c.Nome}, {c.Cidade} - {c.Uf}"));
            if (pagina >= parte.TotalPaginas) break;
        }
    }
}

public sealed class PedidoVerModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    public PedidoDto Pedido { get; private set; } = null!;
    public CargaDto? Carga { get; private set; }
    public IReadOnlyList<VeiculoDto> Frota { get; private set; } = [];
    public ProcessoPedido? Processo { get; private set; }
    public MateriaisDoPedido? Materiais { get; private set; }
    /// <summary>A carga automática ainda está na fila ou em cálculo.</summary>
    public bool Calculando => Pedido is { Status: StatusPedido.CONFIRMADO, TemCarga: false, ViagemId: null, AvisoCarga: null };

    public async Task<IActionResult> OnGetAsync(long id, CancellationToken ct)
    {
        if (await OuNulo(Api.PedidoAsync(id, ct)) is not { } p) return NotFound();
        Pedido = p;
        if (p.TemCarga && p.ViagemId is null && p.Status != StatusPedido.CANCELADO) Carga = await OuNulo(Api.CargaAsync(id, ct));
        if (p is { Status: StatusPedido.CONFIRMADO, ViagemId: null }) Frota = [.. (await Api.VeiculosAsync(false, ct)).Where(v => v.Situacao == SituacaoVeiculo.DISPONIVEL)];
        if (p.Status != StatusPedido.CANCELADO) Processo = await Api.ProcessoAsync(id, ct);
        if (p.Status != StatusPedido.CANCELADO) Materiais = await Api.MateriaisDoPedidoAsync(id, ct);
        return Page();
    }

    public async Task<IActionResult> OnPostTrocarAsync(long id, long caixa, Operacao operacao, long maquina, CancellationToken ct) =>
        Concluir(await Tentar(Api.TrocarMaquinaAsync(id, new(id, caixa, operacao, maquina), ct)), "Máquina trocada. O resto do processo foi acertado.", $"/Pedidos/{id}#processo");
    public async Task<IActionResult> OnPostEtapaAsync(long id, long caixa, int ordem, long maquina, AcoesEtapa acao, MotivoPausa? motivo, string? observacao, CancellationToken ct) =>
        Concluir(await Tentar(Api.RegistrarEtapaAsync(id, new(id, caixa, ordem, maquina, acao, motivo, observacao), ct)), RegistroVisivel.Mensagem(acao), $"/Pedidos/{id}#processo");
    public async Task<IActionResult> OnPostPassadaAsync(long id, long caixa, CancellationToken ct) =>
        Concluir(await Tentar(Api.NovaPassadaAsync(id, new(id, caixa), ct)), "O processo recomeçou para o que ainda falta. Os registros anteriores ficaram guardados.", $"/Pedidos/{id}#processo");
    public async Task<IActionResult> OnPostRefazerAsync(long id, CancellationToken ct) =>
        Concluir(await Tentar(Api.RefazerProcessoAsync(id, ct)), "Processo refeito com as máquinas disponíveis agora.", $"/Pedidos/{id}#processo");

    public async Task<IActionResult> OnPostConfirmarAsync(long id, CancellationToken ct) => Concluir(await Tentar(Api.ConfirmarPedidoAsync(id, ct)), "Pedido confirmado e estoque reservado.", $"/Pedidos/{id}");
    public async Task<IActionResult> OnPostProduzirAsync(long id, CancellationToken ct) => Concluir(await Tentar(Api.ProduzirPedidoAsync(id, ct)), "Pedido na fila de produção. O que havia no estoque já está reservado.", $"/Pedidos/{id}");
    public async Task<IActionResult> OnPostRascunhoAsync(long id, CancellationToken ct) => Concluir(await Tentar(Api.RascunhoPedidoAsync(id, ct)), "O pedido saiu da fila e voltou a rascunho.", $"/Pedidos/{id}");
    public async Task<IActionResult> OnPostExpedirAsync(long id, CancellationToken ct) => Concluir(await Tentar(Api.ExpedirPedidoAsync(id, ct)), "Pedido expedido. O estoque foi baixado e os veículos estão em viagem.", $"/Pedidos/{id}");
    public async Task<IActionResult> OnPostEntregarAsync(long id, CancellationToken ct) => Concluir(await Tentar(Api.EntregarPedidoAsync(id, ct)), "Entrega registrada. Os veículos voltaram a ficar disponíveis.", $"/Pedidos/{id}");
    public async Task<IActionResult> OnPostCancelarAsync(long id, CancellationToken ct) => Concluir(await Tentar(Api.CancelarPedidoAsync(id, ct)), "Pedido cancelado. A reserva de estoque foi desfeita.", $"/Pedidos/{id}");

    public async Task<IActionResult> OnPostCalcularAsync(long id, ModoCarga modo, long[] veiculos, CancellationToken ct) =>
        Concluir(await Tentar(Api.CalcularCargaAsync(id, new(id, modo, veiculos), ct)), "Carga calculada.", $"/Pedidos/{id}#carga");
}

public abstract class CargaModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    /// <summary>Uma cor por caixa, a mesma no 3D, no pedido e no papel. O código sempre aparece junto.</summary>
    public static readonly string[] Cores = ["#d09a5b", "#5aaca6", "#b18bbf", "#a9bf55", "#e08a74", "#86a6db", "#e3c653", "#a9b2b7"];

    public CargaDto Carga { get; private set; } = null!;
    public string Empresa { get; private set; } = "";

    public string Cor(long caixaId) => Cores[Math.Max(0, Carga.Caixas.ToList().FindIndex(c => c.Id == caixaId)) % Cores.Length];
    /// <summary>Na viagem, a cor separa as entregas; no pedido sozinho, as caixas.</summary>
    public static string CorDaParada(int parada) => Cores[(parada - 1) % Cores.Length];
    public bool PorParada => Carga.Paradas.Count > 1;
    public string Origem => Carga.ViagemId is { } v ? $"/Viagens/{v}" : $"/Pedidos/{Carga.PedidoId}";
    public string NomeOrigem => Carga.ViagemId is { } v ? $"Viagem {v}" : $"Pedido {Carga.PedidoId}";
    public string Endereco => Carga.ViagemId is { } v ? $"/Viagens/{v}/Carga" : $"/Cargas/{Carga.PedidoId}";
    public string Relatorio => Carga.ViagemId is { } v ? $"/Viagens/{v}/Relatorio" : $"/Cargas/{Carga.PedidoId}/Relatorio";
    public string Clientes => string.Join(", ", Carga.Paradas.Select(p => p.Cliente));
    protected virtual Task<CargaDto> BuscarAsync(long id, CancellationToken ct) => Api.CargaAsync(id, ct);
    /// <summary>A cor dos desenhos do veículo inteiro.</summary>
    public string CorFardo(CargaFardoDto f) => PorParada ? CorDaParada(f.Parada) : Cor(f.CaixaId);
    public CargaCaixaDto Caixa(long id) => Carga.Caixas.First(c => c.Id == id);

    public async Task<IActionResult> OnGetAsync(long id, CancellationToken ct)
    {
        if (await OuNulo(BuscarAsync(id, ct)) is not { } c) return NotFound();
        Carga = c;
        Empresa = (await Api.ParametrosAsync(ct)).Empresa;
        return Page();
    }
}

public sealed class CargaVerModel(IEmbalaCaixasMVPApi api) : CargaModel(api);
public sealed class CargaRelatorioModel(IEmbalaCaixasMVPApi api) : CargaModel(api);
