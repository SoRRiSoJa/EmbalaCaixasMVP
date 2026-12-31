namespace EmbalaCaixasMVP.Arrumacao;

/// <summary>
/// Implementação própria do EB-AFIT, a heurística de camadas da dissertação de Erhan Baltacıoğlu (Air Force Institute of Technology, 2001).
/// A carroceria é vista em seis orientações. Em cada uma, camadas são empilhadas ao longo de um eixo; a espessura da camada
/// sai das medidas dos fardos. Dentro da camada, o próximo fardo vai para o ponto mais recuado da borda.
/// Diferenças para o original: contas em inteiros, fardos agrupados por tipo e giro limitado ao que o fardo permite.
/// Cada instância cuida de uma orientação e tem o próprio estado: por isso as seis podem ser calculadas ao mesmo tempo.
/// </summary>
internal sealed class EbAfit(Espaco espaco, Item?[] itens, int[] quantidades)
{
    private const int CamadasPorOrientacao = 14;

    // (perfil, camada, avanço): eixos do veículo que fazem o papel de x, y e z do algoritmo original.
    private static readonly (int Perfil, int Camada, int Avanco)[] Orientacoes = [(2, 1, 0), (0, 1, 2), (2, 0, 1), (1, 0, 2), (0, 2, 1), (1, 2, 0)];

    private readonly int[] _restam = new int[quantidades.Length];
    /// <summary>Uma posição de um tipo de fardo, com as medidas já nos eixos do algoritmo. As do mesmo tipo ficam juntas.</summary>
    private readonly record struct Opcao(int Tipo, int Perfil, int Camada, int Avanco, Orientacao Tamanho);
    private Opcao[] _opcoes = [];
    /// <summary>Espessuras possíveis de camada, sem repetição.</summary>
    private int[] _espessuras = [];
    private int _perfil, _camada, _avanco;
    private int _px, _py, _pz;

    // Estado da camada que está sendo preenchida.
    private int _espessura, _espessuraInicial, _limiteInterno;
    private bool _camadaDentro;

    /// <summary>Todas as arrumações geradas, sem ordem de qualidade. Ainda não consideram apoio nem peso.</summary>
    public static IEnumerable<List<Colocado>> Gerar(Espaco espaco, Item?[] itens, int[] quantidades, ParallelOptions paralelo)
    {
        var geradas = new List<List<Colocado>>[Orientacoes.Length];
        // Cada orientação grava na própria posição: a ordem final não depende de quem termina antes.
        Parallel.For(0, geradas.Length, paralelo, i => geradas[i] = new EbAfit(espaco, itens, quantidades).GerarOrientacao(Orientacoes[i], paralelo.CancellationToken));
        return geradas.SelectMany(g => g);
    }

    private List<List<Colocado>> GerarOrientacao((int Perfil, int Camada, int Avanco) eixos, CancellationToken ct)
    {
        (_perfil, _camada, _avanco) = eixos;
        (_px, _py, _pz) = (espaco.Eixo(_perfil), espaco.Eixo(_camada), espaco.Eixo(_avanco));
        _opcoes = [.. itens.SelectMany((item, tipo) => (item?.Orientacoes ?? []).Select(o => new Opcao(tipo, o.Eixo(_perfil), o.Eixo(_camada), o.Eixo(_avanco), o)))];
        _espessuras = [.. _opcoes.Select(o => o.Camada).Distinct()];
        quantidades.CopyTo(_restam, 0);

        // Primeiras camadas: da espessura que mais combina com os outros fardos para a que menos combina.
        var primeiras = _espessuras.Where(e => e <= _py).Select(e => (Espessura: e, Desvio: Desvio(e))).Where(e => e.Desvio is not null)
            .OrderBy(e => e.Desvio).ThenByDescending(e => e.Espessura).Take(CamadasPorOrientacao).ToList();
        var geradas = new List<List<Colocado>>(primeiras.Count);
        foreach (var (espessura, _) in primeiras)
        {
            ct.ThrowIfCancellationRequested();
            geradas.Add(Preencher(espessura));
        }
        return geradas;
    }

