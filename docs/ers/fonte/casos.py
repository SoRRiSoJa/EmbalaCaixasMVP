"""Casos de uso. Um caso novo entra no fim, para não mudar a numeração."""
UC=[]
def uc(nome,refs,desc,atores,pre,pos,fluxo,alt): UC.append(dict(id=f'UC{len(UC)+1:02d}',nome=nome,refs=refs,desc=desc,atores=atores,pre=pre,pos=pos,fluxo=fluxo,alt=alt))
T='Operador, Administrador'; A='Administrador'
uc('Entrar no sistema','RF_F1','A pessoa se identifica com usuário e senha, e o sistema libera as áreas do nível dela.',T,'Usuário ativo.','Sessão aberta.',
 ['O ator informa usuário e senha.','O sistema confere e abre a sessão.','O sistema mostra o painel.'],
 [('2.1','Usuário ou senha errados: exibe a mesma mensagem nos dois casos, sem dizer qual falhou.'),('2.2','Tentativas demais em um minuto: recusa até o minuto seguinte.')])
uc('Manter clientes','RF_B1, RF_B2, RF_F24','Cadastra e altera quem compra, com o endereço de entrega.',T,'Sessão aberta.','Cliente salvo, com a localização quando o CEP é encontrado.',
 ['O ator informa nome, contato e CEP.','O sistema busca o endereço e preenche os campos.','O ator confere, informa o número e, se houver, o horário de recebimento, e salva.','O sistema valida, guarda a localização e estima a distância até a fábrica.'],
 [('2.1','CEP não encontrado ou serviço fora do ar: avisa e deixa preencher à mão.'),('4.1','CPF ou CNPJ não confere: mostra o campo com erro e não salva.'),('4.2','Horário incompleto ou com o fim antes do começo: explica e não salva.')])
uc('Manter produtos','RF_B3, RF_F2, RF_F26','Cadastra maleta, corte e vinco ou chapa e o fardo em que o produto é empilhado e transportado.',A,'Sessão de administrador.','Caixa disponível para lotes e pedidos.',
 ['O ator informa código, tipo, medidas, papelão, peças por fardo, cores, fechamento e, se houver, o preço.','O ator pede o cálculo do fardo.','O sistema sugere comprimento, largura, altura e peso pela planificação da caixa.','O ator corrige com as medidas da trena, informa quantos fardos a pilha aguenta e salva.'],
 [('3.1','Medidas fora dos limites: explica qual e não sugere.'),('4.1','Código já usado por outra caixa: recusa.')])
uc('Manter veículos','RF_B4','Cadastra a frota, com as medidas internas da carroceria, a porta, a capacidade e os custos.',A,'Sessão de administrador.','Veículo considerado nos próximos cálculos.',
 ['O ator informa placa, tipo e medidas internas em metros.','O ator informa a capacidade e os custos de saída, por km e por hora.','O ator informa, se tiver, posição, tara e limite dos dois eixos.','O sistema valida, calcula o volume e salva.'],
 [('1.1','Placa já cadastrada: recusa.'),('3.1','Dados de eixo pela metade: recusa. Ou todos, ou nenhum.'),('4.1','Porta maior que o baú: aponta o campo e não salva.')])
uc('Registrar lote produzido','RF_F3','Dá entrada no estoque do que a produção terminou.',T,'Caixa cadastrada.','Saldo aumentado e movimento registrado.',
 ['O ator escolhe a caixa e informa número do lote, data e fardos.','O sistema grava o lote e o movimento de entrada.'],
 [('2.1','Já existe lote com esse número para a caixa: recusa.')])
uc('Ajustar saldo de um lote','RF_F4','Acerta o saldo depois de uma contagem.',A,'Lote registrado.','Saldo igual ao contado e movimento com o motivo.',
 ['O ator informa os fardos contados e o motivo.','O sistema troca o saldo e registra a diferença.'],
 [('2.1','Contagem menor que o reservado para pedidos: recusa e informa quantos estão reservados.')])
uc('Consultar estoque','RF_S1, RF_S2','Mostra saldo, reserva e o que está livre, por caixa e por lote, e o histórico.',T,'Sessão aberta.','–',
 ['O ator abre Estoque.','O sistema lista cada caixa com o saldo, o reservado, o livre e o lote mais antigo.','O ator abre os lotes de uma caixa ou os movimentos.'],
 [('2.1','Nenhuma caixa atende à busca: informa que nada foi encontrado.')])
