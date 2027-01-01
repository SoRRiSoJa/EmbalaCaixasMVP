namespace EmbalaCaixasMVP.Arrumacao;

/// <summary>
/// Carroceria sendo carregada de verdade: um item só entra se ficar apoiado, se quem está embaixo aguentar e se o peso total couber.
/// </summary>
internal sealed class Montagem(Espaco espaco, long capacidadeGramas, double apoioMinimo, Item?[] itens, Eixos? eixos = null)
{
    /// <summary>Tamanho, em milímetros, de cada faixa do comprimento. Só quem está nas mesmas faixas do item novo é comparado com ele.</summary>
    private const int Faixa = 400;

    private readonly List<Colocado> _colocados = [];
    private readonly List<int>[] _faixas = [.. Enumerable.Range(0, espaco.X / Faixa + 1).Select(_ => new List<int>())];
    private readonly List<(int Indice, double Parte)[]> _apoios = [];
    private readonly List<long> _sobre = [];
    private readonly List<double> _acrescimo = [];
    private readonly List<(int Indice, int Area)> _contato = [];

    public IReadOnlyList<Colocado> Colocados => _colocados;
    public bool TemEixos => eixos is not null;
    public long Peso { get; private set; }
    public long Volume { get; private set; }
    public int ComprimentoUsado { get; private set; }
    /// <summary>Algum item foi recusado porque o eixo dianteiro passaria do limite.</summary>
    public bool FrentePesada { get; private set; }
    /// <summary>Peso vezes posição no comprimento, para achar o peso em cada eixo.</summary>
    private double _momento;
    /// <summary>Onde começa o item mais próximo da porta entre os que descem depois do grupo atual.</summary>
    private int _fundo = -1;
    private int _entrega = int.MaxValue;

    /// <summary>Cópia independente, para testar outra arrumação da próxima entrega sobre a mesma carga.</summary>
    public Montagem Clonar()
    {
        var m = new Montagem(espaco, capacidadeGramas, apoioMinimo, itens, eixos)
        {
            Peso = Peso, Volume = Volume, ComprimentoUsado = ComprimentoUsado, FrentePesada = FrentePesada, _momento = _momento, _fundo = _fundo, _entrega = _entrega
        };
        m._colocados.AddRange(_colocados);
        m._apoios.AddRange(_apoios);
        m._sobre.AddRange(_sobre);
        m._acrescimo.AddRange(_acrescimo);
        for (var f = 0; f < _faixas.Length; f++) m._faixas[f].AddRange(_faixas[f]);
        return m;
    }

    /// <summary>Começa a carregar outra entrega. O que já está no veículo desce depois dela e não pode ficar no caminho.</summary>
    public void Iniciar(int entrega)
    {
        if (entrega == _entrega) return;
        _entrega = entrega;
        _fundo = _colocados.Count == 0 ? -1 : _colocados.Max(c => c.X);
    }

