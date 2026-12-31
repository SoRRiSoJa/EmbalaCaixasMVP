namespace EmbalaCaixasMVP.Arrumacao;

/// <summary>
/// Monta pilhas do mesmo fardo e encaixa as bases no piso (MaxRects). Quando é o empilhamento que limita, o piso acaba antes do volume,
/// e as camadas do EB-AFIT deixam vãos no chão. Aqui cada sorteio experimenta outra ordem e outro critério de encaixe.
/// </summary>
internal static class Pilhas
{
    private readonly record struct Livre(int X, int Z, int Comprimento, int Largura)
    {
        public int FimX => X + Comprimento;
        public int FimZ => Z + Largura;
        public bool Contem(Livre o) => X <= o.X && Z <= o.Z && FimX >= o.FimX && FimZ >= o.FimZ;
    }

    public static List<Colocado> Gerar(Espaco espaco, Item?[] itens, int[] quantidades, Random sorteio)
    {
        var pilhas = new List<(int Tipo, Orientacao[] Bases, int Fardos, double Nota)>();
        for (var tipo = 0; tipo < itens.Length; tipo++)
        {
            if (itens[tipo] is not { } item || quantidades[tipo] == 0) continue;
            // As duas posições de mesma altura são a mesma pilha, girada no piso.
            var alturas = item.Orientacoes.GroupBy(o => o.Y).ToList();
            var bases = alturas[sorteio.Next(alturas.Count)].ToArray();
            var niveis = (int)Math.Min(espaco.Y / bases[0].Y, item.PesoSuportado / item.Peso + 1);
            if (niveis == 0) continue;
            for (var resta = quantidades[tipo]; resta > 0; resta -= niveis)
                pilhas.Add((tipo, bases, Math.Min(resta, niveis), (long)bases[0].X * bases[0].Z * (0.6 + sorteio.NextDouble() * 0.8) * (resta < niveis ? 0.5 : 1)));
        }

        var peloFundo = sorteio.Next(2) == 0;
        var livres = new List<Livre> { new(0, 0, espaco.X, espaco.Z) };
        var colocados = new List<Colocado>();
        foreach (var p in pilhas.OrderByDescending(p => p.Nota))
        {
            (Livre Lugar, Orientacao Base, (long, long) Nota)? melhor = null;
            foreach (var l in livres)
                foreach (var b in p.Bases)
                {
                    if (b.X > l.Comprimento || b.Z > l.Largura) continue;
                    long folga = Math.Min(l.Comprimento - b.X, l.Largura - b.Z);
                    (long, long) nota = peloFundo ? (l.X + b.X, folga) : (folga, l.X);
                    if (melhor is null || nota.CompareTo(melhor.Value.Nota) < 0) melhor = (l, b, nota);
                }
            if (melhor is not var (lugar, girada, _)) continue;
            for (var n = 0; n < p.Fardos; n++) colocados.Add(new(p.Tipo, lugar.X, n * girada.Y, lugar.Z, girada));
            livres = Cortar(livres, new(lugar.X, lugar.Z, girada.X, girada.Z));
        }
        return colocados;
    }

    /// <summary>Tira a base ocupada dos retângulos livres. Eles se sobrepõem de propósito: cada um é o maior possível.</summary>
    private static List<Livre> Cortar(List<Livre> livres, Livre usado)
    {
        var novos = new List<Livre>();
        foreach (var l in livres)
        {
            if (usado.X >= l.FimX || usado.FimX <= l.X || usado.Z >= l.FimZ || usado.FimZ <= l.Z) { novos.Add(l); continue; }
            if (usado.X > l.X) novos.Add(l with { Comprimento = usado.X - l.X });
            if (usado.FimX < l.FimX) novos.Add(l with { X = usado.FimX, Comprimento = l.FimX - usado.FimX });
            if (usado.Z > l.Z) novos.Add(l with { Largura = usado.Z - l.Z });
            if (usado.FimZ < l.FimZ) novos.Add(l with { Z = usado.FimZ, Largura = l.FimZ - usado.FimZ });
        }
        return [.. novos.Where((a, i) => !novos.Where((b, j) => i != j && b.Contem(a) && (a != b || j < i)).Any())];
    }
}
