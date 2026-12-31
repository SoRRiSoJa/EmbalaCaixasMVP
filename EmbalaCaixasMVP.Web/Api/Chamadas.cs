using EmbalaCaixasMVP.Domain.Comum;

namespace EmbalaCaixasMVP.Web.Api;

public static class Chamadas
{
    /// <summary>Recusa da API vira Resultado. Sessão expirada e indisponibilidade continuam como exceção.</summary>
    public static async Task<Resultado<T>> Tentar<T>(Task<T> chamada)
    {
        try { return Resultado.De(await chamada); }
        catch (ApiException e) { return e.Erro; }
    }

    public static async Task<Resultado<Nada>> Tentar(Task chamada)
    {
        try { await chamada; return Nada.Valor; }
        catch (ApiException e) { return e.Erro; }
    }

    /// <summary>Nulo quando o registro não existe; outras falhas interrompem a página.</summary>
    public static async Task<T?> OuNulo<T>(Task<T> chamada) where T : class
    {
        try { return await chamada; }
        catch (ApiException e) when (e.Erro.Tipo == TipoErro.NaoEncontrado) { return null; }
    }
}
