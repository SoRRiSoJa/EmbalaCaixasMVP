namespace EmbalaCaixasMVP.Arrumacao;

/// <summary>Limites que nenhuma arrumação, de nenhum método, consegue furar. São eles que permitem provar que não há solução mais barata.</summary>
public static class Limites
{
    /// <summary>
    /// Volume que pode ser aproveitado. Qualquer carga pode ser empurrada para a frente, para baixo e para um lado até tudo encostar;
    /// então cada medida ocupada é uma soma de medidas dos fardos, e o que passa da maior soma possível é perda certa.
    /// </summary>
    public static long VolumeUtil(Veiculo veiculo, IReadOnlyList<Fardo> fardos) =>
        VolumeUtil(new(veiculo.Interno.Comprimento, veiculo.Interno.Altura, veiculo.Interno.Largura), [.. fardos.Where(f => f.Quantidade > 0).Select(f => Item.Criar(f.Id, f.Medidas, f.PesoGramas, f.EmpilhamentoMaximo, f.PodeTombar))]);

    internal static long VolumeUtil(Espaco espaco, IReadOnlyList<Item> itens) =>
        (long)MaiorSoma(espaco.X, itens.SelectMany(i => i.Orientacoes.Select(o => o.X))) * MaiorSoma(espaco.Y, itens.SelectMany(i => i.Orientacoes.Select(o => o.Y))) * MaiorSoma(espaco.Z, itens.SelectMany(i => i.Orientacoes.Select(o => o.Z)));

    public static double PisoMinimo(IReadOnlyList<Fardo> fardos) =>
        PisoMinimo([.. fardos.Select(f => Item.Criar(f.Id, f.Medidas, f.PesoGramas, f.EmpilhamentoMaximo, f.PodeTombar))], [.. fardos.Select(f => f.Quantidade)]);

    /// <summary>
    /// Piso que a carga exige pelo empilhamento. Tudo o que não está no piso pesa sobre quem está, e cada fardo sustenta no máximo o peso da sua pilha.
    /// Escolhendo para o piso, um a um, os que sustentam mais peso por área, chega-se à menor área que segura o peso total.
    /// </summary>
    internal static double PisoMinimo(IReadOnlyList<Item> itens, IReadOnlyList<int> quantidades)
    {
        var falta = itens.Zip(quantidades, (i, q) => (double)i.Peso * q).Sum();
        double area = 0;
        foreach (var (item, quantos) in itens.Zip(quantidades).Where(x => x.Second > 0).OrderBy(x => Area(x.First) / Sustenta(x.First)))
        {
            var usados = Math.Min(quantos, falta / Sustenta(item));
            area += usados * Area(item);
            falta -= usados * Sustenta(item);
            if (falta <= 0) break;
        }
        return area;

        static double Area(Item i) => i.Orientacoes.Min(o => (double)o.X * o.Z);
        static double Sustenta(Item i) => i.Peso + i.PesoSuportado;
    }

    private static int MaiorSoma(int limite, IEnumerable<int> medidas)
    {
        var possivel = new bool[limite + 1];
        possivel[0] = true;
        foreach (var m in medidas.Distinct().Where(m => m <= limite))
            for (var s = m; s <= limite; s++) possivel[s] |= possivel[s - m];
        return Array.LastIndexOf(possivel, true);
    }
}
