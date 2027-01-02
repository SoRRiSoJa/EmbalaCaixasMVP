using EmbalaCaixasMVP.Domain.Comum;

namespace EmbalaCaixasMVP.Domain.Producao;

/// <param name="Tom">De 1, a mais clara, a 9, a mais escura.</param>
public sealed record TintaUsada(int Unidade, long Id, int Tom);

/// <summary>O que fica montado na máquina depois deste produto, e decide o preparo do próximo. Lista vazia é dado que falta no cadastro.</summary>
public sealed record Montagem(long CaixaId, TipoOnda Onda, long? ComposicaoId, int? ChapaComprimento, int? ChapaLargura, int FardoComprimento, int FardoLargura, IReadOnlyList<TintaUsada> Tintas, IReadOnlyList<long> Facas);

/// <param name="Preparo">Minutos da troca completa.</param>
/// <param name="Correcao">Tempo real dividido pelo previsto, nas etapas já medidas. 1 quando ainda não há medição.</param>
public sealed record MaquinaNaFila(long Id, int Preparo, int? Parcial, int Lavagem, decimal Correcao = 1);

/// <param name="Producao">Minutos previstos, sem o preparo.</param>
/// <param name="Andamento">Já começou e ocupa a máquina: faltam estes minutos.</param>
public sealed record Passo(int Ordem, Operacao Operacoes, long MaquinaId, decimal Producao, bool Andamento = false);

/// <summary>Um produto de um pedido, com o que ainda falta fazer.</summary>
/// <param name="Lugar">Na fila de atendimento.</param>
/// <param name="Prazo">Minutos de trabalho até a hora em que precisa estar pronto. Negativo já passou. Nulo é sem prazo.</param>
/// <param name="Caminhos">O primeiro é o de agora. Os outros são trocas de máquina possíveis.</param>
/// <param name="Parado">Falta papel, faca ou clichê: só o que já começou entra na conta.</param>
public sealed record Servico(long PedidoId, int Lugar, bool Urgente, decimal? Prazo, Montagem Montagem, IReadOnlyList<IReadOnlyList<Passo>> Caminhos, bool Parado = false);

/// <summary>Quanto do preparo é preciso. NENHUM repete o produto.</summary>
public enum TipoPreparo { COMPLETO, PARCIAL, NENHUM }

/// <summary>Uma etapa com hora marcada, em minutos de trabalho a partir de agora.</summary>
public sealed record Marcacao(int Servico, Passo Passo, decimal Inicio, decimal Fim, decimal Preparo, TipoPreparo Tipo, bool Lavagem);

/// <param name="Marcacoes">Na ordem em que começam.</param>
/// <param name="Fins">Quando cada pedido termina. Pedido com produto parado fica de fora.</param>
/// <param name="EsperaUrgente">Soma de quando os urgentes terminam.</param>
/// <param name="Atraso">Soma dos minutos depois do prazo, de todos os pedidos.</param>
/// <param name="Trabalho">Preparo e produção de todas as máquinas.</param>
public sealed record Agenda(IReadOnlyList<Marcacao> Marcacoes, IReadOnlyDictionary<long, decimal> Fins, decimal EsperaUrgente, decimal Atraso, int Atrasados, decimal Preparo, decimal Trabalho, decimal Fim)
{
    /// <summary>Primeiro os urgentes prontos o quanto antes, mesmo com folga no prazo; depois o atraso de todos, depois as horas de máquina e, por fim, terminar cedo.</summary>
    public bool MelhorQue(Agenda outra)
    {
        (decimal, decimal)[] pares = [(EsperaUrgente, outra.EsperaUrgente), (Atraso, outra.Atraso), (Trabalho, outra.Trabalho), (Fins.Values.Sum(), outra.Fins.Values.Sum())];
        // Diferença de segundos é só arredondamento.
        foreach (var (a, b) in pares) if (Math.Abs(a - b) > 0.1m) return a < b;
        return false;
    }
}

/// <param name="Atual">As máquinas de agora, na ordem da fila.</param>
/// <param name="Sugerida">Nunca pior que a atual, nesta simulação.</param>
/// <param name="Caminhos">O caminho escolhido para cada serviço. Zero mantém as máquinas.</param>
public sealed record Programacao(Agenda Atual, Agenda Sugerida, IReadOnlyList<int> Caminhos);

/// <summary>
/// Sugere a ordem de cada máquina. Simula a fábrica etapa por etapa: quando uma máquina fica livre, escolhe entre o que já pode começar.
/// A escolha pesa prazo, tempo e preparo (regra ATCS), com vários pesos; depois experimenta trocar máquinas. Fica a melhor simulação,
/// e a ordem da fila é sempre uma das candidatas.
/// </summary>
public static class Programador
{
    /// <summary>Limite de simulações. É uma contagem, e não um tempo, para o resultado não depender do computador.</summary>
    private const int MaximoSimulacoes = 500;

    private sealed record Regra(double Folga, double Troca, bool UrgenteAntes);

