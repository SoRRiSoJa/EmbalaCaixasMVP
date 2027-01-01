-- Endereço no galpão, bloqueio por qualidade, estoque mínimo, papel em bobinas e contagem.

-- "bloqueado" fica no lote, e não só no histórico, porque a reserva confere a linha que está travando.
alter table lote
    add column endereco varchar(20),
    add column bloqueado boolean not null default false;
create index ix_lote_endereco on lote (endereco) where saldo > 0;

-- Zero é sem mínimo: produto feito só sob encomenda.
alter table caixa
    add column estoque_minimo integer not null default 0 check (estoque_minimo between 0 and 100000),
    add column reposicao_dias integer not null default 5 check (reposicao_dias between 1 and 180);

create table papel (
    id bigint generated always as identity primary key,
    codigo varchar(20) not null,
    descricao varchar(120) not null,
    uso varchar(10) not null check (uso in ('CAPA', 'MIOLO')),
    gramatura integer not null check (gramatura between 50 and 600),
    largura integer not null check (largura between 300 and 4000),
    estoque_minimo_kg integer not null default 0 check (estoque_minimo_kg between 0 and 10000000),
    reposicao_dias integer not null default 20 check (reposicao_dias between 1 and 180),
    ativo boolean not null default true
);
create unique index ux_papel_codigo on papel (upper(codigo));

-- Cada bobina é pesada na chegada e a cada vez que volta da onduladeira.
create table bobina (
    id bigint generated always as identity primary key,
    papel_id bigint not null references papel (id),
    codigo varchar(30) not null,
    lote_fornecedor varchar(40),
    recebida_em date not null,
    peso_kg integer not null check (peso_kg between 1 and 10000),
    saldo_kg integer not null check (saldo_kg between 0 and 10000),
    endereco varchar(20),
    bloqueado boolean not null default false,
    criado_em timestamptz not null default now()
);
create unique index ux_bobina_codigo on bobina (upper(codigo));
create index ix_bobina_disponivel on bobina (papel_id, recebida_em) where saldo_kg > 0;

create table movimento_bobina (
    id bigint generated always as identity primary key,
    bobina_id bigint not null references bobina (id),
    tipo varchar(20) not null check (tipo in ('ENTRADA', 'CONSUMO', 'AJUSTE')),
    kg integer not null check (kg <> 0),
    saldo_kg integer not null check (saldo_kg >= 0),
    -- Em que pedido o papel foi usado, quando se sabe.
    pedido_id bigint references pedido (id),
    motivo varchar(200),
    usuario_id bigint not null references usuario (id),
    ocorrido_em timestamptz not null default now()
);
create index ix_movimento_bobina on movimento_bobina (bobina_id, id desc);
create index ix_movimento_bobina_consumo on movimento_bobina (ocorrido_em) where tipo = 'CONSUMO';
create index ix_movimento_bobina_pedido on movimento_bobina (pedido_id) where pedido_id is not null;
create index ix_movimento_estoque_expedicao on movimento_estoque (ocorrido_em) where tipo = 'EXPEDICAO';

-- Por que um lote ou uma bobina parou, quem parou e quem liberou.
create table estoque_bloqueio (
    id bigint generated always as identity primary key,
    lote_id bigint references lote (id),
    bobina_id bigint references bobina (id),
    motivo varchar(200) not null,
    bloqueado_por bigint not null references usuario (id),
    bloqueado_em timestamptz not null default now(),
    liberacao varchar(200),
    liberado_por bigint references usuario (id),
    liberado_em timestamptz,
    check (num_nonnulls(lote_id, bobina_id) = 1),
    check (num_nonnulls(liberacao, liberado_por, liberado_em) in (0, 3))
);
create unique index ux_estoque_bloqueio_lote on estoque_bloqueio (lote_id) where liberado_em is null and lote_id is not null;
create unique index ux_estoque_bloqueio_bobina on estoque_bloqueio (bobina_id) where liberado_em is null and bobina_id is not null;
create index ix_estoque_bloqueio_lote on estoque_bloqueio (lote_id, id desc) where lote_id is not null;
create index ix_estoque_bloqueio_bobina on estoque_bloqueio (bobina_id, id desc) where bobina_id is not null;

-- Contagem por amostra: uma lista curta por vez, sem parar a fábrica.
create table contagem (
    id bigint generated always as identity primary key,
    alvo varchar(10) not null check (alvo in ('LOTES', 'BOBINAS')),
    situacao varchar(10) not null default 'ABERTA' check (situacao in ('ABERTA', 'FECHADA', 'CANCELADA')),
    criada_por bigint not null references usuario (id),
    criada_em timestamptz not null default now(),
    encerrada_por bigint references usuario (id),
    encerrada_em timestamptz,
    check ((situacao = 'ABERTA') = (encerrada_em is null)),
    check ((encerrada_em is null) = (encerrada_por is null))
);
create table contagem_item (
    id bigint generated always as identity primary key,
    contagem_id bigint not null references contagem (id) on delete cascade,
    lote_id bigint references lote (id),
    bobina_id bigint references bobina (id),
    classe char(1) not null check (classe in ('A', 'B', 'C')),
    -- Saldo na hora em que a pessoa contou: o que sair depois não vira diferença.
    sistema integer check (sistema >= 0),
    contado integer check (contado >= 0),
    contado_por bigint references usuario (id),
    contado_em timestamptz,
    ajustado boolean not null default false,
    check (num_nonnulls(lote_id, bobina_id) = 1),
    check (num_nonnulls(sistema, contado, contado_por, contado_em) in (0, 4))
);
create unique index ux_contagem_item_lote on contagem_item (contagem_id, lote_id) where lote_id is not null;
create unique index ux_contagem_item_bobina on contagem_item (contagem_id, bobina_id) where bobina_id is not null;
create index ix_contagem_item_lote on contagem_item (lote_id, contado_em) where lote_id is not null;
create index ix_contagem_item_bobina on contagem_item (bobina_id, contado_em) where bobina_id is not null;
