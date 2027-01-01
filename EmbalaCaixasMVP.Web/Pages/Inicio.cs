using System.Security.Claims;
using EmbalaCaixasMVP.Application.Painel;
using EmbalaCaixasMVP.Application.Seguranca;
using EmbalaCaixasMVP.Domain.Comum;
using EmbalaCaixasMVP.Web.Comum;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace EmbalaCaixasMVP.Web.Pages;

public sealed class InicioModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    public PainelDto Painel { get; private set; } = null!;

    public async Task OnGetAsync(CancellationToken ct) => Painel = await Api.PainelAsync(ct);
}

/// <summary>Consultas feitas pelo JavaScript das telas. O navegador não fala com a API direto.</summary>
public sealed class ApoioModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    public IActionResult OnGet() => NotFound();

    public async Task<IActionResult> OnGetCepAsync(string cep, CancellationToken ct) => Responder(await Tentar(Api.CepAsync(new string([.. (cep ?? "").Where(char.IsAsciiDigit)]).PadLeft(1, '0'), ct)));

    /// <summary>Medidas em centímetros, como a pessoa digita.</summary>
    public async Task<IActionResult> OnGetFardoAsync(decimal comprimento, decimal largura, decimal altura, TipoOnda onda, int caixas, int gramatura, ModeloCaixa modelo, CancellationToken ct) =>
        Responder(await Tentar(Api.FardoSugeridoAsync(Medida.Mm(comprimento), Medida.Mm(largura), Medida.Mm(altura), onda, caixas, gramatura, modelo, ct)));

    public async Task<IActionResult> OnGetSituacaoAsync(long pedido, CancellationToken ct) =>
        await OuNulo(Api.PedidoAsync(pedido, ct)) is { } p ? new JsonResult(new { pronto = p.TemCarga || p.ViagemId is not null || p.AvisoCarga is not null || p.Status != StatusPedido.CONFIRMADO }) : NotFound();

    private static JsonResult Responder<T>(Resultado<T> r) => r.Sucesso ? new JsonResult(r.Valor) : new JsonResult(new { erro = r.Erro!.Mensagem }) { StatusCode = 422 };
}

public sealed class EntrarModel(IEmbalaCaixasMVPApi api) : PaginaBase(api)
{
    [BindProperty] public string Login { get; set; } = "";
    [BindProperty] public string Senha { get; set; } = "";
    [BindProperty(SupportsGet = true)] public string? Volta { get; set; }

    public IActionResult OnGet() => User.Identity?.IsAuthenticated == true ? Redirect("/") : Page();

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        var sessao = await Tentar(Api.EntrarAsync(new Entrar(Login ?? "", Senha ?? ""), ct));
        if (!Aceitar(sessao)) return Page();
        await AbrirSessaoAsync(HttpContext, sessao.Valor);
        return LocalRedirect(Url.IsLocalUrl(Volta) ? Volta : "/");
    }

    /// <summary>Guarda o token em um cookie cifrado, que o navegador não deixa nenhum script ler.</summary>
    internal static Task AbrirSessaoAsync(HttpContext http, SessaoDto s)
    {
        var identidade = new ClaimsIdentity([new("sub", s.UsuarioId.ToString()), new(ClaimTypes.Name, s.Login), new(ClaimTypes.Role, s.Nivel.ToString()), new("token", s.Token)], "Cookies");
        return http.SignInAsync(new ClaimsPrincipal(identidade), new AuthenticationProperties { ExpiresUtc = s.ExpiraEm });
    }

    public async Task<IActionResult> OnPostSairAsync()
    {
        await HttpContext.SignOutAsync();
        return Redirect("/Entrar");
    }
}

[IgnoreAntiforgeryToken, ResponseCache(NoStore = true)]
public sealed class ErroModel : PageModel
{
    public string Titulo { get; private set; } = "";
    public string Detalhe { get; private set; } = "";

    public void OnGet(int? codigo) => Preparar(codigo);
    public void OnPost(int? codigo) => Preparar(codigo);

    private void Preparar(int? codigo)
    {
        (Titulo, Detalhe) = HttpContext.Features.Get<IExceptionHandlerFeature>()?.Error switch
        {
            ApiException e => ("Não foi possível abrir esta página", e.Erro.Mensagem),
            HttpRequestException or TimeoutException or Polly.ExecutionRejectedException => ("O servidor não respondeu", "A API do EmbalaCaixasMVP está fora do ar ou reiniciando. Aguarde alguns segundos e recarregue."),
            not null => ("Algo deu errado", "O erro foi registrado. Volte e tente de novo."),
            null when codigo == 404 => ("Página não encontrada", "O endereço não existe ou o registro foi removido."),
            null when codigo == 429 => ("Muitas tentativas", "Aguarde um minuto e tente de novo."),
            null when codigo == 400 => ("O formulário expirou", "Recarregue a página e envie de novo."),
            _ => ("Acesso não permitido", "Seu nível de acesso não inclui esta página. Fale com o administrador.")
        };
    }
}
