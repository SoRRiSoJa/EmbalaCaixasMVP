using EmbalaCaixasMVP.API.Comum;
using EmbalaCaixasMVP.Application.Cadastros;
using EmbalaCaixasMVP.Application.Comum;
using EmbalaCaixasMVP.Application.Producao;
using EmbalaCaixasMVP.Domain.Comum;
using EmbalaCaixasMVP.Domain.Producao;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EmbalaCaixasMVP.API.Controllers;

public sealed class ClientesController(ISender m) : ApiController(m)
{
    [HttpGet] public Task<ActionResult<Pagina<ClienteResumo>>> Listar(string? busca, bool inativos = false, int pagina = 1, int tamanho = 50, CancellationToken ct = default) => Enviar(new ListarClientes(busca, inativos, Pagina(pagina, tamanho)), ct);
    [HttpGet("{id:long}")] public Task<ActionResult<ClienteDto>> Obter(long id, CancellationToken ct) => Enviar(new ObterCliente(id), ct);
    [HttpPost] public Task<ActionResult<long>> Criar(ClienteDados dados, CancellationToken ct) => Enviar(new SalvarCliente(null, dados), ct);
    [HttpPut("{id:long}")] public Task<ActionResult<long>> Alterar(long id, ClienteDados dados, CancellationToken ct) => Enviar(new SalvarCliente(id, dados), ct);
}

public sealed class CepsController(ISender m) : ApiController(m)
{
    /// <summary>Endereço e localização de um CEP.</summary>
    [HttpGet("{cep}")] public Task<ActionResult<EnderecoCep>> Obter(string cep, CancellationToken ct) => Enviar(new BuscarCep(cep), ct);
}

public sealed class CaixasController(ISender m) : ApiController(m)
{
    [HttpGet] public Task<ActionResult<IReadOnlyList<CaixaDto>>> Listar(string? busca, bool inativas = false, CancellationToken ct = default) => Enviar(new ListarCaixas(busca, inativas), ct);
    [HttpGet("{id:long}")] public Task<ActionResult<CaixaDto>> Obter(long id, CancellationToken ct) => Enviar(new ObterCaixa(id), ct);
    /// <summary>Medidas e peso esperados do fardo, pela planificação da caixa normal (FEFCO 0201).</summary>
    [HttpGet("fardo-sugerido")]
    public Task<ActionResult<FardoSugerido>> Sugerir(int comprimento, int largura, int altura, TipoOnda onda, int caixasPorFardo, int gramatura = 0, ModeloCaixa modelo = ModeloCaixa.MALETA, CancellationToken ct = default) =>
        Enviar(new SugerirFardo(comprimento, largura, altura, onda, gramatura, caixasPorFardo, modelo), ct);
    /// <summary>Por quais máquinas o produto passaria agora, e em quanto tempo.</summary>
    [HttpGet("{id:long}/processo")] public Task<ActionResult<ProcessoProduto>> Processo(long id, int fardos = 100, CancellationToken ct = default) => Enviar(new SimularProcesso(id, fardos), ct);
    [HttpPost, Authorize(Roles = Perfis.Administracao)] public Task<ActionResult<long>> Criar(CaixaDto caixa, CancellationToken ct) => Enviar(new SalvarCaixa(caixa with { Id = 0 }), ct);
    [HttpPut("{id:long}"), Authorize(Roles = Perfis.Administracao)] public Task<ActionResult<long>> Alterar(long id, CaixaDto caixa, CancellationToken ct) => Enviar(new SalvarCaixa(caixa with { Id = id }), ct);
}

public sealed class MaquinasController(ISender m) : ApiController(m)
{
    [HttpGet] public Task<ActionResult<IReadOnlyList<MaquinaDto>>> Listar(bool inativas = false, CancellationToken ct = default) => Enviar(new ListarMaquinas(inativas), ct);
    [HttpGet("{id:long}")] public Task<ActionResult<MaquinaDto>> Obter(long id, CancellationToken ct) => Enviar(new ObterMaquina(id), ct);
    /// <summary>Tipos de máquina, com as operações, a unidade da velocidade e os dados da ficha técnica de cada um.</summary>
    [HttpGet("tipos")] public ActionResult<IReadOnlyList<InfoMaquina>> Tipos() => Ok(CatalogoMaquinas.Todos);
    [HttpPost, Authorize(Roles = Perfis.Administracao)] public Task<ActionResult<long>> Criar(MaquinaDto maquina, CancellationToken ct) => Enviar(new SalvarMaquina(maquina with { Id = 0 }), ct);
    [HttpPut("{id:long}"), Authorize(Roles = Perfis.Administracao)] public Task<ActionResult<long>> Alterar(long id, MaquinaDto maquina, CancellationToken ct) => Enviar(new SalvarMaquina(maquina with { Id = id }), ct);
}

public sealed class VeiculosController(ISender m) : ApiController(m)
{
    [HttpGet] public Task<ActionResult<IReadOnlyList<VeiculoDto>>> Listar(bool inativos = false, CancellationToken ct = default) => Enviar(new ListarVeiculos(inativos), ct);
    [HttpGet("{id:long}")] public Task<ActionResult<VeiculoDto>> Obter(long id, CancellationToken ct) => Enviar(new ObterVeiculo(id), ct);
    [HttpPost, Authorize(Roles = Perfis.Administracao)] public Task<ActionResult<long>> Criar(VeiculoDto veiculo, CancellationToken ct) => Enviar(new SalvarVeiculo(veiculo with { Id = 0 }), ct);
    [HttpPut("{id:long}"), Authorize(Roles = Perfis.Administracao)] public Task<ActionResult<long>> Alterar(long id, VeiculoDto veiculo, CancellationToken ct) => Enviar(new SalvarVeiculo(veiculo with { Id = id }), ct);
}

public sealed class ParametrosController(ISender m) : ApiController(m)
{
    [HttpGet] public Task<ActionResult<ParametrosDto>> Obter(CancellationToken ct) => Enviar(new ObterParametros(), ct);
    [HttpPut, Authorize(Roles = Perfis.Administracao)] public Task<ActionResult<Nada>> Salvar(ParametrosDto dados, CancellationToken ct) => Enviar(new SalvarParametros(dados), ct);
}
