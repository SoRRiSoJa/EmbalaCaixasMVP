using System.Reflection;
using System.Text.RegularExpressions;
using EmbalaCaixasMVP.Application.Cadastros;
using EmbalaCaixasMVP.Domain.Comum;
using EmbalaCaixasMVP.Web.Api;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Refit;

namespace EmbalaCaixasMVP.Tests.Integracao;

/// <summary>O cliente Refit do Web contra a API real: um caminho ou parâmetro com nome errado aparece aqui, não na tela.</summary>
[Collection("api")]
public sealed partial class ClienteWebTests(ApiFixture api)
{
    private IEmbalaCaixasMVPApi Cliente(HttpClient origem)
    {
        var http = api.Anonimo();
        http.BaseAddress = new Uri("http://localhost/api/v1");
        http.DefaultRequestHeaders.Authorization = origem.DefaultRequestHeaders.Authorization;
        return RestService.ForGenerated<IEmbalaCaixasMVPApi>(http, ConfiguracaoApi.Ajustes());
    }

    private IEmbalaCaixasMVPApi Admin() => Cliente(api.Admin);

    [Fact]
    public void Todo_metodo_do_cliente_tem_rota_e_parametros_na_api()
    {
        var rotas = api.Servicos.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.Metadata.GetMetadata<ControllerActionDescriptor>() is not null)
            .SelectMany(e => e.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.Select(m => (Rota: $"{m} {Normal(e.RoutePattern.RawText!)}", Acao: e.Metadata.GetMetadata<ControllerActionDescriptor>()!)))
            .ToLookup(x => x.Rota, x => x.Acao);
        var falhas = new List<string>();
        foreach (var metodo in typeof(IEmbalaCaixasMVPApi).GetInterfaces().SelectMany(i => i.GetMethods()))
        {
            var http = metodo.GetCustomAttribute<HttpMethodAttribute>()!;
            var rota = $"{http.Method} {Normal("api/v1" + http.Path)}";
            if (rotas[rota].FirstOrDefault() is not { } acao) { falhas.Add($"{metodo.Name}: não existe {rota}"); continue; }
            var aceitos = acao.Parameters.Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            falhas.AddRange(metodo.GetParameters()
                .Where(p => p.ParameterType != typeof(CancellationToken) && p.GetCustomAttribute<BodyAttribute>() is null && p.GetCustomAttribute<HeaderAttribute>() is null && !http.Path.Contains($"{{{p.Name}}}"))
                .Select(p => p.GetCustomAttribute<AliasAsAttribute>()?.Name ?? p.Name!).Where(n => !aceitos.Contains(n)).Select(n => $"{metodo.Name}: {rota} não recebe '{n}'"));
        }
        Assert.Empty(falhas);
    }

    [Fact]
    public async Task Consultas_enviam_filtros_enums_e_decimais()
    {
        var web = Admin();
        var confirmados = await web.PedidosAsync(null, StatusPedido.CONFIRMADO, 1, 200, default);
        Assert.NotEmpty(confirmados.Itens);
        Assert.All(confirmados.Itens, p => Assert.Equal(StatusPedido.CONFIRMADO, p.Status));
        Assert.Equal(700, (await web.FardoSugeridoAsync(400, 300, 200, TipoOnda.BC, 10, 0, ModeloCaixa.MALETA, default)).Comprimento);
        // Barra e acento viajam escapados na busca.
        Assert.Empty((await web.ClientesAsync("não/existe & nada", false, 1, 10, default)).Itens);
        await web.SalvarParametrosAsync(await web.ParametrosAsync(default), default);
        Assert.NotNull(await web.PainelAsync(default));
    }

    [Fact]
    public async Task Recusa_da_api_vira_resultado_e_sessao_expirada_vira_excecao()
    {
        var web = Admin();
        Assert.Null(await Chamadas.OuNulo(web.PedidoAsync(999_999, default)));
        var invalida = await Chamadas.Tentar(web.CriarClienteAsync(new ClienteDados(), default));
        Assert.Equal(TipoErro.Validacao, invalida.Erro!.Tipo);
        Assert.NotEmpty(invalida.Erro.Campos!);
        var senha = await Chamadas.Tentar(web.EntrarAsync(new("admin", "errada-errada"), default));
        Assert.Equal(TipoErro.NaoAutorizado, senha.Erro!.Tipo);
        await Assert.ThrowsAsync<SessaoExpiradaException>(() => Cliente(api.Anonimo()).VeiculosAsync(false, default));
    }

    private static string Normal(string rota) => Parametro().Replace(rota.Trim('/').ToLowerInvariant(), "{}");

    [GeneratedRegex(@"\{[^}]*\}")] private static partial Regex Parametro();
}
