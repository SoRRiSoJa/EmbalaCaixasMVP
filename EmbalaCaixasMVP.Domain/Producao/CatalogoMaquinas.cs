using EmbalaCaixasMVP.Domain.Comum;

namespace EmbalaCaixasMVP.Domain.Producao;

public enum GrupoMaquina { ONDULACAO, CONJUNTO, CONVERSAO, ACABAMENTO }

/// <summary>Dado técnico que fica no cadastro para consulta e não entra no cálculo do processo.</summary>
public sealed record CampoFicha(string Chave, string Rotulo);

/// <param name="Padrao">Operações que toda máquina deste tipo faz.</param>
/// <param name="Opcionais">Operações que só alguns modelos fazem, marcadas no cadastro.</param>
/// <param name="Medidas">O que os limites de medida descrevem. Nulo quando o tipo não limita o tamanho.</param>
/// <param name="LimitaComprimento">Falso quando só a largura importa.</param>
public sealed record InfoMaquina(TipoMaquina Tipo, string Nome, string Funcao, GrupoMaquina Grupo, UnidadeVelocidade Unidade, Operacao Padrao = Operacao.NENHUMA, Operacao Opcionais = Operacao.NENHUMA,
    string? Medidas = null, bool LimitaComprimento = true, params CampoFicha[] Ficha)
{
    /// <summary>Parte de uma onduladeira: limita a linha, mas não é uma etapa do processo.</summary>
    public bool Conjunto => Grupo == GrupoMaquina.CONJUNTO;
    public Operacao Possiveis => Padrao | Opcionais;
    /// <summary>A máquina só é usada quando o bloco tem uma destas operações. A FFG não serve só para imprimir ou só para colar.</summary>
    public Operacao Essencial => Tipo == TipoMaquina.FFG ? Operacao.ENTALHAR | Operacao.CORTE_VINCO : Possiveis;
    public bool UsaOndas => Grupo is GrupoMaquina.ONDULACAO or GrupoMaquina.CONVERSAO;
    public bool PodeImprimir => Possiveis.HasFlag(Operacao.IMPRIMIR);
}

/// <summary>Tipos de máquina de uma fábrica de papelão ondulado, com o que se cadastra de cada um.</summary>
public static class CatalogoMaquinas
{
    private const string Papel = "Papel", Chapa = "Chapa", Fardo = "Fardo";

