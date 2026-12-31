create table lote (
    id bigint generated always as identity primary key,
    caixa_id bigint not null references caixa (id),
    numero varchar(30) not null,
    fabricado_em date not null,
    produzido integer not null check (produzido > 0),
    saldo integer not null check (saldo >= 0),
    reservado integer not null default 0 check (reservado >= 0),
    observacao varchar(200),
    criado_em timestamptz not null default now(),
    check (reservado <= saldo)
);
create unique index ux_lote_numero on lote (caixa_id, upper(numero));
create index ix_lote_disponivel on lote (caixa_id, fabricado_em) where saldo > 0;

create table pedido (
    id bigint generated always as identity primary key,
    cliente_id bigint not null references cliente (id),
    status varchar(20) not null default 'RASCUNHO' check (status in ('RASCUNHO', 'CONFIRMADO', 'EXPEDIDO', 'ENTREGUE', 'CANCELADO')),
    entregar_ate date,
    observacao varchar(500),
    -- Situação do cálculo automático: preenchido quando a carga não pôde ser calculada.
    aviso_carga varchar(500),
    usuario_id bigint not null references usuario (id),
    criado_em timestamptz not null default now(),
    confirmado_em timestamptz,
    expedido_em timestamptz,
    entregue_em timestamptz,
    cancelado_em timestamptz
);
create index ix_pedido_cliente on pedido (cliente_id);
create index ix_pedido_status on pedido (status, id desc);

create table pedido_item (
    pedido_id bigint not null references pedido (id) on delete cascade,
    caixa_id bigint not null references caixa (id),
    fardos integer not null check (fardos between 1 and 5000),
    primary key (pedido_id, caixa_id)
);
create index ix_pedido_item_caixa on pedido_item (caixa_id);

-- De que lotes saem os fardos do pedido.
create table pedido_lote (
    pedido_id bigint not null references pedido (id) on delete cascade,
    lote_id bigint not null references lote (id),
    fardos integer not null check (fardos > 0),
    primary key (pedido_id, lote_id)
);
create index ix_pedido_lote_lote on pedido_lote (lote_id);

create table movimento_estoque (
    id bigint generated always as identity primary key,
    lote_id bigint not null references lote (id),
    tipo varchar(20) not null check (tipo in ('ENTRADA', 'EXPEDICAO', 'AJUSTE')),
    -- Positivo entra, negativo sai.
    fardos integer not null check (fardos <> 0),
    saldo integer not null check (saldo >= 0),
    pedido_id bigint references pedido (id),
    motivo varchar(200),
    usuario_id bigint not null references usuario (id),
    ocorrido_em timestamptz not null default now()
);
create index ix_movimento_lote on movimento_estoque (lote_id, id desc);
create index ix_movimento_pedido on movimento_estoque (pedido_id) where pedido_id is not null;
