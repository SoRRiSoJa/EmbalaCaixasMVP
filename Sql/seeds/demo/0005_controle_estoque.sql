-- Histórico, papel e contagem fictícios, para as telas de reposição, giro e contagem terem o que mostrar.
update lote l set endereco = chr(65 + (l.id % 4)::int) || '-' || lpad((1 + l.id % 12)::text, 2, '0') where l.endereco is null and l.saldo > 0;
update caixa c set estoque_minimo = m.minimo, reposicao_dias = m.dias
  from (values ('CX 02', 80, 4), ('CX 04', 60, 4), ('CX 06', 300, 5), ('CX 10', 150, 5), ('CX 14', 420, 6)) as m (codigo, minimo, dias) where c.codigo = m.codigo and c.estoque_minimo = 0;

-- Saídas dos últimos três meses, de lotes que já acabaram.
create temp table saida on commit drop as
select c.id as caixa_id, d.dias, v.media + ((d.dias * 7 + c.id * 3) % 9 - 4) * v.media / 10 as fardos
  from (values ('CX 02', 24, 4), ('CX 04', 18, 5), ('CX 06', 70, 3), ('CX 10', 55, 4), ('CX 14', 30, 5), ('CX 20', 10, 11)) as v (codigo, media, intervalo)
  join caixa c on c.codigo = v.codigo cross join lateral generate_series(3, 86, v.intervalo) as d (dias);
insert into lote (caixa_id, numero, fabricado_em, produzido, saldo, observacao)
select s.caixa_id, 'H' || to_char(current_date - 95, 'YYMMDD') || '-' || s.caixa_id, current_date - 95, sum(s.fardos)::int, 0, 'Histórico de exemplo' from saida s group by s.caixa_id
    on conflict do nothing;
insert into movimento_estoque (lote_id, tipo, fardos, saldo, usuario_id, ocorrido_em)
select l.id, 'ENTRADA', l.produzido, l.produzido, (select min(id) from usuario), l.fabricado_em + interval '15 hours' from lote l where l.observacao = 'Histórico de exemplo';
insert into movimento_estoque (lote_id, tipo, fardos, saldo, motivo, usuario_id, ocorrido_em)
select l.id, 'EXPEDICAO', -s.fardos, l.produzido - sum(s.fardos) over (partition by l.id order by s.dias desc), 'Saída de exemplo', (select min(id) from usuario), current_date - s.dias + interval '16 hours'
  from saida s join lote l on l.caixa_id = s.caixa_id and l.observacao = 'Histórico de exemplo' order by s.dias desc, l.id;

-- Um lote velho, parado por qualidade.
insert into lote (caixa_id, numero, fabricado_em, produzido, saldo, endereco, bloqueado)
select c.id, 'L' || to_char(current_date - 130, 'YYMMDD') || '-' || c.id, current_date - 130, 35, 35, 'D-12', true from caixa c where c.codigo = 'CX 32' on conflict do nothing;
insert into movimento_estoque (lote_id, tipo, fardos, saldo, usuario_id, ocorrido_em)
select l.id, 'ENTRADA', 35, 35, (select min(id) from usuario), l.fabricado_em + interval '15 hours' from lote l where l.bloqueado and l.saldo > 0 and not exists (select 1 from movimento_estoque m where m.lote_id = l.id);
insert into estoque_bloqueio (lote_id, motivo, bloqueado_por, bloqueado_em)
select l.id, 'Fardos úmidos perto do portão', (select min(id) from usuario), now() - interval '6 days' from lote l where l.bloqueado and not exists (select 1 from estoque_bloqueio b where b.lote_id = l.id and b.liberado_em is null);

