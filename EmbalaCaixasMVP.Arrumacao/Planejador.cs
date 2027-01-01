using System.Diagnostics;

namespace EmbalaCaixasMVP.Arrumacao;

/// <summary>Escolhe os veículos e arruma os fardos neles. Sem estado: pode ser usado por várias requisições ao mesmo tempo.</summary>
public static class Planejador
{
    /// <summary>Combinações guardadas para explicar a escolha.</summary>
    private const int CombinacoesMostradas = 12;
    /// <summary>Combinações examinadas antes de desistir de percorrer a frota inteira.</summary>
    private const int LimiteDeBusca = 200_000;
    /// <summary>Ocupação que quase sempre dá certo. Vale quando metade do tempo já passou.</summary>
    private const double OcupacaoFolgada = 0.7;
    /// <summary>Vezes que a insistência volta às combinações que falharam, se o tempo não acabar antes.</summary>
    private const int Rodadas = 2000;

    public static Plano Planejar(IReadOnlyList<Veiculo> veiculos, IReadOnlyList<Fardo> fardos, Opcoes? opcoes = null, CancellationToken ct = default)
    {
        opcoes ??= new();
        Validar(veiculos, fardos, opcoes);
        var relogio = Stopwatch.StartNew();
        var pedidos = fardos.Where(f => f.Quantidade > 0).ToList();
        if (opcoes.Modo == ModoCarga.SOLTA)
        {
            // A procura passa pelas mesmas combinações que dão o custo mínimo: anota no caminho, em vez de percorrer tudo duas vezes.
            var busca = new Busca(veiculos, Unidades.Soltas(pedidos), opcoes, relogio, opcoes.TempoLimite, ct);
            var solta = busca.Executar();
            return solta with { CustoMinimo = busca.Percorrido ? busca.Minimo : Busca.CustoMinimo(veiculos, pedidos, opcoes, ct), Duracao = relogio.Elapsed };
        }
        var minimo = Busca.CustoMinimo(veiculos, pedidos, opcoes, ct);

        // A altura do palete depende de onde ele vai viajar: testa uma montagem para cada altura de carroceria.
        var alturas = veiculos.Select(v => Math.Min(opcoes.Palete.AlturaMaxima, v.PortaAltura > 0 ? Math.Min(v.PortaAltura, v.Interno.Altura) : v.Interno.Altura))
            .Where(a => a > opcoes.Palete.AlturaBase).Distinct().OrderDescending().Take(4).ToList();
        if (alturas.Count == 0) alturas = [opcoes.Palete.AlturaMaxima];
        Plano? melhor = null;
        for (var i = 0; i < alturas.Count; i++)
        {
            var unidades = Unidades.Paletes(pedidos, opcoes, alturas[i], ct);
            var plano = new Busca(veiculos, unidades, opcoes, relogio, opcoes.TempoLimite * (i + 1) / alturas.Count, ct).Executar();
            if (melhor is null || (Fora(plano), plano.Custo, plano.Veiculos.Count).CompareTo((Fora(melhor), melhor.Custo, melhor.Veiculos.Count)) < 0) melhor = plano;
        }
        return melhor! with { Duracao = relogio.Elapsed, CustoMinimo = minimo };
    }

    private static int Fora(Plano p) => p.Sobras.Sum(s => s.Quantidade);

    private static void Validar(IReadOnlyList<Veiculo> veiculos, IReadOnlyList<Fardo> fardos, Opcoes o)
    {
        if (fardos.Any(f => f.Medidas is not { Comprimento: > 0, Largura: > 0, Altura: > 0 } || f.PesoGramas <= 0 || f.Quantidade < 0 || f.EmpilhamentoMaximo < 1))
            throw new ArgumentException("Todo fardo precisa de medidas, peso e empilhamento maiores que zero.", nameof(fardos));
        if (fardos.Select(f => f.Id).Distinct().Count() != fardos.Count) throw new ArgumentException("Há fardos com o mesmo Id.", nameof(fardos));
        if (veiculos.Any(v => v.Interno is not { Comprimento: > 0, Largura: > 0, Altura: > 0 } || v.CapacidadeKg <= 0 || v.Custo < 0))
            throw new ArgumentException("Todo veículo precisa de medidas e capacidade maiores que zero, e custo que não seja negativo.", nameof(veiculos));
        if (veiculos.Any(v => v.Eixos is { } e && (e.Traseiro <= e.Dianteiro || e.TaraDianteiraKg < 0 || e.TaraTraseiraKg < 0 || e.LimiteDianteiroKg <= e.TaraDianteiraKg || e.LimiteTraseiroKg <= e.TaraTraseiraKg)))
            throw new ArgumentException("O eixo traseiro fica depois do dianteiro, e o limite de cada eixo é maior que a tara.", nameof(veiculos));
        if (veiculos.Select(v => v.Id).Distinct().Count() != veiculos.Count) throw new ArgumentException("Há veículos com o mesmo Id.", nameof(veiculos));
        if (o.LimiteNucleos < 1) throw new ArgumentException("O limite de núcleos precisa ser de pelo menos 1.", nameof(o));
        if (o.ApoioMinimo is < 0 or > 1) throw new ArgumentException("O apoio mínimo vai de 0 a 1.", nameof(o));
    }

