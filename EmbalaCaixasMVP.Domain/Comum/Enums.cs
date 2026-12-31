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
