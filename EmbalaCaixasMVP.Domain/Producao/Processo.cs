using System.Globalization;
using EmbalaCaixasMVP.Domain.Cadastros;
using EmbalaCaixasMVP.Domain.Comum;

namespace EmbalaCaixasMVP.Domain.Producao;

/// <summary>
/// O que o cálculo precisa saber de uma máquina. Medidas em mm. Largura é a dimensão que atravessa a máquina; comprimento, a do avanço.
/// Limite nulo não restringe.
/// </summary>
/// <param name="Parada">Por que não pode ser usada agora. Nulo quando pode.</param>
/// <param name="PreparoParcial">Preparo quando o produto de antes usa o mesmo papel, tinta ou faca. Nulo é igual ao normal.</param>
/// <param name="LavagemMinutos">A mais, quando a tinta de antes é mais escura.</param>
public sealed record MaquinaProducao(long Id, string Nome, TipoMaquina Tipo, Operacao Operacoes, int? LarguraMin, int? LarguraMax, int? ComprimentoMin, int? ComprimentoMax,
    OndasAceitas Ondas, int Cores, int? Velocidade, int PreparoMinutos, decimal CustoHora, int Refile = 0, int? CortesLargura = null, string? Parada = null, bool Ativa = true,
    int? PreparoParcial = null, int LavagemMinutos = 0)
{
    /// <summary>A linha anda no passo do conjunto mais lento, aceita só o que todos aceitam e para quando um deles para.</summary>
    public MaquinaProducao ComConjuntos(IReadOnlyCollection<MaquinaProducao> conjuntos)
    {
        MaquinaProducao[] todos = [this, .. conjuntos];
        return this with
        {
            LarguraMin = todos.Max(m => m.LarguraMin), LarguraMax = todos.Min(m => m.LarguraMax), ComprimentoMin = todos.Max(m => m.ComprimentoMin), ComprimentoMax = todos.Min(m => m.ComprimentoMax),
            Velocidade = todos.Min(m => m.Velocidade),
            Parada = Parada ?? (conjuntos.FirstOrDefault(c => c.Parada is not null) is { } c ? $"{c.Nome} está em manutenção" : null)
        };
    }
}

/// <summary>Produto visto pela fábrica.</summary>
/// <param name="ChapaComprimento">Nulo quando a medida da chapa não foi informada.</param>
/// <param name="ChapaLargura">Dimensão no sentido das ondas.</param>
/// <param name="Gira">A chapa pode entrar nos dois sentidos.</param>
/// <param name="PapelLargura">Largura da bobina, quando a composição da chapa é conhecida.</param>
public sealed record ProdutoFabricado(IReadOnlyList<Operacao> Operacoes, TipoOnda Onda, int? ChapaComprimento, int? ChapaLargura, bool Gira, int PecasPorChapa, int Cores,
    int PecasPorFardo, int FardoComprimento, int FardoLargura, decimal AreaM2, int? PapelLargura = null)
{
    /// <summary>As operações de cada tipo de produto, na ordem em que acontecem.</summary>
    public static IReadOnlyList<Operacao> OperacoesDe(ModeloCaixa modelo, int cores, Fechamento fechamento, bool paletizar)
    {
        List<Operacao> o = [Operacao.ONDULAR];
        if (cores > 0) o.Add(Operacao.IMPRIMIR);
        if (modelo == ModeloCaixa.MALETA) o.Add(Operacao.ENTALHAR);
        if (modelo == ModeloCaixa.CORTE_VINCO) o.Add(Operacao.CORTE_VINCO);
        if (modelo != ModeloCaixa.CHAPA && fechamento != Fechamento.NENHUM) o.Add(fechamento == Fechamento.COLA ? Operacao.COLAR : Operacao.GRAMPEAR);
        o.Add(Operacao.AMARRAR);
        if (paletizar) o.Add(Operacao.PALETIZAR);
        return o;
    }
}

/// <summary>As chapas correndo na onduladeira.</summary>
/// <param name="LadoALado">Zero quando a medida da chapa não é conhecida.</param>
/// <param name="Aproveitado">Milímetros da largura que viram chapa. O resto é refile e sobra lateral.</param>
public sealed record PassadaLinha(decimal Metros, int LadoALado, int Aproveitado);

