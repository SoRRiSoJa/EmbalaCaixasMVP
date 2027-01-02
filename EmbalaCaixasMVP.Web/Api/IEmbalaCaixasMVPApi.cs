using EmbalaCaixasMVP.Application.Cadastros;
using EmbalaCaixasMVP.Application.Cargas;
using EmbalaCaixasMVP.Application.Comum;
using EmbalaCaixasMVP.Application.Estoque;
using EmbalaCaixasMVP.Application.Painel;
using EmbalaCaixasMVP.Application.Pedidos;
using EmbalaCaixasMVP.Application.Privacidade;
using EmbalaCaixasMVP.Application.Producao;
using EmbalaCaixasMVP.Application.Viagens;
using EmbalaCaixasMVP.Application.Seguranca;
using EmbalaCaixasMVP.Domain.Comum;
using Refit;

namespace EmbalaCaixasMVP.Web.Api;

/// <summary>
/// A API do EmbalaCaixasMVP usada pelas telas. O Refit gera a implementação na compilação.
/// Falha vira exceção (ver <see cref="ConfiguracaoApi"/>); em comandos, <see cref="Chamadas.Tentar{T}"/> a transforma em Resultado.
/// </summary>
public interface IEmbalaCaixasMVPApi : ISegurancaApi, ICadastrosApi, IEstoqueApi, IPedidosApi, IViagensApi, IPrivacidadeApi;

public interface ISegurancaApi
{
    [Post("/auth/login")] Task<SessaoDto> EntrarAsync([Body] Entrar comando, CancellationToken ct);
    [Post("/auth/senha")] Task<SessaoDto> TrocarSenhaAsync([Body] TrocarSenha comando, CancellationToken ct);
    [Get("/usuarios")] Task<IReadOnlyList<UsuarioDto>> UsuariosAsync(CancellationToken ct);
    [Post("/usuarios")] Task<long> CriarUsuarioAsync([Body] SalvarUsuario comando, CancellationToken ct);
    [Put("/usuarios/{id}")] Task<long> AlterarUsuarioAsync(long id, [Body] SalvarUsuario comando, CancellationToken ct);
}

public interface IPrivacidadeApi
{
    [Get("/privacidade/aviso")] Task<AvisoPrivacidade> AvisoPrivacidadeAsync(CancellationToken ct);
    [Get("/privacidade")] Task<PrivacidadeDto> PrivacidadeAsync(CancellationToken ct);
    [Put("/privacidade")] Task SalvarPrivacidadeAsync([Body] SalvarPrivacidade comando, CancellationToken ct);
    [Post("/privacidade/clientes/{id}/copia")] Task<CopiaDados> CopiarDadosAsync(long id, CancellationToken ct);
    [Post("/privacidade/clientes/{id}/eliminar")] Task<TipoRegistroPrivacidade> EliminarDadosAsync(long id, CancellationToken ct);
    [Post("/privacidade/usuarios/{id}/anonimizar")] Task AnonimizarUsuarioAsync(long id, CancellationToken ct);
}

public interface ICadastrosApi
{
    [Get("/clientes")] Task<Pagina<ClienteResumo>> ClientesAsync(string? busca, bool inativos, int pagina, int tamanho, CancellationToken ct);
    [Get("/clientes/{id}")] Task<ClienteDto> ClienteAsync(long id, CancellationToken ct);
    [Post("/clientes")] Task<long> CriarClienteAsync([Body] ClienteDados dados, CancellationToken ct);
    [Put("/clientes/{id}")] Task<long> AlterarClienteAsync(long id, [Body] ClienteDados dados, CancellationToken ct);
    [Get("/ceps/{cep}")] Task<EnderecoCep> CepAsync(string cep, CancellationToken ct);

    [Get("/caixas")] Task<IReadOnlyList<CaixaDto>> CaixasAsync(string? busca, bool inativas, CancellationToken ct);
    [Get("/caixas/{id}")] Task<CaixaDto> CaixaAsync(long id, CancellationToken ct);
    [Get("/caixas/fardo-sugerido")] Task<FardoSugerido> FardoSugeridoAsync(int comprimento, int largura, int altura, TipoOnda onda, int caixasPorFardo, int gramatura, ModeloCaixa modelo, CancellationToken ct);
    [Post("/caixas")] Task<long> CriarCaixaAsync([Body] CaixaDto caixa, CancellationToken ct);
    [Put("/caixas/{id}")] Task<long> AlterarCaixaAsync(long id, [Body] CaixaDto caixa, CancellationToken ct);