    private static readonly Regra[] Regras = [.. from u in new[] { true, false } from f in new[] { 0.5, 1, 2, 4 } from t in new[] { 0.1, 0.3, 1, 3 } select new Regra(f, t, u)];

    public static Programacao Programar(IReadOnlyList<Servico> servicos, IReadOnlyList<MaquinaNaFila> maquinas)
    {
        var porId = maquinas.ToDictionary(m => m.Id);
        var caminhos = new int[servicos.Count];
        var atual = Simular(servicos, caminhos, porId, null);
        var (melhor, regra, usadas) = Testar(atual, null);

        // Troca de máquina: um serviço por vez, na ordem da fila, enquanto melhorar.
        for (var mudou = true; mudou && usadas < MaximoSimulacoes;)
        {
            mudou = false;
            foreach (var i in Enumerable.Range(0, servicos.Count).Where(i => !servicos[i].Parado && servicos[i].Caminhos.Count > 1).OrderBy(i => servicos[i].Lugar))
                for (var c = 0; c < servicos[i].Caminhos.Count && usadas < MaximoSimulacoes; c++)
                {
                    if (c == caminhos[i]) continue;
                    var antes = caminhos[i];
                    caminhos[i] = c;
                    usadas++;
                    var nova = Simular(servicos, caminhos, porId, regra);
                    if (nova.MelhorQue(melhor)) (melhor, mudou) = (nova, true); else caminhos[i] = antes;
                }
        }
        if (caminhos.Any(c => c > 0)) (melhor, _, _) = Testar(melhor, regra);
        return new(atual, melhor, caminhos);

        (Agenda, Regra?, int) Testar(Agenda melhor, Regra? daMelhor)
        {
            foreach (var r in Regras)
                if (Simular(servicos, caminhos, porId, r) is var a && a.MelhorQue(melhor)) (melhor, daMelhor) = (a, r);
            return (melhor, daMelhor, Regras.Length);
        }
    }

    /// <summary>Preparo entre dois produtos na mesma máquina.</summary>
    public static (decimal Minutos, TipoPreparo Tipo, bool Lavagem) Preparar(MaquinaNaFila m, (Montagem Montagem, Operacao Operacoes)? antes, Montagem agora, Operacao operacoes)
    {
        if (antes is not { } a) return (m.Preparo, TipoPreparo.COMPLETO, false);
        if (a.Montagem.CaixaId == agora.CaixaId && a.Operacoes == operacoes) return (0, TipoPreparo.NENHUM, false);
        var lavagem = m.Lavagem > 0 && operacoes.HasFlag(Operacao.IMPRIMIR) && a.Operacoes.HasFlag(Operacao.IMPRIMIR)
            && agora.Tintas.Any(t => a.Montagem.Tintas.Any(x => x.Unidade == t.Unidade && x.Id != t.Id && x.Tom > t.Tom));
        var parcial = m.Parcial is { } p && p < m.Preparo && Parecido(a.Montagem, a.Operacoes, agora, operacoes);
        return ((parcial ? m.Parcial!.Value : m.Preparo) + (lavagem ? m.Lavagem : 0), parcial ? TipoPreparo.PARCIAL : TipoPreparo.COMPLETO, lavagem);
    }

    /// <summary>A montagem serve em parte: tudo o que esta etapa usa já está na máquina. Dado que falta no cadastro não conta como igual.</summary>
    private static bool Parecido(Montagem a, Operacao antes, Montagem b, Operacao operacoes) => operacoes.Separar().All(o => antes.HasFlag(o) && o switch
    {
        Operacao.ONDULAR => a.ComposicaoId is not null && a.ComposicaoId == b.ComposicaoId,
        Operacao.IMPRIMIR => b.Tintas.Count > 0 && b.Tintas.All(t => a.Tintas.Any(x => x.Unidade == t.Unidade && x.Id == t.Id)),
        Operacao.CORTE_VINCO => b.Facas.Count > 0 && b.Facas.Any(a.Facas.Contains),
        Operacao.AMARRAR or Operacao.PALETIZAR => (a.FardoComprimento, a.FardoLargura) == (b.FardoComprimento, b.FardoLargura),
        _ => b.ChapaComprimento is not null && (a.ChapaComprimento, a.ChapaLargura) == (b.ChapaComprimento, b.ChapaLargura)
    });

