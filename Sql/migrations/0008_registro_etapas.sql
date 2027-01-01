-- Início e fim de cada etapa. Uma passada nova guarda a anterior, para o que faltou produzir.
alter table pedido_etapa
    add column rodada integer not null default 1 check (rodada > 0),
    -- Copiados no início: o que se ia produzir e quanto se esperava demorar.
    add column fardos integer check (fardos > 0),
    add column preparo_minutos numeric(10,2) check (preparo_minutos >= 0),
    add column producao_minutos numeric(10,2) check (producao_minutos >= 0),
    add column iniciada_em timestamptz,
    add column iniciada_por bigint references usuario (id),
    add column concluida_em timestamptz,
    add column concluida_por bigint references usuario (id),
    drop constraint pedido_etapa_pkey,
    add primary key (pedido_id, caixa_id, rodada, ordem),
    add constraint pedido_etapa_inicio_check check (num_nonnulls(iniciada_em, iniciada_por, fardos, preparo_minutos, producao_minutos) in (0, 5) and (iniciada_em is null or maquina_id is not null)),
    add constraint pedido_etapa_fim_check check (num_nonnulls(concluida_em, concluida_por) in (0, 2) and (concluida_em is null or concluida_em >= iniciada_em));
-- Uma máquina faz um trabalho por vez.
create unique index ux_pedido_etapa_aberta on pedido_etapa (maquina_id) where iniciada_em is not null and concluida_em is null;
create index ix_pedido_etapa_concluida on pedido_etapa (concluida_em) where concluida_em is not null;