    [Get("/caixas/{id}/processo")] Task<ProcessoProduto> ProcessoDoProdutoAsync(long id, int fardos, CancellationToken ct);

    [Get("/maquinas")] Task<IReadOnlyList<MaquinaDto>> MaquinasAsync(bool inativas, CancellationToken ct);
    [Get("/maquinas/{id}")] Task<MaquinaDto> MaquinaAsync(long id, CancellationToken ct);
    [Post("/maquinas")] Task<long> CriarMaquinaAsync([Body] MaquinaDto maquina, CancellationToken ct);
    [Put("/maquinas/{id}")] Task<long> AlterarMaquinaAsync(long id, [Body] MaquinaDto maquina, CancellationToken ct);

    [Get("/veiculos")] Task<IReadOnlyList<VeiculoDto>> VeiculosAsync(bool inativos, CancellationToken ct);
    [Get("/veiculos/{id}")] Task<VeiculoDto> VeiculoAsync(long id, CancellationToken ct);
    [Post("/veiculos")] Task<long> CriarVeiculoAsync([Body] VeiculoDto veiculo, CancellationToken ct);
    [Put("/veiculos/{id}")] Task<long> AlterarVeiculoAsync(long id, [Body] VeiculoDto veiculo, CancellationToken ct);

    [Get("/parametros")] Task<ParametrosDto> ParametrosAsync(CancellationToken ct);
    [Put("/parametros")] Task SalvarParametrosAsync([Body] ParametrosDto dados, CancellationToken ct);
}

public interface IEstoqueApi
{
    [Get("/estoque/saldos")] Task<IReadOnlyList<SaldoCaixa>> SaldosAsync(string? busca, CancellationToken ct);
    [Get("/estoque/lotes")] Task<Pagina<LoteDto>> LotesAsync(long? caixaId, string? busca, bool zerados, int pagina, int tamanho, CancellationToken ct);
    [Get("/estoque/movimentos")] Task<Pagina<MovimentoDto>> MovimentosAsync(long? caixaId, int pagina, int tamanho, CancellationToken ct);
    [Post("/estoque/lotes")] Task<long> RegistrarLoteAsync([Body] RegistrarLote comando, CancellationToken ct);
    [Post("/estoque/lotes/{id}/ajuste")] Task AjustarLoteAsync(long id, [Body] AjustarLote comando, CancellationToken ct);
    [Get("/estoque/lotes/{id}")] Task<LoteDetalhe> LoteAsync(long id, CancellationToken ct);
    [Put("/estoque/lotes/{id}/endereco")] Task EnderecarLoteAsync(long id, [Body] EnderecarLote comando, CancellationToken ct);
    [Post("/estoque/lotes/{id}/bloqueio")] Task BloquearLoteAsync(long id, [Body] BloquearLote comando, CancellationToken ct);
    [Post("/estoque/lotes/{id}/liberacao")] Task LiberarLoteAsync(long id, [Body] LiberarLote comando, CancellationToken ct);
    [Get("/estoque/analise")] Task<AnaliseEstoque> AnaliseAsync(CancellationToken ct);

    [Get("/papeis")] Task<IReadOnlyList<PapelDto>> PapeisAsync(string? busca, bool inativos, CancellationToken ct);
    [Get("/papeis/{id}")] Task<PapelDto> PapelAsync(long id, CancellationToken ct);
    [Post("/papeis")] Task<long> CriarPapelAsync([Body] PapelDto papel, CancellationToken ct);
    [Put("/papeis/{id}")] Task<long> AlterarPapelAsync(long id, [Body] PapelDto papel, CancellationToken ct);