    /// <summary>Solta o item sobre o ponto (x, z). Ele desce até encostar em algo; se não puder ficar ali, nada muda.</summary>
    public bool Colocar(int tipo, Orientacao o, int x, int z)
    {
        var item = itens[tipo]!;
        if (x < 0 || z < 0 || x + o.X > espaco.X || z + o.Z > espaco.Z || Peso + item.Peso > capacidadeGramas) return false;

        var y = 0;
        _contato.Clear();
        int primeira = x / Faixa, ultima = (x + o.X - 1) / Faixa;
        for (var f = primeira; f <= ultima; f++)
        {
            foreach (var i in _faixas[f])
            {
                var c = _colocados[i];
                if (c.FimY < y || c.X >= x + o.X || c.FimX <= x || c.Z >= z + o.Z || c.FimZ <= z) continue;
                // Quem ocupa várias faixas só conta na primeira delas.
                if (Math.Max(c.X / Faixa, primeira) != f) continue;
                if (c.FimY > y) { y = c.FimY; _contato.Clear(); if (y + o.Y > espaco.Y) return false; }
                _contato.Add((i, (Math.Min(c.FimX, x + o.X) - Math.Max(c.X, x)) * (Math.Min(c.FimZ, z + o.Z) - Math.Max(c.Z, z))));
            }
        }
        if (y + o.Y > espaco.Y) return false;

        long area = 0;
        if (y > 0)
        {
            foreach (var c in _contato) area += c.Area;
            if (area < apoioMinimo * o.X * o.Z || !Equilibrado(x, z, o)) return false;
        }

        if (_fundo >= x + o.X && !CaminhoLivre(x + o.X, y, z, o)) return false;
        var momento = _momento + item.Peso * (x + o.X / 2d);
        if (eixos is not null)
        {
            // Carregar na ordem inversa das entregas passa pelos mesmos pesos da viagem: respeitar aqui é respeitar em todos os trechos.
            var (dianteiro, traseiro) = eixos.Pesos(Peso + item.Peso, momento);
            if (dianteiro > eixos.LimiteDianteiroKg * 1000d) { FrentePesada = true; return false; }
            if (traseiro > eixos.LimiteTraseiroKg * 1000d) return false;
        }
        (int, double)[] apoios = [];
        if (y > 0)
        {
            // Em ordem de entrada, para o arredondamento da soma dos pesos não depender das faixas.
            _contato.Sort((a, b) => a.Indice.CompareTo(b.Indice));
            apoios = new (int, double)[_contato.Count];
            for (var i = 0; i < apoios.Length; i++) apoios[i] = (_contato[i].Indice, (double)_contato[i].Area / area);
            if (!Aguentam(apoios, item.Peso)) return false;
        }

        for (var f = primeira; f <= ultima; f++) _faixas[f].Add(_colocados.Count);
        _momento = momento;
        _colocados.Add(new(tipo, x, y, z, o));
        _apoios.Add(apoios);
        _sobre.Add(0);
        _acrescimo.Add(0);
        Peso += item.Peso;
        Volume += (long)o.X * o.Y * o.Z;
        ComprimentoUsado = Math.Max(ComprimentoUsado, x + o.X);
        return true;
    }

    /// <summary>Quem desce depois não pode estar entre o item e a porta.</summary>
    private bool CaminhoLivre(int x, int y, int z, Orientacao o)
    {
        for (var f = x / Faixa; f < _faixas.Length; f++)
            foreach (var i in _faixas[f])
            {
                var c = _colocados[i];
                if (c.X >= x && itens[c.Tipo]!.Entrega != _entrega && c.Y < y + o.Y && y < c.FimY && c.Z < z + o.Z && z < c.FimZ) return false;
            }
        return true;
    }

    /// <summary>O meio do item precisa cair dentro da área de contato, senão ele tomba mesmo com bastante apoio.</summary>
    private bool Equilibrado(int x, int z, Orientacao o)
    {
        int x0 = int.MaxValue, z0 = int.MaxValue, x1 = 0, z1 = 0;
        foreach (var (i, _) in _contato)
        {
            var c = _colocados[i];
            (x0, z0) = (Math.Min(x0, Math.Max(c.X, x)), Math.Min(z0, Math.Max(c.Z, z)));
            (x1, z1) = (Math.Max(x1, Math.Min(c.FimX, x + o.X)), Math.Max(z1, Math.Min(c.FimZ, z + o.Z)));
        }
        int meioX = 2 * x + o.X, meioZ = 2 * z + o.Z;
        return meioX > 2 * x0 && meioX < 2 * x1 && meioZ > 2 * z0 && meioZ < 2 * z1;
    }

    /// <summary>Distribui o peso novo por toda a pilha, até o piso. Só grava se ninguém passar do limite.</summary>
    private bool Aguentam((int Indice, double Parte)[] apoios, int peso)
    {
        var maior = 0;
        foreach (var (i, parte) in apoios) { _acrescimo[i] += peso * parte; maior = Math.Max(maior, i); }
        var ok = true;
        // Quem apoia sempre entrou antes: de trás para a frente, cada um já recebeu tudo o que está sobre ele.
        for (var i = maior; i >= 0 && ok; i--)
        {
            if (_acrescimo[i] <= 0) continue;
            ok = _sobre[i] + _acrescimo[i] <= itens[_colocados[i].Tipo]!.PesoSuportado + 1;
            foreach (var (j, parte) in _apoios[i]) _acrescimo[j] += _acrescimo[i] * parte;
        }
        for (var i = maior; i >= 0; i--)
        {
            if (ok) _sobre[i] += (long)Math.Round(_acrescimo[i]);
            _acrescimo[i] = 0;
        }
        return ok;
    }
}
