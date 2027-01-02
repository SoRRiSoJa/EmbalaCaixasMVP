-- Composições, tintas, facas, clichês e aparas fictícios. Só completa o que a demonstração criou e ainda está em branco.
create temp table nova_chapa on commit drop as
select * from (values
    ('E-15', 'Onda E, capas kraft 150', 'E', array['KL 150/220', 'FL 110/220', 'KL 150/220']), ('B-15', 'Onda B, capas kraft 150', 'B', array['KL 150/220', 'FL 110/220', 'KL 150/220']),
    ('E-14B', 'Onda E, capa branca', 'E', array['BR 140/220', 'FL 110/220', 'KL 150/220']), ('C-20', 'Onda C, capas kraft 200', 'C', array['KL 200/220', 'FL 110/220', 'KL 200/220']),
    ('BC-20', 'Parede dupla, capas kraft 200', 'BC', array['KL 200/220', 'FL 110/220', 'KL 150/220', 'FL 110/220', 'KL 200/220'])
) as c (codigo, descricao, onda, papeis) where not exists (select 1 from composicao) and not exists (select 1 from unnest(c.papeis) as x (codigo) where not exists (select 1 from papel p where p.codigo = x.codigo));
insert into composicao (codigo, descricao, onda) select codigo, descricao, onda from nova_chapa;
insert into composicao_camada (composicao_id, ordem, papel_id)
select c.id, x.ordem, p.id from nova_chapa n join composicao c on c.codigo = n.codigo cross join unnest(n.papeis) with ordinality as x (codigo, ordem) join papel p on p.codigo = x.codigo;

create temp table nova_tinta on commit drop as
select * from (values ('PRETO', 'Preto', 9, 6.5, 24000, 10000, 'T-01'), ('AZUL', 'Azul', 7, 7.0, 15500, 8000, 'T-02'), ('VERDE', 'Verde', 6, 7.0, 9200, 5000, 'T-02'), ('VERMELHO', 'Vermelho', 5, 7.5, 12800, 8000, 'T-03'), ('AMARELO', 'Amarelo', 3, 8.0, 3100, 5000, 'T-03')) as t (codigo, nome, tom, gasto, saldo, minimo, endereco)
 where not exists (select 1 from tinta);
insert into tinta (codigo, nome, tom, gasto_g_m2, saldo_g, estoque_minimo_g, endereco) select codigo, nome, tom, gasto, saldo, minimo, endereco from nova_tinta;
insert into movimento_tinta (tinta_id, tipo, gramas, saldo_g, motivo, usuario_id, ocorrido_em)
select t.id, 'ENTRADA', t.saldo_g, t.saldo_g, 'Saldo de exemplo', (select min(id) from usuario), now() - interval '15 days' from nova_tinta n join tinta t on t.codigo = n.codigo order by t.id;

-- Em uma fábrica recém-criada, alguns produtos parecidos e uma fila em que a ordem das máquinas faz diferença.
create temp table recente on commit drop as select not exists (select 1 from pedido where criado_em < now() - interval '1 hour') and exists (select 1 from nova_chapa) as sim;
insert into caixa (codigo, descricao, onda, comprimento, largura, altura, gramatura, caixas_por_fardo, fardo_comprimento, fardo_largura, fardo_altura, fardo_peso, empilhamento_maximo, cores_impressao)
select v.* from (values
    ('CX 05A', 'Caixa para cosméticos, linha azul', 'B', 350, 250, 200, 446, 25, 600, 450, 150, 6197, 12, 1), ('CX 05P', 'Caixa para cosméticos, linha preta', 'B', 350, 250, 200, 446, 25, 600, 450, 150, 6197, 12, 1),
    ('CX 11', 'Caixa para conservas', 'C', 380, 280, 250, 557, 25, 660, 530, 200, 9980, 12, 2), ('CX 13', 'Caixa para brinquedos', 'C', 480, 320, 260, 557, 20, 800, 580, 160, 10560, 12, 2)
) as v (codigo, descricao, onda, comprimento, largura, altura, gramatura, por_fardo, fc, fl, fa, fp, pilha, cores) where (select sim from recente) on conflict do nothing;

update caixa c set composicao_id = k.id
  from (values ('CX 02', 'E-15'), ('CX 04', 'B-15'), ('CX 06', 'B-15'), ('CV 08', 'E-14B'), ('CH 1200', 'B-15'), ('CX 10', 'C-20'), ('CX 14', 'C-20'), ('CX 20', 'BC-20'), ('CX 24', 'BC-20'), ('CX 32', 'BC-20'), ('CX 05A', 'B-15'), ('CX 05P', 'B-15'), ('CX 11', 'C-20'), ('CX 13', 'C-20')) as v (caixa, chapa)
  join nova_chapa n on n.codigo = v.chapa join composicao k on k.codigo = n.codigo where c.codigo = v.caixa and c.onda = k.onda and c.composicao_id is null;