uc('Montar pedido','RF_F5, RF_F17','Registra o que o cliente comprou, em fardos.',T,'Cliente e caixas cadastrados.','Pedido em rascunho.',
 ['O ator escolhe o cliente e, se houver, o prazo.','O ator informa os fardos de cada caixa.','O ator altera, se quiser, preço, desconto e frete, e marca se é urgente.','O sistema mostra na hora fardos, volume, peso e valor, e avisa quando passa do estoque livre.','O ator salva.'],
 [('4.1','Produto sem preço: o pedido é aceito, sem total.'),('5.1','Nenhum fardo informado: pede ao menos uma caixa.'),('5.2','O mesmo envio chega duas vezes: grava um pedido só.')])
uc('Confirmar pedido','RF_F6, RF_F7, RF_F9','Reserva os fardos e manda calcular a carga.',T,'Pedido em rascunho.','Estoque reservado e carga na fila de cálculo.',
 ['O ator confirma o pedido.','O sistema separa os fardos dos lotes mais antigos.','O sistema muda a situação e registra o aviso para calcular a carga.','O sistema calcula em segundo plano, e a página mostra o resultado.'],
 [('2.1','Estoque insuficiente: informa caixa por caixa quanto falta e não reserva nada. O ator pode enviar para produção.'),('4.1','Nenhum veículo disponível ou fardo que não cabe em nenhum: grava o aviso no pedido.')])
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
uc('Ajustar fábrica, preços e regras','RF_B5, RF_B7','Define a origem das viagens, a tabela de preço, a duração das viagens, o apoio mínimo e o palete.',A,'Sessão de administrador.','Valores usados nas próximas cargas.',
 ['O ator informa o nome e o CEP da fábrica.','O ator informa preço por m² de cada onda, IPI estimado, tempos de viagem, apoio mínimo e palete.','O sistema valida e salva.'],[('1.1','CEP sem localização: o frete conta só o custo de saída.')])
uc('Manter usuários','RF_B6','Cria acessos e define o nível de cada um.',A,'Sessão de administrador.','Acesso criado ou alterado.',
 ['O ator informa usuário, senha e nível.','O sistema valida e salva.'],[('2.1','Usuário já existe ou senha com menos de 8 caracteres: recusa.')])
uc('Consultar painel','RF_S3','Mostra o que precisa sair e como estão galpão e frota.',T,'Sessão aberta.','–',
 ['O ator abre o painel.','O sistema lista as cargas a expedir pela data de entrega e as que estão em viagem.','O sistema mostra fardos, veículos disponíveis e a ocupação média dos últimos 30 dias.'],[('2.1','Carga com problema: aparece marcada na lista.')])
uc('Enviar pedido para produção','RF_F19, RF_F20, RF_F26','Aceita um pedido que o estoque ainda não atende.',T,'Pedido em rascunho, com falta de estoque.','Pedido na fila, com o que havia já reservado.',
 ['O ator manda o pedido para a produção.','O sistema reserva o que existe, põe o resto na fila e grava o processo de fabricação.','O ator consulta a fila e vê o que produzir, por produto, e a ordem dos pedidos.','Quando um lote é registrado, o sistema entrega os fardos a quem está na frente.','O sistema confirma o pedido que ficou completo e manda calcular a carga.'],
 [('2.1','Um pedido urgente entra depois: o sistema refaz a divisão, e ele passa na frente.'),('3.1','O ator tira o pedido da fila: a reserva é desfeita, e ele volta a rascunho.')])
uc('Planejar viagens','RF_F16, RF_F18, RF_F21, RF_F24','Divide pedidos de vários clientes entre os veículos e define a ordem de entrega.',T,'Pedidos confirmados, clientes e fábrica com localização.','Viagens planejadas, cada uma com a sua carga.',
 ['O ator marca os pedidos, o dia e a primeira saída, os veículos e o modo de carga.','O sistema calcula distâncias e tempos.','O sistema procura a divisão mais barata em que toda carga cabe, na ordem de descarga, dentro do limite dos eixos e do horário de recebimento de cada cliente.','O sistema confere cada carga e grava as viagens.','O sistema mostra hora de saída, ordem, chegadas, percurso, custo por pedido e a prova ou a margem do custo.'],
 [('2.1','Mapa de ruas desligado ou incompleto: usa a estimativa e avisa.'),('3.1','Pedido que não cabe, fica longe demais, não recebe nesse dia ou hora, está sem localização ou sem veículo: fica fora, com o motivo.'),('4.1','Outra pessoa usou um dos veículos durante o cálculo: recusa e pede novo plano.')])
