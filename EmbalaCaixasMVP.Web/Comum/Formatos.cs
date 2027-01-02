using System.Globalization;
using EmbalaCaixasMVP.Application.Privacidade;
using EmbalaCaixasMVP.Application.Producao;
using EmbalaCaixasMVP.Application.Viagens;
using EmbalaCaixasMVP.Arrumacao;
using EmbalaCaixasMVP.Domain.Comum;

namespace EmbalaCaixasMVP.Web.Comum;

public static class Formatos
{
    public static readonly CultureInfo Br = new("pt-BR");
    public static TimeZoneInfo Fuso { get; set; } = TimeZoneInfo.Utc;

    public static string Moeda(this decimal v) => v.ToString("C2", Br).Replace(' ', '\u00a0');
    public static string Qtd(this int v) => v.ToString("#,##0", Br);
    public static string Qtd(this decimal v) => v.ToString("#,##0.#", Br);
    public static string Pct(this decimal fracao) => (fracao * 100).ToString("0", Br) + "%";
    public static string Dia(this DateOnly d) => d.ToString("dd/MM/yyyy", Br);
    public static string Dia(this DateOnly? d) => d?.Dia() ?? "sem data";
    public static DateTime Local(this DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc.ToUniversalTime(), DateTimeKind.Utc), Fuso);
    private static readonly string[] Dias = ["domingo", "segunda", "terça", "quarta", "quinta", "sexta", "sábado"];
    /// <summary>Dia da semana, data e hora: "segunda, 05/01, às 07:30".</summary>
    public static string Quando(this DateTime local) => $"{Dias[(int)local.DayOfWeek]}, {local.ToString("dd/MM", Br)}, às {local.ToString("HH:mm", Br)}";
    /// <summary>Só a hora, ou com o dia quando muda em relação à saída.</summary>
    public static string HoraDesde(this DateTime local, DateTime saida) => local.Date == saida.Date ? local.ToString("HH:mm", Br) : local.Quando();
    public static string DataHora(this DateTime utc) => utc.Local().ToString("dd/MM/yyyy HH:mm", Br);
    public static string DataHora(this DateTime? utc) => utc?.DataHora() ?? "–";
    public static DateOnly Hoje => DateOnly.FromDateTime(DateTime.UtcNow.Local());

    /// <summary>Milímetros em centímetros, sem a unidade.</summary>
    public static string Cm(this int mm) => (mm / 10m).ToString("0.#", Br);
    public static string Metros(this int mm) => (mm / 1000m).ToString("0.00", Br);
    public static string Kg(this long gramas) => (gramas / 1000m).ToString("#,##0", Br) + "\u00a0kg";
    public static string Kg(this int gramas) => (gramas / 1000m).ToString("#,##0.0", Br) + "\u00a0kg";
    public static string Fardos(this int n) => n == 1 ? "1 fardo" : $"{n.Qtd()} fardos";

    /// <summary>Peso de bobina, que já vem em quilos.</summary>
    public static string Quilos(this int kg) => $"{kg.Qtd()}\u00a0kg";

    public static string Km(this int metros) => (metros / 1000m).ToString("#,##0", Br) + "\u00a0km";
    public static string Duracao(this int segundos) => segundos < 3600 ? $"{(segundos + 59) / 60}\u00a0min" : $"{segundos / 3600}h{segundos % 3600 / 60:00}";
    /// <summary>Tempo de máquina, a partir de minutos.</summary>
    public static string Minutos(decimal minutos) => ((int)Math.Ceiling(minutos * 60)).Duracao();
    /// <summary>Hora, com o dia quando não é hoje.</summary>
    public static string Hora(this DateTime utc) { var l = utc.Local(); return DateOnly.FromDateTime(l) == Hoje ? $"às {l.ToString("HH:mm", Br)}" : $"em {l.ToString("dd/MM", Br)}, às {l.ToString("HH:mm", Br)}"; }
    /// <summary>Real contra previsto: "12% a mais".</summary>
    public static string Desvio(decimal real, decimal previsto) => previsto <= 0 ? "" : Math.Round((real / previsto - 1) * 100) switch { 0 => "no previsto", > 0 and var d => $"{d.ToString("0", Br)}% a mais", var d => $"{(-d).ToString("0", Br)}% a menos" };
    /// <summary>Preço de uma peça: abaixo de um real, o centavo não basta.</summary>
    public static string Unitario(this decimal v) => v.ToString("C4", Br).Replace(' ', '\u00a0');

    public static string Placa(string p) => p.Length == 7 && char.IsAsciiDigit(p[4]) ? $"{p[..3]}-{p[3..]}" : p;
    public static string Telefone(string? t) => t?.Length switch { 11 => $"({t[..2]}) {t[2..7]}-{t[7..]}", 10 => $"({t[..2]}) {t[2..6]}-{t[6..]}", _ => t ?? "" };
    public static string Cep(string? c) => c is { Length: 8 } ? $"{c[..5]}-{c[5..]}" : c ?? "";

    public static string MascararDocumento(string? d) => d?.Length switch
    {
        11 => $"{d[..3]}.{d[3..6]}.{d[6..9]}-{d[9..]}",
        14 => $"{d[..2]}.{d[2..5]}.{d[5..8]}/{d[8..12]}-{d[12..]}",
        _ => d ?? ""
    };

    public static string Rotulo(this Enum valor) => valor switch
    {
        TipoRegistroPrivacidade.COPIA => "Cópia dos dados", TipoRegistroPrivacidade.EXCLUSAO => "Cadastro excluído", TipoRegistroPrivacidade.ANONIMIZACAO => "Cadastro anonimizado", TipoRegistroPrivacidade.USUARIO => "Usuário anonimizado",
        NivelAcesso.ADMINISTRADOR => "Administrador", NivelAcesso.OPERADOR => "Operador",
        TipoOnda.E => "Onda E (1,6 mm)", TipoOnda.B => "Onda B (3 mm)", TipoOnda.C => "Onda C (4 mm)", TipoOnda.BC => "Parede dupla BC (6,5 mm)",
        TipoVeiculo.VAN => "Van", TipoVeiculo.VUC => "VUC", TipoVeiculo.TRES_QUARTOS => "Três-quartos", TipoVeiculo.TOCO => "Toco", TipoVeiculo.TRUCK => "Truck", TipoVeiculo.CARRETA => "Carreta",
        SituacaoVeiculo.DISPONIVEL => "Disponível", SituacaoVeiculo.EM_VIAGEM => "Em viagem", SituacaoVeiculo.MANUTENCAO => "Em manutenção",
        ModeloCaixa.MALETA => "Maleta", ModeloCaixa.CORTE_VINCO => "Corte e vinco", ModeloCaixa.CHAPA => "Chapa", CorCapa.PARDA => "Parda", CorCapa.BRANCA => "Branca",
        SituacaoMaquina.DISPONIVEL => "Disponível", SituacaoMaquina.MANUTENCAO => "Em manutenção",
        Fechamento.COLA => "Colada", Fechamento.GRAMPO => "Grampeada", Fechamento.NENHUM => "Sem fechamento (entregue aberta)",
        MotivoPausa.REFEICAO => "Refeição", MotivoPausa.FIM_TURNO => "Fim do turno", MotivoPausa.FALTA_MATERIAL => "Falta de material", MotivoPausa.QUEBRA => "Quebra da máquina", MotivoPausa.AJUSTE => "Ajuste ou limpeza",
        MotivoPausa.FALTA_OPERADOR => "Falta de operador", MotivoPausa.OUTRO_PEDIDO => "Outro pedido na frente", MotivoPausa.OUTRO => "Outro motivo",
        RegistroCorrigido.INICIO => "Início", RegistroCorrigido.PAUSA => "Início da pausa", RegistroCorrigido.VOLTA => "Volta da pausa", RegistroCorrigido.FIM => "Fim",
        UnidadeProduto.CHAPA => "chapas", UnidadeProduto.PECA => "peças", UnidadeProduto.FARDO => "fardos",
        UnidadeVelocidade.METROS_MINUTO => "m/min", UnidadeVelocidade.CHAPAS_HORA => "chapas/h", UnidadeVelocidade.PECAS_HORA => "peças/h", UnidadeVelocidade.FARDOS_HORA => "fardos/h",
        StatusViagem.PLANEJADA => "Planejada", StatusViagem.EM_ROTA => "Em rota", StatusViagem.CONCLUIDA => "Concluída",
        MotivoSemViagem.SEM_LOCALIZACAO => "o cliente está sem localização: informe o CEP no cadastro", MotivoSemViagem.NAO_CABE => "não cabe inteiro em nenhum dos veículos: use a carga própria do pedido", MotivoSemViagem.LONGE_DEMAIS => "ir e voltar passa da duração máxima da viagem", MotivoSemViagem.FORA_DO_HORARIO => "não há como chegar dentro do horário de recebimento nesse dia: escolha outro dia ou outra primeira saída", MotivoSemViagem.SEM_VEICULO => "faltou veículo",
        StatusPedido.RASCUNHO => "Rascunho", StatusPedido.NA_FILA => "Na fila", StatusPedido.CONFIRMADO => "Confirmado", StatusPedido.EXPEDIDO => "Expedido", StatusPedido.ENTREGUE => "Entregue", StatusPedido.CANCELADO => "Cancelado",
        TipoMovimento.ENTRADA => "Entrada", TipoMovimento.EXPEDICAO => "Expedição", TipoMovimento.AJUSTE => "Ajuste",
        TipoMovimentoPapel.ENTRADA => "Chegada", TipoMovimentoPapel.CONSUMO => "Uso", TipoMovimentoPapel.AJUSTE => "Ajuste",
        TipoFerramenta.FACA => "Faca", TipoFerramenta.CLICHE => "Clichê", SituacaoFerramenta.DISPONIVEL => "Disponível", SituacaoFerramenta.MANUTENCAO => "Em manutenção",
        OrigemApara.REFILE => "Refile da bobina", OrigemApara.ACERTO => "Acerto de máquina", OrigemApara.CORTE => "Recorte da caixa", OrigemApara.DEFEITO => "Peça com defeito", OrigemApara.FIM_BOBINA => "Fim de bobina", OrigemApara.OUTRA => "Outra",
        TipoEtiqueta.LOTE => "Lote", TipoEtiqueta.BOBINA => "Bobina", TipoEtiqueta.FERRAMENTA => "Faca ou clichê", TipoEtiqueta.TINTA => "Tinta", TipoEtiqueta.PRODUTO => "Produto",
        UsoPapel.CAPA => "Capa", UsoPapel.MIOLO => "Miolo",
        AlvoContagem.LOTES => "Lotes de produtos", AlvoContagem.BOBINAS => "Bobinas de papel",
        SituacaoContagem.ABERTA => "Aberta", SituacaoContagem.FECHADA => "Encerrada", SituacaoContagem.CANCELADA => "Cancelada",
        ModoCarga.SOLTA => "Fardos soltos", ModoCarga.PALETIZADA => "Paletizada",
        MotivoSobra.SEM_ESPACO => "faltou espaço ou capacidade nos veículos", MotivoSobra.NAO_CABE_EM_NENHUM_VEICULO => "não cabe em nenhum dos veículos", MotivoSobra.NAO_CABE_NO_PALETE => "não cabe no palete",
        _ => valor.ToString()
    };
}
