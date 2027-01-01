using EmbalaCaixasMVP.API.Comum;
using EmbalaCaixasMVP.Application.Cargas;
using EmbalaCaixasMVP.Application.Comum;
using EmbalaCaixasMVP.Application.Estoque;
using EmbalaCaixasMVP.Application.Painel;
using EmbalaCaixasMVP.Application.Pedidos;
using EmbalaCaixasMVP.Application.Producao;
using EmbalaCaixasMVP.Application.Viagens;
using EmbalaCaixasMVP.Arrumacao;
using EmbalaCaixasMVP.Domain.Comum;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EmbalaCaixasMVP.API.Controllers;

public sealed class EstoqueController(ISender m) : ApiController(m)
{
    [HttpGet("saldos")] public Task<ActionResult<IReadOnlyList<SaldoCaixa>>> Saldos(string? busca, CancellationToken ct) => Enviar(new ListarSaldos(busca), ct);
    [HttpGet("lotes")] public Task<ActionResult<Pagina<LoteDto>>> Lotes(long? caixaId, string? busca, bool zerados = false, int pagina = 1, int tamanho = 50, CancellationToken ct = default) => Enviar(new ListarLotes(caixaId, busca, zerados, Pagina(pagina, tamanho)), ct);
    [HttpGet("movimentos")] public Task<ActionResult<Pagina<MovimentoDto>>> Movimentos(long? caixaId, int pagina = 1, int tamanho = 50, CancellationToken ct = default) => Enviar(new ListarMovimentos(caixaId, Pagina(pagina, tamanho)), ct);
    /// <summary>Entrada de um lote produzido.</summary>
    [HttpPost("lotes")] public Task<ActionResult<long>> Registrar(RegistrarLote c, CancellationToken ct) => Enviar(c, ct);
    /// <summary>Acerta o saldo depois da contagem.</summary>
    [HttpPost("lotes/{id:long}/ajuste"), Authorize(Roles = Perfis.Administracao)] public Task<ActionResult<Nada>> Ajustar(long id, AjustarLote c, CancellationToken ct) => Enviar(c with { LoteId = id }, ct);
}

public sealed class PedidosController(ISender m) : ApiController(m)
{
    [HttpGet] public Task<ActionResult<Pagina<PedidoResumo>>> Listar(string? busca, StatusPedido? status, int pagina = 1, int tamanho = 50, CancellationToken ct = default) => Enviar(new ListarPedidos(busca, status, Pagina(pagina, tamanho)), ct);
    [HttpGet("{id:long}")] public Task<ActionResult<PedidoDto>> Obter(long id, CancellationToken ct) => Enviar(new ObterPedido(id), ct);
    [HttpPost] public Task<ActionResult<long>> Criar(SalvarPedido c, CancellationToken ct) => Enviar(c with { Id = null }, ct);
    [HttpPut("{id:long}")] public Task<ActionResult<long>> Alterar(long id, SalvarPedido c, CancellationToken ct) => Enviar(c with { Id = id }, ct);
    /// <summary>Reserva o estoque e manda calcular a carga em segundo plano.</summary>
    [HttpPost("{id:long}/confirmar")] public Task<ActionResult<Nada>> Confirmar(long id, CancellationToken ct) => Enviar(new ConfirmarPedido(id), ct);
    /// <summary>Reserva o que houver e deixa o resto esperando a produção.</summary>
    [HttpPost("{id:long}/produzir")] public Task<ActionResult<Nada>> Produzir(long id, CancellationToken ct) => Enviar(new EnviarParaProducao(id), ct);
    /// <summary>Tira da fila de produção e volta a rascunho.</summary>
    [HttpPost("{id:long}/rascunho")] public Task<ActionResult<Nada>> Rascunho(long id, CancellationToken ct) => Enviar(new TirarDaFila(id), ct);
    /// <summary>Baixa o estoque e põe os veículos em viagem.</summary>
    [HttpPost("{id:long}/expedir")] public Task<ActionResult<Nada>> Expedir(long id, CancellationToken ct) => Enviar(new ExpedirPedido(id), ct);
    /// <summary>Registra a entrega e libera os veículos.</summary>
    [HttpPost("{id:long}/entregar")] public Task<ActionResult<Nada>> Entregar(long id, CancellationToken ct) => Enviar(new EntregarPedido(id), ct);
    [HttpPost("{id:long}/cancelar")] public Task<ActionResult<Nada>> Cancelar(long id, CancellationToken ct) => Enviar(new CancelarPedido(id), ct);

