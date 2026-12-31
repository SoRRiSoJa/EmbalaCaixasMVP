"""Casos de uso. Um caso novo entra no fim, para não mudar a numeração."""
UC=[]
def uc(nome,refs,desc,atores,pre,pos,fluxo,alt): UC.append(dict(id=f'UC{len(UC)+1:02d}',nome=nome,refs=refs,desc=desc,atores=atores,pre=pre,pos=pos,fluxo=fluxo,alt=alt))
T='Operador, Administrador'; A='Administrador'
uc('Entrar no sistema','RF_F1','A pessoa se identifica com usuário e senha, e o sistema libera as áreas do nível dela.',T,'Usuário ativo.','Sessão aberta.',
 ['O ator informa usuário e senha.','O sistema confere e abre a sessão.','O sistema mostra o painel.'],
 [('2.1','Usuário ou senha errados: exibe a mesma mensagem nos dois casos, sem dizer qual falhou.'),('2.2','Tentativas demais em um minuto: recusa até o minuto seguinte.')])
uc('Manter clientes','RF_B1, RF_B2','Cadastra e altera quem compra, com o endereço de entrega.',T,'Sessão aberta.','Cliente salvo, com a localização quando o CEP é encontrado.',
 ['O ator informa nome, contato e CEP.','O sistema busca o endereço e preenche os campos.','O ator confere, informa o número e salva.','O sistema valida, guarda a localização e estima a distância até a fábrica.'],
 [('2.1','CEP não encontrado ou serviço fora do ar: avisa e deixa preencher à mão.'),('4.1','CPF ou CNPJ não confere: mostra o campo com erro e não salva.')])
uc('Manter modelos de caixa','RF_B3, RF_F2','Cadastra a caixa e o fardo em que ela é empilhada e transportada.',A,'Sessão de administrador.','Caixa disponível para lotes e pedidos.',
 ['O ator informa código, medidas internas, papelão e caixas por fardo.','O ator pede o cálculo do fardo.','O sistema sugere comprimento, largura, altura e peso pela planificação da caixa.','O ator corrige com as medidas da trena, informa quantos fardos a pilha aguenta e salva.'],
 [('3.1','Medidas fora dos limites: explica qual e não sugere.'),('4.1','Código já usado por outra caixa: recusa.')])
uc('Manter veículos','RF_B4','Cadastra a frota, com as medidas internas da carroceria, a porta, a capacidade e os custos.',A,'Sessão de administrador.','Veículo considerado nos próximos cálculos.',
 ['O ator informa placa, tipo e medidas internas em metros.','O ator informa a capacidade, o custo de saída e o custo por km.','O sistema valida, calcula o volume e salva.'],
 [('1.1','Placa já cadastrada: recusa.'),('3.1','Porta maior que o baú: aponta o campo e não salva.')])
uc('Registrar lote produzido','RF_F3','Dá entrada no estoque do que a produção terminou.',T,'Caixa cadastrada.','Saldo aumentado e movimento registrado.',
 ['O ator escolhe a caixa e informa número do lote, data e fardos.','O sistema grava o lote e o movimento de entrada.'],
 [('2.1','Já existe lote com esse número para a caixa: recusa.')])
uc('Ajustar saldo de um lote','RF_F4','Acerta o saldo depois de uma contagem.',A,'Lote registrado.','Saldo igual ao contado e movimento com o motivo.',
 ['O ator informa os fardos contados e o motivo.','O sistema troca o saldo e registra a diferença.'],
 [('2.1','Contagem menor que o reservado para pedidos: recusa e informa quantos estão reservados.')])
uc('Consultar estoque','RF_S1, RF_S2','Mostra saldo, reserva e o que está livre, por caixa e por lote, e o histórico.',T,'Sessão aberta.','–',
 ['O ator abre Estoque.','O sistema lista cada caixa com o saldo, o reservado, o livre e o lote mais antigo.','O ator abre os lotes de uma caixa ou os movimentos.'],
 [('2.1','Nenhuma caixa atende à busca: informa que nada foi encontrado.')])
uc('Montar pedido','RF_F5','Registra o que o cliente comprou, em fardos.',T,'Cliente e caixas cadastrados.','Pedido em rascunho.',
 ['O ator escolhe o cliente e, se houver, o prazo.','O ator informa os fardos de cada caixa.','O sistema mostra na hora o total de fardos, o volume e o peso, e avisa quando passa do estoque livre.','O ator salva.'],
 [('4.1','Nenhum fardo informado: pede ao menos uma caixa.'),('4.2','O mesmo envio chega duas vezes: grava um pedido só.')])
