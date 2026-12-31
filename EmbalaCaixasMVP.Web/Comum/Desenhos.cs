using System.Globalization;
using System.Text;
using EmbalaCaixasMVP.Application.Cargas;
using Microsoft.AspNetCore.Html;

namespace EmbalaCaixasMVP.Web.Comum;

/// <summary>Desenhos da carga em SVG, para a tela do pedido e para o papel. As medidas do desenho são os milímetros reais.</summary>
public static class Desenhos
{
    private const string Contorno = "#17211d", Madeira = "#a07a4c";

    private static string N(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);

    /// <summary>Vista do lado esquerdo do veículo, com a cabine à esquerda.</summary>
    public static IHtmlContent Lateral(CargaVeiculoDto v, Func<long, string> cor, bool numerar = false)
    {
        int c = v.Comprimento, a = v.Altura, cabine = Math.Min(1700, c / 3), roda = 420, topo = numerar ? 420 : 60;
        var s = new StringBuilder($"<svg class='lateral-svg' viewBox='{-cabine - 80} {-topo} {c + cabine + 160} {a + topo + roda * 2 + 80}' role='img' aria-label='{WebUtility(v.Descricao)} visto de lado, com {v.Fardos.Count} fardos em {v.Paredes} paredes'>");
        s.Append($"<path d='M{-cabine} {a + 250}V{a - 900}l{cabine / 3} -750H-60V{a + 250}z' fill='#dfe5e1' stroke='{Contorno}' stroke-width='16'/><path d='M{-cabine + 150} {a - 850}l{cabine / 4} -560H{-cabine / 3}v560z' fill='#fff' stroke='{Contorno}' stroke-width='10'/>");
        s.Append($"<rect x='0' y='0' width='{c}' height='{a}' fill='#fff' stroke='{Contorno}' stroke-width='22'/><rect x='{-60}' y='{a}' width='{c + 60}' height='110' fill='{Contorno}'/>");
        foreach (var p in v.Paletes.OrderByDescending(p => p.Z).DistinctBy(p => p.X)) s.Append($"<rect x='{p.X}' y='{a - p.AlturaBase}' width='{p.TamanhoX}' height='{p.AlturaBase}' fill='{Madeira}'/>");
        // De longe para perto. Quem fica exatamente atrás de outro não precisa ser desenhado.
        foreach (var f in v.Fardos.OrderBy(f => f.Z).DistinctBy(f => (f.X, f.Y, f.TamanhoX, f.TamanhoY)).Reverse()) s.Append(Retangulo(f.X, a - f.Y - f.TamanhoY, f.TamanhoX, f.TamanhoY, cor(f.CaixaId)));
        foreach (var x in (int[])[-cabine / 2, c - Math.Min(900, c / 4), c - Math.Min(900, c / 4) - 900 * (c > 6000 ? 1 : 0)]) s.Append($"<circle cx='{x}' cy='{a + roda}' r='{roda - 40}' fill='#2b3531'/><circle cx='{x}' cy='{a + roda}' r='150' fill='#cfd6d2'/>");
        if (numerar)
            foreach (var g in v.Fardos.GroupBy(f => f.Parede))
            {
                int x0 = g.Min(f => f.X), x1 = g.Max(f => f.X + f.TamanhoX);
                s.Append($"<path d='M{x0 + 25} -70v-60H{x1 - 25}v60' fill='none' stroke='{Contorno}' stroke-width='14'/><text x='{(x0 + x1) / 2}' y='-175' text-anchor='middle' font-size='230' font-weight='650' fill='{Contorno}'>{g.Key}</text>");
            }
        return new HtmlString(s.Append("</svg>").ToString());
    }

    /// <summary>Uma parede como quem carrega a vê: da porta, olhando para a frente do veículo. O número é o passo.</summary>
    public static IHtmlContent Parede(CargaVeiculoDto v, int parede, Func<long, string> cor) =>
        Frente([.. v.Fardos.Where(f => f.Parede == parede)], 0, v.Largura, v.Altura, $"Parede {parede} vista da porta", "Esquerda", "Direita", cor);

