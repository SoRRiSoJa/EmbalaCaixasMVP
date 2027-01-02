using System.Text;
using Microsoft.AspNetCore.Html;

namespace EmbalaCaixasMVP.Web.Comum;

/// <summary>Code 128, conjunto B: letras, números e sinais, sem acento. É o que os leitores de mão de fábrica leem sem configuração.</summary>
public static class CodigoBarras
{
    // Largura das barras e dos espaços de cada símbolo. 104 começa no conjunto B; 106 termina.
    private const string Larguras = "212222222122222221121223121322131222122213122312132212221213221312231212112232122132122231113222123122123221223211221132221231213212223112312131311222321122321221312212322112322211"
        + "212123212321232121111323131123131321112313132113132311211313231113231311112133112331132131113123113321133121313121211331231131213113213311213131311123311321331121312113312311332111314111221411431111111224111422121124121421141122141221"
        + "112214112412122114122411142112142211241211221114413111241112134111111242121142121241114212124112124211411212421112421211212141214121412121111143111341131141114113114311411113411311113141114131311141411131"
        + "211412211214211232";
    private const string Fim = "2331112";

    /// <summary>Falso quando o texto tem caractere fora do conjunto.</summary>
    public static bool Aceita(string texto) => texto.Length is > 0 and <= 40 && texto.All(c => c is >= ' ' and <= '~');

    /// <summary>Larguras alternadas de barra e espaço, com o dígito de controle.</summary>
    public static string Modulos(string texto)
    {
        if (!Aceita(texto)) throw new ArgumentException("Texto fora do Code 128 B.", nameof(texto));
        var soma = 104 + texto.Select((c, i) => (c - 32) * (i + 1)).Sum();
        var s = new StringBuilder(Simbolo(104));
        foreach (var c in texto) s.Append(Simbolo(c - 32));
        return s.Append(Simbolo(soma % 103)).Append(Fim).ToString();
        static string Simbolo(int n) => Larguras.Substring(n * 6, 6);
    }

    /// <summary>Dez módulos de margem de cada lado, como a norma pede.</summary>
    public static IHtmlContent Svg(string texto)
    {
        var (x, traco) = (10, new StringBuilder());
        foreach (var (largura, i) in Modulos(texto).Select((c, i) => (c - '0', i)))
        {
            if (i % 2 == 0) traco.Append($"M{x} 0h{largura}v1h-{largura}z");
            x += largura;
        }
        return new HtmlString($"<svg class='barras' viewBox='0 0 {x + 10} 1' preserveAspectRatio='none' shape-rendering='crispEdges' role='img' aria-label='Código de barras {System.Net.WebUtility.HtmlEncode(texto)}'><path d='{traco}'/></svg>");
    }
}

/// <summary>QR Code em modo byte, correção M (recupera cerca de 15% do desenho), versões 1 a 6: até 106 letras.</summary>
public static class QrCode
{
    // De cada versão: bytes de dados, bytes de correção por bloco e blocos.
    private static readonly (int Dados, int Correcao, int Blocos)[] Versoes = [(16, 10, 1), (28, 16, 1), (44, 26, 1), (64, 18, 2), (86, 24, 2), (108, 16, 4)];
    private static readonly byte[] Exp = new byte[512];
    private static readonly byte[] Log = new byte[256];

    static QrCode()
    {
        for (var (i, x) = (0, 1); i < 255; i++)
        {
            (Exp[i], Exp[i + 255], Log[x]) = ((byte)x, (byte)x, (byte)i);
            x = (x << 1) ^ (x >= 128 ? 0x11D : 0);
        }
    }

    public static bool Aceita(string texto) => Encoding.UTF8.GetByteCount(texto) <= Versoes[^1].Dados - 2;

