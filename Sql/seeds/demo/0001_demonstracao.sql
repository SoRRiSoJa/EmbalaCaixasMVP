-- Dados fictícios para demonstração. As coordenadas são do centro das cidades.
update parametros set empresa = 'Embala Caixas Demonstração', cep = '19010000', logradouro = 'Rua Barão do Rio Branco', numero = '1000', bairro = 'Centro',
       cidade = 'Presidente Prudente', uf = 'SP', latitude = -22.122874, longitude = -51.389709;

insert into caixa (codigo, descricao, onda, comprimento, largura, altura, gramatura, caixas_por_fardo, fardo_comprimento, fardo_largura, fardo_altura, fardo_peso, empilhamento_maximo) values
    ('CX 02', 'Caixa para e-commerce pequena', 'E', 260, 180, 120, 380, 50, 440, 300, 160, 5216, 12),
    ('CX 04', 'Caixa para frascos', 'B', 350, 250, 200, 400, 30, 600, 450, 180, 6669, 12),
    ('CX 06', 'Caixa para calçados e confecção', 'B', 510, 280, 105, 400, 30, 790, 385, 180, 7461, 12),
    ('CX 10', 'Caixa para alimentos embalados', 'C', 400, 300, 300, 440, 25, 700, 600, 200, 9471, 12),
    ('CX 14', 'Caixa para hortifrúti', 'C', 500, 330, 280, 460, 20, 830, 610, 160, 9512, 10),
    ('CX 20', 'Caixa para peças', 'BC', 600, 400, 400, 700, 15, 1000, 800, 195, 17094, 10),
    ('CX 32', 'Caixa para mudança', 'BC', 650, 450, 500, 700, 10, 1100, 950, 130, 14863, 8);

insert into cliente (nome, documento, contato, telefone, cep, logradouro, numero, bairro, cidade, uf, latitude, longitude) values
    ('Calçados Passo Largo Ltda.', '11222333000181', 'Marina Torres', '18900000001', '16200001', 'Avenida Exemplo', '100', 'Distrito Industrial', 'Birigui', 'SP', -21.288611, -50.340278),
    ('Frigorífico Boa Serra S.A.', '22333444000181', 'Paulo Nunes', '44900000002', '87013000', 'Avenida Exemplo', '200', 'Distrito Industrial', 'Maringá', 'PR', -23.420556, -51.933333),
    ('Hortifrúti Vale Verde', '33444555000181', 'Rita Campos', '14900000003', '17500000', 'Avenida Exemplo', '300', 'Distrito Industrial', 'Marília', 'SP', -22.213889, -49.945833),
    ('Loja Virtual Tudo em Casa', '44555666000181', 'Caio Prado', '43900000004', '86010000', 'Avenida Exemplo', '400', 'Distrito Industrial', 'Londrina', 'PR', -23.310278, -51.162778),
    ('Metalúrgica Três Pontes', '55666777000181', 'Sônia Lopes', '18900000005', '19400000', 'Avenida Exemplo', '500', 'Distrito Industrial', 'Presidente Venceslau', 'SP', -21.876111, -51.843889);

insert into veiculo (placa, descricao, tipo, comprimento, largura, altura, porta_largura, porta_altura, capacidade_kg, custo_saida, custo_km, situacao) values
    ('DEM0A01', 'Van furgão', 'VAN', 3200, 1700, 1850, 1550, 1800, 1400, 120, 1.90, 'DISPONIVEL'),
    ('DEM0A02', 'VUC baú 1', 'VUC', 4300, 2100, 2100, null, null, 3000, 160, 2.40, 'DISPONIVEL'),
    ('DEM0A03', 'VUC baú 2', 'VUC', 4300, 2100, 2100, null, null, 3000, 160, 2.40, 'DISPONIVEL'),
    ('DEM0A04', 'Três-quartos baú', 'TRES_QUARTOS', 5500, 2200, 2300, null, null, 4000, 200, 2.80, 'DISPONIVEL'),
    ('DEM0A05', 'Toco baú', 'TOCO', 7000, 2400, 2500, null, null, 6500, 260, 3.60, 'DISPONIVEL'),
    ('DEM0A06', 'Truck baú', 'TRUCK', 9000, 2450, 2700, null, null, 13500, 340, 4.60, 'DISPONIVEL'),
    ('DEM0A07', 'Carreta baú', 'CARRETA', 14500, 2480, 2750, null, null, 26000, 520, 6.80, 'DISPONIVEL'),
    ('DEM0A08', 'Toco baú antigo', 'TOCO', 6500, 2350, 2350, null, null, 6000, 260, 3.90, 'MANUTENCAO');