/// <summary>Uma passada por uma máquina.</summary>
/// <param name="MaquinaId">Nulo na chapa comprada e quando nenhuma máquina serve.</param>
/// <param name="Escolhida">Operação em que alguém escolheu a máquina. Nenhuma quando o sistema escolheu.</param>
/// <param name="Problema">Por que a etapa não pode ser feita assim.</param>
public sealed record Etapa(Operacao Operacoes, long? MaquinaId, int Quantidade, UnidadeProduto Unidade, decimal PreparoMinutos, decimal ProducaoMinutos, decimal Custo, bool ChapaComprada = false, Operacao Escolhida = Operacao.NENHUMA, string? Problema = null)
{
    public decimal Minutos => PreparoMinutos + ProducaoMinutos;
}

/// <summary>
/// Escolhe por quais máquinas um produto passa. Cada máquina faz uma ou mais operações seguidas; vence o caminho de menor tempo,
/// somando preparo e produção. Como as operações têm ordem fixa, a programação dinâmica testa todos os caminhos.
/// </summary>
public static class Processo
{
    private const decimal SemMaquina = 1_000_000_000m;
    private static readonly CultureInfo Br = new("pt-BR");

    /// <param name="fixas">Operação em que a máquina já foi escolhida por alguém.</param>
    public static IReadOnlyList<Etapa> Montar(ProdutoFabricado produto, int fardos, IReadOnlyList<MaquinaProducao> maquinas, IReadOnlyDictionary<Operacao, long>? fixas = null)
    {
        fixas ??= new Dictionary<Operacao, long>();
        var ops = produto.Operacoes;
        // De trás para a frente: o melhor jeito de terminar a partir de cada operação.
        var melhor = new (decimal Peso, int Passadas, Etapa? Etapa, int Proxima)[ops.Count + 1];
        for (var i = ops.Count - 1; i >= 0; i--)
        {
            var falta = SemEtapa(produto, fardos, ops[i], maquinas);
            melhor[i] = ((falta.ChapaComprada ? 0 : SemMaquina) + melhor[i + 1].Peso, 1 + melhor[i + 1].Passadas, falta, i + 1);
            var bloco = Operacao.NENHUMA;
            for (var j = i; j < ops.Count; j++)
            {
                bloco |= ops[j];
                var donas = fixas.Where(f => bloco.HasFlag(f.Key)).ToList();
                foreach (var m in maquinas)
                {
                    if (!m.Operacoes.HasFlag(bloco) || donas.Any(d => d.Value != m.Id)) continue;
                    var etapa = Avaliar(m, bloco, produto, fardos);
                    if (etapa.Problema is not null) continue;
                    var (peso, passadas) = (etapa.Minutos + melhor[j + 1].Peso, 1 + melhor[j + 1].Passadas);
                    if (peso < melhor[i].Peso || (peso == melhor[i].Peso && passadas < melhor[i].Passadas))
                        melhor[i] = (peso, passadas, etapa with { Escolhida = donas.Aggregate(Operacao.NENHUMA, (o, d) => o | d.Key) }, j + 1);
                }
            }
        }
        var caminho = new List<Etapa>();
        for (var i = 0; i < ops.Count; i = melhor[i].Proxima) caminho.Add(melhor[i].Etapa!);
        return caminho;
    }

    /// <summary>Etapa sem máquina: chapa comprada, quando a fábrica não tem onduladeira, ou o motivo de nenhuma servir.</summary>
    public static Etapa SemEtapa(ProdutoFabricado produto, int fardos, Operacao operacao, IReadOnlyList<MaquinaProducao> maquinas)
    {
        var (quantidade, unidade) = Quantidade(operacao, produto, fardos);
        var capazes = maquinas.Where(m => m.Operacoes.HasFlag(operacao)).ToList();
        if (capazes.Count == 0 && operacao == Operacao.ONDULAR) return new(operacao, null, quantidade, unidade, 0, 0, 0, true);
        var motivos = capazes.Select(m => (m.Nome, Problema: Recusa(m, operacao, produto, fardos))).Where(x => x.Problema is not null).Select(x => $"{x.Nome}: {x.Problema}").ToList();
        return new(operacao, null, quantidade, unidade, 0, 0, 0, Problema: capazes.Count == 0 ? $"nenhuma máquina cadastrada para {operacao.Nome()}"
            : motivos.Count < capazes.Count ? "já existe máquina para esta etapa: refaça o processo" : string.Join("; ", motivos));
    }