    /// <summary>Processo de fabricação: por quais máquinas cada produto passa, e em que ordem.</summary>
    [HttpGet("{id:long}/processo")] public Task<ActionResult<ProcessoPedido>> Processo(long id, CancellationToken ct) => Enviar(new ObterProcesso(id), ct);
    /// <summary>Troca a máquina de uma operação e refaz o resto do caminho. Só na fila de produção.</summary>
    [HttpPost("{id:long}/processo/maquina")] public Task<ActionResult<Nada>> TrocarMaquina(long id, TrocarMaquina c, CancellationToken ct) => Enviar(c with { PedidoId = id }, ct);
    /// <summary>Monta o processo de novo, com as máquinas disponíveis agora.</summary>
    [HttpPost("{id:long}/processo/refazer")] public Task<ActionResult<Nada>> Refazer(long id, CancellationToken ct) => Enviar(new RefazerProcesso(id), ct);
    /// <summary>Registra uma etapa: INICIAR, PAUSAR (com o motivo), RETOMAR, CONCLUIR ou DESFAZER o último registro.</summary>
    [HttpPost("{id:long}/processo/etapa")] public Task<ActionResult<Nada>> RegistrarEtapa(long id, RegistrarEtapa c, CancellationToken ct) => Enviar(c with { PedidoId = id }, ct);
    /// <summary>As horas registradas de uma etapa e as correções que já teve.</summary>
    [HttpGet("{id:long}/processo/horarios"), Authorize(Roles = Perfis.Administracao)] public Task<ActionResult<HorariosEtapa>> Horarios(long id, long caixa, int ordem, CancellationToken ct) => Enviar(new ObterHorarios(id, caixa, ordem), ct);
    /// <summary>Corrige as horas registradas de uma etapa. As anteriores ficam guardadas.</summary>
    [HttpPut("{id:long}/processo/horarios"), Authorize(Roles = Perfis.Administracao)] public Task<ActionResult<Nada>> Corrigir(long id, CorrigirHorarios c, CancellationToken ct) => Enviar(c with { PedidoId = id }, ct);
    /// <summary>Recomeça o processo de um produto que ainda tem fardos faltando depois da última etapa.</summary>
    [HttpPost("{id:long}/processo/nova-passada")] public Task<ActionResult<Nada>> NovaPassada(long id, NovaPassada c, CancellationToken ct) => Enviar(c with { PedidoId = id }, ct);

    /// <summary>Carga atual do pedido, com a posição de cada fardo.</summary>
    [HttpGet("{id:long}/carga")] public Task<ActionResult<CargaDto>> Carga(long id, CancellationToken ct) => Enviar(new ObterCarga(id), ct);
    /// <summary>Calcula a carga agora e troca a anterior.</summary>
    [HttpPost("{id:long}/carga")] public Task<ActionResult<long>> Calcular(long id, CalcularCarga c, CancellationToken ct) => Enviar(c with { PedidoId = id }, ct);
}

public sealed class ProducaoController(ISender m) : ApiController(m)
{
    /// <summary>Pedidos que esperam produção, na ordem de atendimento, e quanto falta de cada produto.</summary>
    [HttpGet("fila")] public Task<ActionResult<FilaDto>> Fila(CancellationToken ct) => Enviar(new ObterFila(), ct);
    /// <summary>O que cada máquina tem para fazer, na ordem da fila, com o tempo estimado.</summary>
    [HttpGet("maquinas")] public Task<ActionResult<CargaDasMaquinas>> Maquinas(CancellationToken ct) => Enviar(new ObterCargaDasMaquinas(), ct);
}

public sealed class ViagensController(ISender m) : ApiController(m)
{
    [HttpGet] public Task<ActionResult<Pagina<ViagemResumo>>> Listar(StatusViagem? status, int pagina = 1, int tamanho = 50, CancellationToken ct = default) => Enviar(new ListarViagens(status, Pagina(pagina, tamanho)), ct);
    [HttpGet("{id:long}")] public Task<ActionResult<ViagemDto>> Obter(long id, CancellationToken ct) => Enviar(new ObterViagem(id), ct);
    /// <summary>Carga da viagem, com a posição e a parada de cada fardo.</summary>
    [HttpGet("{id:long}/carga")] public Task<ActionResult<CargaDto>> Carga(long id, CancellationToken ct) => Enviar(new ObterCargaDaViagem(id), ct);
    /// <summary>Divide os pedidos entre os veículos, com ordem de entrega, carga e peso por eixo conferidos.</summary>
    [HttpPost("planejar")] public Task<ActionResult<PlanoDeViagens>> Planejar(PlanejarViagens c, CancellationToken ct) => Enviar(c, ct);
    /// <summary>Baixa o estoque dos pedidos e põe o veículo em rota.</summary>
    [HttpPost("{id:long}/sair")] public Task<ActionResult<Nada>> Sair(long id, CancellationToken ct) => Enviar(new SairViagem(id), ct);
    /// <summary>Registra uma entrega. A última libera o veículo.</summary>
    [HttpPost("{id:long}/entregas/{pedidoId:long}")] public Task<ActionResult<Nada>> Entregar(long id, long pedidoId, CancellationToken ct) => Enviar(new EntregarNaViagem(id, pedidoId), ct);
    /// <summary>Apaga uma viagem que ainda não saiu. Os pedidos continuam confirmados.</summary>
    [HttpDelete("{id:long}")] public Task<ActionResult<Nada>> Desfazer(long id, CancellationToken ct) => Enviar(new DesfazerViagem(id), ct);
}

public sealed class ArrumacoesController(ISender m) : ApiController(m)
{
    /// <summary>Módulo de arrumação direto: recebe veículos e fardos, devolve o plano. Não usa cadastro nem grava nada.</summary>
    [HttpPost("simular")] public Task<ActionResult<Plano>> Simular(SimularCarga c, CancellationToken ct) => Enviar(c, ct);
}

public sealed class PainelController(ISender m) : ApiController(m)
{
    [HttpGet] public Task<ActionResult<PainelDto>> Obter(CancellationToken ct) => Enviar(new ObterPainel(), ct);
}