    /// <summary>O que entra no veículo: fardos soltos ou paletes já montados.</summary>
    internal sealed class Unidades
    {
        public required Item[] Itens { get; init; }
        public required int[] Quantidades { get; init; }
        public IReadOnlyList<Sobra> JaDeFora { get; init; } = [];
        /// <summary>Conteúdo de cada palete, na ordem de <see cref="Itens"/>. Nulo na carga solta.</summary>
        public List<PaleteMontado>? Montados { get; init; }

        public int Fardos(int tipo) => Montados?[tipo].Passos.Count ?? 1;

        public static Unidades Soltas(IReadOnlyList<Fardo> fardos) => new()
        {
            Itens = [.. fardos.Select(Converter)], Quantidades = [.. fardos.Select(f => f.Quantidade)]
        };

        public static Unidades Paletes(IReadOnlyList<Fardo> fardos, Opcoes opcoes, int altura, CancellationToken ct)
        {
            var p = opcoes.Palete;
            var itens = fardos.Select(Converter).ToArray();
            var restam = fardos.Select(f => f.Quantidade).ToArray();
            var entregas = itens.Select(i => i.Entrega).ToArray();
            var montados = new List<PaleteMontado>();
            var vao = new Vao(new(p.Comprimento, altura - p.AlturaBase, p.Largura), p.CargaMaximaKg * 1000L);
            // Um palete leva fardos de uma parada só.
            foreach (var entrega in entregas.Distinct().Order())
            while (true)
            {
                var arranjo = Arrumador.Arrumar(vao, itens, [.. restam.Select((q, i) => entregas[i] == entrega ? q : 0)], opcoes.ApoioMinimo, opcoes.NucleosEmUso, ct);
                if (arranjo.Colocados.Count == 0) break;
                montados.Add(new(entrega, Sequenciador.Ordenar(arranjo.Colocados, entregas), [.. itens.Select(i => i.Id)],
                    p.AlturaBase + arranjo.Colocados.Max(c => c.FimY), p.PesoGramas + arranjo.Colocados.Sum(c => itens[c.Tipo].Peso), [.. itens.Select(i => i.Peso)]));
                foreach (var c in arranjo.Colocados) restam[c.Tipo]--;
            }
            return new()
            {
                Montados = montados,
                Itens = [.. montados.Select((m, i) => Item.Criar(i, new(p.Comprimento, p.Largura, m.Altura), m.Peso, 1, false, m.Entrega))],
                Quantidades = [.. montados.Select(_ => 1)],
                JaDeFora = [.. restam.Select((q, i) => new Sobra(itens[i].Id, q, MotivoSobra.NAO_CABE_NO_PALETE)).Where(s => s.Quantidade > 0)]
            };
        }

        private static Item Converter(Fardo f) => Item.Criar(f.Id, f.Medidas, f.PesoGramas, f.EmpilhamentoMaximo, f.PodeTombar, f.Entrega);
    }

    internal sealed record PaleteMontado(int Entrega, List<Passo> Passos, long[] Ids, int Altura, int Peso, int[] Pesos);

    /// <summary>Procura a combinação mais barata que leva tudo.</summary>
    private sealed class Busca(IReadOnlyList<Veiculo> veiculos, Unidades unidades, Opcoes opcoes, Stopwatch relogio, TimeSpan prazo, CancellationToken ct)
    {
        /// <summary>Veículos iguais em tudo que importa, com o que os limites perguntam já calculado. Cada bit de Aceita é um item que cabe nele.</summary>
        private sealed record Classe(Veiculo Modelo, List<Veiculo> Veiculos, long VolumeUtil, long Piso, ulong[] Aceita);

