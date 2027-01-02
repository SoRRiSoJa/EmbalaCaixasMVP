extern alias web;
using web::EmbalaCaixasMVP.Web.Comum;
using ZXing;
using ZXing.Common;

namespace EmbalaCaixasMVP.Tests.Unidade;

/// <summary>As etiquetas são lidas de volta por um decodificador de outra origem.</summary>
public sealed class CodigosTests
{
    private static Result? Ler(bool[,] desenho, BarcodeFormat formato, int margem, int escala = 4)
    {
        var (altura, largura) = ((desenho.GetLength(0) + 2 * margem) * escala, (desenho.GetLength(1) + 2 * margem) * escala);
        var cinza = new byte[altura * largura];
        for (var y = 0; y < altura; y++)
            for (var x = 0; x < largura; x++)
            {
                var (l, c) = (y / escala - margem, x / escala - margem);
                cinza[y * largura + x] = l >= 0 && c >= 0 && l < desenho.GetLength(0) && c < desenho.GetLength(1) && desenho[l, c] ? (byte)0 : (byte)255;
            }
        var imagem = new BinaryBitmap(new HybridBinarizer(new RGBLuminanceSource(cinza, largura, altura, RGBLuminanceSource.BitmapFormat.Gray8)));
        return new MultiFormatReader().decode(imagem, new Dictionary<DecodeHintType, object> { [DecodeHintType.POSSIBLE_FORMATS] = new List<BarcodeFormat> { formato }, [DecodeHintType.TRY_HARDER] = true });
    }

    [Theory]
    [InlineData("L1")]
    [InlineData("B987654321")]
    [InlineData("F42")]
    [InlineData("Az 09-/~!")]
    public void Codigo_de_barras_e_lido_de_volta(string texto)
    {
        var modulos = CodigoBarras.Modulos(texto).SelectMany((c, i) => Enumerable.Repeat(i % 2 == 0, c - '0')).ToArray();
        var desenho = new bool[20, modulos.Length];
        for (var y = 0; y < 20; y++) for (var x = 0; x < modulos.Length; x++) desenho[y, x] = modulos[x];
        Assert.Equal(texto, Ler(desenho, BarcodeFormat.CODE_128, 10)?.Text);
    }

    [Fact]
    public void Todos_os_simbolos_do_codigo_de_barras_estao_certos()
    {
        // Os 95 caracteres do conjunto B, em pedaços que cabem em uma linha.
        foreach (var parte in Enumerable.Range(32, 95).Select(c => (char)c).Chunk(19)) Codigo_de_barras_e_lido_de_volta($"a{new string(parte)}b");
        Assert.False(CodigoBarras.Aceita("ção"));
    }

    [Fact]
    public void Qr_code_e_decodificado_em_todos_os_tamanhos()
    {
        for (var n = 1; n <= 106; n++)
        {
            var texto = string.Concat(Enumerable.Range(0, n).Select(i => "http://192.168.0.10:5390/e/L"[(i * 7 + n) % 28]));
            var m = QrCode.Matriz(texto);
            var bits = new BitMatrix(m.GetLength(0));
            for (var y = 0; y < bits.Height; y++) for (var x = 0; x < bits.Width; x++) bits[x, y] = m[y, x];
            Assert.Equal(texto, new ZXing.QrCode.Internal.Decoder().decode(bits, null)?.Text);
        }
        Assert.False(QrCode.Aceita(new string('x', 107)));
    }

    [Theory]
    [InlineData("http://192.168.0.10:5390")]
    [InlineData("https://fabrica.local")]
    [InlineData("http://estoque.minhafabrica.com.br:5390")]
    public void Qr_code_da_etiqueta_e_lido_na_imagem(string endereco)
    {
        foreach (var tipo in "LBFTP")
            for (var id = 1; id < 4000; id = id * 2 + 1) Assert.Equal($"{endereco}/e/{tipo}{id}", Ler(QrCode.Matriz($"{endereco}/e/{tipo}{id}"), BarcodeFormat.QR_CODE, 4)?.Text);
    }

    [Fact]
    public void Qr_code_aguenta_sujeira()
    {
        var m = QrCode.Matriz("http://fabrica.local:5390/e/L1234");
        for (var i = 10; i < 14; i++) for (var j = 10; j < 13; j++) m[i, j] = !m[i, j];
        Assert.Equal("http://fabrica.local:5390/e/L1234", Ler(m, BarcodeFormat.QR_CODE, 4)?.Text);
    }
}