-- Papel: só entra onde ainda não há nenhum.
create temp table novo_papel on commit drop as
select * from (values
    ('KL 150/220', 'Capa kraft 150 g, bobina de 220 cm', 'CAPA', 150, 2200, 9000, 20, 5), ('KL 200/220', 'Capa kraft 200 g, bobina de 220 cm', 'CAPA', 200, 2200, 6000, 20, 9),
    ('BR 140/220', 'Capa branca 140 g, bobina de 220 cm', 'CAPA', 140, 2200, 3000, 30, 20), ('FL 110/220', 'Miolo 110 g, bobina de 220 cm', 'MIOLO', 110, 2200, 12000, 15, 4),
    ('FL 140/180', 'Miolo 140 g, bobina de 180 cm', 'MIOLO', 140, 1800, 0, 15, 12)
) as p (codigo, descricao, uso, gramatura, largura, minimo, dias, intervalo) where not exists (select 1 from papel);
insert into papel (codigo, descricao, uso, gramatura, largura, estoque_minimo_kg, reposicao_dias) select codigo, descricao, uso, gramatura, largura, minimo, dias from novo_papel;

-- Bobinas já usadas: metade em um dia, o resto no seguinte.
create temp table usada on commit drop as
select p.id as papel_id, d.dias, 1700 + ((d.dias * 13 + p.id * 29) % 11 * 30)::int as peso, 'U' || p.id || '-' || lpad(d.dias::text, 2, '0') as codigo
  from novo_papel n join papel p on p.codigo = n.codigo cross join lateral generate_series(2, 84, n.intervalo) as d (dias);
insert into bobina (papel_id, codigo, lote_fornecedor, recebida_em, peso_kg, saldo_kg) select papel_id, codigo, 'EX-' || codigo, current_date - dias - 25, peso, 0 from usada;
insert into movimento_bobina (bobina_id, tipo, kg, saldo_kg, usuario_id, ocorrido_em)
select b.id, m.tipo, m.kg, m.saldo, (select min(id) from usuario), m.quando
  from usada u join bobina b on b.codigo = u.codigo
 cross join lateral (values ('ENTRADA', u.peso, u.peso, current_date - u.dias - 25 + interval '12 hours'), ('CONSUMO', -u.peso / 2, u.peso - u.peso / 2, current_date - u.dias - 1 + interval '14 hours'),
                            ('CONSUMO', u.peso / 2 - u.peso, 0, current_date - u.dias + interval '13 hours')) as m (tipo, kg, saldo, quando) order by m.quando, b.id;

-- Bobinas no galpão. A mais antiga de cada papel já foi usada em parte; a última do papel branco está bloqueada.
insert into bobina (papel_id, codigo, lote_fornecedor, recebida_em, peso_kg, saldo_kg, endereco, bloqueado)
select p.id, 'B' || p.id || '-' || lpad(s.n::text, 3, '0'), 'EX-' || p.id || to_char(current_date - s.n * 9, 'MMDD'), current_date - case when p.codigo = 'FL 140/180' then 120 else 60 - s.n * 9 end, 1850, case when s.n = 1 then 740 else 1850 end,
       'P-' || lpad(((p.id * 4 + s.n) % 24 + 1)::text, 2, '0'), p.codigo = 'BR 140/220' and s.n = 3
  from novo_papel n join papel p on p.codigo = n.codigo cross join lateral generate_series(1, case p.codigo when 'KL 150/220' then 6 when 'FL 110/220' then 5 when 'KL 200/220' then 4 else 3 end) as s (n);
insert into movimento_bobina (bobina_id, tipo, kg, saldo_kg, usuario_id, ocorrido_em)
select b.id, m.tipo, m.kg, m.saldo, (select min(id) from usuario), m.quando
  from novo_papel n join papel p on p.codigo = n.codigo join bobina b on b.papel_id = p.id and b.saldo_kg > 0
 cross join lateral (values ('ENTRADA', b.peso_kg, b.peso_kg, b.recebida_em + interval '12 hours'), ('CONSUMO', b.saldo_kg - b.peso_kg, b.saldo_kg, now() - interval '1 day')) as m (tipo, kg, saldo, quando)
 where m.kg <> 0 order by m.quando, b.id;
insert into estoque_bloqueio (bobina_id, motivo, bloqueado_por) select b.id, 'Borda amassada no transporte', (select min(id) from usuario) from bobina b where b.bloqueado and not exists (select 1 from estoque_bloqueio x where x.bobina_id = b.id and x.liberado_em is null);
