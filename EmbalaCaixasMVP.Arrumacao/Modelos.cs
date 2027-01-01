namespace EmbalaCaixasMVP.Arrumacao;

/// <summary>Medidas em milímetros.</summary>
public readonly record struct Medidas(int Comprimento, int Largura, int Altura)
{
    public long Volume => (long)Comprimento * Largura * Altura;
}

public enum ModoCarga { SOLTA, PALETIZADA }

/// <summary>Um tipo de fardo e quantos dele precisam ser levados.</summary>
/// <param name="PesoGramas">Peso de um fardo.</param>
/// <param name="EmpilhamentoMaximo">Quantos fardos iguais podem ficar um sobre o outro. O de baixo aguenta (N − 1) vezes o próprio peso.</param>
/// <param name="PodeTombar">Se pode viajar de lado ou em pé. O normal do papelão é viajar deitado.</param>
/// <param name="Entrega">Parada em que o fardo desce: 1 é a primeira. Quem desce antes fica com o caminho livre até a porta.</param>
public sealed record Fardo(long Id, string Codigo, Medidas Medidas, int PesoGramas, int Quantidade, int EmpilhamentoMaximo = 10, bool PodeTombar = false, int Entrega = 1);

/// <summary>
/// Os dois apoios do veículo no chão: eixo dianteiro (ou pino-rei, na carreta) e eixo ou conjunto traseiro.
/// Posições em milímetros a partir da parede da frente do baú, por dentro. Antes dela, a posição é negativa.
/// </summary>
public sealed record Eixos(int Dianteiro, int Traseiro, int TaraDianteiraKg, int TaraTraseiraKg, int LimiteDianteiroKg, int LimiteTraseiroKg)
{
    /// <summary>Peso em cada apoio, em gramas, com a carga resumida em peso e centro de massa.</summary>
    internal (double Dianteiro, double Traseiro) Pesos(double gramas, double momento)
    {
        var atras = (momento - gramas * Dianteiro) / (Traseiro - Dianteiro);
        return (TaraDianteiraKg * 1000d + gramas - atras, TaraTraseiraKg * 1000d + atras);
    }

    internal Eixos Recuar(int mm) => this with { Dianteiro = Dianteiro - mm, Traseiro = Traseiro - mm };
}

/// <summary>Peso nos eixos em um trecho da viagem. Trecho 0 é a saída; 1, depois da primeira entrega, e assim por diante.</summary>
public sealed record PesoNosEixos(int Trecho, int DianteiroKg, int TraseiroKg);

/// <param name="Interno">Vão livre da carroceria. O comprimento vai da frente até a porta.</param>
/// <param name="PortaLargura">Vão da porta. Zero quando a porta tem a largura e a altura do baú.</param>
/// <param name="Custo">Custo desta viagem. É o que decide entre combinações que levam a carga toda.</param>
/// <param name="Eixos">Sem eles, o peso por eixo não é conferido.</param>
public sealed record Veiculo(long Id, string Nome, Medidas Interno, int CapacidadeKg, decimal Custo, int PortaLargura = 0, int PortaAltura = 0, Eixos? Eixos = null);

public sealed record Palete(int Comprimento = 1200, int Largura = 1000, int AlturaBase = 150, int PesoGramas = 25_000, int AlturaMaxima = 2000, int CargaMaximaKg = 1000);

