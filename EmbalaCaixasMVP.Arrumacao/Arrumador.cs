namespace EmbalaCaixasMVP.Arrumacao;

internal sealed record Arranjo(IReadOnlyList<Colocado> Colocados, int[] Restam, long Volume, int ComprimentoUsado);

/// <summary>Arruma o máximo possível em um espaço: EB-AFIT, assentamento e complemento dos vãos.</summary>
internal static class Arrumador
{
    private const int Finalistas = 4;

    public static Arranjo Arrumar(Espaco espaco, long capacidadeGramas, int portaLargura, int portaAltura, Item[] itens, int[] quantidades, double apoioMinimo, CancellationToken ct)
    {
        var cabem = itens.Select(i => i.Para(espaco, portaLargura, portaAltura)).ToArray();
        var disponiveis = quantidades.Select((q, i) => cabem[i] is null ? 0 : q).ToArray();
        if (disponiveis.Sum() == 0) return new([], [.. quantidades], 0, 0);

        // Sem esqueleto, o complemento sozinho monta colunas alinhadas: perde volume, mas quase nada é recusado por falta de apoio.
        var esqueletos = new EbAfit(espaco, cabem, disponiveis).Gerar(ct)
            .Select(e => (Lista: e, Volume: e.Sum(c => cabem[c.Tipo]!.Volume), Fim: e.Count == 0 ? 0 : e.Max(c => c.FimX)))
            .OrderByDescending(e => e.Volume).ThenBy(e => e.Fim).DistinctBy(e => (e.Volume, e.Fim, e.Lista.Count)).Take(Finalistas)
            .Select(e => e.Lista).Append([]);

        Arranjo? melhor = null;
        foreach (var esqueleto in esqueletos)
        {
            var arranjo = Assentar(esqueleto, espaco, capacidadeGramas, cabem, quantidades, disponiveis, apoioMinimo, ct);
            // Mais volume primeiro. Empatado, a carga mais curta: sobra um vão só, junto da porta.
            if (melhor is null || arranjo.Volume > melhor.Volume || (arranjo.Volume == melhor.Volume && arranjo.ComprimentoUsado < melhor.ComprimentoUsado)) melhor = arranjo;
        }
        return melhor!;
    }

    private static Arranjo Assentar(List<Colocado> esqueleto, Espaco espaco, long capacidade, Item?[] itens, int[] quantidades, int[] disponiveis, double apoioMinimo, CancellationToken ct)
    {
        var montagem = new Montagem(espaco, capacidade, apoioMinimo, itens);
        int[] restam = [.. disponiveis];
        foreach (var c in esqueleto.OrderBy(c => c.Y).ThenBy(c => c.X).ThenBy(c => c.Z))
            if (montagem.Colocar(c.Tipo, c.Tamanho, c.X, c.Z)) restam[c.Tipo]--;

        Completar(montagem, itens, restam, ct);
        var sobra = quantidades.Select((q, i) => itens[i] is null ? q : restam[i]).ToArray();
        return new([.. montagem.Colocados], sobra, montagem.Volume, montagem.ComprimentoUsado);
    }

    /// <summary>Tenta cada tipo, do maior para o menor, nos cantos formados pelo que já está carregado, do fundo para a porta.</summary>
    private static void Completar(Montagem montagem, Item?[] itens, int[] restam, CancellationToken ct)
    {
        var ordem = Comparer<(int X, int Z)>.Create((a, b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Z.CompareTo(b.Z));
        foreach (var tipo in Enumerable.Range(0, itens.Length).Where(i => restam[i] > 0).OrderByDescending(i => itens[i]!.Volume).ThenByDescending(i => itens[i]!.Base))
        {
            var pontos = new SortedSet<(int X, int Z)>(ordem) { (0, 0) };
            foreach (var c in montagem.Colocados) Cantos(pontos, c);
            // Um ponto recusado só piora com a pilha crescendo, então cada um é tentado até falhar e nunca mais.
            while (restam[tipo] > 0 && pontos.Count > 0)
            {
                ct.ThrowIfCancellationRequested();
                var p = pontos.Min;
                var entrou = false;
                foreach (var o in itens[tipo]!.Orientacoes)
                {
                    if (!montagem.Colocar(tipo, o, p.X, p.Z)) continue;
                    restam[tipo]--;
                    entrou = true;
                    Cantos(pontos, montagem.Colocados[^1]);
                    break;
                }
                if (!entrou) pontos.Remove(p);
            }
        }
    }

    private static void Cantos(SortedSet<(int X, int Z)> pontos, Colocado c)
    {
        pontos.Add((c.X, c.Z));
        pontos.Add((c.FimX, c.Z));
        pontos.Add((c.X, c.FimZ));
        pontos.Add((c.FimX, 0));
    }
}
