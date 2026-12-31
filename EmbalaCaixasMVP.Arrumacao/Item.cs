namespace EmbalaCaixasMVP.Arrumacao;

/// <summary>Tamanho de um item já girado, nos eixos da carroceria.</summary>
internal readonly record struct Orientacao(int X, int Y, int Z)
{
    public int Eixo(int eixo) => eixo switch { 0 => X, 1 => Y, _ => Z };
}

internal readonly record struct Espaco(int X, int Y, int Z)
{
    public int Eixo(int eixo) => eixo switch { 0 => X, 1 => Y, _ => Z };
    public long Volume => (long)X * Y * Z;
}

/// <summary>Tipo de item a arrumar: fardo ou palete montado. As quantidades ficam fora, em vetores paralelos.</summary>
internal sealed class Item
{
    public required long Id { get; init; }
    public required Orientacao[] Orientacoes { get; init; }
    public required int Peso { get; init; }
    public required long PesoSuportado { get; init; }
    /// <summary>Parada em que desce. Um número maior desce depois e entra antes.</summary>
    public int Entrega { get; init; } = 1;
    public long Volume { get; private init; }
    public int Base { get; private init; }

    public static Item Criar(long id, Medidas m, int peso, int empilhamento, bool podeTombar, int entrega = 1)
    {
        Orientacao[] todas = podeTombar
            ? [new(m.Comprimento, m.Altura, m.Largura), new(m.Largura, m.Altura, m.Comprimento), new(m.Comprimento, m.Largura, m.Altura),
               new(m.Altura, m.Largura, m.Comprimento), new(m.Largura, m.Comprimento, m.Altura), new(m.Altura, m.Comprimento, m.Largura)]
            : [new(m.Comprimento, m.Altura, m.Largura), new(m.Largura, m.Altura, m.Comprimento)];
        return new()
        {
            Id = id, Orientacoes = [.. todas.Distinct()], Peso = peso, PesoSuportado = (long)(Math.Max(empilhamento, 1) - 1) * peso,
            Volume = m.Volume, Base = m.Comprimento * m.Largura, Entrega = entrega
        };
    }

    /// <summary>Mantém só as posições em que o item cabe no espaço e passa pela porta. Nulo quando nenhuma serve.</summary>
    public Item? Para(Espaco espaco, int portaLargura, int portaAltura)
    {
        var cabem = Orientacoes.Where(o => o.X <= espaco.X && o.Y <= espaco.Y && o.Z <= espaco.Z
            && (portaAltura <= 0 || o.Y <= portaAltura) && (portaLargura <= 0 || Math.Min(o.X, o.Z) <= portaLargura)).ToArray();
        return cabem.Length == 0 ? null : new() { Id = Id, Orientacoes = cabem, Peso = Peso, PesoSuportado = PesoSuportado, Volume = Volume, Base = Base, Entrega = Entrega };
    }
}

internal readonly record struct Colocado(int Tipo, int X, int Y, int Z, Orientacao Tamanho)
{
    public int FimX => X + Tamanho.X;
    public int FimY => Y + Tamanho.Y;
    public int FimZ => Z + Tamanho.Z;
}