    /// <param name="regra">Nula segue a ordem da fila.</param>
    private static Agenda Simular(IReadOnlyList<Servico> servicos, int[] caminhos, Dictionary<long, MaquinaNaFila> maquinas, Regra? regra)
    {
        var livre = new Dictionary<long, decimal>();
        var montada = new Dictionary<long, (Montagem, Operacao)>();
        var (passos, proximo, pronto, resta) = (new IReadOnlyList<Passo>[servicos.Count], new int[servicos.Count], new decimal[servicos.Count], new decimal[servicos.Count]);
        var feitas = new List<Marcacao>();
        for (var i = 0; i < servicos.Count; i++)
        {
            passos[i] = servicos[i].Caminhos[caminhos[i]];
            // O que já começou ocupa a máquina desde agora.
            foreach (var p in passos[i].Where(p => p.Andamento))
            {
                var fim = p.Producao * maquinas[p.MaquinaId].Correcao;
                livre[p.MaquinaId] = Math.Max(livre.GetValueOrDefault(p.MaquinaId), fim);
                montada[p.MaquinaId] = (servicos[i].Montagem, p.Operacoes);
                pronto[i] = Math.Max(pronto[i], fim);
                feitas.Add(new(i, p, 0, fim, 0, TipoPreparo.NENHUM, false));
            }
            passos[i] = servicos[i].Parado ? [] : [.. passos[i].Where(p => !p.Andamento)];
            resta[i] = passos[i].Sum(p => p.Producao * maquinas[p.MaquinaId].Correcao);
        }
        var pendentes = Enumerable.Range(0, servicos.Count).Where(i => passos[i].Count > 0).ToHashSet();
        var total = passos.Sum(p => p.Count);
        var mediaTempo = total == 0 ? 1 : (double)Math.Max(1, resta.Sum() / total);
        var mediaPreparo = total == 0 ? 1 : (double)Math.Max(1, passos.SelectMany(p => p).Sum(p => maquinas[p.MaquinaId].Preparo) / (decimal)total);

        while (pendentes.Count > 0)
        {
            // A máquina que pode começar antes, e quando.
            var (hora, maquina) = pendentes.GroupBy(i => passos[i][proximo[i]].MaquinaId).Select(g => (Hora: Math.Max(livre.GetValueOrDefault(g.Key), g.Min(i => pronto[i])), Id: g.Key)).Min();
            var m = maquinas[maquina];
            (int I, double Nota, decimal Preparo, TipoPreparo Tipo, bool Lavagem)? escolhida = null;
            foreach (var i in pendentes)
            {
                var (s, p) = (servicos[i], passos[i][proximo[i]]);
                if (p.MaquinaId != maquina || pronto[i] > hora) continue;
                var (preparo, tipo, lavagem) = Preparar(m, montada.TryGetValue(maquina, out var a) ? a : null, s.Montagem, p.Operacoes);
                var nota = regra is null ? 0 : Nota(regra, s, (double)(p.Producao * m.Correcao), (double)preparo, (double)hora, (double)resta[i], mediaTempo, mediaPreparo);
                if (escolhida is not { } e || nota > e.Nota || (nota == e.Nota && (s.Lugar, i).CompareTo((servicos[e.I].Lugar, e.I)) < 0)) escolhida = (i, nota, preparo, tipo, lavagem);
            }
            var (k, _, minutos, doTipo, comLavagem) = escolhida!.Value;
            var passo = passos[k][proximo[k]];
            var producao = passo.Producao * m.Correcao;
            var termina = hora + minutos * m.Correcao + producao;
            feitas.Add(new(k, passo, hora, termina, minutos * m.Correcao, doTipo, comLavagem));
            (livre[maquina], pronto[k], montada[maquina]) = (termina, termina, (servicos[k].Montagem, passo.Operacoes));
            resta[k] -= producao;
            if (++proximo[k] == passos[k].Count) pendentes.Remove(k);
        }

        var parados = servicos.Where(s => s.Parado).Select(s => s.PedidoId).ToHashSet();
        var fins = new Dictionary<long, decimal>();
        var (urgente, atraso, atrasados) = (0m, 0m, 0);
        foreach (var g in servicos.Select((s, i) => (Servico: s, Fim: pronto[i])).Where(x => !parados.Contains(x.Servico.PedidoId)).GroupBy(x => x.Servico.PedidoId))
        {
            var fim = fins[g.Key] = g.Max(x => x.Fim);
            var s = g.First().Servico;
            if (s.Urgente) urgente += fim;
            if (s.Prazo is not { } prazo || fim <= prazo) continue;
            atraso += fim - prazo;
            atrasados++;
        }
        return new([.. feitas.OrderBy(f => f.Inicio).ThenBy(f => f.Passo.MaquinaId).ThenBy(f => f.Fim)], fins, urgente, atraso, atrasados, feitas.Sum(f => f.Preparo), feitas.Sum(f => f.Fim - f.Inicio), feitas.Count == 0 ? 0 : feitas.Max(f => f.Fim));
    }

    /// <summary>ATCS: serviço curto vale mais, cai com a folga até o prazo e com o preparo que exige. Em logaritmo, para não zerar com folga grande.</summary>
    private static double Nota(Regra r, Servico s, double producao, double preparo, double hora, double resta, double mediaTempo, double mediaPreparo)
    {
        // Sem prazo, conta como um prazo distante.
        var folga = s.Prazo is { } p ? Math.Max((double)p - resta - hora, 0) : 20 * mediaTempo;
        return Math.Log((s.Urgente ? 3 : 1) / Math.Max(1, producao)) - folga / (r.Folga * mediaTempo) - preparo / (r.Troca * mediaPreparo) + (r.UrgenteAntes && s.Urgente ? 1e6 : 0);
    }
}
