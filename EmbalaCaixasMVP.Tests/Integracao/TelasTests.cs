extern alias web;
using System.Net;
using System.Text.RegularExpressions;
using EmbalaCaixasMVP.Application.Cadastros;
using EmbalaCaixasMVP.Application.Cargas;
using EmbalaCaixasMVP.Application.Comum;
using EmbalaCaixasMVP.Application.Estoque;
using EmbalaCaixasMVP.Application.Pedidos;
using EmbalaCaixasMVP.Application.Producao;
using EmbalaCaixasMVP.Application.Seguranca;
using EmbalaCaixasMVP.Application.Viagens;
using EmbalaCaixasMVP.Arrumacao;
using EmbalaCaixasMVP.Domain.Comum;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Http;

namespace EmbalaCaixasMVP.Tests.Integracao;

/// <summary>
/// Abre todas as telas do Web, com a API e o banco reais. Erro de Razor só aparece quando a página é montada: a compilação não acusa.
/// Tela nova sem parâmetro entra sozinha; com parâmetro, precisa de um endereço de exemplo, ou o teste falha.
/// </summary>
[Collection("api")]
public sealed partial class TelasTests
{
    private static readonly HttpMethod Post = HttpMethod.Post;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Todas_as_telas_abrem_com_pedidos_em_todas_as_situacoes()
    {
        await using var fabrica = await Fabrica.AbrirAsync(demo: true);
        var http = fabrica.Api.Admin;
        var (cliente, caixa) = (await fabrica.Api.SqlAsync<long>("select min(id) from cliente"), await fabrica.Api.SqlAsync<long>("select min(id) from caixa"));

        async Task<long> Novo(int fardos, params string[] acoes)
        {
            var id = await http.EnviarAsync<long>(Post, "pedidos", new SalvarPedido(null, cliente, null, "Teste <b>das telas</b>", [new(caixa, fardos)], Guid.NewGuid()));
            foreach (var a in acoes)
                if (a is "SOLTA" or "PALETIZADA") await http.EnviarAsync<long>(Post, $"pedidos/{id}/carga", new CalcularCarga(id, Enum.Parse<ModoCarga>(a), [await fabrica.Api.SqlAsync<long>("select id from veiculo v where situacao = 'DISPONIVEL' and ativo order by comprimento desc limit 1")]));
                else await http.EnviarAsync<Nada>(Post, $"pedidos/{id}/{a}");
            return id;
        }
        long rascunho = await Novo(5), confirmado = await Novo(5, "confirmar"), paletizado = await Novo(12, "confirmar", "PALETIZADA"), cancelado = await Novo(3, "confirmar", "SOLTA", "cancelar"),
            entregue = await Novo(4, "confirmar", "SOLTA", "expedir", "entregar"), expedido = await Novo(4, "confirmar", "SOLTA", "expedir");
        // Van pequena para um pedido grande: carga incompleta.
        var van = await fabrica.Api.SqlAsync<long>("select id from veiculo where situacao = 'DISPONIVEL' and ativo order by comprimento::bigint * largura * altura limit 1");
        var incompleto = await http.EnviarAsync<long>(Post, "pedidos", new SalvarPedido(null, cliente, null, null, [new(await fabrica.Api.SqlAsync<long>("select id from caixa order by fardo_comprimento::bigint * fardo_largura * fardo_altura desc limit 1"), 90)], Guid.NewGuid()));
        await http.EnviarAsync<Nada>(Post, $"pedidos/{incompleto}/confirmar");
        await http.EnviarAsync<long>(Post, $"pedidos/{incompleto}/carga", new CalcularCarga(incompleto, ModoCarga.SOLTA, [van]));
        Assert.True((await http.ObterAsync<CargaDto>($"pedidos/{incompleto}/carga")).FardosFora > 0);

        // Fila de produção e viagens, com os dados de demonstração.
        var semEstoque = await http.EnviarAsync<long>(Post, "pedidos", new SalvarPedido(null, cliente, null, null, [new(caixa, 4000)], Guid.NewGuid(), true, 5, 120));
        await http.EnviarAsync<Nada>(Post, $"pedidos/{semEstoque}/produzir");
        // Uma etapa com pausa e com um horário já corrigido.
        var etapa = (await http.ObterAsync<ProcessoPedido>($"pedidos/{semEstoque}/processo")).Produtos.Single().Etapas.First(e => e.Acoes.HasFlag(AcoesEtapa.INICIAR));
        foreach (var acao in new[] { AcoesEtapa.INICIAR, AcoesEtapa.PAUSAR }) await http.EnviarAsync<Nada>(Post, $"pedidos/{semEstoque}/processo/etapa", new RegistrarEtapa(semEstoque, caixa, etapa.Ordem, etapa.MaquinaId!.Value, acao, MotivoPausa.QUEBRA, "Correia <b>das telas</b>"));
        var horarios = $"processo/horarios?caixa={caixa}&ordem={etapa.Ordem}";
        var registro = (await http.ObterAsync<HorariosEtapa>($"pedidos/{semEstoque}/{horarios}")).Registro;
        await http.EnviarAsync<Nada>(HttpMethod.Put, $"pedidos/{semEstoque}/{horarios}", new CorrigirHorarios(semEstoque, caixa, etapa.Ordem, registro.IniciadaEm.AddMinutes(-15), null, [.. registro.Pausas.Select(p => new HorasPausa(p.Id, p.IniciadaEm.AddMinutes(-5), null))], "Esqueci"));
        var paraViagem = (await http.ObterAsync<Pagina<PedidoResumo>>("pedidos?status=CONFIRMADO&tamanho=100")).Itens.Where(p => p.ViagemId is null && p.Id < rascunho).Select(p => p.Id).Take(4).ToList();
        Assert.True(paraViagem.Count >= 2, "A demonstração precisa de pedidos confirmados para as viagens.");
        var plano = await http.EnviarAsync<PlanoDeViagens>(Post, "viagens/planejar", new PlanejarViagens(paraViagem, null, ModoCarga.SOLTA, Guid.NewGuid()));
        Assert.NotEmpty(plano.Viagens);
        var emRota = (await http.EnviarAsync<PlanoDeViagens>(Post, "viagens/planejar", new PlanejarViagens([confirmado], null, ModoCarga.PALETIZADA, Guid.NewGuid()))).Viagens.Single();
        await http.EnviarAsync<Nada>(Post, $"viagens/{emRota}/sair");
        long[] viagens = [.. plano.Viagens, emRota];

        // Um cliente sem pedidos, um anonimizado e alguém que saiu da empresa.
        var ficha = new ClienteDados { Nome = "Cliente <b>das telas</b>", Cidade = "Assis", Uf = "SP" };
        long novo = await http.EnviarAsync<long>(Post, "clientes", ficha), anonimo = await http.EnviarAsync<long>(Post, "clientes", ficha), saiu = await http.EnviarAsync<long>(Post, "usuarios", new SalvarUsuario(null, "saiu.telas", "senha-de-saida", NivelAcesso.OPERADOR));
        await http.EnviarAsync<Nada>(Post, $"pedidos/{await http.EnviarAsync<long>(Post, "pedidos", new SalvarPedido(null, anonimo, null, null, [new(caixa, 1)], Guid.NewGuid()))}/cancelar");
        await http.EnviarAsync<object>(Post, $"privacidade/clientes/{anonimo}/eliminar");
        await http.EnviarAsync<long>(HttpMethod.Put, $"usuarios/{saiu}", new SalvarUsuario(saiu, "saiu.telas", null, NivelAcesso.OPERADOR, false));

        // Lote e bobina bloqueados, e contagens aberta, encerrada e de bobinas.
        long lote = await http.EnviarAsync<long>(Post, "estoque/lotes", new RegistrarLote(caixa, "TELAS-1", new DateOnly(2026, 6, 1), 20, null, "z-01")), papel = await fabrica.Api.SqlAsync<long>("select min(id) from papel");
        var bobina = await http.EnviarAsync<long>(Post, "bobinas", new ReceberBobina(papel, "TELAS-B1", "LF <b>das telas</b>", new DateOnly(2026, 6, 1), 900, "z-02"));
        await http.EnviarAsync<Nada>(Post, $"bobinas/{bobina}/consumo", new ConsumirBobina(bobina, 400, semEstoque));
        var contagens = new List<long>();
        foreach (var (alvo, fechar) in new[] { (AlvoContagem.LOTES, true), (AlvoContagem.LOTES, false), (AlvoContagem.BOBINAS, false) })
        {
            contagens.Add(await http.EnviarAsync<long>(Post, "contagens", new CriarContagem(alvo, 50, "Z")));
            var item = (await http.ObterAsync<ContagemDto>($"contagens/{contagens[^1]}")).Itens[0];
            await http.EnviarAsync<Nada>(Post, $"contagens/{contagens[^1]}/itens", new AnotarContagem(contagens[^1], [new(item.Id, 19)]));
            if (fechar) await http.EnviarAsync<Nada>(Post, $"contagens/{contagens[^1]}/fechar", new FecharContagem(contagens[^1], []));
        }
        await http.EnviarAsync<Nada>(Post, $"estoque/lotes/{lote}/bloqueio", new BloquearLote(lote, "Úmido <b>das telas</b>"));
        await http.EnviarAsync<Nada>(Post, $"bobinas/{bobina}/bloqueio", new BloquearBobina(bobina, "Borda amassada"));
        var outroLote = await fabrica.Api.SqlAsync<long>("select min(lote_id) from pedido_lote");

        long tinta = await fabrica.Api.SqlAsync<long>("select min(id) from tinta"), faca = await fabrica.Api.SqlAsync<long>("select min(id) from ferramenta");
        await http.EnviarAsync<Nada>(Post, $"ferramentas/{faca}/revisao");
        await http.EnviarAsync<Nada>(HttpMethod.Put, $"ferramentas/{faca}/situacao", new MudarSituacaoFerramenta(faca, SituacaoFerramenta.MANUTENCAO));
        await http.EnviarAsync<Nada>(Post, "producao/programacao");

        long[] pedidos = [semEstoque, .. paraViagem, rascunho, confirmado, paletizado, cancelado, entregue, expedido, incompleto], comCarga = [paletizado, entregue, expedido, incompleto];
        var exemplos = new Dictionary<string, string[]>
        {
            ["/Apoio"] = ["/Apoio?handler=Cep&cep=19010000", "/Apoio?handler=Fardo&comprimento=40&largura=30,5&altura=20&onda=B&caixas=25&gramatura=0", $"/Apoio?handler=Situacao&pedido={rascunho}"],
            ["/Pedidos/Index"] = ["/Pedidos", "/Pedidos?busca=naoexiste", "/Pedidos?status=CONFIRMADO"],
            ["/Pedidos/Ver"] = [.. pedidos.Select(p => $"/Pedidos/{p}")],
            ["/Pedidos/Editar"] = ["/Pedidos/Editar", $"/Pedidos/Editar/{rascunho}", $"/Pedidos/Editar?cliente={cliente}"],
            ["/Cargas/Ver"] = [.. comCarga.Select(p => $"/Cargas/{p}"), $"/Cargas/{paletizado}?veiculo=99"],
            ["/Cargas/Relatorio"] = [.. comCarga.Select(p => $"/Cargas/{p}/Relatorio")],
            ["/Viagens/Index"] = ["/Viagens", "/Viagens?status=EM_ROTA", "/Viagens?status=CONCLUIDA"],
            ["/Viagens/Planejar"] = ["/Viagens/Planejar", $"/Viagens/Planejar?pedido={incompleto}"],
            ["/Viagens/Ver"] = [.. viagens.Select(v => $"/Viagens/{v}")],
            ["/Viagens/Carga"] = [.. viagens.Select(v => $"/Viagens/{v}/Carga")],
            ["/Viagens/Relatorio"] = [.. viagens.Select(v => $"/Viagens/{v}/Relatorio")],
            ["/Estoque/Lotes"] = ["/Estoque/Lotes", $"/Estoque/Lotes?caixa={caixa}&zerados=true", "/Estoque/Lotes?busca=naoexiste"],
            ["/Estoque/Lote"] = [$"/Estoque/Lote/{lote}", $"/Estoque/Lote/{outroLote}"],
            ["/Estoque/Papel/Editar"] = ["/Estoque/Papel/Editar", $"/Estoque/Papel/Editar/{papel}"],
            ["/Estoque/Papel/Bobinas"] = ["/Estoque/Papel/Bobinas", $"/Estoque/Papel/Bobinas?papel={papel}&vazias=true", "/Estoque/Papel/Bobinas?busca=naoexiste"],
            ["/Estoque/Papel/Bobina"] = [$"/Estoque/Papel/Bobina/{bobina}", $"/Estoque/Papel/Bobina/{await fabrica.Api.SqlAsync<long>("select min(id) from bobina where saldo_kg > 0")}"],
            ["/Estoque/Reposicao"] = ["/Estoque/Reposicao", "/Estoque/Reposicao?tudo=true"],
            ["/Estoque/Contagens/Ver"] = [.. contagens.Select(c => $"/Estoque/Contagens/{c}")],
            ["/Estoque/Etiquetas"] = [$"/Estoque/Etiquetas?Tipo=LOTE&Id={lote}", $"/Estoque/Etiquetas?Tipo=LOTE&Id={lote}&Quantidade=3&Formato=FOLHA", $"/Estoque/Etiquetas?Tipo=BOBINA&Id={bobina}", $"/Estoque/Etiquetas?Tipo=PRODUTO&Id={caixa}", $"/Estoque/Etiquetas?Tipo=TINTA&Id={tinta}", $"/Estoque/Etiquetas?Tipo=FERRAMENTA&Id={faca}"],
            ["/Estoque/Ler"] = ["/Estoque/Ler", "/Estoque/Ler?codigo=naoexiste", "/e/L999999"],
            ["/Estoque/Papel/Composicao"] = ["/Estoque/Papel/Composicao", $"/Estoque/Papel/Composicao/{await fabrica.Api.SqlAsync<long>("select min(id) from composicao")}"],
            ["/Estoque/Tintas/Editar"] = ["/Estoque/Tintas/Editar", $"/Estoque/Tintas/Editar/{tinta}"],
            ["/Estoque/Tintas/Ver"] = [$"/Estoque/Tintas/{tinta}"],
            ["/Producao/Ferramentas/Editar"] = ["/Producao/Ferramentas/Editar", $"/Producao/Ferramentas/Editar/{faca}"],
            ["/Producao/Ferramentas/Ver"] = [$"/Producao/Ferramentas/{faca}"],
            ["/Caixas/Editar"] = ["/Caixas/Editar", $"/Caixas/Editar/{caixa}"],
            ["/Clientes/Editar"] = ["/Clientes/Editar", $"/Clientes/Editar/{cliente}", $"/Clientes/Editar/{anonimo}"],
            ["/Veiculos/Editar"] = ["/Veiculos/Editar", $"/Veiculos/Editar/{van}"],
            ["/Maquinas/Editar"] = ["/Maquinas/Editar", .. Enum.GetValues<TipoMaquina>().Select(t => $"/Maquinas/Editar?tipo={t}"), .. (await http.ObterAsync<List<MaquinaDto>>("maquinas")).Select(m => $"/Maquinas/Editar/{m.Id}")],
            ["/Producao/Horarios"] = [$"/Producao/Horarios/{semEstoque}/{caixa}/{etapa.Ordem}", $"/Producao/Horarios/{semEstoque}/{caixa}/{etapa.Ordem}?porMaquina=true"],
            ["/Ajustes/Usuarios"] = ["/Ajustes/Usuarios", "/Ajustes/Usuarios?id=1", $"/Ajustes/Usuarios?id={saiu}"],
            ["/Clientes/Dados"] = [$"/Clientes/Dados/{cliente}", $"/Clientes/Dados/{cliente}?handler=Arquivo", $"/Clientes/Dados/{novo}"]
        };
        var telas = fabrica.Telas();
        var semExemplo = telas.Where(t => t.Rota.Contains('{') && !exemplos.ContainsKey(t.Nome)).Select(t => $"{t.Nome} ({t.Rota})");
        Assert.True(!semExemplo.Any(), $"Inclua em 'exemplos' um endereço para: {string.Join(", ", semExemplo)}");
        Assert.Empty(exemplos.Keys.Except(telas.Select(t => t.Nome)));

        using var admin = await fabrica.EntrarAsync("admin", ApiFixture.SenhaAdmin);
        await AbrirAsync(admin, telas.Where(t => t.Nome != "/Entrar").SelectMany(t => exemplos.GetValueOrDefault(t.Nome) ?? [$"/{t.Rota}"]));
        // O que a pessoa digita aparece como texto, nunca como marcação.
        Assert.DoesNotContain("<b>das telas", await admin.GetStringAsync($"/Pedidos/{rascunho}", Ct));

        Assert.DoesNotContain("<b>das telas", await admin.GetStringAsync($"/Clientes/Dados/{novo}", Ct));
        // Um caminho de navegação só: a troca de senha mantém a sessão desta pessoa.
        var conta = await fabrica.EnviarAsync(admin, "/Conta", new() { ["Atual"] = ApiFixture.SenhaAdmin, ["Nova"] = "outra-senha-do-admin", ["Repetida"] = "outra-senha-do-admin" });
        Assert.Equal(HttpStatusCode.Redirect, conta);
        await AbrirAsync(admin, ["/Conta", "/Ajustes/Privacidade"]);
        http.DefaultRequestHeaders.Authorization = (await fabrica.Api.EntrarAsync("admin", "outra-senha-do-admin")).DefaultRequestHeaders.Authorization;

        // O operador trabalha sem os cadastros técnicos nem os ajustes.
        await http.EnviarAsync<long>(Post, "usuarios", new SalvarUsuario(null, "opera.telas", "senha-do-opera", NivelAcesso.OPERADOR, true));
        using var operador = await fabrica.EntrarAsync("opera.telas", "senha-do-opera");
        await AbrirAsync(operador, ["/", "/Conta", "/Privacidade", "/Pedidos", "/Estoque", "/Estoque/Movimentos", "/Estoque/Papel", "/Estoque/Giro", "/Estoque/Contagens", "/Caixas", "/Clientes", "/Veiculos", "/Producao", "/Producao/Maquinas", "/Maquinas", "/Estoque/Papel/Composicoes", "/Estoque/Tintas", "/Producao/Ferramentas", "/Producao/Aparas", "/Producao/Materiais", "/Producao/Programacao", .. new[] { "/Estoque/Etiquetas", "/Estoque/Ler", "/Estoque/Tintas/Ver", "/Producao/Ferramentas/Ver", "/Viagens/Index", "/Viagens/Planejar", "/Viagens/Ver", "/Viagens/Carga", "/Viagens/Relatorio", "/Pedidos/Ver", "/Pedidos/Editar", "/Cargas/Ver", "/Cargas/Relatorio", "/Estoque/Lotes", "/Estoque/Lote", "/Estoque/Papel/Bobinas", "/Estoque/Papel/Bobina", "/Estoque/Reposicao", "/Estoque/Contagens/Ver", "/Clientes/Editar" }.SelectMany(t => exemplos[t])]);
        foreach (var proibida in new[] { "/Ajustes", "/Ajustes/Usuarios", "/Caixas/Editar", "/Veiculos/Editar", "/Maquinas/Editar", "/Estoque/Papel/Editar", "/Estoque/Papel/Composicao", "/Estoque/Tintas/Editar", "/Producao/Ferramentas/Editar", "/Ajustes/Privacidade", $"/Clientes/Dados/{cliente}", exemplos["/Producao/Horarios"][0] })
        {
            using var r = await operador.GetAsync(proibida, Ct);
            Assert.NotEqual(HttpStatusCode.OK, r.StatusCode);
        }

        using var visitante = fabrica.Visitante();
        await AbrirAsync(visitante, ["/Entrar", "/Erro", "/Privacidade"]);
        using var semEntrar = await visitante.GetAsync("/Pedidos", Ct);
        Assert.Equal(HttpStatusCode.Redirect, semEntrar.StatusCode);
    }