        /// <summary>Uma combinação: a anterior mais um veículo da classe. As somas vêm prontas, e a lista só é montada para quem passa nos limites.</summary>
        private sealed record Combinado(Combinado? Anterior, int Classe, int Quantos, long VolumeUtil, long CapacidadeGramas, long Piso, decimal Custo);

        private sealed record Tentativa(List<(Veiculo Veiculo, Arranjo Arranjo)> Cargas, int[] Restam, int FardosFora, decimal Custo, List<Veiculo>? Combinacao = null)
        {
            public decimal CustoDaCombinacao { get; } = Combinacao?.Sum(v => v.Custo) ?? Custo;
        }

        private readonly Dictionary<string, Arranjo> _memoria = [];
        private readonly List<Tentativa> _tentativas = [];
        private readonly long _volume = unidades.Itens.Zip(unidades.Quantidades, (i, q) => i.Volume * q).Sum();
        private readonly double _piso = Limites.PisoMinimo(unidades.Itens, unidades.Quantidades);
        private readonly long _peso = unidades.Itens.Zip(unidades.Quantidades, (i, q) => (long)i.Peso * q).Sum();

        /// <summary>Custo da combinação mais barata que os limites não descartam. Só vale com <see cref="Percorrido"/>: o tempo pode acabar antes.</summary>
        public decimal? Minimo { get; private set; }
        public bool Percorrido { get; private set; }

        public Plano Executar()
        {
            // Veículos iguais em tudo que importa são intercambiáveis: testar um basta.
            var classes = Classes();

            Tentativa? escolhida = null;
            if (_volume > 0 && classes.Count > 0)
            {
                var vistas = 0;
                foreach (var combinado in EmOrdemDeCusto(classes))
                {
                    if (relogio.Elapsed > prazo) break;
                    vistas++;
                    var pode = PodeLevar(classes, combinado, 1);
                    // Nem tudo é percorrido: no fim, vale o custo até onde se chegou, que também é um limite.
                    if (!Percorrido && (pode || vistas >= LimiteDeBusca - 1)) (Minimo, Percorrido) = (combinado.Custo, true);
                    if (!pode || (relogio.Elapsed > prazo / 2 && !PodeLevar(classes, combinado, OcupacaoFolgada))) continue;
                    var tentativa = Carregar(Lista(classes, combinado));
                    _tentativas.Add(tentativa);
                    if (tentativa.FardosFora == 0) { escolhida = tentativa; break; }
                }
                escolhida = Insistir(escolhida);
                // Nenhuma levou tudo: a frota inteira leva o máximo e os veículos que ficarem vazios saem da conta.
                if (escolhida is null)
                {
                    _tentativas.Add(Carregar([.. veiculos]));
                    escolhida = _tentativas.MinBy(t => (t.FardosFora, t.Custo));
                }
            }
            return Montar(escolhida);
        }

        /// <summary>
        /// O que falhou sem prova ganha outras arrumações, da combinação que mais se aproximou para a mais distante, até acabar o tempo.
        /// </summary>
        private Tentativa? Insistir(Tentativa? escolhida)
        {
            var fim = relogio.Elapsed + opcoes.TempoInsistencia;
            if (fim > prazo) fim = prazo;
            var prontas = new Dictionary<(List<Veiculo>, int), Tentativa>();
            for (var rodada = 1; rodada <= Rodadas && relogio.Elapsed < fim; rodada++)
            {
                var pendentes = _tentativas.Where(t => t.FardosFora > 0 && t.Combinacao is not null && (escolhida is null || t.CustoDaCombinacao < escolhida.CustoDaCombinacao)).OrderBy(t => t.FardosFora).ThenBy(t => t.CustoDaCombinacao).ToList();
                if (pendentes.Count == 0) break;
                foreach (var pendente in pendentes)
                {
                    if (relogio.Elapsed >= fim) break;
                    if (escolhida is not null && pendente.CustoDaCombinacao >= escolhida.CustoDaCombinacao) continue;
                    if (!prontas.Remove((pendente.Combinacao!, rodada), out var nova))
                    {
                        Adiantar(prontas, pendentes, pendente, rodada);
                        prontas.Remove((pendente.Combinacao!, rodada), out nova);
                    }
                    if (nova!.FardosFora >= pendente.FardosFora) continue;
                    _tentativas[_tentativas.IndexOf(pendente)] = nova;
                    if (nova.FardosFora == 0) escolhida = nova;
                }
            }
            return escolhida;
        }

