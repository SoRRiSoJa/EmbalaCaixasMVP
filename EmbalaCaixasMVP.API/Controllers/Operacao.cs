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
    /// <summary>Um lote com os pedidos que o usam, os movimentos e os bloqueios.</summary>
    [HttpGet("lotes/{id:long}")] public Task<ActionResult<LoteDetalhe>> Lote(long id, CancellationToken ct) => Enviar(new ObterLote(id), ct);
    /// <summary>Lugar no galpão. Vazio tira o endereço.</summary>
    [HttpPut("lotes/{id:long}/endereco")] public Task<ActionResult<Nada>> Enderecar(long id, EnderecarLote c, CancellationToken ct) => Enviar(c with { LoteId = id }, ct);
    /// <summary>Para o lote por qualidade: não é reservado nem expedido até a liberação.</summary>
    [HttpPost("lotes/{id:long}/bloqueio")] public Task<ActionResult<Nada>> Bloquear(long id, BloquearLote c, CancellationToken ct) => Enviar(c with { LoteId = id }, ct);
    [HttpPost("lotes/{id:long}/liberacao"), Authorize(Roles = Perfis.Administracao)] public Task<ActionResult<Nada>> Liberar(long id, LiberarLote c, CancellationToken ct) => Enviar(c with { LoteId = id }, ct);
    /// <summary>Reposição, giro, curva ABC e idade de produtos e papéis.</summary>
    [HttpGet("analise")] public Task<ActionResult<AnaliseEstoque>> Analisar(CancellationToken ct) => Enviar(new AnalisarEstoque(), ct);
}

public sealed class PapeisController(ISender m) : ApiController(m)
{
    [HttpGet] public Task<ActionResult<IReadOnlyList<PapelDto>>> Listar(string? busca, bool inativos = false, CancellationToken ct = default) => Enviar(new ListarPapeis(busca, inativos), ct);
    [HttpGet("{id:long}")] public Task<ActionResult<PapelDto>> Obter(long id, CancellationToken ct) => Enviar(new ObterPapel(id), ct);
    [HttpPost, Authorize(Roles = Perfis.Administracao)] public Task<ActionResult<long>> Criar(PapelDto papel, CancellationToken ct) => Enviar(new SalvarPapel(papel with { Id = 0 }), ct);
    [HttpPut("{id:long}"), Authorize(Roles = Perfis.Administracao)] public Task<ActionResult<long>> Alterar(long id, PapelDto papel, CancellationToken ct) => Enviar(new SalvarPapel(papel with { Id = id }), ct);
}

public sealed class ComposicoesController(ISender m) : ApiController(m)
{
    /// <summary>Os papéis de cada chapa, de fora para dentro.</summary>
    [HttpGet] public Task<ActionResult<IReadOnlyList<ComposicaoDto>>> Listar(bool inativas = false, CancellationToken ct = default) => Enviar(new ListarComposicoes(inativas), ct);
    [HttpGet("{id:long}")] public Task<ActionResult<ComposicaoDto>> Obter(long id, CancellationToken ct) => Enviar(new ObterComposicao(id), ct);
    [HttpPost, Authorize(Roles = Perfis.Administracao)] public Task<ActionResult<long>> Criar(ComposicaoDto composicao, CancellationToken ct) => Enviar(new SalvarComposicao(composicao with { Id = 0 }), ct);
    [HttpPut("{id:long}"), Authorize(Roles = Perfis.Administracao)] public Task<ActionResult<long>> Alterar(long id, ComposicaoDto composicao, CancellationToken ct) => Enviar(new SalvarComposicao(composicao with { Id = id }), ct);
}

public sealed class TintasController(ISender m) : ApiController(m)
{
    [HttpGet] public Task<ActionResult<IReadOnlyList<TintaDto>>> Listar(bool inativas = false, CancellationToken ct = default) => Enviar(new ListarTintas(inativas), ct);
    [HttpGet("{id:long}")] public Task<ActionResult<TintaDetalhe>> Obter(long id, CancellationToken ct) => Enviar(new ObterTinta(id), ct);
    [HttpPost, Authorize(Roles = Perfis.Administracao)] public Task<ActionResult<long>> Criar(TintaDto tinta, CancellationToken ct) => Enviar(new SalvarTinta(tinta with { Id = 0 }), ct);
    [HttpPut("{id:long}"), Authorize(Roles = Perfis.Administracao)] public Task<ActionResult<long>> Alterar(long id, TintaDto tinta, CancellationToken ct) => Enviar(new SalvarTinta(tinta with { Id = id }), ct);
    /// <summary>Chegada, uso ou ajuste. No uso e no ajuste, informa o peso que a balança mostra. Só o administrador ajusta.</summary>
    [HttpPost("{id:long}/movimento")] public Task<ActionResult<Nada>> Movimentar(long id, MovimentarTinta c, CancellationToken ct) => Enviar(c with { TintaId = id }, ct);
}

