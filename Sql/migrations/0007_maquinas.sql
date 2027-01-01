-- Máquinas da fábrica. Medidas em mm; largura atravessa a máquina, comprimento é o do avanço. Limite nulo não restringe.
create table maquina (
    id bigint generated always as identity primary key,
    codigo varchar(20) not null,
    nome varchar(80) not null,
    tipo varchar(30) not null check (tipo in ('ONDULADEIRA', 'PORTA_BOBINAS', 'CABECOTE_ONDULADOR', 'PRE_AQUECEDOR', 'COLADEIRA_DUPLA', 'RISCADEIRA', 'CORTADEIRA', 'EMPILHADOR',
        'IMPRESSORA_FLEXO', 'SLOTTER', 'CORTE_VINCO_ROTATIVA', 'CORTE_VINCO_PLANA', 'FFG', 'COLADEIRA', 'GRAMPEADEIRA', 'AMARRADEIRA', 'PALETIZADORA')),
    -- Onduladeira de que este conjunto faz parte.
    linha_id bigint references maquina (id),
    fabricante varchar(60),
    modelo varchar(60),
    ano integer check (ano between 1900 and 2100),
    -- Soma de ondular 1, imprimir 2, entalhar 4, corte e vinco 8, colar 16, grampear 32, amarrar 64 e paletizar 128.
    operacoes integer not null default 0 check (operacoes between 0 and 255),
    largura_min integer check (largura_min > 0),
    largura_max integer check (largura_max > 0),
    comprimento_min integer check (comprimento_min > 0),
    comprimento_max integer check (comprimento_max > 0),
    refile integer not null default 0 check (refile between 0 and 500),
    -- Soma de E 1, B 2, C 4 e BC 8.
    ondas integer not null default 15 check (ondas between 0 and 15),
    cores integer not null default 0 check (cores between 0 and 12),
    -- Metros por minuto, chapas, peças ou fardos por hora, conforme o tipo.
    velocidade integer check (velocidade > 0),
    preparo_minutos integer not null default 0 check (preparo_minutos between 0 and 1440),
    custo_hora numeric(10,2) not null default 0 check (custo_hora >= 0),
    -- Dados técnicos de cada tipo, só para consulta.
    ficha jsonb not null default '{}' check (jsonb_typeof(ficha) = 'object'),
    situacao varchar(20) not null default 'DISPONIVEL' check (situacao in ('DISPONIVEL', 'MANUTENCAO')),
    observacao varchar(500),
    ativo boolean not null default true,
    constraint maquina_medidas_check check ((largura_min is null or largura_max is null or largura_min <= largura_max) and (comprimento_min is null or comprimento_max is null or comprimento_min <= comprimento_max)),
    constraint maquina_linha_check check ((linha_id is not null) = (tipo in ('PORTA_BOBINAS', 'CABECOTE_ONDULADOR', 'PRE_AQUECEDOR', 'COLADEIRA_DUPLA', 'RISCADEIRA', 'CORTADEIRA', 'EMPILHADOR')))
);
create unique index ux_maquina_codigo on maquina (upper(codigo));
create index ix_maquina_linha on maquina (linha_id) where linha_id is not null;

-- O que define as etapas de cada produto.
alter table caixa
    add column cores_impressao integer not null default 0 check (cores_impressao between 0 and 12),
    add column fechamento varchar(10) not null default 'COLA' check (fechamento in ('COLA', 'GRAMPO', 'NENHUM')),
    add column chapa_comprimento integer check (chapa_comprimento between 50 and 10000),
    add column chapa_largura integer check (chapa_largura between 50 and 10000),
    add column pecas_por_chapa integer not null default 1 check (pecas_por_chapa between 1 and 200),
    add column paletizar boolean not null default false,
    add constraint caixa_chapa_check check (num_nonnulls(chapa_comprimento, chapa_largura) in (0, 2));
update caixa set fechamento = 'NENHUM' where modelo <> 'MALETA';

-- Por quais máquinas o pedido passa, guardado quando ele entra na fila de produção.
create table pedido_etapa (
    pedido_id bigint not null references pedido (id) on delete cascade,
    caixa_id bigint not null references caixa (id),
    ordem integer not null check (ordem > 0),
    operacoes integer not null check (operacoes between 1 and 255),
    -- Nulo: chapa comprada, ou nenhuma máquina servia.
    maquina_id bigint references maquina (id),
    -- Operações em que uma pessoa escolheu a máquina.
    escolhida integer not null default 0 check (escolhida between 0 and 255),
    primary key (pedido_id, caixa_id, ordem)
);
create index ix_pedido_etapa_maquina on pedido_etapa (maquina_id);
