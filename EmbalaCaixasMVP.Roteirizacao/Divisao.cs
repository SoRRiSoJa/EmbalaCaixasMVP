namespace EmbalaCaixasMVP.Roteirizacao;

/// <summary>
/// Programação dinâmica que reparte as entregas entre os veículos, com uma camada por veículo. De uma rodada para a outra quase todos os custos são os
/// mesmos, e os que mudam só sobem. Quem não usava um custo que subiu continua sendo o melhor: só o resto é refeito.
/// O resultado é o mesmo de calcular tudo de novo, até no desempate.
/// </summary>
internal sealed class Divisao
{
    public const long Nunca = long.MaxValue / 4;

    private readonly int _todos;
    private readonly long[] _multa;
    /// <summary>Classe do veículo de cada camada.</summary>
    private readonly int[] _classe;
    /// <summary>Menor custo de cada conjunto com os veículos até a camada. A posição 0 é sem veículo nenhum.</summary>
    private readonly long[][] _melhor;
    /// <summary>O que o veículo da camada leva em cada conjunto. Zero quando ele fica parado.</summary>
    private readonly int[][] _escolha;
    private readonly long[]?[] _custos;

    /// <param name="usar">Quantos veículos de cada classe podem ser usados.</param>
    public Divisao(int trechos, int[] usar, long[] multa)
    {
        (_todos, _multa) = ((1 << trechos) - 1, multa);
        _classe = [.. usar.SelectMany((q, k) => Enumerable.Repeat(k, Math.Min(q, trechos)))];
        _custos = new long[]?[usar.Length];
        _melhor = [.. Enumerable.Range(0, _classe.Length + 1).Select(_ => new long[_todos + 1])];
        _escolha = [.. _classe.Select(_ => new int[_todos + 1])];
        Array.Fill(_melhor[0], Nunca);
        _melhor[0][0] = 0;
    }

    private Divisao(Divisao outra)
    {
        (_todos, _multa, _classe) = (outra._todos, outra._multa, outra._classe);
        (_custos, _melhor, _escolha) = ([.. outra._custos], [.. outra._melhor.Select(m => (long[])m.Clone())], [.. outra._escolha.Select(e => (int[])e.Clone())]);
    }

    /// <summary>Cópia para supor recusas sem perder o que já foi calculado.</summary>
    public Divisao Clonar() => new(this);

    /// <param name="custos">Custo de cada conjunto em uma classe de veículo.</param>
    public (List<(int Classe, int Conjunto)> Viagens, long Total) Resolver(Func<int, long[]> custos)
    {
        var subiu = new bool[_custos.Length][];
        foreach (var k in _classe.Distinct())
        {
            var (antes, agora) = (_custos[k], custos(k));
            _custos[k] = agora;
            subiu[k] = new bool[_todos + 1];
            for (var t = 1; t <= _todos; t++)
            {
                if (antes is not null && agora[t] < antes[t]) antes = null;
                if (antes is null) { Array.Fill(subiu[k], true); break; }
                subiu[k][t] = agora[t] > antes[t];
            }
            if (antes is null) Array.Fill(_escolha[0], -1);
        }

        var tudo = _escolha.Length > 0 && _escolha[0][0] == -1;
        var mudou = new bool[_todos + 1];
        for (var c = 0; c < _classe.Length; c++)
        {
            // Dois veículos iguais seguidos: se o anterior não ajudou, este também não ajuda.
            if (tudo && c > 0 && _classe[c] == _classe[c - 1] && Array.TrueForAll(_escolha[c - 1], e => e == 0))
            {
                _melhor[c].CopyTo(_melhor[c + 1], 0);
                Array.Clear(_escolha[c]);
                continue;
            }
            var (custo, sobe, anterior, melhor, escolha) = (_custos[_classe[c]]!, subiu[_classe[c]], _melhor[c], _melhor[c + 1], _escolha[c]);
            var novas = new bool[_todos + 1];
            for (var s = 0; s <= _todos; s++)
            {
                var usa = escolha[s];
                if (!tudo && !(usa == 0 ? mudou[s] : sobe[usa] || mudou[s ^ usa])) continue;
                var (valor, qual) = (anterior[s], 0);
                // Do maior conjunto para o menor: no empate, fica sempre o mesmo.
                for (var t = s; t > 0; t = (t - 1) & s)
                {
                    var soma = custo[t] + anterior[s ^ t];
                    if (soma < valor) (valor, qual) = (soma, t);
                }
                novas[s] = valor != melhor[s];
                (melhor[s], escolha[s]) = (valor, qual);
            }
            mudou = novas;
        }
        return Ler();
    }

    private (List<(int, int)>, long) Ler()
    {
        var (total, conjunto, ultima) = (long.MaxValue, 0, _melhor[^1]);
        for (var s = 0; s <= _todos; s++)
            if (ultima[s] < Nunca && ultima[s] + _multa[_todos ^ s] is var custo && custo < total) (total, conjunto) = (custo, s);
        var viagens = new List<(int, int)>();
        for (var c = _classe.Length - 1; c >= 0; c--)
        {
            if (_escolha[c][conjunto] is not (> 0 and var t)) continue;
            viagens.Add((_classe[c], t));
            conjunto ^= t;
        }
        return (viagens, total);
    }
}