    public static IReadOnlyList<InfoMaquina> Todos { get; } =
    [
        new(TipoMaquina.ONDULADEIRA, "Onduladeira", "Linha contínua que transforma bobinas de papel em chapas cortadas na medida.", GrupoMaquina.ONDULACAO, UnidadeVelocidade.METROS_MINUTO, Operacao.ONDULAR,
            Medidas: Papel, Ficha: [new("cortes_largura", "Chapas lado a lado, no máximo"), new("niveis_corte", "Níveis da cortadeira transversal"), new("pressao_vapor_bar", "Pressão do vapor (bar)"), new("consumo_vapor_kg_h", "Consumo de vapor (kg/h)")]),

        new(TipoMaquina.PORTA_BOBINAS, "Porta-bobinas e emendador", "Sustenta os rolos de papel e troca a bobina sem parar a linha.", GrupoMaquina.CONJUNTO, UnidadeVelocidade.METROS_MINUTO, Medidas: Papel, LimitaComprimento: false,
            Ficha: [new("bobina_diametro_mm", "Diâmetro máximo da bobina (mm)"), new("bobina_peso_kg", "Peso máximo da bobina (kg)"), new("velocidade_emenda_m_min", "Velocidade máxima na emenda (m/min)")]),
        new(TipoMaquina.CABECOTE_ONDULADOR, "Cabeçote ondulador", "Forma as ondas do miolo entre rolos dentados e cola a primeira capa (face simples).", GrupoMaquina.CONJUNTO, UnidadeVelocidade.METROS_MINUTO, Medidas: Papel, LimitaComprimento: false,
            Ficha: [new("rolo_diametro_mm", "Diâmetro do rolo ondulador (mm)"), new("rolo_temperatura_c", "Temperatura do rolo (°C)"), new("onda_altura_mm", "Altura da onda (mm)"), new("troca_rolo_min", "Troca do par de rolos (min)")]),
        new(TipoMaquina.PRE_AQUECEDOR, "Ponte e pré-aquecedor", "Acumula a face simples e acerta temperatura e umidade antes da colagem final.", GrupoMaquina.CONJUNTO, UnidadeVelocidade.METROS_MINUTO, Medidas: Papel, LimitaComprimento: false,
            Ficha: [new("cilindros", "Cilindros aquecidos"), new("cilindro_diametro_mm", "Diâmetro do cilindro (mm)"), new("temperatura_c", "Temperatura (°C)")]),
        new(TipoMaquina.COLADEIRA_DUPLA, "Coladeira dupla e mesa secadora", "Aplica cola nas pontas das ondas, une a capa externa e seca a chapa com calor e pressão.", GrupoMaquina.CONJUNTO, UnidadeVelocidade.METROS_MINUTO, Medidas: Papel, LimitaComprimento: false,
            Ficha: [new("mesa_comprimento_m", "Comprimento da mesa secadora (m)"), new("mesa_temperatura_c", "Temperatura da mesa (°C)"), new("cola_gramatura_g_m2", "Aplicação de cola (g/m²)")]),
        new(TipoMaquina.RISCADEIRA, "Riscadeira longitudinal", "Faz os vincos no sentido da linha, apara as bordas e divide a largura em várias chapas.", GrupoMaquina.CONJUNTO, UnidadeVelocidade.METROS_MINUTO, Medidas: Papel, LimitaComprimento: false,
            Ficha: [new("facas", "Facas de corte"), new("vincadores", "Pares de vincadores"), new("corte_minimo_mm", "Menor largura de corte (mm)"), new("troca_medida_s", "Troca de medida (s)")]),
        new(TipoMaquina.CORTADEIRA, "Cortadeira transversal", "Corta a chapa contínua no comprimento exato.", GrupoMaquina.CONJUNTO, UnidadeVelocidade.METROS_MINUTO, Medidas: Papel,
            Ficha: [new("niveis", "Níveis de corte"), new("precisao_mm", "Precisão do corte (± mm)")]),
        new(TipoMaquina.EMPILHADOR, "Empilhador", "Organiza e empilha as chapas prontas.", GrupoMaquina.CONJUNTO, UnidadeVelocidade.METROS_MINUTO, Medidas: Papel,
            Ficha: [new("pilha_altura_mm", "Altura máxima da pilha (mm)"), new("pilha_peso_kg", "Peso máximo da pilha (kg)")]),

        new(TipoMaquina.IMPRESSORA_FLEXO, "Impressora flexográfica", "Imprime logotipos, textos e códigos de barras. Alguns modelos entalham ou cortam na mesma passada.", GrupoMaquina.CONVERSAO, UnidadeVelocidade.CHAPAS_HORA, Operacao.IMPRIMIR, Operacao.ENTALHAR | Operacao.CORTE_VINCO,
            Chapa, Ficha: [new("cilindro_passo_mm", "Circunferência do cilindro de impressão (mm)"), new("impressao_largura_mm", "Largura máxima de impressão (mm)"), new("anilox_linhas_cm", "Anilox (linhas/cm)"), new("registro_mm", "Precisão de registro (± mm)")]),
        new(TipoMaquina.SLOTTER, "Slotter (riscadeira e entalhadeira)", "Faz os vincos e os entalhes das abas da maleta.", GrupoMaquina.CONVERSAO, UnidadeVelocidade.CHAPAS_HORA, Operacao.ENTALHAR, Operacao.IMPRIMIR,
            Chapa, Ficha: [new("entalhe_profundidade_mm", "Profundidade máxima do entalhe (mm)"), new("entalhe_largura_mm", "Largura do entalhe (mm)"), new("vinco_distancia_mm", "Menor distância entre vincos (mm)"), new("precisao_mm", "Precisão (± mm)")]),
        new(TipoMaquina.CORTE_VINCO_ROTATIVA, "Corte e vinco rotativa", "Corta formatos, alças e furos com faca em cilindro, em alta velocidade.", GrupoMaquina.CONVERSAO, UnidadeVelocidade.CHAPAS_HORA, Operacao.CORTE_VINCO, Operacao.IMPRIMIR,
            Chapa, Ficha: [new("cilindro_passo_mm", "Circunferência do cilindro da faca (mm)"), new("corte_largura_mm", "Largura máxima de corte (mm)"), new("precisao_mm", "Precisão (± mm)")]),
        new(TipoMaquina.CORTE_VINCO_PLANA, "Corte e vinco plana", "Prensa a chapa contra faca plana. Dá mais precisão de encaixe e serve bem a tiragens menores.", GrupoMaquina.CONVERSAO, UnidadeVelocidade.CHAPAS_HORA, Operacao.CORTE_VINCO,
            Medidas: Chapa, Ficha: [new("forca_corte_t", "Força de corte (t)"), new("margem_pinca_mm", "Margem da pinça (mm)"), new("corte_comprimento_mm", "Comprimento máximo de corte (mm)"), new("corte_largura_mm", "Largura máxima de corte (mm)")]),
        new(TipoMaquina.FFG, "Flexo Folder Gluer (FFG)", "Imprime, entalha, dobra e cola em uma passada só.", GrupoMaquina.CONVERSAO, UnidadeVelocidade.CHAPAS_HORA, Operacao.IMPRIMIR | Operacao.ENTALHAR | Operacao.COLAR, Operacao.CORTE_VINCO | Operacao.AMARRAR,
            Chapa, Ficha: [new("cilindro_passo_mm", "Circunferência do cilindro de impressão (mm)"), new("entalhe_profundidade_mm", "Profundidade máxima do entalhe (mm)"), new("aba_cola_mm", "Largura da aba de cola (mm)"), new("registro_mm", "Precisão de registro (± mm)")]),
        new(TipoMaquina.COLADEIRA, "Coladeira", "Dobra a caixa e cola a aba lateral.", GrupoMaquina.CONVERSAO, UnidadeVelocidade.PECAS_HORA, Operacao.COLAR, Operacao.GRAMPEAR,
            Chapa, Ficha: [new("aba_cola_mm", "Largura da aba de cola (mm)"), new("pontos_colagem", "Pontos de colagem"), new("velocidade_esteira_m_min", "Velocidade da esteira (m/min)")]),
        new(TipoMaquina.GRAMPEADEIRA, "Grampeadeira", "Fecha a aba lateral com grampos metálicos.", GrupoMaquina.CONVERSAO, UnidadeVelocidade.PECAS_HORA, Operacao.GRAMPEAR,
            Medidas: Chapa, Ficha: [new("grampos_min", "Grampos por minuto"), new("grampo_distancia_min_mm", "Menor distância entre grampos (mm)"), new("grampo_distancia_max_mm", "Maior distância entre grampos (mm)"), new("cabecotes", "Cabeçotes")]),

        new(TipoMaquina.AMARRADEIRA, "Amarradeira", "Junta as peças em fardos, com fita plástica.", GrupoMaquina.ACABAMENTO, UnidadeVelocidade.FARDOS_HORA, Operacao.AMARRAR,
            Medidas: Fardo, Ficha: [new("fita_largura_mm", "Largura da fita (mm)"), new("tensao_n", "Tensão da fita (N)"), new("fardo_altura_mm", "Altura máxima do fardo (mm)"), new("fitas", "Fitas por fardo")]),
        new(TipoMaquina.PALETIZADORA, "Paletizadora", "Organiza os fardos sobre os paletes.", GrupoMaquina.ACABAMENTO, UnidadeVelocidade.FARDOS_HORA, Operacao.PALETIZAR,
            Medidas: Fardo, Ficha: [new("palete_altura_mm", "Altura máxima do palete carregado (mm)"), new("palete_peso_kg", "Peso máximo do palete (kg)")])
    ];

