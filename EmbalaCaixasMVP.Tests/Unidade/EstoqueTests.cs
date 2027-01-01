using EmbalaCaixasMVP.Domain.Comum;
using EmbalaCaixasMVP.Domain.Estoque;

namespace EmbalaCaixasMVP.Tests.Unidade;

public sealed class EstoqueTests
{
    private static Lote Lote(long id, int saldo)
    {
        var l = new Lote { Id = id, CaixaId = 1, Numero = $"L{id}", FabricadoEm = new(2026, 12, (int)id) };
        Assert.True(l.Ajustar(saldo).Sucesso);
        return l;
    }

    private static Bobina Bobina(int kg)
    {
        var b = new Bobina { Id = 1, Codigo = "B1" };
        b.Ajustar(kg);
        return b;
    }

    [Fact]
    public void Lote_bloqueado_fica_fora_da_reserva_e_guarda_o_que_ja_tinha()
    {
        var (velho, novo) = (Lote(1, 10), Lote(2, 10));
        velho.Reservar(4);
        Assert.True(velho.Bloquear().Sucesso);
        Assert.Equal((0, 4), (velho.Livre, velho.Reservado));
        Assert.Equal([new Separacao(2, 1, 5)], Separador.Separar([velho, novo], [(1, "CX", 5)]).Valor);
        Assert.Equal("estoque_insuficiente", Separador.Separar([velho, novo], [(1, "CX", 6)]).Erro!.Codigo);

        // A fila devolve o reservado de um lote bloqueado sem poder pegá-lo de novo.
        velho.Liberar(4);
        Assert.Equal(0, velho.Reservar(4));
        Assert.Equal("ja_bloqueado", velho.Bloquear().Erro!.Codigo);
        Assert.True(velho.Desbloquear().Sucesso);
        Assert.Equal(10, velho.Livre);
    }

    [Fact]
    public void Bobina_consome_pelo_peso_da_sobra()
    {
        var b = Bobina(1850);
        Assert.Equal(1110, b.Consumir(740).Valor);
        Assert.Equal("sobra_invalida", b.Consumir(740).Erro!.Codigo);
        Assert.Equal(740, b.SaldoKg);
        b.Bloquear();
        Assert.Equal("bobina_bloqueada", b.Consumir(0).Erro!.Codigo);
        b.Desbloquear();
        Assert.Equal(740, b.Consumir(0).Valor);
        Assert.Equal("bobina_vazia", b.Consumir(0).Erro!.Codigo);
        // 1.000 kg de papel de 200 g/m² com 2 m de largura: 2.500 m.
        Assert.Equal(2500, EmbalaCaixasMVP.Domain.Estoque.Bobina.Metros(1000, 200, 2000));
    }

    [Fact]
    public void Curva_abc_separa_80_15_e_5_por_cento()
    {
        var c = Giro.Classificar([(1, 3), (2, 50), (3, 30), (4, 15), (5, 2), (6, 0)]);
        Assert.Equal([ClasseGiro.C, ClasseGiro.A, ClasseGiro.A, ClasseGiro.B, ClasseGiro.C, ClasseGiro.C], c.OrderBy(x => x.Key).Select(x => x.Value));
        // Um item só concentra tudo: é A, mesmo passando dos 80%.
        Assert.Equal(ClasseGiro.A, Giro.Classificar([(9, 10)])[9]);
        Assert.Equal(ClasseGiro.C, Giro.Classificar([(9, 0)])[9]);
    }

    [Fact]
    public void Ponto_de_reposicao_cobre_o_prazo_e_a_variacao()
    {
        // 10 por dia, todos os dias: sem variação, sem segurança.
        Assert.Equal(50, Giro.PontoDeReposicao(900, 90 * 100, 90, 5));
        // O mesmo total em 9 dias de 100: média 10, variância 900, mais 1,645 × √(900 × 5).
        Assert.Equal(161, Giro.PontoDeReposicao(900, 9 * 10_000, 9, 5));
        Assert.Null(Giro.PontoDeReposicao(900, 900 * 900, 1, 5));
        Assert.Equal(12, Giro.Cobertura(120, 900));
        Assert.Null(Giro.Cobertura(120, 0));
    }

    [Fact]
    public void Contagem_prioriza_o_mais_atrasado_para_a_classe()
    {
        Assert.True(Giro.AtrasoDaContagem(ClasseGiro.A, 40) > Giro.AtrasoDaContagem(ClasseGiro.C, 200));
        Assert.True(Giro.AtrasoDaContagem(ClasseGiro.C, 200) > Giro.AtrasoDaContagem(ClasseGiro.B, 60));
    }

    [Theory, InlineData("  a-03 ", "A-03"), InlineData("rua b  -  2", "RUA B-2"), InlineData("   ", null), InlineData(null, null)]
    public void Endereco_igual_escrito_de_outro_jeito_e_o_mesmo(string? digitado, string? esperado) => Assert.Equal(esperado, EnderecoGalpao.Normalizar(digitado));
}
