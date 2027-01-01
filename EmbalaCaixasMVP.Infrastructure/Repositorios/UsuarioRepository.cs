using EmbalaCaixasMVP.Application.Seguranca;

namespace EmbalaCaixasMVP.Infrastructure.Repositorios;

public sealed class UsuarioRepository(SessaoDb db) : IUsuarioRepository
{
    public Task<UsuarioCredencial?> BuscarPorLoginAsync(string login, CancellationToken ct) =>
        db.ObterAsync<UsuarioCredencial>("select id, login, senha_hash, nivel, ativo from usuario where lower(login) = lower(@login)", new { login }, ct);

    public Task<UsuarioCredencial?> BuscarPorIdAsync(long id, CancellationToken ct) =>
        db.ObterAsync<UsuarioCredencial>("select id, login, senha_hash, nivel, ativo from usuario where id = @id", new { id }, ct);

    public Task TrocarSenhaAsync(long id, string senhaHash, DateTimeOffset agora, CancellationToken ct) =>
        db.ExecutarAsync("update usuario set senha_hash = @senhaHash, senha_em = @agora where id = @id", new { id, senhaHash, agora = agora.UtcDateTime }, ct);

    public Task<IReadOnlyList<UsuarioDto>> ListarAsync(CancellationToken ct) => db.ListarAsync<UsuarioDto>("select id, login, nivel, ativo, anonimizado_em is not null as anonimizado from usuario order by login", null, ct);

    public Task<bool> LoginEmUsoAsync(string login, long? excetoId, CancellationToken ct) => db.ValorAsync<bool>(
        "select exists (select 1 from usuario where lower(login) = lower(@login) and id is distinct from @excetoId)", new { login, excetoId }, ct);

    public Task<int> ContarAdministradoresAsync(long? excetoId, CancellationToken ct) => db.ValorAsync<int>(
        "select count(*)::int from usuario where nivel = 'ADMINISTRADOR' and ativo and id is distinct from @excetoId", new { excetoId }, ct);

    public Task<long> InserirAsync(string login, string senhaHash, NivelAcesso nivel, DateTimeOffset agora, CancellationToken ct) => db.ValorAsync<long>(
        "insert into usuario (login, senha_hash, nivel, senha_em) values (@login, @senhaHash, @nivel, @agora) returning id",
        new { login, senhaHash, nivel = nivel.ToString(), agora = agora.UtcDateTime }, ct);

    public async Task<bool> AtualizarAsync(long id, string login, string? senhaHash, NivelAcesso nivel, bool ativo, DateTimeOffset agora, CancellationToken ct) =>
        await db.ExecutarAsync("""
            update usuario set login = @login, senha_hash = coalesce(@senhaHash, senha_hash), senha_em = case when @senhaHash::text is null then senha_em else @agora end, nivel = @nivel, ativo = @ativo
             where id = @id and anonimizado_em is null
            """, new { id, login, senhaHash, nivel = nivel.ToString(), ativo, agora = agora.UtcDateTime }, ct) == 1;
}
