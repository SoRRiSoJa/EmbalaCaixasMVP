namespace EmbalaCaixasMVP.Domain.Comum;

public enum NivelAcesso { ADMINISTRADOR, OPERADOR }

/// <summary>Onda do papelão. BC é parede dupla.</summary>
public enum TipoOnda { E, B, C, BC }

/// <summary>Maleta é a caixa normal, dobrada e colada (FEFCO 0201). Corte e vinco sai plano da faca. Chapa não vira caixa.</summary>
public enum ModeloCaixa { MALETA, CORTE_VINCO, CHAPA }

public enum CorCapa { PARDA, BRANCA }

public enum TipoVeiculo { VAN, VUC, TRES_QUARTOS, TOCO, TRUCK, CARRETA }

public enum SituacaoVeiculo { DISPONIVEL, EM_VIAGEM, MANUTENCAO }

public enum StatusPedido { RASCUNHO, NA_FILA, CONFIRMADO, EXPEDIDO, ENTREGUE, CANCELADO }

public enum StatusViagem { PLANEJADA, EM_ROTA, CONCLUIDA }

/// <summary>Estimadas: linha reta com acréscimo. Ruas: calculadas sobre o mapa.</summary>
public enum OrigemDistancias { ESTIMADAS, RUAS }

public enum TipoMovimento { ENTRADA, EXPEDICAO, AJUSTE }

public enum TipoMovimentoPapel { ENTRADA, CONSUMO, AJUSTE }

/// <summary>Capa é o papel liso de fora e de dentro; miolo é o ondulado.</summary>
public enum UsoPapel { CAPA, MIOLO }

/// <summary>Faca corta e vinca; clichê é o carimbo da impressão, um por cor.</summary>
public enum TipoFerramenta { FACA, CLICHE }

public enum SituacaoFerramenta { DISPONIVEL, MANUTENCAO }

public enum TipoApara { GERADA, RETIRADA }

/// <summary>De onde veio a sobra. CORTE é a do desenho da caixa, que não se evita na máquina; REFILE é a lateral da bobina.</summary>
public enum OrigemApara { REFILE, ACERTO, CORTE, DEFEITO, FIM_BOBINA, OUTRA }

/// <summary>O que uma etiqueta identifica.</summary>
public enum TipoEtiqueta { LOTE, BOBINA, FERRAMENTA, TINTA, PRODUTO }

public enum AlvoContagem { LOTES, BOBINAS }

public enum SituacaoContagem { ABERTA, FECHADA, CANCELADA }

/// <summary>Curva ABC: A concentra 80% do peso que sai, B os 15% seguintes, C o resto.</summary>
public enum ClasseGiro { A, B, C }

/// <summary>Como a caixa é fechada na lateral.</summary>
public enum Fechamento { COLA, GRAMPO, NENHUM }

public enum SituacaoMaquina { DISPONIVEL, MANUTENCAO }

/// <summary>Na ordem do processo. De PORTA_BOBINAS a EMPILHADOR são conjuntos da onduladeira, não etapas.</summary>
public enum TipoMaquina
{
    ONDULADEIRA, PORTA_BOBINAS, CABECOTE_ONDULADOR, PRE_AQUECEDOR, COLADEIRA_DUPLA, RISCADEIRA, CORTADEIRA, EMPILHADOR,
    IMPRESSORA_FLEXO, SLOTTER, CORTE_VINCO_ROTATIVA, CORTE_VINCO_PLANA, FFG, COLADEIRA, GRAMPEADEIRA, AMARRADEIRA, PALETIZADORA
}

/// <summary>O que é feito com o papelão. O valor segue a ordem do processo.</summary>
[Flags]
public enum Operacao { NENHUMA = 0, ONDULAR = 1, IMPRIMIR = 2, ENTALHAR = 4, CORTE_VINCO = 8, COLAR = 16, GRAMPEAR = 32, AMARRAR = 64, PALETIZAR = 128 }

[Flags]
public enum OndasAceitas { NENHUMA = 0, E = 1, B = 2, C = 4, BC = 8, TODAS = 15 }

/// <summary>Por que uma etapa parou. OUTRO_PEDIDO deixa a máquina livre; nos outros, ela continua ocupada.</summary>
public enum MotivoPausa { REFEICAO, FIM_TURNO, FALTA_MATERIAL, QUEBRA, AJUSTE, FALTA_OPERADOR, OUTRO_PEDIDO, OUTRO }

/// <summary>O que passa pela máquina em uma etapa.</summary>
public enum UnidadeProduto { CHAPA, PECA, FARDO }

/// <summary>O que a velocidade da máquina conta.</summary>
public enum UnidadeVelocidade { METROS_MINUTO, CHAPAS_HORA, PECAS_HORA, FARDOS_HORA }