uc('Executar viagem','RF_F22','Registra a saída e cada entrega.',T,'Viagem planejada.','Pedidos entregues e veículo liberado.',
 ['O ator registra a saída.','O sistema baixa o estoque de todos os pedidos e põe o veículo em viagem.','O ator registra a entrega de cada pedido.','Na última, o sistema conclui a viagem e libera o veículo.'],
 [('2.1','A saída real leva a chegar fora do horário de um cliente: avisa na entrega dele.'),('1.1','O ator desfaz a viagem antes de sair: os pedidos continuam confirmados e podem entrar em outra.'),('1.2','Veículo indisponível: recusa.')])
uc('Manter máquinas','RF_B8','Cadastra as máquinas da fábrica, com o que cada uma faz e os seus limites.',A,'Sessão de administrador.','Máquina considerada nos próximos processos.',
 ['O ator escolhe o tipo da máquina.','O sistema mostra os campos daquele tipo.','O ator informa identificação, operações, medidas aceitas, velocidade, preparo e, se quiser, custo e ficha técnica.','O sistema valida e salva.'],
 [('1.1','Conjunto da onduladeira sem uma onduladeira cadastrada: pede para cadastrar a linha primeiro.'),('4.1','Código já usado, mínimo maior que o máximo ou impressora sem o número de cores: aponta o erro e não salva.')])
uc('Acompanhar o processo de fabricação','RF_F26, RF_F27, RF_S8','Mostra por quais máquinas um pedido passa e permite mudar a escolha.',T,'Pedido com produtos cadastrados.','Processo conferido ou alterado.',
 ['O ator abre o pedido.','O sistema mostra, para cada produto, as etapas na ordem, a máquina, a quantidade e o tempo.','O ator troca a máquina de uma etapa.','O sistema confere se ela serve, ajusta o resto do caminho e grava.','O ator consulta o trabalho somado de cada máquina.'],
 [('2.1','Nenhuma máquina serve para uma etapa: mostra o motivo de cada uma.'),('3.1','Pedido fora da fila de produção: o processo só pode ser consultado.'),('3.2','O ator manda refazer: as trocas são esquecidas, e o sistema escolhe de novo.')])
uc('Registrar etapas da produção','RF_F28, RF_F29, RF_F30, RF_S9, RF_S10','Anota quando cada máquina começou, parou e terminou, e compara o tempo previsto com o real.',T,'Pedido na fila de produção, com máquina em cada etapa.','Início ou fim gravado, com a hora e a pessoa.',
 ['O ator abre o trabalho por máquina ou o pedido.','O ator inicia a etapa.','O sistema grava a hora, os fardos e o tempo previsto, e marca a máquina como ocupada.','O ator conclui a etapa.','O sistema grava a hora, libera a máquina e atualiza o previsto e o real.'],
 [('2.1','Máquina com outro trabalho em andamento: recusa e diz qual é o pedido.'),('2.2','Etapa anterior ainda não começou: não oferece o início.'),('4.1','A máquina parou: o ator pausa com o motivo e retoma na volta. O tempo da pausa não conta.'),('4.2','Um pedido urgente precisa da máquina: o ator pausa com “outro pedido na frente”, e ela fica livre.'),('4.3','Registro errado: o ator desfaz o início, a pausa ou o fim.'),('5.1','Última etapa concluída: o sistema pede o registro do lote. Se ainda faltarem fardos, o ator manda produzir de novo.')])

uc('Corrigir horários de uma etapa','RF_F31','Acerta a hora de um início, de uma pausa ou de um fim registrado fora da hora.',A,'Sessão de administrador e etapa iniciada.','Hora corrigida, com a anterior guardada.',
 ['O ator abre a correção, a partir da etapa.','O sistema mostra as horas registradas e as correções que já houve.','O ator muda as horas e informa o motivo.','O sistema confere a ordem dos registros e o uso da máquina, grava e guarda as horas anteriores.'],
 [('4.1','Hora fora de ordem, no futuro ou em que a máquina estava com outro pedido: recusa e diz por quê.'),('4.2','Alguém registrou ou desfez algo enquanto a tela estava aberta: recusa e pede para abrir de novo.')])
