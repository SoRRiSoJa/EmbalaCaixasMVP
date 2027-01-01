using EmbalaCaixasMVP.Application.Cadastros;
using EmbalaCaixasMVP.Application.Cargas;
using EmbalaCaixasMVP.Application.Estoque;
using EmbalaCaixasMVP.Application.Pedidos;

namespace EmbalaCaixasMVP.Application.Viagens;

public sealed class ViagensHandler(PlanoServico plano, IViagemRepository viagens, IPedidoRepository pedidos, ICargaRepository cargas, IVeiculoRepository veiculos, IEstoqueRepository estoque, IOutbox outbox, IUsuarioAtual usuario) :
    IRequestHandler<ListarViagens, Resultado<Pagina<ViagemResumo>>>, IRequestHandler<ObterViagem, Resultado<ViagemDto>>, IRequestHandler<ObterCargaDaViagem, Resultado<CargaDto>>, IRequestHandler<PlanejarViagens, Resultado<PlanoDeViagens>>,
    IRequestHandler<DesfazerViagem, Resultado<Nada>>, IRequestHandler<SairViagem, Resultado<Nada>>, IRequestHandler<EntregarNaViagem, Resultado<Nada>>
{
    public async Task<Resultado<Pagina<ViagemResumo>>> Handle(ListarViagens q, CancellationToken ct) => await viagens.ListarAsync(q.Status, q.Paginacao, ct);
    public async Task<Resultado<ViagemDto>> Handle(ObterViagem q, CancellationToken ct) => await viagens.ObterAsync(q.Id, ct) is { } v ? v : Erro.NaoEncontrado("Viagem");
    public async Task<Resultado<CargaDto>> Handle(ObterCargaDaViagem q, CancellationToken ct) => await cargas.ObterDaViagemAsync(q.Id, ct) is { } c ? c : Erro.NaoEncontrado("Carga");
    public Task<Resultado<PlanoDeViagens>> Handle(PlanejarViagens c, CancellationToken ct) => plano.PlanejarAsync(c, ct);

    public async Task<Resultado<Nada>> Handle(DesfazerViagem c, CancellationToken ct)
    {
        if (await viagens.TravarAsync(c.Id, ct) is not { } viagem) return Erro.NaoEncontrado("Viagem");
        if (viagem.PodeDesfazer() is { Sucesso: false } recusa) return recusa;
        var dela = await viagens.PedidosAsync(c.Id, ct);
        await viagens.ExcluirAsync(c.Id, ct);
        // Cada pedido volta a ter a sua própria carga, calculada em segundo plano.
        foreach (var (pedido, _) in dela) await outbox.PublicarAsync(new PedidoConfirmado(pedido), ct);
        return Nada.Valor;
    }

    public async Task<Resultado<Nada>> Handle(SairViagem c, CancellationToken ct)
    {
        if (await viagens.TravarAsync(c.Id, ct) is not { } viagem) return Erro.NaoEncontrado("Viagem");
        if (viagem.Sair() is { Sucesso: false } recusa) return recusa;
        long[] ids = [.. (await viagens.PedidosAsync(c.Id, ct)).Select(p => p.PedidoId)];
        foreach (var id in ids)
        {
            var pedido = (await pedidos.TravarAsync(id, ct))!;
            if (pedido.Expedir(0) is { Sucesso: false } erro) return erro;
            await pedidos.GravarStatusAsync(pedido, ct);
        }
        var veiculo = (await veiculos.TravarAsync(viagem.VeiculoId, ct))!;
        if (!veiculo.Ativo || veiculo.Situacao != SituacaoVeiculo.DISPONIVEL) return Erro.Regra("veiculo_indisponivel", $"Veículo indisponível: {veiculo.Placa}. Desfaça a viagem e planeje com outro.");
        await veiculos.MudarSituacaoAsync([veiculo.Id], SituacaoVeiculo.EM_VIAGEM, ct);
        if (await PedidosHandler.BaixarAsync(ids, pedidos, estoque, usuario.Id, ct) is { Sucesso: false } bloqueado) return bloqueado;
        await viagens.GravarStatusAsync(viagem, ct);
        return Nada.Valor;
    }

    public async Task<Resultado<Nada>> Handle(EntregarNaViagem c, CancellationToken ct)
    {
        if (await viagens.TravarAsync(c.Id, ct) is not { } viagem) return Erro.NaoEncontrado("Viagem");
        if (viagem.PodeEntregar() is { Sucesso: false } recusa) return recusa;
        var dela = await viagens.PedidosAsync(c.Id, ct);
        if (dela.All(p => p.PedidoId != c.PedidoId)) return Erro.NaoEncontrado("Pedido nesta viagem");
        var pedido = (await pedidos.TravarAsync(c.PedidoId, ct))!;
        if (pedido.Entregar() is { Sucesso: false } erro) return erro;
        await pedidos.GravarStatusAsync(pedido, ct);
        await viagens.EntregarAsync(c.Id, c.PedidoId, ct);
        if (dela.Any(p => !p.Entregue && p.PedidoId != c.PedidoId)) return Nada.Valor;

        viagem.Concluir();
        await viagens.GravarStatusAsync(viagem, ct);
        // Quem foi para a oficina no meio da viagem continua lá.
        if (await veiculos.TravarAsync(viagem.VeiculoId, ct) is { Situacao: SituacaoVeiculo.EM_VIAGEM } v) await veiculos.MudarSituacaoAsync([v.Id], SituacaoVeiculo.DISPONIVEL, ct);
        return Nada.Valor;
    }
}
