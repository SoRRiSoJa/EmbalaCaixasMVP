using Bogus;
using EmbalaCaixasMVP.Arrumacao;

namespace EmbalaCaixasMVP.Tests.Unidade;

public sealed class ArrumacaoTests
{
    private static readonly Veiculo Van = new(1, "Van", new(2800, 1700, 1750), 1200, 180), Vuc = new(2, "VUC", new(4300, 2100, 2100), 3000, 320), Toco = new(3, "Toco", new(7000, 2400, 2500), 6500, 560), Truck = new(4, "Truck", new(8500, 2450, 2700), 13000, 750);

    private static void Conferido(Plano plano, IReadOnlyList<Fardo> fardos, Opcoes? opcoes = null)
    {
        Assert.Empty(Verificador.Conferir(plano, fardos, opcoes));
        // Nada que já entrou pode tapar o caminho do que ainda vai entrar pela porta. O palete é montado fora: dentro dele não há porta.
        foreach (var v in plano.Veiculos)
            foreach (var a in v.Fardos)
                Assert.DoesNotContain(v.Fardos, b => b.Sequencia < a.Sequencia && (a.Palete is null || a.Palete != b.Palete) && b.X >= a.X + a.TamanhoX && b.Y < a.Y + a.TamanhoY && a.Y < b.Y + b.TamanhoY && b.Z < a.Z + a.TamanhoZ && a.Z < b.Z + b.TamanhoZ);
    }

    [Theory]
    [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(4)] [InlineData(5)] [InlineData(6)] [InlineData(7)] [InlineData(8)]
    public void Cargas_sorteadas_respeitam_as_regras_nos_dois_modos(int semente)
    {
        var f = new Faker { Random = new Randomizer(semente) };
        var fardos = Enumerable.Range(1, f.Random.Int(1, 7)).Select(i => new Fardo(i, $"CX {i}", new(f.Random.Int(300, 1400), f.Random.Int(250, 1100), f.Random.Int(60, 320)), f.Random.Int(3000, 28000), f.Random.Int(5, 90),
            f.Random.Int(3, 15), f.Random.Bool(0.3f))).ToList();
        foreach (var modo in Enum.GetValues<ModoCarga>())
        {
            var opcoes = new Opcoes { Modo = modo, ApoioMinimo = 0.75 };
            Conferido(Planejador.Planejar([Van, Vuc, Toco, Truck], fardos, opcoes, default), fardos, opcoes);
        }
    }

    [Theory]
    [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(4)]
    public void O_limite_de_nucleos_muda_o_tempo_mas_nao_a_carga(int semente)
    {
        var f = new Faker { Random = new Randomizer(semente) };
        var fardos = Enumerable.Range(1, 8).Select(i => new Fardo(i, $"CX {i}", new(f.Random.Int(300, 1300), f.Random.Int(250, 1000), f.Random.Int(80, 300)), f.Random.Int(3000, 20000), f.Random.Int(10, 50),
            f.Random.Int(4, 12), f.Random.Bool(0.3f))).ToList();
        foreach (var modo in Enum.GetValues<ModoCarga>())
        {
            // Sem corte por tempo, que faria a busca parar em pontos diferentes.
            string Posicoes(int nucleos) => string.Join('\n', Planejador.Planejar([Van, Vuc, Toco, Truck], fardos, new() { Modo = modo, LimiteNucleos = nucleos, TempoLimite = TimeSpan.FromMinutes(5) })
                .Veiculos.SelectMany(v => v.Fardos.Select(p => $"{v.Veiculo.Id} {p}")));
            var sozinho = Posicoes(1);
            Assert.NotEmpty(sozinho);
            foreach (var nucleos in new[] { 2, 4, 1000 }) Assert.Equal(sozinho, Posicoes(nucleos));
        }
    }

    [Fact]
    public void Sem_limite_de_nucleos_definido_vale_o_minimo_recomendado()
    {
        Assert.Equal(2, new Opcoes().LimiteNucleos);
        Assert.Throws<ArgumentException>(() => Planejador.Planejar([Van], [new(1, "CX", new(600, 500, 200), 5000, 1)], new() { LimiteNucleos = 0 }));
    }

