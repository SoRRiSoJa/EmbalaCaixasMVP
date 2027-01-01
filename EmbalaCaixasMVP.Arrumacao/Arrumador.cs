namespace EmbalaCaixasMVP.Arrumacao;

internal sealed record Arranjo(IReadOnlyList<Colocado> Colocados, int[] Restam, long Volume, int ComprimentoUsado);

/// <summary>Espaço a preencher e as regras que valem nele.</summary>
internal sealed record Vao(Espaco Espaco, long CapacidadeGramas, int PortaLargura = 0, int PortaAltura = 0, Eixos? Eixos = null);

/// <summary>Arruma o máximo possível em um espaço: EB-AFIT, assentamento e complemento dos vãos.</summary>
internal static class Arrumador
{
    private const int Finalistas = 4;
    /// <summary>Encaixes de pilhas sorteados em cada nova tentativa.</summary>
    private const int Sorteios = 8;
    /// <summary>Tentativas que ainda aproveitam camadas do EB-AFIT que não foram finalistas. Depois delas, só as pilhas variam.</summary>
    private const int TentativasComCamadas = 6;
    /// <summary>Partes do comprimento deixadas vazias junto da cabine quando o eixo dianteiro é que limita a carga.</summary>
    private static readonly double[] Recuos = [0.04, 0.08, 0.12, 0.18, 0.25, 0.35];

    /// <param name="soCompleto">Desiste quando já se sabe que algo fica de fora. O arranjo volta com o que tinha entrado.</param>
    /// <param name="tentativa">Zero é a busca normal. Cada número seguinte experimenta outras arrumações, sempre as mesmas para o mesmo número.</param>
    public static Arranjo Arrumar(Vao vao, Item[] itens, int[] quantidades, double apoioMinimo, int nucleos, CancellationToken ct, int tentativa = 0, bool soCompleto = false)
    {
        var (melhor, frentePesada) = Arrumar(vao, itens, quantidades, apoioMinimo, nucleos, tentativa, soCompleto, ct);
        if (!frentePesada || melhor.Restam.Sum() == 0) return melhor;
        foreach (var parte in Recuos)
        {
            var recuo = (int)(vao.Espaco.X * parte);
            var (arranjo, _) = Arrumar(vao with { Espaco = vao.Espaco with { X = vao.Espaco.X - recuo }, Eixos = vao.Eixos!.Recuar(recuo) }, itens, quantidades, apoioMinimo, nucleos, tentativa, soCompleto, ct);
            if (arranjo.Volume <= melhor.Volume) continue;
            melhor = arranjo with { Colocados = [.. arranjo.Colocados.Select(c => c with { X = c.X + recuo })], ComprimentoUsado = arranjo.ComprimentoUsado + recuo };
            if (melhor.Restam.Sum() == 0) break;
        }
        return melhor;
    }

    private static (Arranjo Arranjo, bool FrentePesada) Arrumar(Vao vao, Item[] itens, int[] quantidades, double apoioMinimo, int nucleos, int tentativa, bool soCompleto, CancellationToken ct)
    {
        var cabem = itens.Select(i => i.Para(vao.Espaco, vao.PortaLargura, vao.PortaAltura)).ToArray();
        var disponiveis = quantidades.Select((q, i) => cabem[i] is null ? 0 : q).ToArray();
        int[] restam = [.. disponiveis];
        var frentePesada = false;
        var montagem = new Montagem(vao.Espaco, vao.CapacidadeGramas, apoioMinimo, cabem, vao.Eixos);
        var paralelo = new ParallelOptions { MaxDegreeOfParallelism = nucleos, CancellationToken = ct };

        // Quem desce por último entra primeiro.
        foreach (var entrega in itens.Where((_, i) => disponiveis[i] > 0).Select(i => i.Entrega).Distinct().OrderDescending())
        {
            var doGrupo = disponiveis.Select((q, i) => itens[i].Entrega == entrega ? q : 0).ToArray();
            montagem.Iniciar(entrega);
            montagem = Melhor(montagem, vao.Espaco, cabem, doGrupo, tentativa, soCompleto, paralelo, out var sobraram, ref frentePesada);
            for (var i = 0; i < restam.Length; i++) if (itens[i].Entrega == entrega) restam[i] = sobraram[i];
            if (soCompleto && sobraram.Any(q => q > 0)) break;
        }
        return (new([.. montagem.Colocados], [.. quantidades.Select((q, i) => cabem[i] is null ? q : restam[i])], montagem.Volume, montagem.ComprimentoUsado), soCompleto ? frentePesada : montagem.FrentePesada);
    }

