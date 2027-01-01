-- Horário em que o cliente recebe: até dois períodos por dia e os dias da semana. Sem período, recebe a qualquer hora.
alter table cliente
    add column recebe_de time,
    add column recebe_ate time,
    add column recebe_de2 time,
    add column recebe_ate2 time,
    -- Soma de domingo 1, segunda 2, terça 4, quarta 8, quinta 16, sexta 32 e sábado 64.
    add column recebe_dias smallint not null default 127 check (recebe_dias between 1 and 127),
    add constraint cliente_recebe_check check (num_nonnulls(recebe_de, recebe_ate) in (0, 2) and num_nonnulls(recebe_de2, recebe_ate2) in (0, 2)
        and (recebe_de is not null or recebe_dias = 127) and (recebe_de is null or recebe_ate > recebe_de) and (recebe_de2 is null or (recebe_de is not null and recebe_de2 > recebe_ate and recebe_ate2 > recebe_de2)));

-- Entre estas horas o veículo pode sair da fábrica.
alter table parametros
    add column saida_de time not null default '07:00',
    add column saida_ate time not null default '18:00',
    add constraint parametros_saida_check check (saida_ate >= saida_de);

-- Nulo nas viagens planejadas antes desta versão.
alter table viagem add column saida_prevista timestamptz;
alter table viagem_parada add column espera_segundos integer not null default 0 check (espera_segundos >= 0);
