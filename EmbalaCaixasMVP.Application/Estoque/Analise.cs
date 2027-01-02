using EmbalaCaixasMVP.Application.Producao;
using EmbalaCaixasMVP.Domain.Estoque;

namespace EmbalaCaixasMVP.Application.Estoque;

/// <summary>Situação de um produto, em fardos, ou de um papel, em quilos.</summary>
public sealed record ItemAnalise
{
    public long Id { get; init; }
    public string Codigo { get; init; } = "";
    public string Descricao { get; init; } = "";
    public int Saldo { get; init; }
    /// <summary>Sem o reservado e sem o bloqueado.</summary>
    public int Livre { get; init; }
    /// <summary>O que a fila de produção ainda precisa. No papel, sai da composição da chapa.</summary>
    public int Falta { get; init; }
    public int Minimo { get; init; }
    public int PrazoDias { get; init; }
    // Saldo por idade, contada da fabricação ou da chegada.
    public int Ate30 { get; init; }
    public int De31a90 { get; init; }
    public int Mais90 { get; init; }
    public DateOnly? MaisAntigo { get; init; }

    /// <summary>O que saiu nos últimos 90 dias.</summary>
    public long Saida { get; init; }
    public DateTime? UltimaSaida { get; init; }
    public ClasseGiro Classe { get; init; }
    /// <summary>Mínimo calculado pelo consumo. Nulo com pouco histórico.</summary>
    public int? Sugerido { get; init; }
    /// <summary>Dias que o livre dura no ritmo atual.</summary>
    public int? CoberturaDias { get; init; }

    public bool AbaixoDoMinimo => Livre < Minimo;
    /// <summary>Quanto falta para atender a fila e voltar ao mínimo.</summary>
    public int Repor => Math.Max(0, Falta + Minimo - Livre);
    /// <summary>Há saldo velho e nada saiu em 90 dias.</summary>
    public bool Parado => Mais90 > 0 && Saida == 0;
}

public sealed record AnaliseEstoque(IReadOnlyList<ItemAnalise> Produtos, IReadOnlyList<ItemAnalise> Papeis);

/// <summary>Saídas de um item na janela. Peso em quilos, para comparar produtos diferentes.</summary>
public sealed record SaidaItem
{
    public long Id { get; init; }
    public long Soma { get; init; }
    public decimal Quadrados { get; init; }
    public int Dias { get; init; }
    public decimal Peso { get; init; }
}

public interface IAnaliseRepository
{
    Task<IReadOnlyList<ItemAnalise>> ItensAsync(AlvoContagem alvo, DateOnly hoje, CancellationToken ct);
    /// <summary>Produtos ou papéis com saída desde a data.</summary>
    Task<IReadOnlyList<SaidaItem>> SaidasAsync(AlvoContagem alvo, DateTimeOffset desde, CancellationToken ct);
}

public sealed record AnalisarEstoque : IQuery<AnaliseEstoque>;

public sealed class AnaliseHandler(IAnaliseRepository analise, MateriaisServico materiais, IRelogio relogio) : IRequestHandler<AnalisarEstoque, Resultado<AnaliseEstoque>>
{
    public async Task<Resultado<AnaliseEstoque>> Handle(AnalisarEstoque q, CancellationToken ct) =>
        new AnaliseEstoque(await MontarAsync(AlvoContagem.LOTES, null, ct), await MontarAsync(AlvoContagem.BOBINAS, (await materiais.FilaAsync(ct)).Papeis.ToDictionary(p => p.Id, p => p.Precisa), ct));

    private async Task<IReadOnlyList<ItemAnalise>> MontarAsync(AlvoContagem alvo, Dictionary<long, int>? faltas, CancellationToken ct)
    {
        var itens = await analise.ItensAsync(alvo, relogio.Hoje, ct);
        var saidas = (await analise.SaidasAsync(alvo, relogio.Agora.AddDays(-Giro.Janela), ct)).ToDictionary(s => s.Id);
        var classes = Giro.Classificar(itens.Select(i => (i.Id, saidas.GetValueOrDefault(i.Id)?.Peso ?? 0)));
        return [.. itens.Select(i =>
        {
            var s = saidas.GetValueOrDefault(i.Id) ?? new();
            return i with { Falta = faltas is null ? i.Falta : faltas.GetValueOrDefault(i.Id), Saida = s.Soma, Classe = classes[i.Id], Sugerido = Giro.PontoDeReposicao(s.Soma, s.Quadrados, s.Dias, i.PrazoDias), CoberturaDias = Giro.Cobertura(i.Livre, s.Soma) };
        })];
    }
}
