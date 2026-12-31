namespace EmbalaCaixasMVP.Domain.Comum;

public enum NivelAcesso { ADMINISTRADOR, OPERADOR }

/// <summary>Onda do papelão. BC é parede dupla.</summary>
public enum TipoOnda { E, B, C, BC }

public enum TipoVeiculo { VAN, VUC, TRES_QUARTOS, TOCO, TRUCK, CARRETA }

public enum SituacaoVeiculo { DISPONIVEL, EM_VIAGEM, MANUTENCAO }

public enum StatusPedido { RASCUNHO, CONFIRMADO, EXPEDIDO, ENTREGUE, CANCELADO }

public enum TipoMovimento { ENTRADA, EXPEDICAO, AJUSTE }