    /// <summary>Um palete, visto do mesmo lado: o que fica virado para a porta.</summary>
    public static IHtmlContent Palete(CargaVeiculoDto v, CargaPaleteDto p, Func<long, string> cor)
    {
        var fardos = v.Fardos.Where(f => f.Palete == p.Numero).ToList();
        return Frente(fardos, p.Z, p.TamanhoZ, fardos.Max(f => f.Y + f.TamanhoY) + 60, $"Palete {p.Numero} visto do lado da porta", "Esquerda", "Direita", cor, p.AlturaBase);
    }

    private static HtmlString Frente(List<CargaFardoDto> fardos, int z0, int l, int a, string titulo, string esquerda, string direita, Func<long, string> cor, int madeira = 0)
    {
        var s = new StringBuilder($"<svg class='parede-svg' viewBox='-40 -40 {l + 80} {a + 230}' role='img' aria-label='{titulo}'>");
        if (madeira == 0) s.Append($"<rect x='0' y='0' width='{l}' height='{a}' fill='#fff' stroke='{Contorno}' stroke-width='16'/>");
        else s.Append($"<rect x='0' y='{a - madeira}' width='{l}' height='{madeira}' fill='{Madeira}'/>");
        foreach (var f in fardos.OrderBy(f => f.X))
        {
            s.Append(Retangulo(f.Z - z0, a - f.Y - f.TamanhoY, f.TamanhoZ, f.TamanhoY, cor(f.CaixaId)));
            // Número só no que aparece: metade de um número confunde mais do que ajuda.
            double cy = f.Y + f.TamanhoY / 2d, cz = f.Z + f.TamanhoZ / 2d;
            var texto = f.Sequencia.ToString(CultureInfo.InvariantCulture);
            var tamanho = Math.Min(f.TamanhoY * 0.72, f.TamanhoZ * 0.85 / (texto.Length * 0.6));
            var meia = texto.Length * 0.3 * tamanho;
            if (fardos.Any(o => o.X > f.X && o.Y < f.Y + f.TamanhoY && f.Y < o.Y + o.TamanhoY && o.Z < cz + meia && cz - meia < o.Z + o.TamanhoZ)) continue;
            s.Append($"<text x='{N(cz - z0)}' y='{N(a - cy + tamanho * 0.36)}' text-anchor='middle' font-size='{N(tamanho)}' font-weight='600' fill='{Contorno}'>{texto}</text>");
        }
        var letra = Math.Min(110, l * 0.09);
        return new(s.Append($"<path d='M0 {a + 16}H{l}' stroke='{Contorno}' stroke-width='34'/><text x='0' y='{a + 160}' font-size='{N(letra)}' fill='{Contorno}'>{esquerda}</text><text x='{l}' y='{a + 160}' text-anchor='end' font-size='{N(letra)}' fill='{Contorno}'>{direita}</text></svg>").ToString());
    }

    /// <summary>Piso do veículo visto de cima, com o lugar de cada palete. Cabine à esquerda do papel.</summary>
    public static IHtmlContent Planta(CargaVeiculoDto v)
    {
        // Olhando da cabine (esquerda do papel) para a porta, o lado direito de quem está na porta fica em cima.
        var s = new StringBuilder($"<svg viewBox='-520 -60 {v.Comprimento + 1000} {v.Largura + 120}' role='img' aria-label='Lugar dos {v.Paletes.Count} paletes no piso' fill='{Contorno}'><rect x='0' y='0' width='{v.Comprimento}' height='{v.Largura}' fill='#fff' stroke='{Contorno}' stroke-width='22'/>");
        foreach (var p in v.Paletes)
            s.Append($"<rect x='{p.X}' y='{v.Largura - p.Z - p.TamanhoZ}' width='{p.TamanhoX}' height='{p.TamanhoZ}' fill='#ead9c3' stroke='{Contorno}' stroke-width='14'/><text x='{p.X + p.TamanhoX / 2}' y='{v.Largura - p.Z - p.TamanhoZ / 2 + 130}' text-anchor='middle' font-size='380' font-weight='650'>{p.Numero}</text>");
        return new HtmlString(s.Append($"<text x='-40' y='{v.Largura / 2 + 40}' text-anchor='end' font-size='140'>Cabine</text><text x='{v.Comprimento + 40}' y='{v.Largura / 2 + 40}' font-size='140'>Porta</text></svg>").ToString());
    }