    [Fact]
    public async Task Todas_as_telas_abrem_em_uma_fabrica_nova()
    {
        await using var fabrica = await Fabrica.AbrirAsync(demo: false);
        using var admin = await fabrica.EntrarAsync("admin", ApiFixture.SenhaAdmin);
        await AbrirAsync(admin, [.. fabrica.Telas().Where(t => !t.Rota.Contains('{') && t.Nome is not ("/Entrar" or "/Apoio" or "/Estoque/Etiquetas")).Select(t => $"/{t.Rota}"), "/Pedidos/Editar", "/Caixas/Editar", "/Clientes/Editar", "/Veiculos/Editar", "/Maquinas/Editar", "/Maquinas/Editar?tipo=EMPILHADOR", "/Estoque/Papel/Composicao", "/Estoque/Tintas/Editar", "/Producao/Ferramentas/Editar"]);
    }

    // ------------------------------------------------------------ apoio
    /// <summary>Percorre todos os endereços antes de falhar, para mostrar de uma vez tudo o que quebrou.</summary>
    private static async Task AbrirAsync(HttpClient http, IEnumerable<string> enderecos)
    {
        var falhas = new List<string>();
        foreach (var endereco in enderecos.Distinct())
        {
            using var r = await http.GetAsync(endereco, Ct);
            if (r.StatusCode != HttpStatusCode.OK) falhas.Add($"{endereco}: {(int)r.StatusCode} {r.Headers.Location}");
        }
        Assert.True(falhas.Count == 0, string.Join(Environment.NewLine, falhas));
    }

