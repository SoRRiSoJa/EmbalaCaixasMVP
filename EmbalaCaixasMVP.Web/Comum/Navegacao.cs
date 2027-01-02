using System.Security.Claims;

namespace EmbalaCaixasMVP.Web.Comum;

public sealed record Aba(string Url, string Nome);

/// <summary>Uma área do menu. As páginas dela aparecem como abas.</summary>
public sealed record Area(string Nome, string Icone, params Aba[] Abas)
{
    public string Url => Abas[0].Url;
}

public static class Navegacao
{
    private static readonly Area[] Todos =
    [
        new("Painel", "chart-column", new Aba("/", "Painel")),
        new("Pedidos", "clipboard", new Aba("/Pedidos", "Pedidos")),
        new("Produção", "factory", new Aba("/Producao", "Fila de produção"), new Aba("/Producao/Maquinas", "Por máquina"), new Aba("/Producao/Programacao", "Sequência sugerida"), new Aba("/Producao/Materiais", "Papel e tinta da fila"), new Aba("/Producao/Ferramentas", "Facas e clichês"), new Aba("/Producao/Aparas", "Aparas"), new Aba("/Maquinas", "Máquinas")),
        new("Viagens", "route", new Aba("/Viagens", "Viagens"), new Aba("/Viagens/Planejar", "Planejar entregas"), new Aba("/Veiculos", "Veículos")),
        new("Estoque", "package", new Aba("/Estoque", "Saldos"), new Aba("/Estoque/Lotes", "Lotes"), new Aba("/Estoque/Papel", "Papel"), new Aba("/Estoque/Tintas", "Tintas"), new Aba("/Estoque/Reposicao", "Reposição"), new Aba("/Estoque/Giro", "Giro e idade"), new Aba("/Estoque/Contagens", "Contagem"), new Aba("/Estoque/Movimentos", "Movimentos"), new Aba("/Caixas", "Produtos"), new Aba("/Estoque/Ler", "Ler etiqueta")),
        new("Clientes", "users", new Aba("/Clientes", "Clientes"))
    ];
    private static readonly Area Ajustes = new("Ajustes", "settings", new Aba("/Ajustes", "Fábrica, carga e preços"), new Aba("/Ajustes/Usuarios", "Usuários"), new Aba("/Ajustes/Privacidade", "Privacidade"));

    public static Area[] Para(ClaimsPrincipal usuario) => usuario.IsInRole("ADMINISTRADOR") ? [.. Todos, Ajustes] : Todos;

    /// <summary>Área da página aberta. A carga faz parte do pedido.</summary>
    public static Area? Atual(IEnumerable<Area> areas, string caminho)
    {
        if (Dentro(caminho, "/Cargas")) caminho = "/Pedidos";
        return areas.SelectMany(a => a.Abas.Select(b => (Area: a, b.Url))).Where(x => Dentro(caminho, x.Url)).OrderByDescending(x => x.Url.Length).Select(x => x.Area).FirstOrDefault();
    }

    public static bool Mesma(string caminho, string url) => caminho.TrimEnd('/').Equals(url.TrimEnd('/'), StringComparison.OrdinalIgnoreCase);

    private static bool Dentro(string caminho, string url) => Mesma(caminho, url) || (url != "/" && caminho.StartsWith(url + "/", StringComparison.OrdinalIgnoreCase));
}