    private List<Colocado> Preencher(int primeiraEspessura)
    {
        quantidades.CopyTo(_restam, 0);
        var colocados = new List<Colocado>();
        var ocupado = 0;
        _espessura = primeiraEspessura;
        while (_espessura > 0 && _espessura <= _py - ocupado)
        {
            _camadaDentro = false;
            var antes = colocados.Count;
            PreencherCamada(colocados, ocupado, _py - ocupado, _pz);
            var total = _espessura;
            if (_camadaDentro)
            {
                // A camada engrossou no meio do caminho: sobra um degrau sobre os primeiros fardos, tratado como outra camada.
                _espessura = total - _espessuraInicial;
                _camadaDentro = false;
                PreencherCamada(colocados, ocupado + _espessuraInicial, _espessura, _limiteInterno, podeEngrossar: false);
            }
            if (colocados.Count == antes) break;
            ocupado += total;
            _espessura = MelhorEspessura(_py - ocupado);
        }
        return colocados;
    }

    /// <summary>A espessura que mais combina com os fardos que restam e cabe no limite. No empate, a maior. Zero quando não há.</summary>
    private int MelhorEspessura(int limite)
    {
        var melhor = 0;
        var menor = long.MaxValue;
        foreach (var espessura in _espessuras)
        {
            if (espessura > limite || Desvio(espessura) is not { } desvio) continue;
            if (desvio < menor || (desvio == menor && espessura > melhor)) (melhor, menor) = (espessura, desvio);
        }
        return melhor;
    }

    /// <summary>Quanto os fardos que restam se afastam da espessura, somados. Nulo quando nenhum deles tem essa medida.</summary>
    private long? Desvio(int espessura)
    {
        long soma = 0;
        var existe = false;
        for (var k = 0; k < _opcoes.Length;)
        {
            var tipo = _opcoes[k].Tipo;
            var menor = int.MaxValue;
            for (; k < _opcoes.Length && _opcoes[k].Tipo == tipo; k++) menor = Math.Min(menor, Math.Abs(_opcoes[k].Camada - espessura));
            existe |= menor == 0 && _restam[tipo] > 0;
            soma += (long)menor * _restam[tipo];
        }
        return existe ? soma : null;
    }

    /// <summary>Trecho da borda da camada: de Inicio, com Largura, preenchido até Avanco.</summary>
    private sealed class Trecho { public int Inicio, Largura, Avanco; }

    private void PreencherCamada(List<Colocado> colocados, int nivel, int alturaRestante, int profundidade, bool podeEngrossar = true)
    {
        var borda = new List<Trecho> { new() { Inicio = 0, Largura = _px, Avanco = 0 } };
        while (true)
        {
            var i = 0;
            for (var k = 1; k < borda.Count; k++) if (borda[k].Avanco < borda[i].Avanco) i = k;
            var vao = borda[i];
            int? esquerda = i > 0 ? borda[i - 1].Avanco : null, direita = i < borda.Count - 1 ? borda[i + 1].Avanco : null;
            var restante = profundidade - vao.Avanco;
            var ateVizinho = Math.Min(esquerda ?? int.MaxValue, direita ?? int.MaxValue) is var v && v == int.MaxValue ? restante : v - vao.Avanco;

            var (dentro, maior) = Escolher(vao.Largura, alturaRestante, ateVizinho, restante);
            var escolha = dentro;
            if (escolha is null && maior is { } m && podeEngrossar && (_camadaDentro || borda.Count == 1))
            {
                if (!_camadaDentro) (_camadaDentro, _espessuraInicial, _limiteInterno) = (vao.Avanco > 0, _espessura, vao.Avanco);
                _espessura = m.Tamanho.Eixo(_camada);
                escolha = m;
            }
            if (escolha is not { } e)
            {
                if (borda.Count == 1) return;
                Nivelar(borda, i, esquerda, direita);
                continue;
            }

            int largura = e.Tamanho.Eixo(_perfil), avanco = e.Tamanho.Eixo(_avanco);
            // Encosta no vizinho mais avançado, para o vão que sobra ficar do lado aberto.
            var naDireita = esquerda is not null && (direita is null || direita > esquerda);
            var inicio = naDireita ? vao.Inicio + vao.Largura - largura : vao.Inicio;
            colocados.Add(Montar(e.Tipo, inicio, nivel, vao.Avanco, e.Tamanho));
            _restam[e.Tipo]--;

            var novo = new Trecho { Inicio = inicio, Largura = largura, Avanco = vao.Avanco + avanco };
            if (largura == vao.Largura) borda[i] = novo;
            else if (naDireita) { vao.Largura -= largura; borda.Insert(i + 1, novo); }
            else { vao.Inicio += largura; vao.Largura -= largura; borda.Insert(i, novo); }
            Unir(borda);
        }
    }