insert into lote (caixa_id, numero, fabricado_em, produzido, saldo)
select c.id, 'L' || to_char(current_date - d.dias, 'YYMMDD') || '-' || c.id, current_date - d.dias, d.fardos, d.fardos
  from caixa c cross join (values (45, 160), (12, 240)) as d (dias, fardos);
insert into movimento_estoque (lote_id, tipo, fardos, saldo, usuario_id, ocorrido_em)
select l.id, 'ENTRADA', l.produzido, l.produzido, (select min(id) from usuario), l.fabricado_em + interval '15 hours' from lote l order by l.fabricado_em, l.id;

create temp table novo (n int, cliente text, status text, prazo int, observacao text) on commit drop;
insert into novo values
    (1, 'Calçados Passo Largo Ltda.', 'CONFIRMADO', 3, 'Descarregar na doca 2.'),
    (2, 'Loja Virtual Tudo em Casa', 'CONFIRMADO', 5, null),
    (3, 'Frigorífico Boa Serra S.A.', 'CONFIRMADO', 7, 'Receber das 7h às 11h.'),
    (4, 'Hortifrúti Vale Verde', 'RASCUNHO', 10, null),
    (5, 'Metalúrgica Três Pontes', 'RASCUNHO', 12, null);
insert into pedido (cliente_id, status, entregar_ate, observacao, usuario_id, confirmado_em)
select c.id, n.status, current_date + n.prazo, n.observacao, (select min(id) from usuario), case when n.status = 'CONFIRMADO' then now() end
  from novo n join cliente c on c.nome = n.cliente order by n.n;

insert into pedido_item (pedido_id, caixa_id, fardos)
select p.id, c.id, i.fardos
  from (values (1, 'CX 06', 140), (1, 'CX 04', 60), (1, 'CX 20', 24), (2, 'CX 02', 70), (2, 'CX 04', 20), (3, 'CX 10', 160), (3, 'CX 14', 120), (3, 'CX 32', 60),
               (4, 'CX 14', 90), (4, 'CX 10', 30), (5, 'CX 20', 40), (5, 'CX 32', 25)) as i (n, codigo, fardos)
  join novo n on n.n = i.n join cliente cl on cl.nome = n.cliente join pedido p on p.cliente_id = cl.id join caixa c on c.codigo = i.codigo;

-- Reserva do lote mais antigo para o mais novo, como a aplicação faz.
insert into pedido_lote (pedido_id, lote_id, fardos)
select i.pedido_id, l.id, least(l.fim, i.fim) - greatest(l.fim - l.saldo, i.fim - i.fardos)
  from (select x.pedido_id, x.caixa_id, x.fardos, sum(x.fardos) over (partition by x.caixa_id order by x.pedido_id) as fim
          from pedido_item x join pedido p on p.id = x.pedido_id where p.status = 'CONFIRMADO') i
  join (select id, caixa_id, saldo, sum(saldo) over (partition by caixa_id order by fabricado_em, id) as fim from lote) l
    on l.caixa_id = i.caixa_id and l.fim - l.saldo < i.fim and l.fim > i.fim - i.fardos;
update lote l set reservado = s.fardos from (select lote_id, sum(fardos)::int as fardos from pedido_lote group by lote_id) s where s.lote_id = l.id;

-- A carga de cada pedido confirmado é calculada assim que a API sobe.
insert into outbox_mensagem (id, tipo, conteudo, proxima_tentativa)
select gen_random_uuid(), 'PedidoConfirmado', jsonb_build_object('PedidoId', p.id), now() + p.id * interval '1 millisecond' from pedido p where p.status = 'CONFIRMADO';