insert into caixa_tinta (caixa_id, ordem, tinta_id, cobertura_pct)
select c.id, v.ordem, t.id, v.cobertura
  from (values ('CX 02', 1, 'PRETO', 6), ('CX 04', 1, 'AZUL', 12), ('CX 04', 2, 'PRETO', 5), ('CX 06', 1, 'PRETO', 8), ('CX 10', 1, 'AMARELO', 15), ('CX 10', 2, 'VERMELHO', 18), ('CX 10', 3, 'PRETO', 6), ('CX 14', 1, 'VERDE', 14),
               ('CV 08', 1, 'VERMELHO', 20), ('CV 08', 2, 'PRETO', 8), ('CX 24', 1, 'AZUL', 7), ('CX 24', 2, 'PRETO', 5), ('CX 05A', 1, 'AZUL', 12), ('CX 05P', 1, 'PRETO', 12), ('CX 11', 1, 'VERMELHO', 15), ('CX 11', 2, 'PRETO', 6), ('CX 13', 1, 'AMARELO', 20), ('CX 13', 2, 'AZUL', 10)) as v (caixa, ordem, tinta, cobertura)
  join caixa c on c.codigo = v.caixa and c.cores_impressao >= v.ordem join nova_tinta n on n.codigo = v.tinta join tinta t on t.codigo = n.codigo;

-- Preparo parcial e lavagem das máquinas da demonstração.
update maquina m set preparo_parcial = v.parcial, lavagem_minutos = v.lavagem
  from (values ('OND-01', 3, 0), ('FLX-01', 10, 12), ('SLT-01', 4, 0), ('CVR-01', 12, 12), ('CVP-01', 6, 0), ('FFG-01', 12, 12), ('COL-01', 4, 0), ('GRP-01', 3, 0)) as v (codigo, parcial, lavagem)
 where m.codigo = v.codigo and m.preparo_parcial is null and m.lavagem_minutos = 0 and exists (select 1 from nova_tinta);

create temp table nova_ferramenta on commit drop as
select v.* from (values ('FC-08', 'Faca do CV 08, 4 peças por chapa', 'FACA', 'FACA-08', 60000, 52400, array['CV 08']), ('CL-04', 'Clichê de duas cores', 'CLICHE', 'CL-A1', 400000, 118000, array['CX 04']),
    ('CL-05', 'Clichê da linha de cosméticos', 'CLICHE', 'CL-A2', 400000, 36500, array['CX 05A', 'CX 05P']), ('CL-08', 'Clichê de duas cores', 'CLICHE', 'CL-A3', 400000, 402300, array['CV 08']), ('CL-10', 'Clichê de três cores', 'CLICHE', 'CL-B1', 300000, 74200, array['CX 10']),
    ('CL-24', 'Clichê de duas cores', 'CLICHE', 'CL-B2', null, 8100, array['CX 24'])) as v (codigo, descricao, tipo, endereco, vida, batidas, caixas) where not exists (select 1 from ferramenta);
insert into ferramenta (codigo, descricao, tipo, endereco, vida_batidas, batidas_antes) select codigo, descricao, tipo, endereco, vida, batidas from nova_ferramenta;
insert into ferramenta_caixa (ferramenta_id, caixa_id) select f.id, c.id from nova_ferramenta n join ferramenta f on f.codigo = n.codigo join caixa c on c.codigo = any (n.caixas);

insert into apara (tipo, data, kg, origem, maquina_id, usuario_id, criado_em)
select 'GERADA', current_date - d.dias, v.kg + (d.dias * 7 + v.kg) % 23, v.origem, (select id from maquina where codigo = v.maquina), (select min(id) from usuario), now() - d.dias * interval '1 day'
  from (values ('REFILE', 95, 'OND-01', 3), ('CORTE', 120, 'CVP-01', 4), ('ACERTO', 55, 'FFG-01', 4), ('DEFEITO', 30, 'FLX-01', 7), ('FIM_BOBINA', 25, 'OND-01', 9)) as v (origem, kg, maquina, intervalo)
 cross join lateral generate_series(1, 28, v.intervalo) as d (dias) where not exists (select 1 from apara) and exists (select 1 from nova_tinta);
insert into apara (tipo, data, kg, observacao, usuario_id) select 'RETIRADA', current_date - 8, 1400, 'Coleta de exemplo', (select min(id) from usuario) where (select coalesce(sum(kg), 0) from apara) > 1400 and not exists (select 1 from apara where tipo = 'RETIRADA');

create temp table nova_fila on commit drop as
select v.*, row_number() over (order by v.n) as ordem from (values (1, 'Loja Virtual Tudo em Casa', 2, 'CX 05A', 160), (2, 'Calçados Passo Largo Ltda.', 2, 'CX 11', 220), (3, 'Hortifrúti Vale Verde', 3, 'CX 05P', 140), (4, 'Frigorífico Boa Serra S.A.', 3, 'CX 13', 180), (5, 'Loja Virtual Tudo em Casa', 4, 'CX 05A', 200), (6, 'Hortifrúti Vale Verde', 6, 'CX 11', 260)) as v (n, cliente, prazo, caixa, fardos)
 where (select sim from recente);
do $$
declare f record; novo bigint;
begin
    for f in select n.*, c.id as cliente_id from nova_fila n join cliente c on c.nome = n.cliente order by n.ordem loop
        insert into pedido (cliente_id, status, entregar_ate, usuario_id, na_fila_em) values (f.cliente_id, 'NA_FILA', current_date + f.prazo, (select min(id) from usuario), now() + f.ordem * interval '1 second') returning id into novo;
        insert into pedido_item (pedido_id, caixa_id, fardos, preco_unitario) select novo, x.id, f.fardos, round(x.fardo_peso::numeric / x.caixas_por_fardo / x.gramatura * t.preco_m2, 4) from caixa x join preco_onda t on t.onda = x.onda where x.codigo = f.caixa;
    end loop;
end $$;
