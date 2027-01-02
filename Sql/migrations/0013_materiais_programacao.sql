-- Etiquetas, composição da chapa, facas e clichês, tintas, aparas e sequência das máquinas.

alter table parametros
    -- Endereço que vai no QR Code. Nulo usa o da página que imprimiu.
    add column endereco_sistema varchar(200),
    -- Metros de miolo em cada metro de chapa.
    add column fator_e numeric(4,3) not null default 1.28 check (fator_e between 1 and 2),
    add column fator_b numeric(4,3) not null default 1.33 check (fator_b between 1 and 2),
    add column fator_c numeric(4,3) not null default 1.43 check (fator_c between 1 and 2),
    add column perda_papel_pct numeric(4,1) not null default 5 check (perda_papel_pct between 0 and 50),
    -- Expediente da fábrica. Dias: soma de domingo 1, segunda 2, terça 4, quarta 8, quinta 16, sexta 32 e sábado 64.
    add column producao_inicio time not null default '07:00',
    add column producao_horas numeric(4,1) not null default 8 check (producao_horas between 1 and 24),
    add column producao_dias smallint not null default 62 check (producao_dias between 1 and 127),
    add column sequencia_em timestamptz;

-- As folhas de papel que formam a chapa, de fora para dentro.
create table composicao (
    id bigint generated always as identity primary key,
    codigo varchar(20) not null,
    descricao varchar(120) not null,
    onda varchar(2) not null check (onda in ('E', 'B', 'C', 'BC')),
    ativo boolean not null default true
);
create unique index ux_composicao_codigo on composicao (upper(codigo));
create table composicao_camada (
    composicao_id bigint not null references composicao (id) on delete cascade,
    ordem integer not null check (ordem between 1 and 5),
    papel_id bigint not null references papel (id),
    primary key (composicao_id, ordem)
);
create index ix_composicao_camada_papel on composicao_camada (papel_id);
alter table caixa add column composicao_id bigint references composicao (id);
create index ix_caixa_composicao on caixa (composicao_id) where composicao_id is not null;

create table ferramenta (
    id bigint generated always as identity primary key,
    codigo varchar(20) not null,
    descricao varchar(120) not null,
    tipo varchar(10) not null check (tipo in ('FACA', 'CLICHE')),
    endereco varchar(20),
    situacao varchar(20) not null default 'DISPONIVEL' check (situacao in ('DISPONIVEL', 'MANUTENCAO')),
    -- Batidas entre uma revisão e outra. Nulo não avisa.
    vida_batidas integer check (vida_batidas between 1 and 100000000),
    -- Batidas que já tinha em revisada_em. As seguintes saem das etapas concluídas.
    batidas_antes integer not null default 0 check (batidas_antes >= 0),
    revisada_em timestamptz not null default now(),
    observacao varchar(500),
    ativo boolean not null default true
);
create unique index ux_ferramenta_codigo on ferramenta (upper(codigo));
create table ferramenta_caixa (
    ferramenta_id bigint not null references ferramenta (id) on delete cascade,
    caixa_id bigint not null references caixa (id),
    primary key (ferramenta_id, caixa_id)
);
create index ix_ferramenta_caixa on ferramenta_caixa (caixa_id);

create table tinta (
    id bigint generated always as identity primary key,
    codigo varchar(20) not null,
    nome varchar(80) not null,
    -- De 1, a mais clara, a 9, a mais escura: da escura para a clara a lavagem demora mais.
    tom integer not null check (tom between 1 and 9),
    -- Gramas de tinta em um metro quadrado impresso por inteiro. Nulo: sem previsão de consumo.
    gasto_g_m2 numeric(5,2) check (gasto_g_m2 > 0),
    saldo_g integer not null default 0 check (saldo_g >= 0),
    estoque_minimo_g integer not null default 0 check (estoque_minimo_g >= 0),
    endereco varchar(20),
    ativo boolean not null default true
);
create unique index ux_tinta_codigo on tinta (upper(codigo));
create table movimento_tinta (
    id bigint generated always as identity primary key,
    tinta_id bigint not null references tinta (id),
    tipo varchar(20) not null check (tipo in ('ENTRADA', 'CONSUMO', 'AJUSTE')),
    gramas integer not null check (gramas <> 0),
    saldo_g integer not null check (saldo_g >= 0),
    pedido_id bigint references pedido (id),
    motivo varchar(200),
    usuario_id bigint not null references usuario (id),
    ocorrido_em timestamptz not null default now()
);
create index ix_movimento_tinta on movimento_tinta (tinta_id, id desc);
create index ix_movimento_tinta_pedido on movimento_tinta (pedido_id) where pedido_id is not null;
create table caixa_tinta (
    caixa_id bigint not null references caixa (id) on delete cascade,
    -- Unidade de impressão em que a tinta entra.
    ordem integer not null check (ordem between 1 and 12),
    tinta_id bigint not null references tinta (id),
    cobertura_pct numeric(4,1) not null check (cobertura_pct > 0 and cobertura_pct <= 100),
    primary key (caixa_id, ordem)
);
create index ix_caixa_tinta_tinta on caixa_tinta (tinta_id);

-- Sobra de papel e papelão, pesada. Retirada é o que saiu para a reciclagem.
create table apara (
    id bigint generated always as identity primary key,
    tipo varchar(10) not null check (tipo in ('GERADA', 'RETIRADA')),
    data date not null,
    kg integer not null check (kg between 1 and 100000),
    origem varchar(20) check (origem in ('REFILE', 'ACERTO', 'CORTE', 'DEFEITO', 'FIM_BOBINA', 'OUTRA')),
    maquina_id bigint references maquina (id),
    pedido_id bigint references pedido (id),
    observacao varchar(200),
    usuario_id bigint not null references usuario (id),
    criado_em timestamptz not null default now(),
    check ((tipo = 'GERADA') = (origem is not null)),
    check (tipo = 'GERADA' or num_nonnulls(maquina_id, pedido_id) = 0)
);
create index ix_apara_data on apara (data desc, id desc);

alter table maquina
    -- Preparo quando o produto de antes usa o mesmo papel, tinta ou faca. Nulo é igual ao preparo normal.
    add column preparo_parcial integer check (preparo_parcial between 0 and 1440),
    add column lavagem_minutos integer not null default 0 check (lavagem_minutos between 0 and 1440);
-- Lugar da etapa na máquina, quando alguém adota a sequência sugerida.
alter table pedido_etapa add column sequencia integer check (sequencia > 0);