        /// <summary>
        /// Calcula ao mesmo tempo esta tentativa e as que viriam a seguir, uma por núcleo: cada uma não depende das outras, e rende mais do que dividir uma só.
        /// Quem decide continua lendo na ordem, e o resultado é o mesmo de uma por vez.
        /// </summary>
        private void Adiantar(Dictionary<(List<Veiculo>, int), Tentativa> prontas, List<Tentativa> pendentes, Tentativa primeira, int rodada)
        {
            var proximas = new List<(List<Veiculo> Combinacao, int Rodada)>();
            for (var (i, r) = (pendentes.IndexOf(primeira), rodada); proximas.Count < opcoes.NucleosEmUso && r <= Rodadas; i = 0, r++)
                for (; i < pendentes.Count && proximas.Count < opcoes.NucleosEmUso; i++)
                    if (!prontas.ContainsKey((pendentes[i].Combinacao!, r))) proximas.Add((pendentes[i].Combinacao!, r));
            var novas = new Tentativa[proximas.Count];
            Parallel.For(0, novas.Length, new ParallelOptions { MaxDegreeOfParallelism = opcoes.NucleosEmUso, CancellationToken = ct }, i => novas[i] = Carregar(proximas[i].Combinacao, proximas[i].Rodada, 1));
            for (var i = 0; i < novas.Length; i++) prontas[proximas[i]] = novas[i];
        }

        /// <summary>Custo da combinação mais barata que os limites não descartam. Usa os fardos, e não os paletes, que já são uma escolha.</summary>
        public static decimal? CustoMinimo(IReadOnlyList<Veiculo> veiculos, IReadOnlyList<Fardo> pedidos, Opcoes opcoes, CancellationToken ct)
        {
            var busca = new Busca(veiculos, Unidades.Soltas(pedidos), opcoes, Stopwatch.StartNew(), opcoes.TempoLimite, ct);
            if (busca._volume == 0) return 0;
            var vistas = 0;
            var classes = busca.Classes();
            foreach (var combinado in EmOrdemDeCusto(classes))
            {
                vistas++;
                // Nem tudo foi percorrido: vale o custo até onde se chegou, que também é um limite.
                if (vistas >= LimiteDeBusca - 1 || busca.PodeLevar(classes, combinado, 1)) return combinado.Custo;
            }
            return null;
        }

        private List<Classe> Classes() => [.. veiculos.GroupBy(v => (v.Interno, v.CapacidadeKg, v.Custo, v.PortaLargura, v.PortaAltura, v.Eixos)).Select(g =>
        {
            var v = g.First();
            var aceita = new ulong[(unidades.Itens.Length + 63) / 64];
            for (var i = 0; i < unidades.Itens.Length; i++)
                if (unidades.Itens[i].Para(Vao(v), v.PortaLargura, v.PortaAltura) is not null && unidades.Itens[i].Peso <= v.CapacidadeKg * 1000L) aceita[i / 64] |= 1UL << (i % 64);
            return new Classe(v, [.. g], Limites.VolumeUtil(Vao(v), unidades.Itens), (long)v.Interno.Comprimento * v.Interno.Largura, aceita);
        }).OrderBy(c => c.Modelo.Custo).ThenBy(c => c.Modelo.Interno.Volume)];

        /// <summary>Limites que nenhuma arrumação consegue furar: volume, peso e ao menos um veículo onde cada item caiba.</summary>
        private bool PodeLevar(List<Classe> classes, Combinado c, double ocupacao)
        {
            if (c.VolumeUtil * ocupacao < _volume || c.CapacidadeGramas < _peso || c.Piso < _piso * 0.999999) return false;
            for (var i = 0; i < unidades.Itens.Length; i += 64)
            {
                var aceita = 0UL;
                for (var n = c; n is not null; n = n.Anterior) aceita |= classes[n.Classe].Aceita[i / 64];
                var todos = unidades.Itens.Length - i >= 64 ? ulong.MaxValue : (1UL << (unidades.Itens.Length - i)) - 1;
                if (aceita != todos) return false;
            }
            return true;
        }