    /// <summary>A carga em perspectiva, vista da porta, do alto e pela direita.</summary>
    public static IHtmlContent Perspectiva(CargaVeiculoDto v, Func<long, string> cor)
    {
        const double Cos = 0.866, Sen = 0.5;
        int c = v.Comprimento, l = v.Largura, a = v.Altura;
        string P(double x, double y, double z) => $"{N((z - x) * Cos)},{N((x + z) * Sen - y)}";
        string Face(string pontos, string fundo) => $"<polygon points='{pontos}' fill='{fundo}'/>";

        var s = new StringBuilder($"<svg class='perspectiva-svg' viewBox='{N(-c * Cos - 60)} {-a - 60} {N((c + l) * Cos + 120)} {N((c + l) * Sen + a + 120)}' role='img' aria-label='Carga em perspectiva, vista da porta' stroke='{Contorno}' stroke-width='9' stroke-linejoin='round'>");
        s.Append(Face($"{P(0, 0, 0)} {P(c, 0, 0)} {P(c, 0, l)} {P(0, 0, l)}", "#e6eae7")).Append(Face($"{P(0, 0, 0)} {P(0, a, 0)} {P(0, a, l)} {P(0, 0, l)}", "#f4f6f5")).Append(Face($"{P(0, 0, 0)} {P(c, 0, 0)} {P(c, a, 0)} {P(0, a, 0)}", "#f9faf9"));

        var blocos = v.Fardos.Select(f => new Bloco(f.X, f.Y, f.Z, f.X + f.TamanhoX, f.Y + f.TamanhoY, f.Z + f.TamanhoZ, cor(f.CaixaId)))
            .Concat(v.Paletes.Select(p => new Bloco(p.X, 0, p.Z, p.X + p.TamanhoX, p.AlturaBase, p.Z + p.TamanhoZ, Madeira))).ToList();
        foreach (var b in DeTrasParaFrente(blocos))
        {
            // Face encoberta por inteiro por um vizinho não aparece: tira a maior parte do desenho.
            if (!blocos.Any(o => o.Y0 == b.Y1 && o.X0 <= b.X0 && o.X1 >= b.X1 && o.Z0 <= b.Z0 && o.Z1 >= b.Z1)) s.Append(Face($"{P(b.X0, b.Y1, b.Z0)} {P(b.X1, b.Y1, b.Z0)} {P(b.X1, b.Y1, b.Z1)} {P(b.X0, b.Y1, b.Z1)}", b.Cor));
            if (!blocos.Any(o => o.X0 == b.X1 && o.Y0 <= b.Y0 && o.Y1 >= b.Y1 && o.Z0 <= b.Z0 && o.Z1 >= b.Z1)) s.Append(Face($"{P(b.X1, b.Y0, b.Z0)} {P(b.X1, b.Y1, b.Z0)} {P(b.X1, b.Y1, b.Z1)} {P(b.X1, b.Y0, b.Z1)}", Escurecer(b.Cor, 0.88)));
            if (!blocos.Any(o => o.Z0 == b.Z1 && o.Y0 <= b.Y0 && o.Y1 >= b.Y1 && o.X0 <= b.X0 && o.X1 >= b.X1)) s.Append(Face($"{P(b.X0, b.Y0, b.Z1)} {P(b.X1, b.Y0, b.Z1)} {P(b.X1, b.Y1, b.Z1)} {P(b.X0, b.Y1, b.Z1)}", Escurecer(b.Cor, 0.74)));
        }
        s.Append($"<path d='M{P(c, 0, 0)}L{P(c, a, 0)}L{P(c, a, l)}L{P(c, 0, l)}M{P(c, a, l)}L{P(0, a, l)}L{P(0, 0, l)}M{P(0, a, l)}L{P(0, a, 0)}L{P(c, a, 0)}' fill='none' stroke-width='14' stroke-dasharray='70 45'/></svg>");
        return new HtmlString(s.ToString());
    }

    private sealed record Bloco(int X0, int Y0, int Z0, int X1, int Y1, int Z1, string Cor);

