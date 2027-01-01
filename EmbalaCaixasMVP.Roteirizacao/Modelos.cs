namespace EmbalaCaixasMVP.Roteirizacao;

/// <summary>Período em que o cliente recebe, em segundos desde a primeira saída possível. Vale a hora da chegada: a descarga pode terminar depois do fim.</summary>
public readonly record struct Janela(int Inicio, int Fim);

/// <summary>Um pedido a entregar. Pedidos do mesmo cliente, um depois do outro, são uma parada só.</summary>
/// <param name="Volume">Na mesma unidade do <see cref="Transporte.VolumeUtil"/>.</param>
/// <param name="Prioridade">De 1 a 100. Quando nem tudo cabe na frota, fica de fora quem tem o menor número.</param>
public sealed record Entrega(long Id, long ClienteId, long Volume, long PesoGramas, int DescargaSegundos = 0, int Prioridade = 1)
{
    /// <summary>Em ordem e sem sobreposição. Nulo recebe a qualquer hora; vazio não recebe nunca. Quem chega antes espera.</summary>
    public IReadOnlyList<Janela>? Janelas { get; init; }
}

/// <param name="Piso">Na mesma unidade do <see cref="Problema.PisoMinimo"/>.</param>
/// <param name="Forma">O que mais distingue o veículo na hora de carregar. Veículos iguais em tudo, fora o Id, são intercambiáveis.</param>
public sealed record Transporte(long Id, long VolumeUtil, long CapacidadeGramas, decimal CustoSaida, decimal CustoKm, decimal CustoHora, string Forma = "", double Piso = double.MaxValue);

/// <summary>Distâncias e tempos entre os locais. A posição 0 é a fábrica; a posição i é a entrega i - 1 da lista. A ida pode ser diferente da volta.</summary>
public sealed record Matriz(int[,] Metros, int[,] Segundos);

public sealed record Problema(IReadOnlyList<Entrega> Entregas, IReadOnlyList<Transporte> Frota, Matriz Matriz)
{
    /// <summary>Tempo máximo de uma viagem, da saída à volta. Zero é sem limite.</summary>
    public int JornadaSegundos { get; init; }
    /// <summary>Até quando um veículo pode sair, em segundos desde a primeira saída possível. Ele sai mais tarde quando isso evita espera no cliente.</summary>
    public int UltimaSaidaSegundos { get; init; }
    /// <summary>Manobra, conferência e papéis em cada cliente, além da descarga.</summary>
    public int SegundosPorParada { get; init; }
    /// <summary>Ordens de visita em que a carga é tentada, para um mesmo conjunto e veículo, antes de desistir dele.</summary>
    public int OrdensPorConjunto { get; init; } = 6;
    /// <summary>Área de piso que estas entregas juntas exigem, no mínimo. Opcional: aperta o limite que serve de prova, nos problemas resolvidos inteiros, e ajuda a prever o que cabe, nos outros.</summary>
    public Func<IReadOnlyList<int>, double>? PisoMinimo { get; init; }
    public TimeSpan TempoLimite { get; init; } = TimeSpan.FromSeconds(12);
    /// <summary>
    /// Núcleos que o cálculo pode usar ao mesmo tempo, somando a busca e os testes de carga. Acima de 1, <see cref="Cabe"/> é chamado por mais de uma
    /// linha de execução. Serve para testar mais cargas no mesmo tempo. Com tempo de sobra, e se quem não cabe também não cabe
    /// com mais pedidos, o plano é o mesmo com qualquer valor. A exceção é de 40 a 90 pedidos: a busca é sorteada e para pelo relógio, e o plano pode mudar de uma vez para outra.
    /// </summary>
    public int LimiteNucleos { get; init; } = 1;
}

/// <summary>
/// Diz se a carga entra no veículo com as entregas nesta ordem. Com <paramref name="ordemLivre"/>, a pergunta é mais fácil:
/// se cabe quando a ordem de descarga não importa.
/// </summary>
/// <param name="entregas">Posições na lista de entregas, da primeira parada para a última.</param>
/// <param name="esforco">De 0 a 3. Zero é a resposta rápida; os outros voltam ao que foi recusado, com mais tempo para achar uma arrumação.</param>
/// <param name="nucleos">Quantos núcleos este teste pode usar. Os outros estão com os testes que correm ao mesmo tempo.</param>
public delegate bool Cabe(Transporte veiculo, IReadOnlyList<int> entregas, bool ordemLivre, int esforco, int nucleos);

public enum MotivoFora
{
    /// <summary>Sozinho, já passa do que qualquer veículo leva.</summary>
    NAO_CABE,
    /// <summary>Ir, descarregar e voltar passa da jornada.</summary>
    LONGE_DEMAIS,
    /// <summary>Não há saída que chegue dentro do horário de recebimento e respeite a jornada.</summary>
    FORA_DO_HORARIO,
    /// <summary>A frota disponível já está ocupada com outros pedidos.</summary>
    SEM_VEICULO
}

/// <param name="Entregas">Posições na lista de entregas, na ordem de visita.</param>
/// <param name="Saida">Segundos desde a primeira saída possível.</param>
/// <param name="Chegadas">Segundos desde a saída até chegar a cada entrega.</param>
/// <param name="Esperas">Segundos parado em cada entrega até o cliente começar a receber. Já contados no tempo e no custo.</param>
public sealed record Rota(Transporte Veiculo, IReadOnlyList<int> Entregas, int Saida, IReadOnlyList<int> Chegadas, IReadOnlyList<int> Esperas, int Metros, int Segundos, decimal Custo);

/// <param name="CustoMinimo">Nenhum plano que atenda os mesmos pedidos sai por menos que isto. Nulo quando não há como afirmar.</param>
/// <param name="Comprovada">Está provado que não há plano mais barato que atenda estes mesmos pedidos, com estas distâncias, custos e jornada.</param>
/// <param name="CargasTestadas">Arrumações conferidas durante a busca.</param>
public sealed record Solucao(IReadOnlyList<Rota> Rotas, IReadOnlyList<(int Entrega, MotivoFora Motivo)> DeFora, decimal Custo, decimal? CustoMinimo, bool Comprovada, int CargasTestadas, TimeSpan Duracao);