    [Get("/bobinas")] Task<Pagina<BobinaDto>> BobinasAsync(long? papelId, string? busca, bool vazias, int pagina, int tamanho, CancellationToken ct);
    [Get("/bobinas/{id}")] Task<BobinaDetalhe> BobinaAsync(long id, CancellationToken ct);
    [Post("/bobinas")] Task<long> ReceberBobinaAsync([Body] ReceberBobina comando, CancellationToken ct);
    [Post("/bobinas/{id}/consumo")] Task ConsumirBobinaAsync(long id, [Body] ConsumirBobina comando, CancellationToken ct);
    [Post("/bobinas/{id}/ajuste")] Task AjustarBobinaAsync(long id, [Body] AjustarBobina comando, CancellationToken ct);
    [Put("/bobinas/{id}/endereco")] Task EnderecarBobinaAsync(long id, [Body] EnderecarBobina comando, CancellationToken ct);
    [Post("/bobinas/{id}/bloqueio")] Task BloquearBobinaAsync(long id, [Body] BloquearBobina comando, CancellationToken ct);
    [Post("/bobinas/{id}/liberacao")] Task LiberarBobinaAsync(long id, [Body] LiberarBobina comando, CancellationToken ct);

    [Get("/composicoes")] Task<IReadOnlyList<ComposicaoDto>> ComposicoesAsync(bool inativas, CancellationToken ct);
    [Get("/composicoes/{id}")] Task<ComposicaoDto> ComposicaoAsync(long id, CancellationToken ct);
    [Post("/composicoes")] Task<long> CriarComposicaoAsync([Body] ComposicaoDto composicao, CancellationToken ct);
    [Put("/composicoes/{id}")] Task<long> AlterarComposicaoAsync(long id, [Body] ComposicaoDto composicao, CancellationToken ct);

    [Get("/tintas")] Task<IReadOnlyList<TintaDto>> TintasAsync(bool inativas, CancellationToken ct);
    [Get("/tintas/{id}")] Task<TintaDetalhe> TintaAsync(long id, CancellationToken ct);
    [Post("/tintas")] Task<long> CriarTintaAsync([Body] TintaDto tinta, CancellationToken ct);
    [Put("/tintas/{id}")] Task<long> AlterarTintaAsync(long id, [Body] TintaDto tinta, CancellationToken ct);
    [Post("/tintas/{id}/movimento")] Task MovimentarTintaAsync(long id, [Body] MovimentarTinta comando, CancellationToken ct);

    [Get("/etiquetas")] Task<IReadOnlyList<ItemEtiquetado>> LerEtiquetaAsync(string codigo, CancellationToken ct);

    [Get("/contagens")] Task<PainelContagens> ContagensAsync(int pagina, int tamanho, CancellationToken ct);
    [Get("/contagens/{id}")] Task<ContagemDto> ContagemAsync(long id, CancellationToken ct);
    [Post("/contagens")] Task<long> CriarContagemAsync([Body] CriarContagem comando, CancellationToken ct);
    [Post("/contagens/{id}/itens")] Task AnotarContagemAsync(long id, [Body] AnotarContagem comando, CancellationToken ct);
    [Post("/contagens/{id}/fechar")] Task FecharContagemAsync(long id, [Body] FecharContagem comando, CancellationToken ct);
    [Post("/contagens/{id}/cancelar")] Task CancelarContagemAsync(long id, CancellationToken ct);
}

