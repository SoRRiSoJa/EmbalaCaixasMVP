create table outbox_mensagem (
    id uuid primary key,
    tipo varchar(100) not null,
    conteudo jsonb not null,
    criado_em timestamptz not null default now(),
    processado_em timestamptz,
    tentativas smallint not null default 0,
    proxima_tentativa timestamptz not null default now(),
    ultimo_erro varchar(1000)
);
create index ix_outbox_pendente on outbox_mensagem (proxima_tentativa) where processado_em is null;

create table inbox_mensagem (
    mensagem_id uuid not null,
    consumidor varchar(100) not null,
    processado_em timestamptz not null default now(),
    primary key (mensagem_id, consumidor)
);

create table chave_idempotencia (
    chave uuid primary key,
    operacao varchar(100) not null,
    criado_em timestamptz not null default now()
);
