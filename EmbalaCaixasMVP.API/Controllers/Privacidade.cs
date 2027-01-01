using EmbalaCaixasMVP.API.Comum;
using EmbalaCaixasMVP.Application.Comum;
using EmbalaCaixasMVP.Application.Privacidade;
using EmbalaCaixasMVP.Domain.Comum;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EmbalaCaixasMVP.API.Controllers;

/// <summary>Atendimento dos direitos do titular de dados pessoais (LGPD).</summary>
[Authorize(Roles = Perfis.Administracao)]
public sealed class PrivacidadeController(ISender m) : ApiController(m)
{
    /// <summary>Quem trata os dados, para quê, por quanto tempo e com quem falar. Aberto a qualquer pessoa.</summary>
    [HttpGet("aviso"), AllowAnonymous] public Task<ActionResult<AvisoPrivacidade>> Aviso(CancellationToken ct) => Enviar(new ObterAviso(), ct);
    /// <summary>Ajustes, clientes além do prazo de guarda e o que já foi atendido.</summary>
    [HttpGet] public Task<ActionResult<PrivacidadeDto>> Obter(CancellationToken ct) => Enviar(new ObterPrivacidade(), ct);
    [HttpPut] public Task<ActionResult<Nada>> Salvar(SalvarPrivacidade c, CancellationToken ct) => Enviar(c, ct);
    /// <summary>Cópia de tudo o que há sobre o cliente. Fica registrada.</summary>
    [HttpPost("clientes/{id:long}/copia")] public Task<ActionResult<CopiaDados>> Copiar(long id, CancellationToken ct) => Enviar(new CopiarDados(id), ct);
    /// <summary>Exclui o cadastro ou, se houver pedidos, o anonimiza. Não pode ser desfeito.</summary>
    [HttpPost("clientes/{id:long}/eliminar")] public Task<ActionResult<TipoRegistroPrivacidade>> Eliminar(long id, CancellationToken ct) => Enviar(new EliminarDados(id), ct);
    /// <summary>Troca o login de um usuário inativo por um número.</summary>
    [HttpPost("usuarios/{id:long}/anonimizar")] public Task<ActionResult<Nada>> AnonimizarUsuario(long id, CancellationToken ct) => Enviar(new AnonimizarUsuario(id), ct);
}