    /// <summary>Por que a máquina não pode fazer esta operação, nem sozinha nem junto com as vizinhas. Nulo quando pode.</summary>
    public static string? Recusa(MaquinaProducao m, Operacao operacao, ProdutoFabricado p, int fardos)
    {
        string? motivo = null;
        for (var i = 0; i < p.Operacoes.Count; i++)
        {
            var bloco = Operacao.NENHUMA;
            for (var j = i; j < p.Operacoes.Count && m.Operacoes.HasFlag(p.Operacoes[j]); j++)
            {
                bloco |= p.Operacoes[j];
                if (!bloco.HasFlag(operacao)) continue;
                if (Avaliar(m, bloco, p, fardos).Problema is not { } problema) return null;
                motivo ??= problema;
            }
        }
        return motivo ?? $"não serve para {operacao.Nome()}";
    }

    /// <summary>O que passa pela máquina: chapas até a faca ou o entalhe, peças depois, fardos no acabamento.</summary>
    public static (int Quantidade, UnidadeProduto Unidade) Quantidade(Operacao bloco, ProdutoFabricado p, int fardos) =>
        (bloco & (Operacao.ONDULAR | Operacao.IMPRIMIR | Operacao.ENTALHAR | Operacao.CORTE_VINCO)) != 0 ? (Chapas(p, fardos), UnidadeProduto.CHAPA)
        : (bloco & (Operacao.COLAR | Operacao.GRAMPEAR)) != 0 ? (fardos * p.PecasPorFardo, UnidadeProduto.PECA) : (fardos, UnidadeProduto.FARDO);

    /// <summary>Confere se a máquina faz o bloco e quanto demora.</summary>
    public static Etapa Avaliar(MaquinaProducao m, Operacao bloco, ProdutoFabricado p, int fardos)
    {
        var (quantidade, unidade) = Quantidade(bloco, p, fardos);
        Etapa Recusa(string motivo) => new(bloco, m.Id, quantidade, unidade, 0, 0, 0, Problema: motivo);
        if (m.Parada is not null) return Recusa(m.Parada);
        if (!m.Operacoes.HasFlag(bloco)) return Recusa($"não serve para {(bloco & ~m.Operacoes).Separar().First().Nome()}");
        if (m.Velocidade is not > 0) return Recusa("está sem velocidade no cadastro");
        var info = CatalogoMaquinas.De(m.Tipo);
        if ((bloco & info.Essencial) == 0) return Recusa($"só é usada quando também faz {string.Join(" ou ", (info.Essencial & m.Operacoes).Separar().Select(o => $"a etapa de {o.Nome()}"))}");
        if (info.UsaOndas && !m.Ondas.HasFlag(Enum.Parse<OndasAceitas>(p.Onda.ToString()))) return Recusa($"não trabalha com onda {p.Onda}");
        if (bloco.HasFlag(Operacao.IMPRIMIR) && p.Cores > m.Cores) return Recusa($"imprime até {m.Cores} {(m.Cores == 1 ? "cor" : "cores")}, e o produto tem {p.Cores}");

        decimal minutos;
        if (bloco == Operacao.ONDULAR)
        {
            if (NaLinha(m, p, quantidade) is not { } passada) return Recusa(ForaDaMedida(m, p));
            minutos = passada.Metros / m.Velocidade.Value;
        }
        else
        {
            var deFardo = info.Grupo == GrupoMaquina.ACABAMENTO;
            int? atravessa = deFardo ? p.FardoComprimento : p.ChapaComprimento, avanca = deFardo ? p.FardoLargura : p.ChapaLargura;
            // Depois da faca, a peça já não tem o tamanho da chapa quando sai mais de uma por vez.
            var medeChapa = deFardo || p.PecasPorChapa == 1 || (bloco & (Operacao.COLAR | Operacao.GRAMPEAR)) != bloco;
            if (medeChapa && atravessa is { } a && avanca is { } b && !Cabe(m, a, b) && !((p.Gira || deFardo) && Cabe(m, b, a)))
                return Recusa($"{(deFardo ? "o fardo" : "a chapa")} de {Cm(a)} × {Cm(b)} cm fica fora dos limites da máquina ({Limites(m)})");
            // A chapa aberta com uma peça só e a peça solta contam igual.
            minutos = (info.Unidade == UnidadeVelocidade.FARDOS_HORA ? fardos : (decimal)quantidade) * 60 / m.Velocidade.Value;
        }
        return new(bloco, m.Id, quantidade, unidade, m.PreparoMinutos, Math.Round(minutos, 2), Math.Round((m.PreparoMinutos + minutos) / 60 * m.CustoHora, 2));
    }

