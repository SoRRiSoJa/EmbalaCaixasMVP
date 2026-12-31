create table usuario (
    id bigint generated always as identity primary key,
    login varchar(50) not null,
    senha_hash varchar(200) not null,
    nivel varchar(20) not null check (nivel in ('ADMINISTRADOR', 'OPERADOR')),
    ativo boolean not null default true
);
create unique index ux_usuario_login on usuario (lower(login));

-- Uma linha só: dados da fábrica e padrões do cálculo de carga.
create table parametros (
    id smallint primary key default 1 check (id = 1),
    empresa varchar(120) not null,
    cep char(8),
    logradouro varchar(120),
    numero varchar(15),
    bairro varchar(80),
    cidade varchar(80),
    uf char(2),
    latitude numeric(9,6) check (latitude between -90 and 90),
    longitude numeric(9,6) check (longitude between -180 and 180),
    apoio_minimo_pct smallint not null default 75 check (apoio_minimo_pct between 50 and 100),
    palete_comprimento integer not null default 1200 check (palete_comprimento between 400 and 3000),
    palete_largura integer not null default 1000 check (palete_largura between 400 and 3000),
    palete_altura_base integer not null default 150 check (palete_altura_base between 50 and 400),
    palete_altura_maxima integer not null default 2000 check (palete_altura_maxima between 500 and 3200),
    palete_peso_kg numeric(6,2) not null default 25 check (palete_peso_kg > 0),
    palete_carga_kg integer not null default 1000 check (palete_carga_kg > 0),
    check ((latitude is null) = (longitude is null)),
    check (palete_altura_maxima > palete_altura_base)
);

create table cliente (
    id bigint generated always as identity primary key,
    nome varchar(120) not null,
    documento varchar(14),
    contato varchar(80),
    telefone varchar(11),
    email varchar(120),
    cep char(8),
    logradouro varchar(120),
    numero varchar(15),
    complemento varchar(60),
    bairro varchar(80),
    cidade varchar(80) not null,
    uf char(2) not null,
    latitude numeric(9,6) check (latitude between -90 and 90),
    longitude numeric(9,6) check (longitude between -180 and 180),
    observacao varchar(300),
    ativo boolean not null default true,
    check ((latitude is null) = (longitude is null))
);
create unique index ux_cliente_documento on cliente (documento) where documento is not null;
create index ix_cliente_nome on cliente (lower(nome));

-- Medidas em milímetros, peso em gramas.
create table caixa (
    id bigint generated always as identity primary key,
    codigo varchar(20) not null,
    descricao varchar(120) not null,
    onda varchar(2) not null check (onda in ('E', 'B', 'C', 'BC')),
    comprimento integer not null check (comprimento between 50 and 3000),
    largura integer not null check (largura between 50 and 3000),
    altura integer not null check (altura between 20 and 3000),
    gramatura integer not null check (gramatura between 100 and 3000),
    caixas_por_fardo integer not null check (caixas_por_fardo between 1 and 500),
    fardo_comprimento integer not null check (fardo_comprimento between 50 and 6000),
    fardo_largura integer not null check (fardo_largura between 50 and 6000),
    fardo_altura integer not null check (fardo_altura between 10 and 3000),
    fardo_peso integer not null check (fardo_peso between 100 and 2000000),
    empilhamento_maximo smallint not null default 10 check (empilhamento_maximo between 1 and 50),
    pode_tombar boolean not null default false,
    ativo boolean not null default true
);
create unique index ux_caixa_codigo on caixa (upper(codigo));

create table veiculo (
    id bigint generated always as identity primary key,
    placa char(7) not null,
    descricao varchar(80) not null,
    tipo varchar(20) not null check (tipo in ('VAN', 'VUC', 'TRES_QUARTOS', 'TOCO', 'TRUCK', 'CARRETA')),
    comprimento integer not null check (comprimento between 500 and 20000),
    largura integer not null check (largura between 500 and 3500),
    altura integer not null check (altura between 500 and 4000),
    porta_largura integer check (porta_largura between 300 and 3500),
    porta_altura integer check (porta_altura between 300 and 4000),
    capacidade_kg integer not null check (capacidade_kg between 100 and 80000),
    custo_saida numeric(10,2) not null default 0 check (custo_saida >= 0),
    custo_km numeric(8,2) not null default 0 check (custo_km >= 0),
    situacao varchar(20) not null default 'DISPONIVEL' check (situacao in ('DISPONIVEL', 'EM_VIAGEM', 'MANUTENCAO')),
    ativo boolean not null default true,
    check (porta_largura is null or porta_largura <= largura),
    check (porta_altura is null or porta_altura <= altura)
);
create unique index ux_veiculo_placa on veiculo (placa);