    private static IEnumerable<Bloco> DeTrasParaFrente(List<Bloco> blocos)
    {
        var espera = new int[blocos.Count];
        var depois = blocos.Select(_ => new List<int>()).ToArray();
        for (var i = 0; i < blocos.Count; i++)
            for (var j = 0; j < blocos.Count; j++)
                if (i != j && Encobre(blocos[j], blocos[i])) { depois[i].Add(j); espera[j]++; }
        var fila = new PriorityQueue<int, int>();
        for (var i = 0; i < blocos.Count; i++) if (espera[i] == 0) fila.Enqueue(i, blocos[i].X0);
        var feito = new bool[blocos.Count];
        for (var n = 0; n < blocos.Count; n++)
        {
            if (!fila.TryDequeue(out var i, out _)) i = Enumerable.Range(0, blocos.Count).Where(k => !feito[k]).MinBy(k => blocos[k].X0 + blocos[k].Y0 + blocos[k].Z0);
            if (feito[i]) { n--; continue; }
            feito[i] = true;
            yield return blocos[i];
            foreach (var j in depois[i]) if (--espera[j] == 0) fila.Enqueue(j, blocos[j].X0);
        }
    }

    /// <summary>Se o bloco da frente pode tapar o de trás nesta vista: está à frente em algum eixo e em nenhum está atrás.</summary>
    private static bool Encobre(Bloco frente, Bloco tras) =>
        (frente.X0 >= tras.X1 || frente.Y0 >= tras.Y1 || frente.Z0 >= tras.Z1) && !(tras.X0 >= frente.X1 || tras.Y0 >= frente.Y1 || tras.Z0 >= frente.Z1);

    private static string Retangulo(int x, int y, int largura, int altura, string cor) => $"<rect x='{x}' y='{y}' width='{largura}' height='{altura}' fill='{cor}' stroke='{Contorno}' stroke-width='9'/>";

    private static string Escurecer(string cor, double fator) => "#" + string.Concat(Enumerable.Range(0, 3).Select(i => ((int)(Convert.ToInt32(cor.Substring(1 + i * 2, 2), 16) * fator)).ToString("x2", CultureInfo.InvariantCulture)));

    private static string WebUtility(string texto) => System.Net.WebUtility.HtmlEncode(texto);
}

/// <summary>Linha do relatório: passos seguidos com a mesma caixa, o mesmo lote e a mesma posição de giro.</summary>
public sealed record LinhaCarga(int De, int Ate, long CaixaId, string Lote, int? Palete, int NivelDe, int NivelAte, int FrenteDe, int FrenteAte, bool Atravessado)
{
    public int Fardos => Ate - De + 1;

    public static List<LinhaCarga> Agrupar(IEnumerable<CargaFardoDto> fardos)
    {
        var linhas = new List<LinhaCarga>();
        foreach (var f in fardos.OrderBy(f => f.Sequencia))
        {
            var atravessado = f.TamanhoZ >= f.TamanhoX;
            if (linhas.Count > 0 && linhas[^1] is var u && u.CaixaId == f.CaixaId && u.Lote == f.Lote && u.Palete == f.Palete && u.Atravessado == atravessado)
                linhas[^1] = u with { Ate = f.Sequencia, NivelDe = Math.Min(u.NivelDe, f.Nivel), NivelAte = Math.Max(u.NivelAte, f.Nivel), FrenteDe = Math.Min(u.FrenteDe, f.X), FrenteAte = Math.Max(u.FrenteAte, f.X + f.TamanhoX) };
            else linhas.Add(new(f.Sequencia, f.Sequencia, f.CaixaId, f.Lote, f.Palete, f.Nivel, f.Nivel, f.X, f.X + f.TamanhoX, atravessado));
        }
        return linhas;
    }

    /// <summary>Avisos simples sobre a distribuição do peso. Não substituem a balança nem o cálculo por eixo.</summary>
    public static IEnumerable<string> Equilibrio(CargaVeiculoDto v)
    {
        if (v.CentroZ is < 0.45m or > 0.55m) yield return $"O peso está mais para a {(v.CentroZ < 0.5m ? "esquerda" : "direita")}.";
        if (v.CentroX > 0.6m) yield return "O peso está mais perto da porta que da cabine.";
        if (v.ComprimentoUsado < v.Comprimento * 0.95m) yield return $"Sobram {(v.Comprimento - v.ComprimentoUsado).Metros()} m até a porta. Trave a carga com cinta ou barra.";
    }
}
