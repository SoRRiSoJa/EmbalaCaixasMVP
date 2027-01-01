-- Direitos do titular (LGPD): saber desde quando o dado existe, apagar ou anonimizar, e provar o que foi feito.
alter table cliente
    add column criado_em timestamptz not null default now(),
    add column anonimizado_em timestamptz;
-- Cadastro antigo: a data mais antiga que se conhece é a do primeiro pedido.
update cliente c set criado_em = p.desde from (select cliente_id, min(criado_em) as desde from pedido group by cliente_id) p where p.cliente_id = c.id;

-- Sessão aberta antes da última troca de senha deixa de valer.
alter table usuario
    add column senha_em timestamptz not null default to_timestamp(0),
    add column anonimizado_em timestamptz;
alter table usuario alter column senha_em set default now();

alter table parametros
    add column encarregado varchar(120),
    add column privacidade_contato varchar(160),
    add column privacidade_complemento varchar(1000),
    add column retencao_meses integer not null default 60 check (retencao_meses between 1 and 240);

-- Guarda o número do cadastro, nunca o nome: o registro precisa sobreviver à exclusão sem trazer o dado de volta.
create table privacidade_registro (
    id bigint generated always as identity primary key,
    tipo varchar(20) not null check (tipo in ('COPIA', 'EXCLUSAO', 'ANONIMIZACAO', 'USUARIO')),
    referencia bigint not null,
    usuario_id bigint not null references usuario (id),
    ocorrido_em timestamptz not null default now()
);
create index ix_privacidade_registro_referencia on privacidade_registro (tipo, referencia, ocorrido_em desc);