    [Fact]
    public void Calculo_cancelado_para_mesmo_em_paralelo()
    {
        using var cancelado = new CancellationTokenSource();
        cancelado.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => Planejador.Planejar([Van], [new(1, "CX", new(600, 500, 200), 5000, 50)], new() { LimiteNucleos = 4 }, cancelado.Token));
    }

    [Fact]
    public void Fardos_iguais_que_enchem_o_bau_ocupam_quase_tudo()
    {
        Fardo[] fardos = [new(1, "CX", new(600, 500, 200), 5000, 240, 20)];
        var plano = Planejador.Planejar([new(1, "Baú", new(3000, 2400, 2000), 5000, 1)], fardos, new(), default);
        Conferido(plano, fardos);
        Assert.True(plano.Completo, $"Ficaram {plano.Sobras.Sum(s => s.Quantidade)} de fora.");
        Assert.True(plano.Veiculos[0].VolumeOcupado > 0.99);
    }

    [Fact]
    public void Escolhe_o_veiculo_mais_barato_que_leva_tudo()
    {
        Fardo[] poucos = [new(1, "CX", new(600, 500, 200), 6000, 40)];
        Assert.Equal(Van.Id, Assert.Single(Planejador.Planejar([Truck, Toco, Vuc, Van], poucos, new(), default).Veiculos).Veiculo.Id);

        Fardo[] pesados = [new(1, "CX", new(600, 500, 200), 25_000, 100)];
        var plano = Planejador.Planejar([Truck, Toco, Vuc, Van], pesados, new(), default);
        Conferido(plano, pesados);
        Assert.Equal(Vuc.Id, Assert.Single(plano.Veiculos).Veiculo.Id);
        Assert.Contains(plano.Combinacoes, c => c.Escolhida && c.FardosDeFora == 0);
    }

    [Fact]
    public void Junta_veiculos_quando_um_so_nao_basta()
    {
        Fardo[] fardos = [new(1, "CX", new(800, 600, 200), 8000, 300, 12)];
        var plano = Planejador.Planejar([Vuc, Vuc with { Id = 5, Nome = "VUC 2" }, Van], fardos, new(), default);
        Conferido(plano, fardos);
        Assert.True(plano.Veiculos.Count > 1);
    }

    [Fact]
    public void O_que_nao_cabe_volta_com_o_motivo()
    {
        Fardo[] fardos = [new(1, "Normal", new(600, 500, 200), 5000, 10), new(2, "Gigante", new(5000, 3000, 200), 5000, 2), new(3, "Largo", new(1500, 1100, 200), 9000, 4)];
        var plano = Planejador.Planejar([Van, Vuc], fardos, new() { Modo = ModoCarga.PALETIZADA }, default);
        Assert.Contains(Planejador.Planejar([Van, Vuc], fardos, new(), default).Sobras, s => s is { FardoId: 2, Quantidade: 2, Motivo: MotivoSobra.NAO_CABE_EM_NENHUM_VEICULO });
        Assert.Contains(plano.Sobras, s => s is { FardoId: 3, Quantidade: 4, Motivo: MotivoSobra.NAO_CABE_NO_PALETE });
        Assert.DoesNotContain(plano.Sobras, s => s.FardoId == 1);
        Conferido(plano, fardos, new() { Modo = ModoCarga.PALETIZADA });

        Fardo[] muitos = [new(1, "Normal", new(600, 500, 200), 5000, 900)];
        var cheio = Planejador.Planejar([Van], muitos, new(), default);
        Conferido(cheio, muitos);
        Assert.Equal(MotivoSobra.SEM_ESPACO, Assert.Single(cheio.Sobras).Motivo);
    }

    [Fact]
    public void Pilha_respeita_o_limite_de_empilhamento_e_o_giro()
    {
        Fardo[] fardos = [new(1, "CX", new(900, 700, 200), 9000, 40, EmpilhamentoMaximo: 3)];
        var plano = Planejador.Planejar([Toco], fardos, new(), default);
        Conferido(plano, fardos);
        Assert.All(plano.Veiculos[0].Fardos, f => { Assert.InRange(f.Nivel, 1, 3); Assert.Equal(200, f.TamanhoY); });
    }

    [Fact]
    public void Fardo_maior_que_a_porta_nao_embarca()
    {
        Fardo[] fardos = [new(1, "CX", new(1600, 1500, 200), 9000, 2)];
        var plano = Planejador.Planejar([Vuc with { PortaLargura = 1200, PortaAltura = 1900 }], fardos, new(), default);
        Assert.Equal(2, plano.Sobras.Sum(s => s.Quantidade));
    }

    [Fact]
    public void Quem_carrega_troca_de_caixa_o_minimo_possivel()
    {
        // Pilhas independentes de duas caixas: cada parede não deve alternar entre elas.
        Fardo[] fardos = [new(1, "A", new(1000, 1000, 200), 5000, 20, 10), new(2, "B", new(1000, 1000, 200), 5000, 20, 10)];
        var plano = Planejador.Planejar([new(1, "Baú", new(2000, 2000, 2000), 5000, 1)], fardos, new(), default);
        Conferido(plano, fardos);
        foreach (var parede in plano.Veiculos[0].Fardos.GroupBy(f => f.Parede))
        {
            var ids = parede.OrderBy(f => f.Sequencia).Select(f => f.FardoId).ToList();
            Assert.True(ids.Zip(ids.Skip(1)).Count(p => p.First != p.Second) <= 2, string.Join(",", ids));
        }
    }

    [Fact]
    public void Verificador_acusa_carga_adulterada()
    {
        Fardo[] fardos = [new(1, "CX", new(600, 500, 200), 5000, 12)];
        var plano = Planejador.Planejar([Van], fardos, new(), default);
        var v = plano.Veiculos[0];
        Plano Trocar(Func<FardoPosicionado, FardoPosicionado> mudar) => plano with { Veiculos = [v with { Fardos = [.. v.Fardos.Select((f, i) => i == v.Fardos.Count - 1 ? mudar(f) : f)] }] };
        Assert.NotEmpty(Verificador.Conferir(Trocar(f => f with { X = v.Fardos[0].X, Y = v.Fardos[0].Y, Z = v.Fardos[0].Z }), fardos));
        Assert.NotEmpty(Verificador.Conferir(Trocar(f => f with { X = 99_000 }), fardos));
        Assert.NotEmpty(Verificador.Conferir(Trocar(f => f with { Y = f.Y + 50 }), fardos));
        Assert.NotEmpty(Verificador.Conferir(Trocar(f => f with { TamanhoX = f.TamanhoX - 100 }), fardos));
        Assert.NotEmpty(Verificador.Conferir(plano, [fardos[0] with { Quantidade = 13 }]));
    }
}
