-- Resultado do cálculo. As medidas são copiadas: mudar o cadastro depois não altera uma carga já montada.
create table carga (
    id bigint generated always as identity primary key,
    -- Uma por pedido: recalcular troca a anterior.
    pedido_id bigint not null unique references pedido (id) on delete cascade,
    modo varchar(20) not null check (modo in ('SOLTA', 'PALETIZADA')),
    distancia_km numeric(8,1),
    custo numeric(12,2) not null check (custo >= 0),
    fardos integer not null check (fardos >= 0),
    fardos_fora integer not null check (fardos_fora >= 0),
    duracao_ms integer not null,
    -- Combinações testadas e fardos que ficaram de fora: só leitura, sem consulta por dentro.
    combinacoes jsonb not null,
    sobras jsonb not null,
    criado_em timestamptz not null default now()
);

create table carga_veiculo (
    id bigint generated always as identity primary key,
    carga_id bigint not null references carga (id) on delete cascade,
    veiculo_id bigint not null references veiculo (id),
    ordem smallint not null,
    comprimento integer not null,
    largura integer not null,
    altura integer not null,
    capacidade_kg integer not null,
    custo numeric(12,2) not null,
    peso bigint not null,
    volume_ocupado numeric(6,4) not null,
    peso_ocupado numeric(6,4) not null,
    comprimento_usado integer not null,
    paredes smallint not null,
    centro_x numeric(5,4) not null,
    centro_z numeric(5,4) not null,
    unique (carga_id, ordem)
);
create index ix_carga_veiculo_veiculo on carga_veiculo (veiculo_id);

create table carga_palete (
    carga_veiculo_id bigint not null references carga_veiculo (id) on delete cascade,
    numero smallint not null,
    parede smallint not null,
    x integer not null,
    z integer not null,
    tamanho_x integer not null,
    tamanho_z integer not null,
    altura integer not null,
    altura_base integer not null,
    peso integer not null,
    fardos integer not null,
    primary key (carga_veiculo_id, numero)
);

create table carga_fardo (
    carga_veiculo_id bigint not null references carga_veiculo (id) on delete cascade,
    sequencia integer not null,
    caixa_id bigint not null references caixa (id),
    lote_id bigint not null references lote (id),
    parede smallint not null,
    nivel smallint not null,
    palete smallint,
    x integer not null check (x >= 0),
    y integer not null check (y >= 0),
    z integer not null check (z >= 0),
    tamanho_x integer not null check (tamanho_x > 0),
    tamanho_y integer not null check (tamanho_y > 0),
    tamanho_z integer not null check (tamanho_z > 0),
    primary key (carga_veiculo_id, sequencia),
    foreign key (carga_veiculo_id, palete) references carga_palete (carga_veiculo_id, numero)
);
create index ix_carga_fardo_caixa on carga_fardo (caixa_id);
create index ix_carga_fardo_lote on carga_fardo (lote_id);