public interface IPedidosApi
{
    [Get("/painel")] Task<PainelDto> PainelAsync(CancellationToken ct);
    [Get("/pedidos")] Task<Pagina<PedidoResumo>> PedidosAsync(string? busca, StatusPedido? status, int pagina, int tamanho, CancellationToken ct);
    [Get("/pedidos/{id}")] Task<PedidoDto> PedidoAsync(long id, CancellationToken ct);
    [Post("/pedidos")] Task<long> CriarPedidoAsync([Body] SalvarPedido comando, CancellationToken ct);
    [Put("/pedidos/{id}")] Task<long> AlterarPedidoAsync(long id, [Body] SalvarPedido comando, CancellationToken ct);
    [Post("/pedidos/{id}/confirmar")] Task ConfirmarPedidoAsync(long id, CancellationToken ct);
    [Post("/pedidos/{id}/produzir")] Task ProduzirPedidoAsync(long id, CancellationToken ct);
    [Post("/pedidos/{id}/rascunho")] Task RascunhoPedidoAsync(long id, CancellationToken ct);
    [Get("/producao/fila")] Task<FilaDto> FilaAsync(CancellationToken ct);
    [Get("/producao/maquinas")] Task<CargaDasMaquinas> CargaDasMaquinasAsync(CancellationToken ct);
    [Get("/producao/materiais")] Task<MateriaisDaFila> MateriaisDaFilaAsync(CancellationToken ct);
    [Get("/producao/programacao")] Task<ProgramacaoDto> ProgramacaoAsync(CancellationToken ct);
    [Post("/producao/programacao")] Task AdotarSequenciaAsync(CancellationToken ct);
    [Delete("/producao/programacao")] Task VoltarParaFilaAsync(CancellationToken ct);
    [Get("/ferramentas")] Task<IReadOnlyList<FerramentaDto>> FerramentasAsync(string? busca, bool inativas, CancellationToken ct);
    [Get("/ferramentas/{id}")] Task<FerramentaDto> FerramentaAsync(long id, CancellationToken ct);
    [Post("/ferramentas")] Task<long> CriarFerramentaAsync([Body] FerramentaDto ferramenta, CancellationToken ct);
    [Put("/ferramentas/{id}")] Task<long> AlterarFerramentaAsync(long id, [Body] FerramentaDto ferramenta, CancellationToken ct);
    [Put("/ferramentas/{id}/situacao")] Task MudarSituacaoFerramentaAsync(long id, [Body] MudarSituacaoFerramenta comando, CancellationToken ct);
    [Post("/ferramentas/{id}/revisao")] Task RevisarFerramentaAsync(long id, CancellationToken ct);
    [Get("/aparas")] Task<PainelAparas> AparasAsync(int dias, int pagina, int tamanho, CancellationToken ct);
    [Post("/aparas")] Task<long> RegistrarAparaAsync([Body] RegistrarApara comando, CancellationToken ct);
    [Delete("/aparas/{id}")] Task ExcluirAparaAsync(long id, CancellationToken ct);
    [Get("/pedidos/{id}/materiais")] Task<MateriaisDoPedido> MateriaisDoPedidoAsync(long id, CancellationToken ct);
    [Get("/pedidos/{id}/processo")] Task<ProcessoPedido> ProcessoAsync(long id, CancellationToken ct);
    [Post("/pedidos/{id}/processo/maquina")] Task TrocarMaquinaAsync(long id, [Body] TrocarMaquina comando, CancellationToken ct);
    [Post("/pedidos/{id}/processo/refazer")] Task RefazerProcessoAsync(long id, CancellationToken ct);
    [Post("/pedidos/{id}/processo/etapa")] Task RegistrarEtapaAsync(long id, [Body] RegistrarEtapa comando, CancellationToken ct);
    [Get("/pedidos/{id}/processo/horarios")] Task<HorariosEtapa> HorariosAsync(long id, long caixa, int ordem, CancellationToken ct);
    [Put("/pedidos/{id}/processo/horarios")] Task CorrigirHorariosAsync(long id, [Body] CorrigirHorarios comando, CancellationToken ct);
    [Post("/pedidos/{id}/processo/nova-passada")] Task NovaPassadaAsync(long id, [Body] NovaPassada comando, CancellationToken ct);
    [Post("/pedidos/{id}/expedir")] Task ExpedirPedidoAsync(long id, CancellationToken ct);
    [Post("/pedidos/{id}/entregar")] Task EntregarPedidoAsync(long id, CancellationToken ct);
    [Post("/pedidos/{id}/cancelar")] Task CancelarPedidoAsync(long id, CancellationToken ct);
    [Get("/pedidos/{id}/carga")] Task<CargaDto> CargaAsync(long id, CancellationToken ct);
    [Post("/pedidos/{id}/carga")] Task<long> CalcularCargaAsync(long id, [Body] CalcularCarga comando, CancellationToken ct);
}

public interface IViagensApi
{
    [Get("/viagens")] Task<Pagina<ViagemResumo>> ViagensAsync(StatusViagem? status, int pagina, int tamanho, CancellationToken ct);
    [Get("/viagens/{id}")] Task<ViagemDto> ViagemAsync(long id, CancellationToken ct);
    [Get("/viagens/{id}/carga")] Task<CargaDto> CargaDaViagemAsync(long id, CancellationToken ct);
    [Post("/viagens/planejar")] Task<PlanoDeViagens> PlanejarViagensAsync([Body] PlanejarViagens comando, CancellationToken ct);
    [Post("/viagens/{id}/sair")] Task SairViagemAsync(long id, CancellationToken ct);
    [Post("/viagens/{id}/entregas/{pedidoId}")] Task EntregarNaViagemAsync(long id, long pedidoId, CancellationToken ct);
    [Delete("/viagens/{id}")] Task DesfazerViagemAsync(long id, CancellationToken ct);
}
