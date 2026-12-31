namespace EmbalaCaixasMVP.Arrumacao;

/// <summary>
/// Confere um plano pronto sem usar nada do que o montou: colisão, limites, apoio, peso, ordem e contagem.
/// Lista vazia quer dizer que o plano pode ser executado.
/// </summary>
public static class Verificador
{
    public static IReadOnlyList<string> Conferir(Plano plano, IReadOnlyList<Fardo> fardos, Opcoes? opcoes = null)
    {
        opcoes ??= new();
        var problemas = new List<string>();
        var tipos = fardos.ToDictionary(f => f.Id);

        foreach (var tipo in fardos)
        {
            var alocados = plano.Veiculos.Sum(v => v.Fardos.Count(f => f.FardoId == tipo.Id)) + plano.Sobras.Where(s => s.FardoId == tipo.Id).Sum(s => s.Quantidade);
            if (alocados != tipo.Quantidade) problemas.Add($"{tipo.Codigo}: {alocados} fardos no plano para {tipo.Quantidade} pedidos.");
        }
        foreach (var carga in plano.Veiculos) Conferir(carga, tipos, opcoes, problemas);
        return problemas;
    }

    private static void Conferir(VeiculoCarregado carga, Dictionary<long, Fardo> tipos, Opcoes opcoes, List<string> problemas)
    {
        var v = carga.Veiculo;
        var f = carga.Fardos;
        void Falha(string texto) => problemas.Add($"{v.Nome}: {texto}");

        if (f.Sum(x => (long)x.PesoGramas) + carga.Paletes.Count * (long)opcoes.Palete.PesoGramas > v.CapacidadeKg * 1000L) Falha("peso acima da capacidade.");
        if (!f.Select(x => x.Sequencia).SequenceEqual(Enumerable.Range(1, f.Count))) Falha("sequência com falhas.");

        for (var i = 0; i < f.Count; i++)
        {
            var a = f[i];
            var tipo = tipos[a.FardoId];
            int[] real = [tipo.Medidas.Comprimento, tipo.Medidas.Largura, tipo.Medidas.Altura], usado = [a.TamanhoX, a.TamanhoZ, a.TamanhoY];
            if (!real.Order().SequenceEqual(usado.Order()) || (!tipo.PodeTombar && a.TamanhoY != tipo.Medidas.Altura)) Falha($"passo {a.Sequencia} com medidas ou giro inválidos.");
            if (a.X < 0 || a.Y < 0 || a.Z < 0 || a.X + a.TamanhoX > v.Interno.Comprimento || a.Y + a.TamanhoY > v.Interno.Altura || a.Z + a.TamanhoZ > v.Interno.Largura) Falha($"passo {a.Sequencia} fora da carroceria.");

            var piso = a.Palete is null ? 0 : opcoes.Palete.AlturaBase;
            long apoio = 0;
            for (var j = 0; j < f.Count; j++)
            {
                if (i == j) continue;
                var b = f[j];
                int dx = Comum(a.X, a.TamanhoX, b.X, b.TamanhoX), dy = Comum(a.Y, a.TamanhoY, b.Y, b.TamanhoY), dz = Comum(a.Z, a.TamanhoZ, b.Z, b.TamanhoZ);
                if (dx > 0 && dy > 0 && dz > 0 && i < j) Falha($"passos {a.Sequencia} e {b.Sequencia} ocupam o mesmo lugar.");
                if (dx <= 0 || dz <= 0 || b.Y + b.TamanhoY != a.Y) continue;
                apoio += (long)dx * dz;
                if (b.Sequencia > a.Sequencia) Falha($"passo {a.Sequencia} depende do passo {b.Sequencia}, que vem depois.");
            }
            if (a.Y > piso && apoio < opcoes.ApoioMinimo * a.TamanhoX * a.TamanhoZ - 1) Falha($"passo {a.Sequencia} com apoio de {100d * apoio / ((long)a.TamanhoX * a.TamanhoZ):0}%.");
        }
        Empilhamento(f, tipos, Falha);
    }

    /// <summary>Desce o peso da pilha de cima para baixo e compara com o que cada fardo aguenta.</summary>
    private static void Empilhamento(IReadOnlyList<FardoPosicionado> fardos, Dictionary<long, Fardo> tipos, Action<string> falha)
    {
        var sobre = fardos.ToDictionary(f => f.Sequencia, _ => 0d);
        foreach (var a in fardos.OrderByDescending(f => f.Y))
        {
            var tipo = tipos[a.FardoId];
            // A folga cobre só o arredondamento da soma de muitas partes.
            if (sobre[a.Sequencia] > (tipo.EmpilhamentoMaximo - 1d) * tipo.PesoGramas + 0.005 * tipo.PesoGramas + 100) falha($"passo {a.Sequencia} com {sobre[a.Sequencia] / 1000:0.0} kg em cima, acima do que aguenta.");
            var apoios = fardos.Where(b => b.Y + b.TamanhoY == a.Y).Select(b => (b.Sequencia, Area: (long)Math.Max(0, Comum(a.X, a.TamanhoX, b.X, b.TamanhoX)) * Math.Max(0, Comum(a.Z, a.TamanhoZ, b.Z, b.TamanhoZ)))).Where(x => x.Area > 0).ToList();
            var total = apoios.Sum(x => x.Area);
            foreach (var (sequencia, area) in apoios) sobre[sequencia] += (sobre[a.Sequencia] + a.PesoGramas) * area / total;
        }
    }

    private static int Comum(int a, int tamanhoA, int b, int tamanhoB) => Math.Min(a + tamanhoA, b + tamanhoB) - Math.Max(a, b);
}
