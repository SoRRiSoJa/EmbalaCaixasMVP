using System.Net;
using System.Threading.RateLimiting;
using EmbalaCaixasMVP.Web.Comum;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Localization;
using Serilog;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSerilog((sp, c) => c.ReadFrom.Configuration(builder.Configuration).WriteTo.Console());
Formatos.Fuso = TimeZoneInfo.FindSystemTimeZoneById(builder.Configuration["FusoHorario"] ?? "America/Sao_Paulo");

var protecao = builder.Services.AddDataProtection().SetApplicationName("EmbalaCaixasMVP.Web");
if (builder.Configuration["Chaves:Pasta"] is { Length: > 0 } pasta) protecao.PersistKeysToFileSystem(new DirectoryInfo(pasta));

// Com ./https.sh, as páginas chegam por um proxy: o endereço e o protocolo de quem acessa vêm nos cabeçalhos dele, e o cookie só viaja cifrado.
var https = builder.Configuration.GetValue<bool>("Https:Ativo");
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
});
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(o =>
{
    o.LoginPath = "/Entrar";
    o.AccessDeniedPath = "/Erro";
    o.ReturnUrlParameter = "volta";
    o.SlidingExpiration = false;
    o.Cookie.Name = "embalacaixas";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Lax;
    if (https) o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
});
builder.Services.AddAuthorization(o =>
{
    o.AddPolicy("Administracao", p => p.RequireRole("ADMINISTRADOR"));
    o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
});
builder.Services.AddRazorPages(o =>
{
    foreach (var aberta in (string[])["/Entrar", "/Erro", "/Privacidade"]) o.Conventions.AllowAnonymousToPage(aberta);
    foreach (var restrita in (string[])["/Ajustes"]) o.Conventions.AuthorizeFolder(restrita, "Administracao");
    // O endereço do QR Code das etiquetas é curto para o desenho ficar grande.
    o.Conventions.AddPageRoute("/Estoque/Ler", "/e/{codigo}");
    o.Conventions.AuthorizePage("/Producao/Horarios", "Administracao");
    o.Conventions.AuthorizePage("/Clientes/Dados", "Administracao");
}).AddMvcOptions(o =>
{
    o.ModelBinderProviders.Insert(0, new DecimalBinderProvider());
    // Quem valida é a API; o Web só converte o que foi digitado.
    o.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
    var m = o.ModelBindingMessageProvider;
    m.SetValueMustNotBeNullAccessor(_ => "Preencha este campo.");
    m.SetAttemptedValueIsInvalidAccessor((v, _) => $"\"{v}\" não é um valor válido.");
    m.SetValueIsInvalidAccessor(v => $"\"{v}\" não é um valor válido.");
    m.SetMissingBindRequiredValueAccessor(_ => "Preencha este campo.");
}).AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));

builder.Services.AddEmbalaCaixasMVPApi(builder.Configuration["Api:Url"] ?? throw new InvalidOperationException("Defina Api__Url."));

builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    // Tentativas de senha, por endereço de rede e por minuto.
    o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(http =>
        HttpMethods.IsPost(http.Request.Method) && (http.Request.Path.StartsWithSegments("/Entrar", StringComparison.OrdinalIgnoreCase) || http.Request.Path.StartsWithSegments("/Conta", StringComparison.OrdinalIgnoreCase))
            ? RateLimitPartition.GetFixedWindowLimiter($"{http.Connection.RemoteIpAddress}", _ => new() { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) })
            : RateLimitPartition.GetNoLimiter(""));
});

var app = builder.Build();
if (https) app.UseForwardedHeaders();
app.UseSerilogRequestLogging();
app.UseRequestLocalization(o =>
{
    o.DefaultRequestCulture = new RequestCulture(Formatos.Br);
    o.SupportedCultures = o.SupportedUICultures = [Formatos.Br];
    o.RequestCultureProviders.Clear();
});
app.Use(async (http, proximo) =>
{
    http.Response.Headers.ContentSecurityPolicy = "default-src 'self'; img-src 'self' data: blob:; frame-ancestors 'none'; form-action 'self'; base-uri 'self'";
    http.Response.Headers.XContentTypeOptions = "nosniff";
    http.Response.Headers["Referrer-Policy"] = "same-origin";
    try
    {
        await proximo(http);
    }
    catch (SessaoExpiradaException) when (!http.Response.HasStarted)
    {
        await http.SignOutAsync();
        http.Response.Redirect(http.Request.Method == "GET" ? $"/Entrar?volta={WebUtility.UrlEncode(http.Request.Path + http.Request.QueryString)}" : "/Entrar");
    }
});
app.UseExceptionHandler(new ExceptionHandlerOptions
{
    ExceptionHandlingPath = "/Erro",
    SuppressDiagnosticsCallback = c => c.Exception is ApiException,
    StatusCodeSelector = e => e is ApiException { Erro.Tipo: EmbalaCaixasMVP.Domain.Comum.TipoErro.NaoEncontrado } ? 404 : e is ApiException { Erro.Tipo: EmbalaCaixasMVP.Domain.Comum.TipoErro.NaoAutorizado } ? 403 : 500
});
app.UseStatusCodePagesWithReExecute("/Erro", "?codigo={0}");
app.UseStaticFiles();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapRazorPages();
await app.RunAsync();