    /// <summary>Linha por linha; verdadeiro é escuro. Sem a margem.</summary>
    public static bool[,] Matriz(string texto)
    {
        var bytes = Encoding.UTF8.GetBytes(texto);
        var v = Array.FindIndex(Versoes, x => bytes.Length <= x.Dados - 2);
        if (v < 0) throw new ArgumentException("Texto grande demais para a etiqueta.", nameof(texto));
        var fluxo = Intercalar(Dados(bytes, Versoes[v].Dados), Versoes[v]);
        return Enumerable.Range(0, 8).Select(mascara => Desenhar(v + 1, fluxo, mascara)).MinBy(Penalidade)!;
    }

    public static IHtmlContent Svg(string texto)
    {
        var (m, traco) = (Matriz(texto), new StringBuilder());
        var n = m.GetLength(0);
        for (var y = 0; y < n; y++)
            for (var x = 0; x < n; x++)
                if (m[y, x]) traco.Append($"M{x + 4} {y + 4}h1v1h-1z");
        return new HtmlString($"<svg class='qr' viewBox='0 0 {n + 8} {n + 8}' shape-rendering='crispEdges' role='img' aria-label='QR Code com o endereço deste item'><path d='{traco}'/></svg>");
    }

    /// <summary>Modo byte (0100), tamanho, texto, fim e enchimento.</summary>
    private static byte[] Dados(byte[] texto, int tamanho)
    {
        var d = new byte[tamanho];
        d[0] = (byte)(0x40 | (texto.Length >> 4));
        d[1] = (byte)(texto.Length << 4);
        for (var i = 0; i < texto.Length; i++)
        {
            d[i + 1] |= (byte)(texto[i] >> 4);
            d[i + 2] = (byte)(texto[i] << 4);
        }
        for (var i = texto.Length + 2; i < tamanho; i++) d[i] = (i - texto.Length) % 2 == 0 ? (byte)0xEC : (byte)0x11;
        return d;
    }

    private static byte[] Intercalar(byte[] dados, (int Dados, int Correcao, int Blocos) v)
    {
        var partes = dados.Chunk(v.Dados / v.Blocos).ToList();
        var correcoes = partes.Select(p => ReedSolomon(p, v.Correcao)).ToList();
        return [.. Enumerable.Range(0, partes[0].Length).SelectMany(i => partes.Select(p => p[i])), .. Enumerable.Range(0, v.Correcao).SelectMany(i => correcoes.Select(c => c[i]))];
    }

    private static byte[] ReedSolomon(byte[] dados, int grau)
    {
        var gerador = new byte[] { 1 };
        for (var i = 0; i < grau; i++)
        {
            var g = new byte[gerador.Length + 1];
            for (var j = 0; j < gerador.Length; j++)
            {
                g[j] ^= gerador[j];
                g[j + 1] ^= Vezes(gerador[j], Exp[i]);
            }
            gerador = g;
        }
        var resto = new byte[dados.Length + grau];
        dados.CopyTo(resto, 0);
        for (var i = 0; i < dados.Length; i++)
            if (resto[i] is var fator && fator != 0)
                for (var j = 0; j < gerador.Length; j++) resto[i + j] ^= Vezes(gerador[j], fator);
        return resto[dados.Length..];
    }

    private static byte Vezes(byte a, byte b) => a == 0 || b == 0 ? (byte)0 : Exp[Log[a] + Log[b]];

