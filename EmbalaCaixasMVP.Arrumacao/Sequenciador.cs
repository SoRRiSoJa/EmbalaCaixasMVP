namespace EmbalaCaixasMVP.Arrumacao;

internal readonly record struct Passo(Colocado Colocado, int Parede, int Nivel);

/// <summary>Ordem em que uma pessoa consegue carregar: o fundo antes da porta e o de baixo antes do de cima.</summary>
internal static class Sequenciador
{
    /// <param name="entregas">Parada em que cada tipo desce. Cada parede leva fardos de uma parada só.</param>
    public static List<Passo> Ordenar(IReadOnlyList<Colocado> itens, IReadOnlyList<int> entregas)
    {
        var n = itens.Count;
        var parede = Paredes(itens, entregas);
        var depois = new List<int>[n];
        var espera = new int[n];
        var nivel = new int[n];
        for (var i = 0; i < n; i++) depois[i] = [];
        for (var i = 0; i < n; i++)
            for (var j = 0; j < n; j++)
                if (i != j && Antes(itens[i], itens[j])) { depois[i].Add(j); espera[j]++; }

        // Uma fila por tipo de fardo: quem carrega termina o que dá de uma caixa antes de buscar outra no estoque.
        var filas = itens.Select(i => i.Tipo).Distinct().ToDictionary(t => t, _ => new PriorityQueue<int, (int, int, int, int)>());
        (int, int, int, int) Prioridade(int i) => (parede[i], itens[i].Y, itens[i].Z, itens[i].X);
        void Liberar(int i) => filas[itens[i].Tipo].Enqueue(i, Prioridade(i));
        for (var i = 0; i < n; i++) if (espera[i] == 0) Liberar(i);

        var ordem = new List<int>(n);
        var feito = new bool[n];
        while (ordem.Count < n)
        {
            var livres = filas.Values.Where(f => f.Count > 0).Select(f => f.Peek()).ToList();
            int i;
            // Bloqueio em círculo é possível em teoria. Nesse caso segue o mais fundo e mais baixo.
            if (livres.Count == 0) i = Enumerable.Range(0, n).Where(k => !feito[k]).MinBy(k => (itens[k].Y, itens[k].X, itens[k].Z));
            else
            {
                var fundo = livres.Min(k => parede[k]);
                i = livres.Where(k => parede[k] == fundo).MinBy(k => (ordem.Count > 0 && itens[k].Tipo == itens[ordem[^1]].Tipo ? 0 : 1, Prioridade(k)));
                filas[itens[i].Tipo].Dequeue();
            }
            if (feito[i]) continue;
            feito[i] = true;
            ordem.Add(i);
            foreach (var j in depois[i])
            {
                // Quem depende de um item de outra parede não pode ser carregado antes dela.
                parede[j] = Math.Max(parede[j], parede[i]);
                if (Sobre(itens[i], itens[j])) nivel[j] = Math.Max(nivel[j], nivel[i] + 1);
                if (--espera[j] == 0) Liberar(j);
            }
        }

        var numeros = parede.Distinct().Order().Select((p, k) => (p, k)).ToDictionary(x => x.p, x => x.k + 1);
        return [.. ordem.Select((i, posicao) => (i, posicao)).OrderBy(x => parede[x.i]).ThenBy(x => x.posicao).Select(x => new Passo(itens[x.i], numeros[parede[x.i]], nivel[x.i] + 1))];
    }

    /// <summary>Fatias naturais da carga: cada uma vai até onde alcança o fardo mais comprido que começa nela.</summary>
    private static int[] Paredes(IReadOnlyList<Colocado> itens, IReadOnlyList<int> entregas)
    {
        var parede = new int[itens.Count];
        int numero = 0, limite = -1, entrega = -1;
        foreach (var grupo in Enumerable.Range(0, itens.Count).GroupBy(i => (Entrega: entregas[itens[i].Tipo], itens[i].X)).OrderByDescending(g => g.Key.Entrega).ThenBy(g => g.Key.X))
        {
            if (grupo.Key.Entrega != entrega) (entrega, limite) = (grupo.Key.Entrega, -1);
            if (grupo.Key.X >= limite) { numero++; limite = grupo.Max(i => itens[i].FimX); }
            foreach (var i in grupo) parede[i] = numero;
        }
        return parede;
    }

    private static bool Antes(Colocado a, Colocado b) =>
        (a.FimX <= b.X && Cruza(a.Y, a.FimY, b.Y, b.FimY) && Cruza(a.Z, a.FimZ, b.Z, b.FimZ))
        || (a.FimY <= b.Y && Cruza(a.X, a.FimX, b.X, b.FimX) && Cruza(a.Z, a.FimZ, b.Z, b.FimZ));

    private static bool Sobre(Colocado baixo, Colocado cima) =>
        baixo.FimY == cima.Y && Cruza(baixo.X, baixo.FimX, cima.X, cima.FimX) && Cruza(baixo.Z, baixo.FimZ, cima.Z, cima.FimZ);

    private static bool Cruza(int a, int fimA, int b, int fimB) => a < fimB && b < fimA;
}