public sealed class FerramentasController(ISender m) : ApiController(m)
{
    /// <summary>Facas e clichês, com as batidas desde a última revisão.</summary>
    [HttpGet] public Task<ActionResult<IReadOnlyList<FerramentaDto>>> Listar(string? busca, bool inativas = false, CancellationToken ct = default) => Enviar(new ListarFerramentas(busca, inativas), ct);
    [HttpGet("{id:long}")] public Task<ActionResult<FerramentaDto>> Obter(long id, CancellationToken ct) => Enviar(new ObterFerramenta(id), ct);
    [HttpPost, Authorize(Roles = Perfis.Administracao)] public Task<ActionResult<long>> Criar(FerramentaDto ferramenta, CancellationToken ct) => Enviar(new SalvarFerramenta(ferramenta with { Id = 0 }), ct);
    [HttpPut("{id:long}"), Authorize(Roles = Perfis.Administracao)] public Task<ActionResult<long>> Alterar(long id, FerramentaDto ferramenta, CancellationToken ct) => Enviar(new SalvarFerramenta(ferramenta with { Id = id }), ct);
    /// <summary>Manda para a manutenção ou traz de volta.</summary>
    [HttpPut("{id:long}/situacao")] public Task<ActionResult<Nada>> Situacao(long id, MudarSituacaoFerramenta c, CancellationToken ct) => Enviar(c with { Id = id }, ct);
    /// <summary>Registra a revisão: a contagem de batidas recomeça.</summary>
    [HttpPost("{id:long}/revisao")] public Task<ActionResult<Nada>> Revisar(long id, CancellationToken ct) => Enviar(new RevisarFerramenta(id), ct);
}

public sealed class AparasController(ISender m) : ApiController(m)
{
    /// <summary>Aparas por origem nos últimos dias, comparadas com o papel usado, e os registros.</summary>
    [HttpGet] public Task<ActionResult<PainelAparas>> Listar(int dias = 30, int pagina = 1, int tamanho = 50, CancellationToken ct = default) => Enviar(new ListarAparas(dias, Pagina(pagina, tamanho)), ct);
    [HttpPost] public Task<ActionResult<long>> Registrar(RegistrarApara c, CancellationToken ct) => Enviar(c, ct);
    [HttpDelete("{id:long}"), Authorize(Roles = Perfis.Administracao)] public Task<ActionResult<Nada>> Excluir(long id, CancellationToken ct) => Enviar(new ExcluirApara(id), ct);
}

public sealed class EtiquetasController(ISender m) : ApiController(m)
{
    /// <summary>O que esta etiqueta identifica. Aceita o código de barras, o endereço do QR Code ou o número escrito.</summary>
    [HttpGet] public Task<ActionResult<IReadOnlyList<ItemEtiquetado>>> Ler(string codigo, CancellationToken ct) => Enviar(new LerEtiqueta(codigo), ct);
}

