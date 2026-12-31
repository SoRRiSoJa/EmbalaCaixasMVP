-- Produto: além da maleta (FEFCO 0201), corte e vinco e chapa.
alter table caixa
    add column modelo varchar(20) not null default 'MALETA' check (modelo in ('MALETA', 'CORTE_VINCO', 'CHAPA')),
    add column cor varchar(10) not null default 'PARDA' check (cor in ('PARDA', 'BRANCA')),
    add column resina boolean not null default false,
    -- Por peça. Nulo usa a tabela por metro quadrado.
    add column preco numeric(12,4) check (preco > 0),
    drop constraint caixa_altura_check,
    add constraint caixa_altura_check check ((modelo = 'CHAPA' and altura = 0) or (modelo <> 'CHAPA' and altura between 20 and 3000));

create table preco_onda (
    onda varchar(2) primary key check (onda in ('E', 'B', 'C', 'BC')),
    preco_m2 numeric(10,4) check (preco_m2 > 0)
);
insert into preco_onda (onda) values ('E'), ('B'), ('C'), ('BC');

alter table parametros
    add column ipi_pct numeric(5,2) not null default 0 check (ipi_pct between 0 and 100),
    add column velocidade_media integer not null default 60 check (velocidade_media between 10 and 110),
    add column minutos_parada integer not null default 20 check (minutos_parada between 0 and 480),
    add column minutos_cem_fardos integer not null default 40 check (minutos_cem_fardos between 0 and 600),
    add column jornada_horas numeric(4,1) not null default 10 check (jornada_horas between 1 and 240);

-- Eixos: posição em mm a partir da parede da frente do baú. Ou se sabe tudo, ou o peso por eixo não é conferido.
alter table veiculo
    add column custo_hora numeric(8,2) not null default 0 check (custo_hora >= 0),
    add column eixo_dianteiro integer check (eixo_dianteiro between -6000 and 20000),
    add column eixo_traseiro integer check (eixo_traseiro between -6000 and 20000),
    add column tara_dianteira_kg integer check (tara_dianteira_kg between 0 and 40000),
    add column tara_traseira_kg integer check (tara_traseira_kg between 0 and 40000),
    add column limite_dianteiro_kg integer check (limite_dianteiro_kg between 1 and 60000),
    add column limite_traseiro_kg integer check (limite_traseiro_kg between 1 and 60000),
    add constraint veiculo_eixos_check check (num_nonnulls(eixo_dianteiro, eixo_traseiro, tara_dianteira_kg, tara_traseira_kg, limite_dianteiro_kg, limite_traseiro_kg) in (0, 6)
        and (eixo_dianteiro is null or (eixo_traseiro > eixo_dianteiro and limite_dianteiro_kg > tara_dianteira_kg and limite_traseiro_kg > tara_traseira_kg)));

alter table pedido
    drop constraint pedido_status_check,
    add constraint pedido_status_check check (status in ('RASCUNHO', 'NA_FILA', 'CONFIRMADO', 'EXPEDIDO', 'ENTREGUE', 'CANCELADO')),
    add column urgente boolean not null default false,
    add column na_fila_em timestamptz,
    add column desconto_pct numeric(5,2) not null default 0 check (desconto_pct between 0 and 100),
    add column frete_cobrado numeric(12,2) not null default 0 check (frete_cobrado >= 0),
    -- Copiado dos ajustes ao salvar: mudar a alíquota não altera pedido antigo.
    add column ipi_pct numeric(5,2) not null default 0 check (ipi_pct between 0 and 100);
create index ix_pedido_fila on pedido (urgente desc, entregar_ate, na_fila_em) where status = 'NA_FILA';

-- Por peça, copiado da tabela ao salvar. Nulo é pedido sem preço.
alter table pedido_item add column preco_unitario numeric(12,4) check (preco_unitario >= 0);

create table viagem (
    id bigint generated always as identity primary key,
    veiculo_id bigint not null references veiculo (id),
    status varchar(20) not null default 'PLANEJADA' check (status in ('PLANEJADA', 'EM_ROTA', 'CONCLUIDA')),
    distancias varchar(20) not null check (distancias in ('ESTIMADAS', 'RUAS')),
    metros integer not null check (metros >= 0),
    segundos integer not null check (segundos >= 0),
    custo numeric(12,2) not null check (custo >= 0),
    -- O plano é o conjunto de viagens calculado de uma vez; é dele que se prova o custo.
    plano_id uuid not null,
    plano_custo numeric(12,2) not null,
    plano_minimo numeric(12,2),
    plano_comprovado boolean not null,
    usuario_id bigint not null references usuario (id),
    criado_em timestamptz not null default now(),
    saida_em timestamptz,
    concluida_em timestamptz
);
create index ix_viagem_veiculo on viagem (veiculo_id);
-- Um veículo só tem uma viagem aberta.
create unique index ux_viagem_veiculo_aberta on viagem (veiculo_id) where status in ('PLANEJADA', 'EM_ROTA');
create index ix_viagem_status on viagem (status, id desc);

create table viagem_parada (
    viagem_id bigint not null references viagem (id) on delete cascade,
    ordem smallint not null,
    -- Um pedido viaja uma vez só. Desfazer a viagem apaga a linha.
    pedido_id bigint not null unique references pedido (id),
    -- Pedidos do mesmo cliente, em sequência, são uma parada só.
    parada smallint not null,
    metros integer not null,
    chegada_segundos integer not null,
    custo numeric(12,2) not null,
    entregue_em timestamptz,
    primary key (viagem_id, ordem)
);

-- A carga passa a ser de um pedido sozinho ou de uma viagem com vários.
alter table carga
    alter column pedido_id drop not null,
    add column viagem_id bigint unique references viagem (id) on delete cascade,
    add column custo_minimo numeric(12,2),
    add constraint carga_dono_check check (num_nonnulls(pedido_id, viagem_id) = 1);
alter table carga_veiculo
    -- Limites e peso em cada eixo, por trecho. Nulo quando o veículo não tem os eixos cadastrados.
    add column eixos jsonb,
    add column recuo_frontal integer not null default 0;
alter table carga_fardo
    add column pedido_id bigint references pedido (id),
    add column parada smallint not null default 1;
update carga_fardo f set pedido_id = c.pedido_id from carga_veiculo v join carga c on c.id = v.carga_id where v.id = f.carga_veiculo_id;
alter table carga_fardo alter column pedido_id set not null;
create index ix_carga_fardo_pedido on carga_fardo (pedido_id);
