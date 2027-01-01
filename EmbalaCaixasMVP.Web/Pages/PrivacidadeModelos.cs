using System.Text.Encodings.Web;
using System.Text.Json;
using EmbalaCaixasMVP.Application.Privacidade;
using EmbalaCaixasMVP.Application.Seguranca;
using EmbalaCaixasMVP.Domain.Comum;
using EmbalaCaixasMVP.Web.Api;
using EmbalaCaixasMVP.Web.Comum;
using Microsoft.AspNetCore.Mvc;
using static EmbalaCaixasMVP.Web.Api.Chamadas;

namespace EmbalaCaixasMVP.Web.Pages;

public sealed class PrivacidadeModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    public AvisoPrivacidade Aviso { get; private set; } = new();
    public async Task OnGetAsync(CancellationToken ct) => Aviso = await Api.AvisoPrivacidadeAsync(ct);
}

public sealed class PrivacidadeForm
{
    public string? Encarregado { get; set; }
    public string? Contato { get; set; }
    public string? Complemento { get; set; }
    public int RetencaoMeses { get; set; }
}

public sealed class AjustesPrivacidadeModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    [BindProperty] public PrivacidadeForm Ajustes { get; set; } = new();
    public PrivacidadeDto Dados { get; private set; } = null!;

    public async Task OnGetAsync(CancellationToken ct)
    {
        Dados = await Api.PrivacidadeAsync(ct);
        var a = Dados.Aviso;
        Ajustes = new() { Encarregado = a.Encarregado, Contato = a.Contato, Complemento = a.Complemento, RetencaoMeses = a.RetencaoMeses };
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (ModelState.IsValid && Aceitar(await Tentar(Api.SalvarPrivacidadeAsync(new(Ajustes.Encarregado, Ajustes.Contato, Ajustes.Complemento, Ajustes.RetencaoMeses), ct))))
        {
            Avisar("Ajustes de privacidade salvos.");
            return Redirect("/Ajustes/Privacidade");
        }
        Dados = await Api.PrivacidadeAsync(ct);
        return Page();
    }
}

public sealed class ClienteDadosModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    private static readonly JsonSerializerOptions Arquivo = new(ConfiguracaoApi.Json) { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    public CopiaDados Copia { get; private set; } = null!;
    public int Abertos => Copia.Pedidos.Count(p => p.Status is not (StatusPedido.ENTREGUE or StatusPedido.CANCELADO));

    public async Task<IActionResult> OnGetAsync(long id, CancellationToken ct) => await AbrirAsync(id, ct) ?? Page();

    /// <summary>Formato aberto, que outro sistema consegue ler.</summary>
    public async Task<IActionResult> OnGetArquivoAsync(long id, CancellationToken ct)
    {
        if (await AbrirAsync(id, ct) is { } recusa) return recusa;
        Response.Headers.CacheControl = "no-store";
        return File(JsonSerializer.SerializeToUtf8Bytes(Copia, Arquivo), "application/json", $"dados-cliente-{id}.json");
    }

    public async Task<IActionResult> OnPostAsync(long id, CancellationToken ct)
    {
        var r = await Tentar(Api.EliminarDadosAsync(id, ct));
        if (!Aceitar(r)) return await AbrirAsync(id, ct) ?? Page();
        Avisar(r.Valor == TipoRegistroPrivacidade.EXCLUSAO ? "Cadastro excluído." : "Dados pessoais eliminados. Os pedidos continuam no histórico, sem o nome.");
        return Redirect("/Clientes");
    }

    private async Task<IActionResult?> AbrirAsync(long id, CancellationToken ct)
    {
        var r = await Tentar(Api.CopiarDadosAsync(id, ct));
        if (r.Sucesso) { Copia = r.Valor; return null; }
        return r.Erro!.Tipo == TipoErro.NaoEncontrado ? NotFound() : Redirect($"/Clientes/Editar/{id}");
    }
}

public sealed class ContaModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    [BindProperty] public string Atual { get; set; } = "";
    [BindProperty] public string Nova { get; set; } = "";
    [BindProperty] public string Repetida { get; set; } = "";

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (Nova != Repetida) ModelState.AddModelError("", "As duas senhas novas não são iguais.");
        if (!ModelState.IsValid) return Page();
        var sessao = await Tentar(Api.TrocarSenhaAsync(new(Atual ?? "", Nova ?? ""), ct));
        if (!Aceitar(sessao)) return Page();
        await EntrarModel.AbrirSessaoAsync(HttpContext, sessao.Valor);
        Avisar("Senha trocada. As outras sessões foram encerradas.");
        return Redirect("/Conta");
    }
}