    private static readonly Dictionary<TipoMaquina, InfoMaquina> PorTipo = Todos.ToDictionary(i => i.Tipo);

    public static InfoMaquina De(TipoMaquina tipo) => PorTipo[tipo];

    /// <summary>As operações contidas no conjunto, na ordem do processo.</summary>
    public static IEnumerable<Operacao> Separar(this Operacao operacoes) => Enum.GetValues<Operacao>().Where(o => o != Operacao.NENHUMA && operacoes.HasFlag(o));

    public static string Nome(this Operacao o) => o switch
    {
        Operacao.ONDULAR => "fabricar a chapa", Operacao.IMPRIMIR => "imprimir", Operacao.ENTALHAR => "vincar e entalhar", Operacao.CORTE_VINCO => "cortar e vincar com faca",
        Operacao.COLAR => "dobrar e colar", Operacao.GRAMPEAR => "dobrar e grampear", Operacao.AMARRAR => "amarrar os fardos", Operacao.PALETIZAR => "paletizar", _ => ""
    };

    /// <summary>"Imprimir, vincar e entalhar".</summary>
    public static string Texto(this Operacao operacoes)
    {
        var t = string.Join(", ", operacoes.Separar().Select(Nome));
        return t.Length == 0 ? "" : char.ToUpperInvariant(t[0]) + t[1..];
    }
}
