namespace EmbalaCaixasMVP.Arrumacao;

/// <summary>
/// Implementação própria do EB-AFIT, a heurística de camadas da dissertação de Erhan Baltacıoğlu (Air Force Institute of Technology, 2001).
/// A carroceria é vista em seis orientações. Em cada uma, camadas são empilhadas ao longo de um eixo; a espessura da camada
/// sai das medidas dos fardos. Dentro da camada, o próximo fardo vai para o ponto mais recuado da borda.
/// Diferenças para o original: contas em inteiros, fardos agrupados por tipo e giro limitado ao que o fardo permite.
/// </summary>
internal sealed class EbAfit(Espaco espaco, Item?[] itens, int[] quantidades)
{
    private const int CamadasPorOrientacao = 14;

    // (perfil, camada, avanço): eixos do veículo que fazem o papel de x, y e z do algoritmo original.
    private static readonly (int Perfil, int Camada, int Avanco)[] Orientacoes = [(2, 1, 0), (0, 1, 2), (2, 0, 1), (1, 0, 2), (0, 2, 1), (1, 2, 0)];

    private readonly int[] _restam = new int[quantidades.Length];
    private int _perfil, _camada, _avanco;
    private int _px, _py, _pz;

    // Estado da camada que está sendo preenchida.
    private int _espessura, _espessuraInicial, _limiteInterno;
    private bool _camadaDentro;

    /// <summary>Todas as arrumações geradas, sem ordem de qualidade. Ainda não consideram apoio nem peso.</summary>
    public IEnumerable<List<Colocado>> Gerar(CancellationToken ct)
    {
        foreach (var (perfil, camada, avanco) in Orientacoes)
        {
            (_perfil, _camada, _avanco) = (perfil, camada, avanco);
            (_px, _py, _pz) = (espaco.Eixo(perfil), espaco.Eixo(camada), espaco.Eixo(avanco));
            quantidades.CopyTo(_restam, 0);
            foreach (var espessura in EspessurasCandidatas().Take(CamadasPorOrientacao).ToList())
            {
                ct.ThrowIfCancellationRequested();
                yield return Preencher(espessura);
            }
        }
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
            _espessura = EspessurasCandidatas(_py - ocupado).FirstOrDefault();
        }
        return colocados;
    }

    /// <summary>Medidas dos fardos ao longo da camada, da que mais combina com os outros fardos para a que menos combina.</summary>
    private IEnumerable<int> EspessurasCandidatas(int limite = int.MaxValue)
    {
        var candidatas = new Dictionary<int, long>();
        for (var i = 0; i < itens.Length; i++)
        {
            if (_restam[i] == 0 || itens[i] is not { } item) continue;
            foreach (var o in item.Orientacoes)
            {
                var espessura = o.Eixo(_camada);
                if (espessura <= limite && espessura <= _py) candidatas.TryAdd(espessura, 0);
            }
        }
        foreach (var espessura in candidatas.Keys)
        {
            long desvio = 0;
            for (var i = 0; i < itens.Length; i++)
                if (_restam[i] > 0 && itens[i] is { } item) desvio += (long)item.Orientacoes.Min(o => Math.Abs(o.Eixo(_camada) - espessura)) * _restam[i];
            candidatas[espessura] = desvio;
        }
        return candidatas.OrderBy(c => c.Value).ThenByDescending(c => c.Key).Select(c => c.Key);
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
        (int Tipo, Orientacao Tamanho)? dentro = null, maior = null;
        (int, int, int) notaDentro = (int.MaxValue, 0, 0), notaMaior = notaDentro;
        for (var tipo = 0; tipo < itens.Length; tipo++)
        {
            if (_restam[tipo] == 0 || itens[tipo] is not { } item) continue;
            foreach (var o in item.Orientacoes)
            {
                int a = o.Eixo(_perfil), b = o.Eixo(_camada), c = o.Eixo(_avanco);
                if (a > largura || b > altura || c > profundidade) continue;
                var nota = (Math.Abs(_espessura - b), largura - a, Math.Abs(ateVizinho - c));
                if (b <= _espessura) { if (nota.CompareTo(notaDentro) < 0) (dentro, notaDentro) = ((tipo, o), nota); }
                else if (nota.CompareTo(notaMaior) < 0) (maior, notaMaior) = ((tipo, o), nota);
            }
        }
        return (dentro, maior);
    }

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