    public static int Chapas(ProdutoFabricado p, int fardos) => (int)(((long)fardos * p.PecasPorFardo + p.PecasPorChapa - 1) / p.PecasPorChapa);

    /// <summary>Como as chapas passam na onduladeira: lado a lado, até onde a linha e o papel deixam. Nulo quando a medida não cabe.</summary>
    public static PassadaLinha? NaLinha(MaquinaProducao m, ProdutoFabricado p, int chapas)
    {
        if (m.LarguraMax is not { } linha || p.PapelLargura > linha) return null;
        var largura = p.PapelLargura ?? linha;
        // Sem a medida da chapa, supõe a largura toda aproveitada.
        if (p.ChapaComprimento is not { } c || p.ChapaLargura is not { } l) return new(p.AreaM2 * p.PecasPorChapa * chapas / ((largura - m.Refile) / 1000m), 0, largura - m.Refile);
        return new[] { Passada(c, l), p.Gira ? Passada(l, c) : null }.Where(x => x is not null).MinBy(x => x!.Metros);

        PassadaLinha? Passada(int avanca, int atravessa)
        {
            var lado = Math.Min((largura - m.Refile) / atravessa, m.CortesLargura ?? int.MaxValue);
            if (lado < 1 || (p.PapelLargura ?? lado * atravessa + m.Refile) < (m.LarguraMin ?? 0) || avanca < (m.ComprimentoMin ?? 0) || avanca > (m.ComprimentoMax ?? int.MaxValue)) return null;
            return new(Math.Ceiling((decimal)chapas / lado) * avanca / 1000m, lado, lado * atravessa);
        }
    }

    private static string ForaDaMedida(MaquinaProducao m, ProdutoFabricado p) => m.LarguraMax is null
        ? "está sem a largura útil no cadastro" : p.PapelLargura > m.LarguraMax ? $"o papel de {Cm(p.PapelLargura.Value)} cm é mais largo que a linha"
        : p.ChapaComprimento is null || p.ChapaLargura is null ? "não recebe este papel" : $"a chapa de {Cm(p.ChapaComprimento!.Value)} × {Cm(p.ChapaLargura!.Value)} cm não cabe na linha{(p.PapelLargura is { } w ? $" com papel de {Cm(w)} cm" : "")} ({Limites(m)})";

    private static bool Cabe(MaquinaProducao m, int atravessa, int avanca) =>
        atravessa >= (m.LarguraMin ?? 0) && atravessa <= (m.LarguraMax ?? int.MaxValue) && avanca >= (m.ComprimentoMin ?? 0) && avanca <= (m.ComprimentoMax ?? int.MaxValue);

    private static string Limites(MaquinaProducao m)
    {
        static string? Faixa(string nome, int? de, int? ate) => (de, ate) switch { (null, null) => null, (null, _) => $"{nome} até {Cm(ate.Value)}", (_, null) => $"{nome} desde {Cm(de.Value)}", _ => $"{nome} de {Cm(de.Value)} a {Cm(ate.Value)}" };
        return string.Join(", ", new[] { Faixa("largura", m.LarguraMin, m.LarguraMax), Faixa("comprimento", m.ComprimentoMin, m.ComprimentoMax) }.Where(x => x is not null)) + " cm";
    }

    private static string Cm(int mm) => (mm / 10m).ToString("0.#", Br);
}
