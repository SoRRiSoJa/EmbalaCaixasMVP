-- Preços, eixos, fila e pedidos pequenos para juntar em uma viagem. Tudo fictício.
update preco_onda p set preco_m2 = v.preco from (values ('E', 3.90), ('B', 4.20), ('C', 4.60), ('BC', 7.40)) as v (onda, preco) where v.onda = p.onda and p.preco_m2 is null;

-- Valores de exemplo: os reais estão no documento do veículo e na balança.
update veiculo v set custo_hora = e.hora, eixo_dianteiro = e.d, eixo_traseiro = e.t, tara_dianteira_kg = e.td, tara_traseira_kg = e.tt, limite_dianteiro_kg = e.ld, limite_traseiro_kg = e.lt
  from (values ('DEM0A04', 38, -700, 3300, 2100, 1900, 3200, 6000), ('DEM0A05', 40, -900, 4500, 2900, 2900, 6000, 10000), ('DEM0A06', 42, -900, 5700, 3700, 5300, 6000, 17000)) as e (placa, hora, d, t, td, tt, ld, lt)
 where v.placa = e.placa and v.eixo_dianteiro is null;

insert into caixa (codigo, descricao, onda, modelo, cor, resina, comprimento, largura, altura, gramatura, caixas_por_fardo, fardo_comprimento, fardo_largura, fardo_altura, fardo_peso, empilhamento_maximo) values
    ('CH 1200', 'Chapa parda 120 × 80', 'B', 'CHAPA', 'PARDA', false, 1200, 800, 0, 400, 50, 1200, 800, 150, 19200, 10),
    ('CV 08', 'Corte e vinco para delivery', 'E', 'CORTE_VINCO', 'BRANCA', true, 250, 250, 45, 380, 100, 620, 540, 165, 11100, 12)
on conflict do nothing;

insert into cliente (nome, contato, cidade, uf, latitude, longitude)
select n.nome, n.contato, n.cidade, n.uf, n.latitude, n.longitude from (values
    ('Doces Araçá', 'Lia Prado', 'Araçatuba', 'SP', -21.208889, -50.432778), ('Papelaria Assis Centro', 'Davi Reis', 'Assis', 'SP', -22.661667, -50.412222),
    ('Embutidos Ourinhos', 'Nara Dias', 'Ourinhos', 'SP', -22.978889, -49.870556), ('Móveis Arapongas Sul', 'Igor Melo', 'Arapongas', 'PR', -23.419444, -51.424444)) as n (nome, contato, cidade, uf, latitude, longitude)
 where not exists (select 1 from cliente c where c.nome = n.nome);

create temp table novo2 (cliente text, status text, prazo int, urgente boolean, caixa text, fardos int) on commit drop;
insert into novo2 values
    ('Doces Araçá', 'CONFIRMADO', 4, false, 'CX 02', 45), ('Papelaria Assis Centro', 'CONFIRMADO', 4, true, 'CX 04', 30),
    ('Embutidos Ourinhos', 'CONFIRMADO', 6, false, 'CX 10', 35), ('Móveis Arapongas Sul', 'NA_FILA', 8, true, 'CH 1200', 60);
insert into pedido (cliente_id, status, entregar_ate, urgente, usuario_id, confirmado_em, na_fila_em)
select c.id, n.status, current_date + n.prazo, n.urgente, (select min(id) from usuario), case when n.status = 'CONFIRMADO' then now() end, case when n.status = 'NA_FILA' then now() end
  from novo2 n join cliente c on c.nome = n.cliente;
insert into pedido_item (pedido_id, caixa_id, fardos)
select p.id, x.id, n.fardos from novo2 n join cliente c on c.nome = n.cliente join pedido p on p.cliente_id = c.id join caixa x on x.codigo = n.caixa;

-- Lote próprio para estes pedidos, já reservado: não depende do que houver no estoque.
insert into lote (caixa_id, numero, fabricado_em, produzido, saldo, reservado, observacao)
select x.id, 'DEMO2-' || x.id, current_date - 2, n.fardos, n.fardos, n.fardos, 'Demonstração' from novo2 n join caixa x on x.codigo = n.caixa where n.status = 'CONFIRMADO';
insert into movimento_estoque (lote_id, tipo, fardos, saldo, usuario_id)
select l.id, 'ENTRADA', l.produzido, l.produzido, (select min(id) from usuario) from lote l where l.numero = 'DEMO2-' || l.caixa_id;
insert into pedido_lote (pedido_id, lote_id, fardos)
select p.id, l.id, n.fardos from novo2 n join cliente c on c.nome = n.cliente join pedido p on p.cliente_id = c.id and p.status = 'CONFIRMADO' join caixa x on x.codigo = n.caixa join lote l on l.numero = 'DEMO2-' || x.id;

-- Pedidos que ainda não têm preço recebem o da tabela. A área da peça sai do peso do fardo e da gramatura.
update pedido_item i set preco_unitario = round(c.fardo_peso::numeric / c.caixas_por_fardo / c.gramatura * t.preco_m2, 4)
  from caixa c join preco_onda t on t.onda = c.onda where c.id = i.caixa_id and i.preco_unitario is null and t.preco_m2 is not null;

insert into outbox_mensagem (id, tipo, conteudo, proxima_tentativa)
select gen_random_uuid(), 'PedidoConfirmado', jsonb_build_object('PedidoId', p.id), now() + p.id * interval '1 millisecond'
  from pedido p join cliente c on c.id = p.cliente_id join novo2 n on n.cliente = c.nome where p.status = 'CONFIRMADO';