public sealed class BobinasController(ISender m) : ApiController(m)
{
    [HttpGet] public Task<ActionResult<Pagina<BobinaDto>>> Listar(long? papelId, string? busca, bool vazias = false, int pagina = 1, int tamanho = 50, CancellationToken ct = default) => Enviar(new ListarBobinas(papelId, busca, vazias, Pagina(pagina, tamanho)), ct);
    [HttpGet("{id:long}")] public Task<ActionResult<BobinaDetalhe>> Obter(long id, CancellationToken ct) => Enviar(new ObterBobina(id), ct);
    /// <summary>Chegada de uma bobina, pelo peso da balança.</summary>
    [HttpPost] public Task<ActionResult<long>> Receber(ReceberBobina c, CancellationToken ct) => Enviar(c, ct);
    /// <summary>Uso na onduladeira: informa o peso da sobra, e o sistema calcula o consumo.</summary>
    [HttpPost("{id:long}/consumo")] public Task<ActionResult<Nada>> Consumir(long id, ConsumirBobina c, CancellationToken ct) => Enviar(c with { BobinaId = id }, ct);
    [HttpPost("{id:long}/ajuste"), Authorize(Roles = Perfis.Administracao)] public Task<ActionResult<Nada>> Ajustar(long id, AjustarBobina c, CancellationToken ct) => Enviar(c with { BobinaId = id }, ct);
    [HttpPut("{id:long}/endereco")] public Task<ActionResult<Nada>> Enderecar(long id, EnderecarBobina c, CancellationToken ct) => Enviar(c with { BobinaId = id }, ct);
    [HttpPost("{id:long}/bloqueio")] public Task<ActionResult<Nada>> Bloquear(long id, BloquearBobina c, CancellationToken ct) => Enviar(c with { BobinaId = id }, ct);
    [HttpPost("{id:long}/liberacao"), Authorize(Roles = Perfis.Administracao)] public Task<ActionResult<Nada>> Liberar(long id, LiberarBobina c, CancellationToken ct) => Enviar(c with { BobinaId = id }, ct);
}

public sealed class ContagensController(ISender m) : ApiController(m)
{
    [HttpGet] public Task<ActionResult<PainelContagens>> Listar(int pagina = 1, int tamanho = 50, CancellationToken ct = default) => Enviar(new ListarContagens(Pagina(pagina, tamanho)), ct);
    [HttpGet("{id:long}")] public Task<ActionResult<ContagemDto>> Obter(long id, CancellationToken ct) => Enviar(new ObterContagem(id), ct);
    /// <summary>Escolhe os lotes ou as bobinas mais atrasados para contar.</summary>
    [HttpPost] public Task<ActionResult<long>> Criar(CriarContagem c, CancellationToken ct) => Enviar(c, ct);
    /// <summary>Grava o que foi contado. Pode ser em partes.</summary>
    [HttpPost("{id:long}/itens")] public Task<ActionResult<Nada>> Anotar(long id, AnotarContagem c, CancellationToken ct) => Enviar(c with { Id = id }, ct);
    /// <summary>Encerra e acerta o saldo dos itens escolhidos.</summary>
    [HttpPost("{id:long}/fechar"), Authorize(Roles = Perfis.Administracao)] public Task<ActionResult<Nada>> Fechar(long id, FecharContagem c, CancellationToken ct) => Enviar(c with { Id = id }, ct);
    [HttpPost("{id:long}/cancelar"), Authorize(Roles = Perfis.Administracao)] public Task<ActionResult<Nada>> Cancelar(long id, CancellationToken ct) => Enviar(new CancelarContagem(id), ct);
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

    /// <summary>Papel e tinta que o pedido ainda vai usar, o que há para ele e o que já foi usado.</summary>
    [HttpGet("{id:long}/materiais")] public Task<ActionResult<MateriaisDoPedido>> Materiais(long id, CancellationToken ct) => Enviar(new ObterMateriaisDoPedido(id), ct);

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
    /// <summary>Papel e tinta que a fila inteira vai usar, e a partir de qual pedido falta.</summary>
    [HttpGet("materiais")] public Task<ActionResult<MateriaisDaFila>> Materiais(CancellationToken ct) => Enviar(new ObterMateriaisDaFila(), ct);
    /// <summary>Ordem sugerida para cada máquina, com as horas previstas, comparada com a ordem da fila.</summary>
    [HttpGet("programacao")] public Task<ActionResult<ProgramacaoDto>> Programacao(CancellationToken ct) => Enviar(new ObterProgramacao(), ct);
    /// <summary>Calcula de novo, guarda a sequência e troca as máquinas sugeridas.</summary>
    [HttpPost("programacao")] public Task<ActionResult<Nada>> Adotar(CancellationToken ct) => Enviar(new AdotarSequencia(), ct);
    /// <summary>Volta a seguir a ordem da fila. As máquinas já trocadas ficam.</summary>
    [HttpDelete("programacao")] public Task<ActionResult<Nada>> Voltar(CancellationToken ct) => Enviar(new VoltarParaFila(), ct);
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
