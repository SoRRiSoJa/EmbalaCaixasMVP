-- Pausas de cada etapa, com o motivo. O tempo delas sai do tempo real.
create table etapa_pausa (
    id bigint generated always as identity primary key,
    pedido_id bigint not null,
    caixa_id bigint not null,
    rodada integer not null,
    ordem integer not null,
    motivo varchar(20) not null check (motivo in ('REFEICAO', 'FIM_TURNO', 'FALTA_MATERIAL', 'QUEBRA', 'AJUSTE', 'FALTA_OPERADOR', 'OUTRO_PEDIDO', 'OUTRO')),
    observacao varchar(200),
    iniciada_em timestamptz not null default now(),
    iniciada_por bigint not null references usuario (id),
    encerrada_em timestamptz,
    encerrada_por bigint references usuario (id),
    foreign key (pedido_id, caixa_id, rodada, ordem) references pedido_etapa (pedido_id, caixa_id, rodada, ordem) on delete cascade,
    constraint etapa_pausa_fim_check check (num_nonnulls(encerrada_em, encerrada_por) in (0, 2) and (encerrada_em is null or encerrada_em >= iniciada_em)),
    constraint etapa_pausa_outro_check check (motivo <> 'OUTRO' or observacao is not null)
);
create unique index ux_etapa_pausa_aberta on etapa_pausa (pedido_id, caixa_id, rodada, ordem) where encerrada_em is null;
create index ix_etapa_pausa_etapa on etapa_pausa (pedido_id, caixa_id, rodada, ordem);
create index ix_etapa_pausa_inicio on etapa_pausa (iniciada_em);

-- Pausa para outro pedido passar na frente: a etapa continua aberta, mas a máquina fica livre.
alter table pedido_etapa add column maquina_livre boolean not null default false,
    add constraint pedido_etapa_livre_check check (not maquina_livre or (iniciada_em is not null and concluida_em is null));
drop index ux_pedido_etapa_aberta;
create unique index ux_pedido_etapa_aberta on pedido_etapa (maquina_id) where iniciada_em is not null and concluida_em is null and not maquina_livre;