uc('Confirmar pedido','RF_F6, RF_F7, RF_F9','Reserva os fardos e manda calcular a carga.',T,'Pedido em rascunho.','Estoque reservado e carga na fila de cálculo.',
 ['O ator confirma o pedido.','O sistema separa os fardos dos lotes mais antigos.','O sistema muda a situação e registra o aviso para calcular a carga.','O sistema calcula em segundo plano, e a página mostra o resultado.'],
 [('2.1','Estoque insuficiente: informa caixa por caixa quanto falta e não reserva nada.'),('4.1','Nenhum veículo disponível ou fardo que não cabe em nenhum: grava o aviso no pedido.')])
uc('Calcular carga com outras opções','RF_F8, RF_F9, RF_F10, RF_F11','Refaz a carga escolhendo o modo e os veículos.',T,'Pedido confirmado.','Carga nova no lugar da anterior.',
 ['O ator escolhe fardos soltos ou sobre paletes.','O ator marca os veículos que podem ser usados.','O sistema procura a combinação mais barata que leva tudo e arruma os fardos.','O sistema confere a arrumação por um caminho independente e grava.','O sistema mostra veículos, ocupação, custo e as combinações testadas.'],
 [('3.1','Nenhuma combinação leva tudo: mostra a que leva mais e o que ficou de fora, com o motivo.'),('4.1','A conferência encontra um problema: não grava a carga.')])
uc('Ver carga em 3D','RF_S4','Mostra o veículo carregado para girar, separar os fardos e acompanhar a ordem.',T,'Carga calculada.','–',
 ['O ator abre a visão 3D.','O sistema desenha o baú e os fardos no lugar calculado.','O ator gira, aproxima, separa os fardos ou escolhe uma parede.','O ator clica em um fardo e vê caixa, lote, passo e posição.','O ator acompanha o carregamento passo a passo.'],
 [('2.1','O navegador não abre gráficos 3D: avisa e indica o relatório, que tem os mesmos dados.')])
uc('Imprimir relatório de carregamento','RF_S5','Gera o papel que o ajudante leva para a doca.',T,'Carga calculada.','–',
 ['O ator abre o relatório.','O sistema mostra, para cada veículo, o resumo, a carga pronta, as instruções e uma seção por parede ou palete.','O ator imprime ou salva em PDF.'],
 [('2.1','Carga incompleta: o relatório abre com um aviso para não liberar o veículo.')])
uc('Expedir pedido','RF_F12','Registra a saída dos veículos.',T,'Pedido confirmado, com carga completa.','Estoque baixado e veículos em viagem.',
 ['O ator manda expedir e confirma.','O sistema confere se a carga leva tudo e se os veículos estão disponíveis.','O sistema baixa os lotes, registra os movimentos e muda a situação dos veículos.'],
 [('2.1','Carga ausente ou incompleta: recusa e explica.'),('2.2','Um dos veículos saiu com outro pedido: recusa e pede novo cálculo.')])
uc('Registrar entrega','RF_F13','Encerra o pedido e libera os veículos.',T,'Pedido expedido.','Pedido entregue e veículos disponíveis.',
 ['O ator registra a entrega.','O sistema encerra o pedido e devolve os veículos à frota.'],[('1.1','Pedido em outra situação: recusa.')])
uc('Cancelar pedido','RF_F14','Desiste de um pedido que ainda não saiu.',T,'Pedido em rascunho ou confirmado.','Reserva desfeita.',
 ['O ator manda cancelar e confirma.','O sistema devolve os fardos reservados e muda a situação.'],[('1.1','Pedido já expedido: recusa.')])
uc('Ajustar fábrica e regras da carga','RF_B5','Define a origem das viagens, o apoio mínimo e o palete.',A,'Sessão de administrador.','Valores usados nas próximas cargas.',
 ['O ator informa o nome e o CEP da fábrica.','O ator informa o apoio mínimo e as medidas do palete.','O sistema valida e salva.'],[('1.1','CEP sem localização: o frete conta só o custo de saída.')])
uc('Manter usuários','RF_B6','Cria acessos e define o nível de cada um.',A,'Sessão de administrador.','Acesso criado ou alterado.',
 ['O ator informa usuário, senha e nível.','O sistema valida e salva.'],[('2.1','Usuário já existe ou senha com menos de 8 caracteres: recusa.')])
uc('Consultar painel','RF_S3','Mostra o que precisa sair e como estão galpão e frota.',T,'Sessão aberta.','–',
 ['O ator abre o painel.','O sistema lista as cargas a expedir pela data de entrega e as que estão em viagem.','O sistema mostra fardos, veículos disponíveis e a ocupação média dos últimos 30 dias.'],[('2.1','Carga com problema: aparece marcada na lista.')])
