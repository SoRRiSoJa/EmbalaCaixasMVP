-- Fábrica fictícia: valores de exemplo dentro das faixas que os fabricantes publicam. Só entra onde ainda não há máquina.
create temp table nova on commit drop as
select * from (values
    ('OND-01', 'Onduladeira', 'ONDULADEIRA', 1, 700, 2200, 500, 5000, 40, 15, 0, 150, 12, 950, '{"niveis_corte": 2, "cortes_largura": 6, "pressao_vapor_bar": 12}'),
    ('FLX-01', 'Flexo 1', 'IMPRESSORA_FLEXO', 6, 600, 2400, 300, 1200, 0, 15, 3, 6000, 22, 260, '{"cilindro_passo_mm": 1270, "registro_mm": 0.8}'),
    ('SLT-01', 'Slotter 1', 'SLOTTER', 4, 500, 2600, 250, 1300, 0, 15, 0, 4500, 15, 140, '{"entalhe_profundidade_mm": 400, "entalhe_largura_mm": 7}'),
    ('CVR-01', 'Rotativa 1', 'CORTE_VINCO_ROTATIVA', 10, 600, 2400, 450, 1500, 0, 15, 4, 7000, 35, 320, '{"cilindro_passo_mm": 1676}'),
    ('CVP-01', 'Plana 1', 'CORTE_VINCO_PLANA', 8, 600, 1650, 520, 1300, 0, 15, 0, 3500, 25, 210, '{"forca_corte_t": 400, "margem_pinca_mm": 15}'),
    ('FFG-01', 'Linha FFG', 'FFG', 22, 690, 2400, 260, 1000, 0, 7, 3, 12000, 30, 480, '{"cilindro_passo_mm": 1270, "aba_cola_mm": 35}'),
    ('COL-01', 'Coladeira 1', 'COLADEIRA', 16, 500, 2600, 200, 1300, 0, 15, 0, 9000, 15, 130, '{"aba_cola_mm": 35}'),
    ('GRP-01', 'Grampeadeira 1', 'GRAMPEADEIRA', 32, 600, 2800, 240, 1500, 0, 15, 0, 1200, 10, 80, '{"grampos_min": 400, "cabecotes": 1}'),
    ('AMR-01', 'Amarradeira 1', 'AMARRADEIRA', 64, 200, 1600, 150, 1600, 0, 15, 0, 600, 2, 45, '{"fita_largura_mm": 5, "fitas": 2}'),
    ('PAL-01', 'Paletizadora', 'PALETIZADORA', 128, 300, 1400, 250, 1200, 0, 15, 0, 500, 5, 90, '{"palete_altura_mm": 2100, "palete_peso_kg": 1200}')
) as m (codigo, nome, tipo, operacoes, largura_min, largura_max, comprimento_min, comprimento_max, refile, ondas, cores, velocidade, preparo, custo, ficha)
where not exists (select 1 from maquina);
insert into maquina (codigo, nome, tipo, operacoes, largura_min, largura_max, comprimento_min, comprimento_max, refile, ondas, cores, velocidade, preparo_minutos, custo_hora, ficha)
select codigo, nome, tipo, operacoes, largura_min, largura_max, comprimento_min, comprimento_max, refile, ondas, cores, velocidade, preparo, custo, ficha::jsonb from nova;

insert into maquina (codigo, nome, tipo, linha_id, largura_max, comprimento_min, comprimento_max, velocidade, ficha)
select c.codigo, c.nome, c.tipo, l.id, 2200, c.de, c.ate, c.velocidade, c.ficha::jsonb
  from maquina l cross join (values
    ('OND-01-A', 'Porta-bobinas e emendador', 'PORTA_BOBINAS', null::int, null::int, 200, '{"bobina_diametro_mm": 1500, "bobina_peso_kg": 3000}'),
    ('OND-01-B', 'Cabeçote da onda B', 'CABECOTE_ONDULADOR', null, null, 180, '{"rolo_diametro_mm": 360, "rolo_temperatura_c": 175}'),
    ('OND-01-C', 'Cabeçote das ondas C e E', 'CABECOTE_ONDULADOR', null, null, 180, '{"rolo_diametro_mm": 360, "rolo_temperatura_c": 175}'),
    ('OND-01-D', 'Ponte e pré-aquecedor', 'PRE_AQUECEDOR', null, null, 200, '{"cilindros": 3}'),
    ('OND-01-E', 'Coladeira dupla e mesa secadora', 'COLADEIRA_DUPLA', null, null, 180, '{"mesa_comprimento_m": 12, "mesa_temperatura_c": 170}'),
    ('OND-01-F', 'Riscadeira longitudinal', 'RISCADEIRA', null, null, 200, '{"facas": 7, "vincadores": 12, "corte_minimo_mm": 135}'),
    ('OND-01-G', 'Cortadeira transversal', 'CORTADEIRA', 500, 5000, 180, '{"niveis": 2, "precisao_mm": 1}'),
    ('OND-01-H', 'Empilhador', 'EMPILHADOR', null, null, 180, '{"pilha_altura_mm": 1800}')) as c (codigo, nome, tipo, de, ate, velocidade, ficha)
 where l.codigo = 'OND-01' and exists (select 1 from nova);

update caixa c set cores_impressao = v.cores from (values ('CX 02', 1), ('CX 04', 2), ('CX 06', 1), ('CX 10', 3), ('CX 14', 1)) as v (codigo, cores) where c.codigo = v.codigo and c.cores_impressao = 0;
update caixa set fechamento = 'GRAMPO' where codigo = 'CX 32';
update caixa set fechamento = 'NENHUM' where codigo in ('CV 08', 'CH 1200') and fechamento = 'COLA';
update caixa set cores_impressao = 2, chapa_comprimento = 1300, chapa_largura = 950, pecas_por_chapa = 4 where codigo = 'CV 08' and chapa_comprimento is null;

insert into caixa (codigo, descricao, onda, comprimento, largura, altura, gramatura, caixas_por_fardo, fardo_comprimento, fardo_largura, fardo_altura, fardo_peso, empilhamento_maximo, cores_impressao, paletizar)
values ('CX 24', 'Caixa para autopeças', 'BC', 500, 400, 400, 700, 15, 900, 800, 195, 15415, 10, 2, true) on conflict do nothing;

-- Um pedido sem estoque, para mostrar o processo na fila. As máquinas são escolhidas quando a tela é aberta.
with c as (select id from cliente where nome = 'Metalúrgica Três Pontes'),
     p as (insert into pedido (cliente_id, status, entregar_ate, usuario_id, na_fila_em) select c.id, 'NA_FILA', current_date + 9, (select min(id) from usuario), now() from c returning id)
insert into pedido_item (pedido_id, caixa_id, fardos, preco_unitario)
select p.id, x.id, i.fardos, round(x.fardo_peso::numeric / x.caixas_por_fardo / x.gramatura * t.preco_m2, 4)
  from p cross join (values ('CV 08', 120), ('CX 24', 90)) as i (codigo, fardos) join caixa x on x.codigo = i.codigo join preco_onda t on t.onda = x.onda;
