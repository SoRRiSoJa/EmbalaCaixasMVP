using EmbalaCaixasMVP.Domain.Comum;

namespace EmbalaCaixasMVP.Domain.Pedidos;

public sealed class Pedido
{
    public long Id { get; init; }
    public long ClienteId { get; init; }
    public StatusPedido Status { get; private set; }

    public Resultado<Nada> PodeEditar() => Status == StatusPedido.RASCUNHO ? Nada.Valor : Recusa("alterado", "Só um rascunho pode ser alterado");
    public Resultado<Nada> PodePlanejar() => Status == StatusPedido.CONFIRMADO ? Nada.Valor : Recusa("planejado", "A carga só é calculada para pedido confirmado");

    public Resultado<Nada> Confirmar() => Mudar(StatusPedido.CONFIRMADO, "Só um rascunho ou um pedido na fila pode ser confirmado", StatusPedido.RASCUNHO, StatusPedido.NA_FILA);
    public Resultado<Nada> Enfileirar() => Mudar(StatusPedido.NA_FILA, "Só um rascunho entra na fila de produção", StatusPedido.RASCUNHO);
    public Resultado<Nada> SairDaFila() => Mudar(StatusPedido.RASCUNHO, "Só um pedido na fila de produção volta a rascunho", StatusPedido.NA_FILA);
    public Resultado<Nada> Entregar() => Mudar(StatusPedido.ENTREGUE, "Só um pedido expedido pode ser entregue", StatusPedido.EXPEDIDO);
    public Resultado<Nada> Cancelar() => Mudar(StatusPedido.CANCELADO, "Depois de expedido, o pedido não pode ser cancelado", StatusPedido.RASCUNHO, StatusPedido.NA_FILA, StatusPedido.CONFIRMADO);

    /// <param name="fardosDeFora">Fardos que a carga atual não conseguiu alocar. Nulo quando não há carga calculada.</param>
    public Resultado<Nada> Expedir(int? fardosDeFora) => fardosDeFora switch
    {
        _ when Status != StatusPedido.CONFIRMADO => Recusa("expedido", "Só um pedido confirmado pode ser expedido"),
        null => Erro.Regra("sem_carga", "Calcule a carga antes de expedir."),
        > 0 => Erro.Regra("carga_incompleta", $"{fardosDeFora} fardos ficaram fora dos veículos. Inclua mais veículos e recalcule a carga."),
        _ => Mudar(StatusPedido.EXPEDIDO, "", StatusPedido.CONFIRMADO)
    };

    private Resultado<Nada> Mudar(StatusPedido novo, string motivo, params StatusPedido[] de)
    {
        if (!de.Contains(Status)) return Recusa(novo.ToString().ToLowerInvariant(), motivo);
        Status = novo;
        return Nada.Valor;
    }

    private Erro Recusa(string acao, string motivo) => Erro.Conflito($"pedido_nao_{acao}", $"{motivo}. Este está {Nome(Status)}.");

    private static string Nome(StatusPedido s) => s switch
    {
        StatusPedido.RASCUNHO => "em rascunho", StatusPedido.NA_FILA => "na fila de produção", StatusPedido.CONFIRMADO => "confirmado", StatusPedido.EXPEDIDO => "expedido", StatusPedido.ENTREGUE => "entregue", _ => "cancelado"
    };
}