    /// <summary>O fardo que melhor preenche o vão sem passar da espessura da camada e, à parte, o que menos passa dela.</summary>
    private ((int Tipo, Orientacao Tamanho)? Dentro, (int Tipo, Orientacao Tamanho)? Maior) Escolher(int largura, int altura, int ateVizinho, int profundidade)
    {
        // É o laço mais executado do módulo: índices e inteiros soltos, em vez de tuplas anuláveis.
        int dentro = -1, dentro1 = int.MaxValue, dentro2 = 0, dentro3 = 0;
        int maior = -1, maior1 = int.MaxValue, maior2 = 0, maior3 = 0;
        for (var k = 0; k < _opcoes.Length; k++)
        {
            ref readonly var o = ref _opcoes[k];
            if (o.Perfil > largura || o.Camada > altura || o.Avanco > profundidade || _restam[o.Tipo] == 0) continue;
            int n1 = Math.Abs(_espessura - o.Camada), n2 = largura - o.Perfil, n3 = Math.Abs(ateVizinho - o.Avanco);
            if (o.Camada <= _espessura) { if (Menor(n1, n2, n3, dentro1, dentro2, dentro3)) (dentro, dentro1, dentro2, dentro3) = (k, n1, n2, n3); }
            else if (Menor(n1, n2, n3, maior1, maior2, maior3)) (maior, maior1, maior2, maior3) = (k, n1, n2, n3);
        }
        return (dentro < 0 ? null : (_opcoes[dentro].Tipo, _opcoes[dentro].Tamanho), maior < 0 ? null : (_opcoes[maior].Tipo, _opcoes[maior].Tamanho));
    }

    /// <summary>Compara as notas critério a critério: espessura, largura e avanço.</summary>
    private static bool Menor(int a1, int a2, int a3, int b1, int b2, int b3) => a1 != b1 ? a1 < b1 : a2 != b2 ? a2 < b2 : a3 < b3;

    private Colocado Montar(int tipo, int perfil, int camada, int avanco, Orientacao o)
    {
        Span<int> p = stackalloc int[3];
        (p[_perfil], p[_camada], p[_avanco]) = (perfil, camada, avanco);
        return new(tipo, p[0], p[1], p[2], o);
    }

    /// <summary>Nada cabe no vão: ele é dado como perdido e sobe até o vizinho mais baixo.</summary>
    private static void Nivelar(List<Trecho> borda, int i, int? esquerda, int? direita)
    {
        borda[i].Avanco = Math.Min(esquerda ?? int.MaxValue, direita ?? int.MaxValue);
        Unir(borda);
    }

    private static void Unir(List<Trecho> borda)
    {
        for (var k = borda.Count - 1; k > 0; k--)
            if (borda[k].Avanco == borda[k - 1].Avanco) { borda[k - 1].Largura += borda[k].Largura; borda.RemoveAt(k); }
    }
}