    /// <summary>Carrega uma entrega de vários jeitos sobre o que já está no veículo e devolve o melhor.</summary>
    private static Montagem Melhor(Montagem carregada, Espaco espaco, Item?[] itens, int[] quantidades, int tentativa, bool soCompleto, ParallelOptions paralelo, out int[] sobraram, ref bool frentePesada)
    {
        var inicio = carregada.ComprimentoUsado;
        var livre = espaco with { X = espaco.X - inicio };
        // Sem esqueleto, o complemento sozinho monta colunas alinhadas: perde volume, mas quase nada é recusado por falta de apoio.
        var esqueletos = (livre.X <= 0 || tentativa > TentativasComCamadas ? [] : EbAfit.Gerar(livre, inicio == 0 ? itens : [.. itens.Select(i => i?.Para(livre, 0, 0))], quantidades, paralelo))
            .Select(e => (Lista: e, Volume: e.Sum(c => itens[c.Tipo]!.Volume), Fim: e.Count == 0 ? 0 : e.Max(c => c.FimX)))
            .OrderByDescending(e => e.Volume).ThenBy(e => e.Fim).DistinctBy(e => (e.Volume, e.Fim, e.Lista.Count)).Skip(tentativa * Finalistas).Take(Finalistas)
            .Select(e => e.Lista).Append([]).ToList();
        if (tentativa > 0 && livre.X > 0) esqueletos.AddRange(Enumerable.Range(0, Sorteios).Select(i => Pilhas.Gerar(livre, inicio == 0 ? itens : [.. itens.Select(t => t?.Para(livre, 0, 0))], quantidades, new Random(tentativa * 1009 + i))));

        var montagens = new (Montagem Montagem, int[] Restam)[esqueletos.Count];
        Parallel.For(0, montagens.Length, paralelo, i => montagens[i] = Assentar(carregada.Clonar(), esqueletos[i], inicio, itens, quantidades, tentativa == 0 ? null : new Random(tentativa * 31 + i), soCompleto, paralelo.CancellationToken));

        // Comparadas na ordem dos esqueletos: em caso de empate, a escolha não depende de quem terminou antes.
        var melhor = montagens[0];
        foreach (var m in montagens)
        {
            // Mais volume primeiro. Empatado, a carga mais curta: sobra um vão só, junto da porta.
            if (m.Montagem.Volume > melhor.Montagem.Volume || (m.Montagem.Volume == melhor.Montagem.Volume && m.Montagem.ComprimentoUsado < melhor.Montagem.ComprimentoUsado)) melhor = m;
        }
        sobraram = melhor.Restam;
        frentePesada |= montagens.Any(m => m.Montagem.FrentePesada);
        return melhor.Montagem;
    }

    private static (Montagem, int[]) Assentar(Montagem montagem, List<Colocado> esqueleto, int inicio, Item?[] itens, int[] quantidades, Random? sorteio, bool soCompleto, CancellationToken ct)
    {
        int[] restam = [.. quantidades];
        foreach (var c in esqueleto.OrderBy(c => c.Y).ThenBy(c => c.X).ThenBy(c => c.Z))
            if (montagem.Colocar(c.Tipo, c.Tamanho, c.X + inicio, c.Z)) restam[c.Tipo]--;

        Completar(montagem, itens, restam, sorteio, soCompleto, ct);
        return (montagem, restam);
    }

    /// <summary>Tenta cada tipo, do maior para o menor, nos cantos formados pelo que já está carregado, do fundo para a porta.</summary>
    private static void Completar(Montagem montagem, Item?[] itens, int[] restam, Random? sorteio, bool soCompleto, CancellationToken ct)
    {
        var pontos = new Pontos();
        var pesos = itens.Select(_ => sorteio is null ? 1 : 0.4 + sorteio.NextDouble()).ToArray();
        foreach (var tipo in Enumerable.Range(0, itens.Length).Where(i => restam[i] > 0).OrderByDescending(i => itens[i]!.Volume * pesos[i]).ThenByDescending(i => itens[i]!.Base))
        {
            pontos.Limpar();
            pontos.Por(0, 0);
            foreach (var c in montagem.Colocados) Cantos(pontos, c);
            // Um ponto recusado só piora com a pilha crescendo, então cada um é tentado até falhar e nunca mais.
            while (restam[tipo] > 0 && !pontos.Vazio)
            {
                ct.ThrowIfCancellationRequested();
                var p = pontos.Primeiro;
                var entrou = false;
                foreach (var o in itens[tipo]!.Orientacoes)
                {
                    if (!montagem.Colocar(tipo, o, p.X, p.Z)) continue;
                    restam[tipo]--;
                    entrou = true;
                    Cantos(pontos, montagem.Colocados[^1]);
                    break;
                }
                if (!entrou) pontos.TirarPrimeiro();
            }
            // Com eixos, só desiste depois de saber se foi a frente que pesou: nesse caso ainda vale recuar a carga.
            if (soCompleto && restam[tipo] > 0 && (!montagem.TemEixos || montagem.FrentePesada)) return;
        }
    }

    private static void Cantos(Pontos pontos, Colocado c)
    {
        pontos.Por(c.X, c.Z);
        pontos.Por(c.FimX, c.Z);
        pontos.Por(c.X, c.FimZ);
        pontos.Por(c.FimX, 0);
    }

    /// <summary>
    /// Pontos do piso, do fundo para a porta e da esquerda para a direita. Um monte binário em um vetor só, reaproveitado de um tipo para o outro:
    /// é o laço que mais criava objetos no cálculo. Ponto repetido entra duas vezes e sai de uma vez.
    /// </summary>
    private sealed class Pontos
    {
        private long[] _monte = new long[256];
        private int _quantos;

        public bool Vazio => _quantos == 0;
        public (int X, int Z) Primeiro => ((int)(_monte[0] >> 32), (int)_monte[0]);
        public void Limpar() => _quantos = 0;

        public void Por(int x, int z)
        {
            if (_quantos == _monte.Length) Array.Resize(ref _monte, 2 * _quantos);
            var valor = (long)x << 32 | (uint)z;
            var i = _quantos++;
            for (; i > 0 && _monte[(i - 1) / 2] > valor; i = (i - 1) / 2) _monte[i] = _monte[(i - 1) / 2];
            _monte[i] = valor;
        }

        public void TirarPrimeiro()
        {
            for (var saiu = _monte[0]; _quantos > 0 && _monte[0] == saiu;)
            {
                var (ultimo, i) = (_monte[--_quantos], 0);
                while (2 * i + 1 < _quantos)
                {
                    var filho = 2 * i + 1;
                    if (filho + 1 < _quantos && _monte[filho + 1] < _monte[filho]) filho++;
                    if (_monte[filho] >= ultimo) break;
                    _monte[i] = _monte[filho];
                    i = filho;
                }
                _monte[i] = ultimo;
            }
        }
    }
}