        private static List<Veiculo> Lista(List<Classe> classes, Combinado c)
        {
            var lista = new List<Veiculo>();
            for (var n = c; n is not null; n = n.Anterior) lista.Add(classes[n.Classe].Veiculos[n.Quantos - 1]);
            lista.Reverse();
            return lista;
        }

        private static IEnumerable<Combinado> EmOrdemDeCusto(List<Classe> classes)
        {
            var fila = new PriorityQueue<Combinado?, (decimal Custo, int Veiculos, long Volume)>();
            fila.Enqueue(null, (0, 0, 0));
            for (var vistos = 0; vistos < LimiteDeBusca && fila.TryDequeue(out var atual, out var nota); vistos++)
            {
                if (atual is not null) yield return atual;
                // Só acrescenta da última classe usada em diante: cada combinação aparece uma vez.
                for (var i = atual?.Classe ?? 0; i < classes.Count; i++)
                {
                    var (c, quantos) = (classes[i], atual?.Classe == i ? atual.Quantos + 1 : 1);
                    if (quantos > c.Veiculos.Count) continue;
                    fila.Enqueue(new(atual, i, quantos, (atual?.VolumeUtil ?? 0) + c.VolumeUtil, (atual?.CapacidadeGramas ?? 0) + c.Modelo.CapacidadeKg * 1000L, (atual?.Piso ?? 0) + c.Piso, nota.Custo + c.Modelo.Custo),
                        (nota.Custo + c.Modelo.Custo, nota.Veiculos + 1, nota.Volume + c.Modelo.Interno.Volume));
                }
            }
        }

        private Tentativa Carregar(List<Veiculo> combinacao, int rodada = 0, int? nucleos = null)
        {
            var restam = unidades.Quantidades;
            var cargas = new List<(Veiculo, Arranjo)>();
            foreach (var v in combinacao.OrderByDescending(v => v.Interno.Volume).ThenByDescending(v => v.CapacidadeKg))
            {
                if (restam.Sum() == 0) break;
                var chave = $"{rodada}|{v.Interno}|{v.CapacidadeKg}|{v.PortaLargura}|{v.PortaAltura}|{v.Eixos}|{string.Join(',', restam)}";
                // As rodadas de insistência são muitas, não se repetem e correm ao mesmo tempo: só a primeira é guardada.
                Arranjo? arranjo = null;
                if (rodada > 0 || !_memoria.TryGetValue(chave, out arranjo))
                {
                    arranjo = Arrumador.Arrumar(new(Vao(v), v.CapacidadeKg * 1000L, v.PortaLargura, v.PortaAltura, v.Eixos), unidades.Itens, restam, opcoes.ApoioMinimo, nucleos ?? opcoes.NucleosEmUso, ct, rodada, opcoes.SoCompleto && combinacao.Count == 1 && unidades.JaDeFora.Count == 0);
                    if (rodada == 0) _memoria[chave] = arranjo;
                }
                if (arranjo.Colocados.Count == 0) continue;
                cargas.Add((v, arranjo));
                restam = arranjo.Restam;
            }
            return new(cargas, restam, restam.Select((q, i) => q * unidades.Fardos(i)).Sum(), cargas.Sum(c => c.Item1.Custo), combinacao);
        }

        /// <summary>Peso nos eixos na saída e depois de cada parada.</summary>
        private List<PesoNosEixos> PorTrecho(Eixos eixos, List<Passo> passos)
        {
            var paradas = passos.Select(p => unidades.Itens[p.Colocado.Tipo].Entrega).Distinct().Order().ToList();
            return [.. Enumerable.Range(0, paradas.Count + 1).Select(trecho =>
            {
                var abordo = passos.Where(p => unidades.Itens[p.Colocado.Tipo].Entrega is var e && !paradas.Take(trecho).Contains(e)).ToList();
                var (dianteiro, traseiro) = eixos.Pesos(abordo.Sum(p => (double)unidades.Itens[p.Colocado.Tipo].Peso), abordo.Sum(p => unidades.Itens[p.Colocado.Tipo].Peso * (p.Colocado.X + p.Colocado.Tamanho.X / 2d)));
                return new PesoNosEixos(trecho, (int)Math.Round(dianteiro / 1000), (int)Math.Round(traseiro / 1000));
            })];
        }

        private static Espaco Vao(Veiculo v) => new(v.Interno.Comprimento, v.Interno.Altura, v.Interno.Largura);