    private static bool[,] Desenhar(int versao, byte[] fluxo, int mascara)
    {
        var n = 17 + 4 * versao;
        var (m, fixo) = (new bool[n, n], new bool[n, n]);
        void Por(int y, int x, bool escuro) { if (y >= 0 && x >= 0 && y < n && x < n) (m[y, x], fixo[y, x]) = (escuro, true); }

        for (var i = 8; i < n - 8; i++) { Por(6, i, i % 2 == 0); Por(i, 6, i % 2 == 0); }
        foreach (var (cy, cx) in new[] { (3, 3), (3, n - 4), (n - 4, 3) })
            for (var dy = -4; dy <= 4; dy++)
                for (var dx = -4; dx <= 4; dx++)
                    Por(cy + dy, cx + dx, Math.Max(Math.Abs(dy), Math.Abs(dx)) is not (2 or 4));
        if (versao > 1)
            for (var dy = -2; dy <= 2; dy++)
                for (var dx = -2; dx <= 2; dx++)
                    Por(n - 7 + dy, n - 7 + dx, Math.Max(Math.Abs(dy), Math.Abs(dx)) != 1);

        // Correção M e máscara, com o próprio código de correção, em dois lugares.
        var bits = mascara;
        for (var i = 0; i < 10; i++) bits = (bits << 1) ^ ((bits >> 9) * 0x537);
        bits = ((mascara << 10) | bits) ^ 0x5412;
        for (var i = 0; i < 15; i++)
        {
            var bit = ((bits >> i) & 1) != 0;
            if (i < 6) Por(i, 8, bit); else if (i < 8) Por(i + 1, 8, bit); else Por(8, i == 8 ? 7 : 14 - i, bit);
            if (i < 8) Por(8, n - 1 - i, bit); else Por(n - 15 + i, 8, bit);
        }
        Por(n - 8, 8, true);

        // Duas colunas por vez, da direita para a esquerda, subindo e descendo.
        var k = 0;
        for (var direita = n - 1; direita > 0; direita -= 2)
        {
            if (direita == 6) direita = 5;
            var sobe = ((direita + 1) & 2) == 0;
            for (var passo = 0; passo < n; passo++)
                for (var j = 0; j < 2; j++)
                {
                    var (y, x) = (sobe ? n - 1 - passo : passo, direita - j);
                    if (fixo[y, x]) continue;
                    var escuro = k < fluxo.Length * 8 && ((fluxo[k >> 3] >> (7 - (k & 7))) & 1) != 0;
                    k++;
                    m[y, x] = escuro ^ Mascarar(mascara, y, x);
                }
        }
        return m;
    }

    private static bool Mascarar(int mascara, int y, int x) => mascara switch
    {
        0 => (y + x) % 2 == 0, 1 => y % 2 == 0, 2 => x % 3 == 0, 3 => (y + x) % 3 == 0, 4 => (y / 2 + x / 3) % 2 == 0,
        5 => y * x % 2 + y * x % 3 == 0, 6 => (y * x % 2 + y * x % 3) % 2 == 0, _ => ((y + x) % 2 + y * x % 3) % 2 == 0
    };

    /// <summary>Evita faixas, blocos e desenhos parecidos com os cantos, que atrapalham a leitura.</summary>
    private static int Penalidade(bool[,] m)
    {
        var (n, total, escuros) = (m.GetLength(0), 0, 0);
        foreach (var deitado in new[] { true, false })
            for (var a = 0; a < n; a++)
            {
                bool Em(int b) => deitado ? m[a, b] : m[b, a];
                for (var (b, seguidos) = (1, 1); b <= n; b++)
                {
                    if (b < n && Em(b) == Em(b - 1)) { seguidos++; continue; }
                    if (seguidos >= 5) total += seguidos - 2;
                    seguidos = 1;
                }
                for (var b = 0; b + 11 <= n; b++)
                {
                    var faixa = string.Concat(Enumerable.Range(b, 11).Select(i => Em(i) ? '1' : '0'));
                    if (faixa is "10111010000" or "00001011101") total += 40;
                }
            }
        for (var y = 0; y < n; y++)
            for (var x = 0; x < n; x++)
            {
                if (m[y, x]) escuros++;
                if (y + 1 < n && x + 1 < n && m[y, x] == m[y, x + 1] && m[y, x] == m[y + 1, x] && m[y, x] == m[y + 1, x + 1]) total += 3;
            }
        return total + Math.Abs(escuros * 20 / (n * n) - 10) * 10;
    }
}
