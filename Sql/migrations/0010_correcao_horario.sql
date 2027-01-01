-- Hora de registro corrigida por um administrador: uma linha por hora trocada, com a que valia antes.
create table etapa_correcao (
    id bigint generated always as identity primary key,
    pedido_id bigint not null,
    caixa_id bigint not null,
    rodada integer not null,
    ordem integer not null,
    registro varchar(10) not null check (registro in ('INICIO', 'PAUSA', 'VOLTA', 'FIM')),
    -- Copiado da pausa, que pode ser desfeita depois.
    pausa varchar(20) check (pausa in ('REFEICAO', 'FIM_TURNO', 'FALTA_MATERIAL', 'QUEBRA', 'AJUSTE', 'FALTA_OPERADOR', 'OUTRO_PEDIDO', 'OUTRO')),
    antes timestamptz not null,
    depois timestamptz not null,
    motivo varchar(200) not null,
    corrigida_em timestamptz not null default now(),
    corrigida_por bigint not null references usuario (id),
    foreign key (pedido_id, caixa_id, rodada, ordem) references pedido_etapa (pedido_id, caixa_id, rodada, ordem) on delete cascade,
    constraint etapa_correcao_registro_pausa_check check ((registro = 'PAUSA' or registro = 'VOLTA') = (pausa is not null))
);
create index ix_etapa_correcao_etapa on etapa_correcao (pedido_id, caixa_id, rodada, ordem);
