using EmbalaCaixasMVP.Domain.Cadastros;
using EmbalaCaixasMVP.Domain.Comum;
using EmbalaCaixasMVP.Domain.Estoque;
using EmbalaCaixasMVP.Domain.Pedidos;

namespace EmbalaCaixasMVP.Tests.Unidade;

public sealed class DominioTests
{
    private static Lote Lote(long id, int dia, int saldo, long caixa = 1)
    {
        var l = new Lote { Id = id, CaixaId = caixa, Numero = $"L{id}", FabricadoEm = new(2026, 12, dia) };
        Assert.True(l.Ajustar(saldo).Sucesso);
        return l;
    }

    [Fact]
    public void Fardo_segue_a_planificacao_da_caixa_normal()
    {
        // Caixa 400 × 300 × 200 em onda C: chapa de 1435 × 500, dobrada em 700 × 500, com duas espessuras de 4 mm.
        var f = FardoPadrao.Calcular(400, 300, 200, TipoOnda.C, 440, 25);
        Assert.Equal((700, 500, 200), (f.Comprimento, f.Largura, f.Altura));
        Assert.Equal(7892, f.PesoGramas);
    }

    [Fact]
    public void Separacao_usa_o_lote_mais_antigo_primeiro()
    {
        var (novo, velho) = (Lote(1, 20, 10), Lote(2, 1, 6));
        var r = Separador.Separar([novo, velho], [(1, "CX", 9)]);
        Assert.Equal([new Separacao(2, 1, 6), new Separacao(1, 1, 3)], r.Valor);
        Assert.Equal((0, 7), (velho.Livre, novo.Livre));
    }

    [Fact]
    public void Falta_de_estoque_nao_reserva_nada()
    {
        var (a, b) = (Lote(1, 1, 10), Lote(2, 1, 2, caixa: 2));
        var r = Separador.Separar([a, b], [(1, "CX 1", 5), (2, "CX 2", 3)]);
        Assert.Equal("estoque_insuficiente", r.Erro!.Codigo);
        Assert.Contains("CX 2", r.Erro.Mensagem);
        Assert.Equal((0, 0), (a.Reservado, b.Reservado));
    }

    [Fact]
    public void Lote_nao_fica_abaixo_do_reservado()
    {
        var l = Lote(1, 1, 10);
        l.Reservar(6);
        Assert.False(l.Ajustar(5).Sucesso);
        Assert.True(l.Ajustar(6).Sucesso);
        l.Expedir(4);
        l.Liberar(2);
        Assert.Equal((2, 0), (l.Saldo, l.Reservado));
        Assert.Throws<InvalidOperationException>(() => l.Expedir(1));
    }

    [Fact]
    public void Pedido_segue_a_ordem_das_situacoes()
    {
        var p = new Pedido();
        Assert.False(p.Expedir(0).Sucesso);
        Assert.False(p.Entregar().Sucesso);
        Assert.True(p.Confirmar().Sucesso);
        Assert.False(p.Confirmar().Sucesso);
        Assert.False(p.PodeEditar().Sucesso);
        Assert.Equal("sem_carga", p.Expedir(null).Erro!.Codigo);
        Assert.Equal("carga_incompleta", p.Expedir(3).Erro!.Codigo);
        Assert.True(p.Expedir(0).Sucesso);
        Assert.False(p.Cancelar().Sucesso);
        Assert.True(p.Entregar().Sucesso);
        Assert.Equal(StatusPedido.ENTREGUE, p.Status);
    }

    [Fact]
    public void Frete_conta_ida_e_volta_pela_estrada()
    {
        // Um grau de latitude tem cerca de 111,2 km em linha reta.
        Assert.InRange(Frete.DistanciaKm(-22, -51, -23, -51)!.Value, 144, 145.5m);
        Assert.Null(Frete.DistanciaKm(null, -51, -23, -51));
        Assert.Equal(700, Frete.Custo(200, 2.5m, 100));
        Assert.Equal(200, Frete.Custo(200, 2.5m, null));
    }

    [Fact]
    public void Horario_de_recebimento_vira_periodos_a_partir_da_saida()
    {
        // Sexta, 2 de janeiro de 2026, às 9h.
        var sexta = new DateTime(2026, 1, 2, 9, 0, 0);
        var r = new Recebimento(new(7, 0), new(11, 0), new(13, 0), new(16, 30), DiasSemana.SEGUNDA | DiasSemana.TERCA | DiasSemana.QUARTA | DiasSemana.QUINTA | DiasSemana.SEXTA);
        Assert.Equal([(-7200, 7200), (14_400, 27_000)], r.Periodos(sexta, 86_400)!);
        Assert.Equal("seg a sex, das 7h às 11h e das 13h às 16h30", r.Texto());
        Assert.Equal(TimeSpan.Zero, r.Espera(sexta));
        Assert.Equal(TimeSpan.FromHours(1), r.Espera(sexta.AddHours(3)));
        // Depois do fim na sexta, só na segunda.
        Assert.Equal(new DateTime(2026, 1, 5, 7, 0, 0), sexta.AddHours(8) + r.Espera(sexta.AddHours(8)));
        Assert.Null(new Recebimento().Periodos(sexta, 86_400));
        Assert.Empty(new Recebimento(new(7, 0), new(8, 0), Dias: DiasSemana.DOMINGO).Periodos(sexta, 3600)!);
        string Dias(DiasSemana d) => new Recebimento(new(7, 0), new(8, 0), Dias: d).Texto().Split(", das")[0];
        Assert.Equal(("seg, qua e sáb", "dom", "sáb e dom"), (Dias(DiasSemana.SEGUNDA | DiasSemana.QUARTA | DiasSemana.SABADO), Dias(DiasSemana.DOMINGO), Dias(DiasSemana.DOMINGO | DiasSemana.SABADO)));
    }

    [Fact]
    public void Horario_de_recebimento_mal_preenchido_e_recusado()
    {
        TimeOnly H(int h) => new(h, 0);
        foreach (var r in new Recebimento[] { new(H(7)), new(null, H(7)), new(H(9), H(8)), new(H(8), H(8)), new(null, null, H(13), H(15)), new(H(7), H(12), H(11), H(15)), new(H(7), H(12), H(13)), new(H(7), H(8), Dias: DiasSemana.NENHUM), new(H(7), H(8), Dias: (DiasSemana)128), new(Dias: DiasSemana.SEXTA) })
            Assert.NotNull(r.Problema());
        Assert.Null(new Recebimento().Problema());
        Assert.Null(new Recebimento(H(7), H(12), H(13), H(15), DiasSemana.SEXTA).Problema());
    }
}