public sealed record Opcoes
{
    public ModoCarga Modo { get; init; } = ModoCarga.SOLTA;
    /// <summary>Parte da base que precisa estar apoiada, de 0 a 1.</summary>
    public double ApoioMinimo { get; init; } = 0.75;
    public Palete Palete { get; init; } = new();
    /// <summary>Tempo para procurar combinações. Esgotado, fica a melhor encontrada.</summary>
    public TimeSpan TempoLimite { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>Valor recomendado: quatro núcleos trazem quase todo o ganho possível.</summary>
    public const int LimiteNucleosPadrao = 4;
    /// <summary>
    /// Núcleos que um cálculo pode usar ao mesmo tempo. Sem valor definido, vale <see cref="LimiteNucleosPadrao"/>; 1 desliga o paralelismo.
    /// Nunca passa dos núcleos da máquina, e acima de 4 quase não há ganho. O valor muda o tempo, não a carga encontrada.
    /// </summary>
    public int LimiteNucleos { get; init; } = LimiteNucleosPadrao;

    /// <summary>
    /// Tempo para insistir, com outras arrumações, nas combinações mais baratas que falharam sem prova de que são impossíveis.
    /// Zero desliga. Conta dentro do <see cref="TempoLimite"/>.
    /// </summary>
    public TimeSpan TempoInsistencia { get; init; } = TimeSpan.Zero;

    /// <summary>
    /// A resposta só interessa se levar tudo: o cálculo para assim que fica certo que não leva, e o plano que volta está incompleto.
    /// Quando leva tudo, a carga é a mesma do cálculo inteiro.
    /// </summary>
    public bool SoCompleto { get; init; }

    internal int NucleosEmUso => Math.Min(LimiteNucleos, Environment.ProcessorCount);
}

/// <summary>Onde um fardo ficou. X cresce da frente para a porta, Y do piso para o teto e Z da esquerda para a direita.</summary>
public sealed record FardoPosicionado(
    int Sequencia, long FardoId, int Parede, int Nivel, int? Palete,
    int X, int Y, int Z, int TamanhoX, int TamanhoY, int TamanhoZ, int PesoGramas);

public sealed record PaletePosicionado(int Numero, int Parede, int X, int Z, int TamanhoX, int TamanhoZ, int Altura, int PesoGramas, int Fardos);

/// <param name="VolumeOcupado">Fração do volume da carroceria, de 0 a 1.</param>
/// <param name="CentroX">Centro de massa ao longo do comprimento: 0 na frente, 1 na porta.</param>
/// <param name="CentroZ">Centro de massa na largura: 0 na esquerda, 1 na direita.</param>
public sealed record VeiculoCarregado(
    Veiculo Veiculo, IReadOnlyList<FardoPosicionado> Fardos, IReadOnlyList<PaletePosicionado> Paletes,
    int Paredes, long PesoGramas, double VolumeOcupado, double PesoOcupado, int ComprimentoUsado, double CentroX, double CentroZ)
{
    /// <summary>Vazio quando o veículo não tem os eixos cadastrados.</summary>
    public IReadOnlyList<PesoNosEixos> PesoPorTrecho { get; init; } = [];
    /// <summary>Espaço livre deixado junto da cabine para aliviar o eixo dianteiro. Precisa ser travado.</summary>
    public int RecuoFrontal => Fardos.Count == 0 ? 0 : Math.Min(Fardos.Min(f => f.X), Paletes.Count == 0 ? int.MaxValue : Paletes.Min(p => p.X));
}

public enum MotivoSobra { SEM_ESPACO, NAO_CABE_EM_NENHUM_VEICULO, NAO_CABE_NO_PALETE }

public sealed record Sobra(long FardoId, int Quantidade, MotivoSobra Motivo);

/// <summary>Combinação testada. Fica no resultado para explicar a escolha.</summary>
public sealed record Combinacao(IReadOnlyList<long> VeiculoIds, decimal Custo, int FardosDeFora, bool Escolhida);

public sealed record Plano(
    IReadOnlyList<VeiculoCarregado> Veiculos, IReadOnlyList<Sobra> Sobras, IReadOnlyList<Combinacao> Combinacoes, TimeSpan Duracao)
{
    public bool Completo => Sobras.Count == 0;
    /// <summary>
    /// Menor custo que ainda não foi descartado por volume, peso ou medida. Nenhuma arrumação, de nenhum método, sai por menos.
    /// Nulo quando nem a frota inteira daria conta.
    /// </summary>
    public decimal? CustoMinimo { get; init; }
    /// <summary>Está provado que não existe combinação mais barata.</summary>
    public bool Comprovado => Completo && CustoMinimo == Custo;
    public decimal Custo => Veiculos.Sum(v => v.Veiculo.Custo);
}
