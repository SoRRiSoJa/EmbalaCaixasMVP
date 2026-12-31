using EmbalaCaixasMVP.Domain.Comum;

namespace EmbalaCaixasMVP.Domain.Viagens;

/// <summary>Um veículo que sai da fábrica, entrega em um ou mais clientes e volta.</summary>
public sealed class Viagem
{
    public long Id { get; init; }
    public long VeiculoId { get; init; }
    public StatusViagem Status { get; private set; }

    public Resultado<Nada> PodeDesfazer() => Status == StatusViagem.PLANEJADA ? Nada.Valor : Recusa("desfeita", "Só uma viagem planejada pode ser desfeita");
    public Resultado<Nada> Sair() => Mudar(StatusViagem.EM_ROTA, StatusViagem.PLANEJADA, "Só uma viagem planejada pode sair");
    public Resultado<Nada> PodeEntregar() => Status == StatusViagem.EM_ROTA ? Nada.Valor : Recusa("entregue", "A entrega só é registrada com a viagem em rota");
    public Resultado<Nada> Concluir() => Mudar(StatusViagem.CONCLUIDA, StatusViagem.EM_ROTA, "Só uma viagem em rota pode ser concluída");

    private Resultado<Nada> Mudar(StatusViagem novo, StatusViagem de, string motivo)
    {
        if (Status != de) return Recusa(novo.ToString().ToLowerInvariant(), motivo);
        Status = novo;
        return Nada.Valor;
    }

    private Erro Recusa(string acao, string motivo) =>
        Erro.Conflito($"viagem_nao_{acao}", $"{motivo}. Esta está {Status switch { StatusViagem.PLANEJADA => "planejada", StatusViagem.EM_ROTA => "em rota", _ => "concluída" }}.");
}
