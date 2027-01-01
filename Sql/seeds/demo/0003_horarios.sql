-- Horários de recebimento fictícios, só para os clientes da demonstração que ainda não têm um.
update cliente c set recebe_de = h.de::time, recebe_ate = h.ate::time, recebe_de2 = h.de2::time, recebe_ate2 = h.ate2::time, recebe_dias = h.dias
  from (values ('Frigorífico Boa Serra S.A.', '07:00', '11:00', null, null, 126), ('Doces Araçá', '13:00', '17:00', null, null, 126), ('Papelaria Assis Centro', '08:00', '11:30', '13:30', '17:00', 126), ('Embutidos Ourinhos', '07:00', '12:00', null, null, 126)) as h (nome, de, ate, de2, ate2, dias)
 where c.nome = h.nome and c.recebe_de is null and c.recebe_dias = 127;