    /// <summary>Quem já entrou não vê a tela de login: ela é aberta à parte.</summary>
    private static bool DaEquipe(Tela t) => t.Nome is not "/Entrar";

    private sealed record Tela(string Nome, string Rota);

    /// <summary>API e Web ligados em memória, sobre um banco só deste teste.</summary>
    private sealed partial class Fabrica(ApiFixture api, WebApplicationFactory<web::Program> site) : IAsyncDisposable
    {
        public ApiFixture Api => api;

        public static async Task<Fabrica> AbrirAsync(bool demo)
        {
            var api = new ApiFixture { Demo = demo };
            await api.InitializeAsync();
            return new(api, new WebApplicationFactory<web::Program>().WithWebHostBuilder(b => b
                .UseEnvironment("Production")
                .UseSetting("Serilog:MinimumLevel:Default", "Error")
                .ConfigureTestServices(s =>
                {
                    s.AddDataProtection().UseEphemeralDataProtectionProvider();
                    s.ConfigureAll<HttpClientFactoryOptions>(o => o.HttpMessageHandlerBuilderActions.Add(h => h.PrimaryHandler = api.Canal()));
                })));
        }

        public List<Tela> Telas() => [.. site.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.Metadata.GetMetadata<PageActionDescriptor>() is not null)
            .Select(e => new Tela(e.Metadata.GetMetadata<PageActionDescriptor>()!.ViewEnginePath, e.RoutePattern.RawText!.TrimStart('/'))).DistinctBy(t => t.Nome)];