uc('Atender pedido sobre dados pessoais','RF_F33, RF_F34','Entrega a cópia dos dados de um cliente ou os elimina, a pedido dele ou no fim do prazo de guarda.',A,'Sessão de administrador e identidade de quem pede confirmada.','Atendimento registrado.',
 ['O ator abre o cadastro do cliente e escolhe a cópia ou eliminação.','O sistema mostra cadastro, pedidos, origem e uso dos dados, e registra o atendimento.','O ator imprime ou baixa o arquivo e o entrega ao cliente.','Se o pedido é de eliminação, o ator confirma.','O sistema exclui o cadastro sem pedidos ou apaga o que identifica o cliente, e registra.'],
 [('4.1','Cliente com pedido em andamento: não oferece a eliminação e explica.'),('4.2','Pessoa que saiu da empresa: o ator desativa o usuário e troca o nome dele por um número.'),('1.1','Cadastro já anonimizado: não há o que copiar nem editar.')])
uc('Cuidar da privacidade','RF_B9, RF_S11, RF_S12','Mantém o aviso de privacidade e revê os cadastros antigos.',A,'Sessão de administrador.','Aviso atualizado.',
 ['O ator informa o contato, o encarregado, se houver, e o prazo de guarda.','O sistema atualiza o aviso, que qualquer pessoa pode abrir.','O sistema lista os clientes além do prazo e os atendimentos feitos.','O ator abre cada cadastro antigo e decide se elimina os dados.'],
 [('1.1','Sem contato ou com prazo fora de 1 a 240 meses: recusa.')])
uc('Controlar bobinas de papel','RF_B10, RF_F35, RF_F36','Cadastra os papéis e acompanha cada bobina, da chegada até acabar.',T,'Papel cadastrado pelo administrador.','Peso da bobina atualizado, com o movimento gravado.',
 ['O ator recebe a bobina: papel, código, peso da balança, lote do fornecedor e endereço.','O sistema grava a chegada e marca a bobina mais antiga de cada papel como a primeira a usar.','Quando a bobina sai da máquina, o ator pesa a sobra e informa o peso e, se quiser, o pedido.','O sistema calcula o que foi usado e mostra quantos metros restam.'],
 [('1.1','Código já usado: recusa.'),('3.1','Sobra igual ou maior que o saldo, ou bobina bloqueada: recusa e explica.'),('3.2','Peso errado no sistema: o administrador ajusta, com motivo.')])
uc('Bloquear e liberar material','RF_F37','Para um lote ou uma bobina com problema de qualidade até que se decida o que fazer.',T,'Lote ou bobina com saldo.','Material fora de reserva, expedição e uso, com o motivo registrado.',
 ['O ator abre o lote ou a bobina e informa o motivo do bloqueio.','O sistema deixa de contar o material como livre e refaz a divisão da fila de produção com os outros lotes.','O administrador informa o que foi decidido e libera.','O sistema devolve o material ao uso e guarda o histórico.'],
 [('2.1','Pedido confirmado com fardos do lote: mantém a reserva, mas não sai até a liberação. A tela do lote lista esses pedidos.'),('3.1','O lote não serve: o administrador cancela os pedidos presos e ajusta o saldo.')])
uc('Planejar a reposição','RF_B11, RF_S13, RF_S14','Mostra o que produzir e comprar, e o que está parado.',T,'Mínimos definidos pelo administrador.','–',
 ['O ator abre a reposição.','O sistema lista os produtos e os papéis abaixo do mínimo e o que a fila de produção espera, com a quantidade a repor.','O ator compara o mínimo com o sugerido pelas saídas.','O ator abre o giro e vê a classe de cada item, a última saída e a idade do saldo.'],
 [('3.1','Menos de cinco dias com saída em 90 dias: não há sugestão.')])
uc('Contar o estoque','RF_F38','Confere uma amostra do galpão sem parar a fábrica.',T,'Lotes ou bobinas com saldo.','Diferenças registradas e saldos acertados.',
 ['O ator escolhe lotes ou bobinas, a quantidade e, se quiser, o começo do endereço.','O sistema monta a lista com os itens mais atrasados para a sua classe, na ordem do endereço.','O ator conta e anota, de uma vez ou aos poucos.','O administrador confere as diferenças, marca o que deve ser acertado e encerra.','O sistema soma cada diferença ao saldo de agora e grava os ajustes.'],
 [('2.1','Nada com saldo naquele endereço, ou tudo já em outra contagem: explica.'),('5.1','O acerto deixaria o saldo abaixo do reservado ou negativo: recusa tudo e diz qual é o item.'),('4.1','O administrador cancela a contagem: nada muda.')])