        private Plano Montar(Tentativa? escolhida)
        {
            var restam = escolhida?.Restam ?? unidades.Quantidades;
            MotivoSobra Motivo(Item i) => veiculos.Any(v => i.Para(Vao(v), v.PortaLargura, v.PortaAltura) is not null && i.Peso <= v.CapacidadeKg * 1000L)
                ? MotivoSobra.SEM_ESPACO : MotivoSobra.NAO_CABE_EM_NENHUM_VEICULO;
            var sobras = restam.SelectMany((q, tipo) => q == 0 ? [] : unidades.Montados is { } m
                    ? m[tipo].Passos.GroupBy(p => m[tipo].Ids[p.Colocado.Tipo]).Select(g => new Sobra(g.Key, g.Count() * q, Motivo(unidades.Itens[tipo])))
                    : [new Sobra(unidades.Itens[tipo].Id, q, Motivo(unidades.Itens[tipo]))])
                .Concat(unidades.JaDeFora).GroupBy(s => (s.FardoId, s.Motivo)).Select(g => new Sobra(g.Key.FardoId, g.Sum(s => s.Quantidade), g.Key.Motivo)).ToList();
            var fora = unidades.JaDeFora.Sum(s => s.Quantidade);
            var mostradas = _tentativas.Where(t => t != escolhida).OrderBy(t => t.FardosFora).ThenBy(t => t.Custo).Take(CombinacoesMostradas - 1)
                .Concat(escolhida is null ? [] : [escolhida]).OrderBy(t => t.Custo)
                .Select(t => new Combinacao([.. t.Cargas.Select(c => c.Veiculo.Id)], t.Custo, t.FardosFora + fora, t == escolhida)).ToList();
            return new([.. (escolhida?.Cargas ?? []).Select(c => Detalhar(c.Veiculo, c.Arranjo))], sobras, mostradas, relogio.Elapsed);
        }

        private VeiculoCarregado Detalhar(Veiculo v, Arranjo arranjo)
        {
            var passos = Sequenciador.Ordenar(arranjo.Colocados, [.. unidades.Itens.Select(i => i.Entrega)]);
            var fardos = new List<FardoPosicionado>();
            var paletes = new List<PaletePosicionado>();
            foreach (var (c, parede, nivel) in passos)
            {
                if (unidades.Montados is not { } montados)
                {
                    fardos.Add(new(fardos.Count + 1, unidades.Itens[c.Tipo].Id, parede, nivel, null, c.X, c.Y, c.Z, c.Tamanho.X, c.Tamanho.Y, c.Tamanho.Z, unidades.Itens[c.Tipo].Peso));
                    continue;
                }
                var palete = montados[c.Tipo];
                var numero = paletes.Count + 1;
                var girado = c.Tamanho.X != opcoes.Palete.Comprimento;
                paletes.Add(new(numero, parede, c.X, c.Z, c.Tamanho.X, c.Tamanho.Z, palete.Altura, palete.Peso, palete.Passos.Count));
                foreach (var (f, _, nivelNoPalete) in palete.Passos)
                    fardos.Add(new(fardos.Count + 1, palete.Ids[f.Tipo], parede, nivelNoPalete, numero,
                        c.X + (girado ? f.Z : f.X), c.Y + opcoes.Palete.AlturaBase + f.Y, c.Z + (girado ? f.X : f.Z),
                        girado ? f.Tamanho.Z : f.Tamanho.X, f.Tamanho.Y, girado ? f.Tamanho.X : f.Tamanho.Z, palete.Pesos[f.Tipo]));
            }

            // Centro de massa das unidades: na carga paletizada, inclui a madeira.
            double peso = passos.Sum(p => (double)unidades.Itens[p.Colocado.Tipo].Peso);
            double Centro(Func<Colocado, double> meio) => passos.Sum(p => unidades.Itens[p.Colocado.Tipo].Peso * meio(p.Colocado)) / peso;
            return new(v, fardos, paletes, passos.Max(p => p.Parede), (long)peso,
                (double)fardos.Sum(f => (long)f.TamanhoX * f.TamanhoY * f.TamanhoZ) / v.Interno.Volume, peso / (v.CapacidadeKg * 1000d), arranjo.ComprimentoUsado,
                Centro(c => c.X + c.Tamanho.X / 2d) / v.Interno.Comprimento, Centro(c => c.Z + c.Tamanho.Z / 2d) / v.Interno.Largura) { PesoPorTrecho = v.Eixos is { } e ? PorTrecho(e, passos) : [] };
        }
    }
}