        public HttpClient Visitante() => site.CreateClient(new() { AllowAutoRedirect = false });

        public async Task<HttpClient> EntrarAsync(string login, string senha)
        {
            var http = Visitante();
            var pagina = await http.GetStringAsync("/Entrar", Ct);
            using var corpo = new FormUrlEncodedContent(new Dictionary<string, string> { ["Login"] = login, ["Senha"] = senha, ["__RequestVerificationToken"] = Antifalsificacao().Match(pagina).Groups[1].Value });
            using var r = await http.PostAsync("/Entrar", corpo, Ct);
            Assert.True(r.StatusCode == HttpStatusCode.Redirect, $"{login} não entrou: {(int)r.StatusCode}");
            return http;
        }

        /// <summary>Preenche e envia um formulário da página.</summary>
        public async Task<HttpStatusCode> EnviarAsync(HttpClient http, string endereco, Dictionary<string, string> campos)
        {
            campos["__RequestVerificationToken"] = Antifalsificacao().Match(await http.GetStringAsync(endereco, Ct)).Groups[1].Value;
            using var corpo = new FormUrlEncodedContent(campos);
            using var r = await http.PostAsync(endereco, corpo, Ct);
            return r.StatusCode;
        }

        public async ValueTask DisposeAsync()
        {
            await site.DisposeAsync();
            await api.DisposeAsync();
        }

        [GeneratedRegex("name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)")] private static partial Regex Antifalsificacao();
    }
}
