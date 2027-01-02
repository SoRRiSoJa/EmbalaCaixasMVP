# Guia de uso

## Do pedido à entrega

1. **Pedidos > Novo pedido:** escolha o cliente, os fardos e, se precisar, o preço. O total aparece embaixo.
2. **Tem estoque:** use **Confirmar pedido**. Os fardos ficam reservados.
3. **Falta estoque:** use **Enviar para produção**. O que existe fica reservado, e o resto aparece em **Produção > Fila de produção**, com as máquinas por onde passa.
4. **Produção > Por máquina:** registre o início, as pausas e o fim de cada etapa.
5. **Estoque > Lotes:** registre o que a produção terminou. Os fardos vão para quem está na frente da fila, e o pedido completo é confirmado sozinho.
6. **Viagens > Planejar entregas:** marque os pedidos, o dia da saída e os veículos. O sistema divide tudo em viagens.
7. **Registrar saída**, na viagem: baixa o estoque.
8. **Registrar entrega**, em cada cliente. A última libera o veículo.

![Viagem com as entregas na ordem](imagens/viagem.png)

Pedido que vai sozinho não precisa de viagem: a carga dele já é calculada na confirmação. Confira em **Ver em 3D** e use **Expedir pedido**.

## Planejar entregas

O custo é o da saída, mais o dos quilômetros e o das horas de cada veículo. Pedido urgente é o último a ficar de fora quando falta veículo.

![Escolha de pedidos e veículos](imagens/planejar.png)

### Horário de recebimento

Em **Clientes**, informe a partir de que horas ele recebe, a última chegada aceita e os dias. Para quem fecha no almoço, use o segundo período. Sem nada preenchido, o cliente recebe a qualquer hora.

Ao planejar, escolha o **dia da saída** e a **primeira saída**. Cada veículo sai dessa hora em diante, até a última saída definida em **Ajustes**, no momento que evita espera na porta do cliente. A viagem e o relatório mostram a saída e a chegada a cada entrega.

- Vale a hora da **chegada**. A descarga pode terminar depois do fim.
- Quando a espera é inevitável, ela conta no tempo e no custo, e a tela mostra quanto.
- Depois de **Registrar saída**, as chegadas são recalculadas pela hora real. Se alguma cair fora do horário, a tela avisa.
- Se o horário do cliente mudar depois do plano, a viagem avisa: desfaça e planeje de novo.

Horário escrito só na observação não entra na conta. Passe-o para os campos do cliente.

### O quanto o plano é bom

Na viagem, a faixa de baixo do custo diz o quanto o plano é bom:

- **Menor custo comprovado:** não existe divisão mais barata para estes pedidos, com estas distâncias, custos e horários de recebimento.
- **Economia ainda possível de, no máximo, R$ X:** o plano pode ser o melhor, mas não deu para provar.
- **Sem prova:** com mais de 12 pedidos por vez. De 40 a 90 pedidos, desfazer e planejar de novo pode dar um plano um pouco diferente.

Pedido sem viagem vem com o motivo. **Sem localização:** informe o CEP do cliente. **Fora do horário de recebimento:** escolha outro dia ou outra primeira saída. **Não cabe inteiro em nenhum veículo:** use a carga própria do pedido, que aceita mais de um veículo.

Para mudar uma viagem planejada, use **Desfazer viagem** e planeje de novo.

## Máquinas e processo de fabricação

### Cadastrar as máquinas

Em **Produção > Máquinas**, use **Nova máquina** e escolha o tipo. Os campos mudam conforme a máquina.

- **Medidas:** largura é o que atravessa a máquina; comprimento, o que avança. Campo em branco não limita.
- **Velocidade:** use a média real, com as paradas. A do catálogo é o máximo em condição ideal.
- **Preparo:** minutos para trocar medida, clichê, faca e tinta. Ele decide muito em tiragem pequena.
- **O que ela faz:** marque o que o modelo também faz na mesma passada, como a impressora que entalha.
- **Ficha técnica** e **custo por hora** são para consulta. A escolha é pelo tempo.

A onduladeira é uma linha só. Cadastre-a primeiro e, se quiser, os conjuntos dela: porta-bobinas, cabeçotes, ponte, coladeira dupla, riscadeira, cortadeira e empilhador. A linha anda na velocidade do mais lento e para quando um deles está em manutenção. Sem onduladeira no cadastro, a primeira etapa aparece como **chapa comprada**.

![Máquinas cadastradas](imagens/maquinas.png)

### Dizer como o produto é feito

Em **Estoque > Produtos**, na parte **Fabricação**, informe as cores da impressão, o fechamento (cola, grampo ou nenhum) e se sai sobre paletes. No corte e vinco, informe também a chapa e quantas peças a faca tira de uma vez. Sem isso, o tamanho não é conferido e o tempo é aproximado. Depois de salvar, a página mostra um exemplo do processo.

### Ver e mudar o processo de um pedido

No pedido, **Processo de fabricação** mostra as etapas na ordem, com a máquina, a quantidade e o tempo de cada uma.

![Processo de fabricação de um pedido](imagens/processo.png)

- Em rascunho, é uma prévia com as máquinas de agora. Ao **Enviar para produção**, o processo fica gravado.
- Na fila, use **Trocar** para escolher outra máquina. O resto do caminho se ajusta a ela. Etapa que já começou não muda.
- **Refazer processo** esquece as trocas e escolhe de novo, com as máquinas disponíveis, o que ainda não começou.
- Etapa sem máquina mostra o motivo de cada uma não servir: tamanho, onda, cores ou manutenção.

**Produção > Por máquina** soma o que cada máquina tem para fazer, na ordem da fila. Quando uma entra em manutenção, os pedidos que dependem dela aparecem no alto.

O processo escolhe a máquina mais rápida para cada pedido, sem olhar a fila dela. Para dividir o trabalho entre as máquinas, use a **Sequência sugerida**.

### Pôr as máquinas em sequência

A **Fila de produção** decide quem recebe os fardos prontos. **Produção > Sequência sugerida** decide outra coisa: em que ordem cada máquina trabalha, para atrasar menos e trocar menos de papel, tinta, faca e medida.

![Ordem da fila e sequência sugerida](imagens/programacao.png)

1. Veja em **O que muda** se vale a pena: atrasos, preparo e horas de máquina, na ordem da fila e na sugerida.
2. Em **Quando cada pedido fica pronto**, confira quem sai mais tarde do que sairia.
3. Use **Adotar sequência**. **Por máquina** passa a mostrar o trabalho nessa ordem, já com as trocas de máquina sugeridas.
4. Adote de novo no começo do turno, ou quando entrar um pedido importante. Pedido novo fica no fim até lá; urgente, na frente.

Urgente passa na frente, mesmo com folga no prazo. Às vezes a sugestão gasta mais horas de máquina para entregar a tempo: quem decide é você. **Voltar à ordem da fila** desfaz a sequência, mas não as trocas de máquina.

Produto **fora da sequência** não pode ser feito agora: falta papel, ou a faca ou o clichê está em manutenção. A tela diz o motivo.

A sugestão é tão boa quanto o cadastro. O que mais ajuda:

| Onde | O que informar |
|---|---|
| **Máquinas** | Velocidade e preparo reais, o **preparo parcial** (quando o produto anterior usa o mesmo papel, tinta, faca ou medida) e a **lavagem** para ir de cor escura a clara |
| **Produtos** | Composição da chapa e tintas, na ordem em que imprimem |
| **Facas e clichês** | Os produtos de cada um e a situação |
| **Ajustes** | Começo, horas e dias de trabalho |
| **Por máquina** | Início e fim das etapas: com cinco medidas em 30 dias, o tempo real corrige o previsto |

### Prever papel e tinta

1. **Estoque > Papel > Composição das chapas** (administrador): informe os papéis, da capa de fora para a de dentro.
2. No produto, em **Papel e tinta**, escolha a composição e as tintas, com a parte da chapa que cada uma cobre.

O pedido mostra o que ainda vai usar, e **Produção > Papel e tinta da fila** soma todos. O estoque é repartido na ordem da fila: a falta aparece em quem está atrás. A **Reposição** já conta essa falta na quantidade a comprar.

![Papel e tinta da fila](imagens/materiais.png)

Em **Ajustes > Previsão de papel** ficam os metros de miolo por metro de chapa, que mudam com o cilindro da onduladeira, e a perda prevista. Compare a perda com a tela **Aparas** e acerte. A tinta só é prevista se o cadastro dela tiver o gasto por m²: peça ao fornecedor ou meça em uma tiragem.

### Facas e clichês

Em **Produção > Facas e clichês**, cada ferramenta tem lugar, situação e os produtos que usa. Cada chapa de uma etapa concluída conta uma **batida**. Passou do previsto, a tela avisa: confira a ferramenta e use **Registrar revisão**, que recomeça a contagem. Estragou? **Mandar para manutenção** tira da sequência os produtos que dependem dela.

Se um produto tem mais de uma faca, qualquer uma serve. Se tem mais de um clichê, todos são necessários.

### Aparas

Em **Produção > Aparas**, pese e diga de onde veio: refile, acerto de máquina, recorte da caixa, defeito ou fim de bobina. Quando a reciclagem buscar, use **Registrar retirada**.

![Aparas por origem](imagens/aparas.png)

O recorte das abas e da faca faz parte do desenho da caixa. O número a baixar é o outro, que a tela mostra separado. A porcentagem só é certa se o uso das bobinas for registrado.

### Registrar o início e o fim das etapas

Em **Produção > Por máquina**, ou no próprio pedido, use **Iniciar** quando a máquina começar o preparo e **Concluir** quando a última peça sair. A tela serve no celular, ao lado da máquina.

![Trabalho de cada máquina](imagens/por-maquina.png)

- A etapa só começa depois que a anterior começou, e só termina depois que ela terminou.
- Cada máquina faz um trabalho por vez. Se outro pedido ficou aberto nela, conclua-o antes.
- Registrou errado? Use **Desfazer início**, **Desfazer pausa** ou **Desfazer fim**.
- Concluir a última etapa não põe os fardos no estoque: **registre o lote**.
- Se o lote foi registrado e ainda faltam fardos, use **Produzir o que falta**, no pedido. O processo recomeça, e os registros anteriores ficam guardados.
- Com a produção começada, o pedido não volta a rascunho. Para cancelar, conclua ou desfaça antes a etapa em andamento.

#### Pausar

Parou a máquina no meio da etapa? Use **Pausar**, escolha o motivo e, na volta, **Retomar**. O tempo parado sai do tempo real.

| Motivo | A máquina |
|---|---|
| Refeição, fim do turno, falta de material, quebra, ajuste ou limpeza, falta de operador, outro motivo | Continua ocupada por este pedido |
| **Outro pedido na frente** | Fica livre para o pedido urgente. Este volta quando ela desocupar |

- Em **Outro motivo**, escreva qual foi.
- Retome antes de concluir. Esqueceu? Retome e peça ao administrador para corrigir a hora da volta.
- **Desfazer pausa** apaga a pausa, como se a máquina não tivesse parado. Desfazer o início apaga também as pausas e as correções de horário.
- A pausa por quebra não muda o cadastro. Se o conserto for demorar, ponha a máquina **em manutenção**, para os próximos processos desviarem dela.

#### Corrigir um horário

Só o **administrador**. Use **Corrigir horários**, ao lado da etapa, quando alguém registrou tarde ou esqueceu. Dá para mudar o início, o fim e cada pausa, mesmo depois que o pedido saiu da fábrica.

![Correção dos horários de uma etapa](imagens/horarios.png)

- Diga o motivo. A hora anterior, a nova, o motivo e quem corrigiu ficam guardados no fim da tela, e a etapa aparece como **Horário corrigido**.
- As horas seguem a ordem do que aconteceu: a pausa fica entre o início e o fim, e a etapa não passa na frente da anterior.
- Se a máquina estava com outro pedido naquela hora, a correção é recusada. Corrija antes o registro do outro.
- Para mudar várias etapas para mais cedo, comece pela primeira. Para mais tarde, comece pela última.
- Não dá para criar uma pausa que ninguém registrou. Com a etapa ainda aberta, pause, retome e depois corrija as duas horas.
- Depois de **Produzir o que falta**, só os horários da passada nova podem ser corrigidos.

A **Fila de produção** mostra quantas etapas cada pedido já concluiu e em que máquina está.

**Previsto e real**, no fim da tela **Por máquina**, compara os tempos dos últimos 30 dias. O real conta do início ao fim, sem as pausas registradas. Se a diferença se repete, acerte a velocidade ou o preparo no cadastro da máquina.

Logo abaixo, **O que mais parou as máquinas** soma as pausas por máquina e motivo, da maior para a menor.

## Controlar o estoque

### Lugar no galpão

Informe o endereço ao registrar o lote ou ao receber a bobina, do jeito que a fábrica já usa: `A-03`, `RUA B 2`. Para mudar, abra o lote ou a bobina. O pedido mostra onde está cada lote separado, e a busca de **Lotes** também procura pelo endereço.

### Papel

1. **Estoque > Papel > Novo papel** (administrador): um cadastro para cada combinação de tipo, gramatura e largura.
2. **Receber bobina:** pese e informe o código, o peso e o lote do fornecedor.
3. Use primeiro a bobina marcada com **Usar primeiro**: é a mais antiga daquele papel.
4. Quando a bobina sair da máquina, pese a sobra, abra a bobina e clique em **Registrar uso**. O sistema calcula o que foi gasto. Se acabou, informe zero.

Pese sempre a sobra antes de guardar: bobina devolvida sem pesar deixa o saldo de papel errado. Quem compra a chapa pronta não precisa desta parte.

### Tinta

Em **Estoque > Tintas**, registre a chegada pelo peso. Depois de usar, pese o que sobrou, sem a embalagem, e use **Registrar uso**. O **tom** vai de 1, a mais clara, a 9, a mais escura: é ele que diz quando a troca pede lavagem.

### Etiquetas

1. Uma vez só: em **Ajustes > Etiquetas** (administrador), informe o endereço do sistema na rede, como `http://192.168.0.10:5390`. Ele vai no QR Code. Se mudar, as etiquetas antigas só abrem pelo código de barras.
2. Abra o lote, a bobina, a tinta, a faca, o clichê ou o produto e clique em **Etiqueta**.
3. Escolha quantas e o papel: **rolo de 10 × 6 cm**, para impressora de etiquetas, ou **folha A4**, com dez por folha.
4. Na janela de impressão, use escala de 100% e sem margens extras.

![Etiquetas de um lote](imagens/etiquetas.png)

Para ler, aponte a câmera do celular para o QR Code: o cadastro abre. Com leitor de código de barras, abra **Estoque > Ler etiqueta** e passe o leitor. Etiqueta rasgada: digite o número escrito nela.

A etiqueta não traz o nome do cliente. É para uso da fábrica: não serve como etiqueta logística GS1.

### Material com problema

Abra o lote ou a bobina, escreva o motivo e clique em **Bloquear**. Qualquer pessoa pode bloquear; só o administrador libera, dizendo o que foi decidido.

- Os pedidos da fila de produção passam a usar outros lotes.
- Pedido já confirmado continua com os fardos, mas **não sai** enquanto o lote estiver bloqueado. A tela do lote mostra quais são.
- Se o lote não servir, cancele esses pedidos, faça outros e ajuste o saldo.

### O que repor

**Estoque > Reposição** mostra o que produzir e o que comprar: a falta da fila de produção mais o que falta para chegar ao mínimo.

![Produtos e papéis a repor](imagens/reposicao.png)

O mínimo e os dias para repor ficam no cadastro do produto e do papel. Marque **Mostrar também o que está em dia** para comparar com o valor sugerido. Ele usa as saídas dos últimos 90 dias e deixa uma folga para a variação. Não aparece quando houve menos de cinco dias com saída. Trate-o como ponto de partida: produto de época pede mais. Produto feito só sob encomenda fica com mínimo zero.

### O que gira e o que está parado

**Estoque > Giro e idade** separa os itens em três classes pelo peso que saiu: a A junta 80%, a B os 15% seguintes e a C o resto. Mostra também há quanto tempo o saldo está no galpão. **Parado** é o que tem mais de 90 dias e não teve saída nesse tempo.

### Contar

1. **Estoque > Contagem:** escolha lotes ou bobinas e quantos itens, e clique em **Montar lista**. Entra primeiro o que está mais atrasado. Para contar uma rua só, informe o começo do endereço.
2. Conte e anote, de uma vez ou aos poucos. Inclua os fardos já reservados, que ainda estão no galpão. Bobina se conta pesando.
3. O administrador confere as diferenças, marca o que deve ser acertado e clica em **Encerrar contagem**.

![Contagem com as diferenças para conferir](imagens/contagem.png)

Quem conta não vê o saldo do sistema na lista, para não ser influenciado. O que entrar ou sair depois da contagem não atrapalha: o sistema acerta só a diferença. A tela mostra quantos itens bateram nos últimos 90 dias.

Nos motivos e observações, não escreva nomes de pessoas.

## Preço

O preço de cada peça vem, nesta ordem, do que foi digitado no pedido, do cadastro do produto ou da tabela por m² em **Ajustes**. Fica gravado no pedido: mudar a tabela não altera pedido antigo.

A alíquota de IPI começa em zero. Informe a da sua fábrica depois de confirmar com a contabilidade.

## Cadastrar um produto

Escolha o tipo: maleta, corte e vinco ou chapa. Informe as medidas, o papelão e as peças por fardo, e use **Calcular medidas do fardo**. Para corte e vinco a conta é a da maleta, e a faca muda a medida: corrija.

A sugestão é só um começo. **Meça e pese um fardo amarrado de verdade** e corrija: poucos milímetros por fardo viram uma pilha que não cabe.

**Fardos em uma pilha, no máximo** é quantos fardos iguais podem ficar um sobre o outro sem amassar o de baixo. O sistema usa esse número também para fardos misturados, comparando o peso.

## Cadastrar um veículo

Fica em **Viagens > Veículos**.

Meça o baú **por dentro**, descontando reforços, ganchos e caixas de roda. Informe a porta só se ela for menor que o baú.

Os custos de saída, por km e por hora decidem qual veículo é usado. Se todos ficarem em zero, a escolha não terá critério de custo. Para caminhão contratado, a tabela de piso da ANTT ajuda: carga e descarga como custo de saída, deslocamento como custo por km. A tabela muda; consulte a vigente.

### Peso por eixo

Preencha os seis campos dos eixos para o sistema conferir cada trecho da viagem:

- **posição:** da parede da frente do baú até o eixo, em metros. Eixo antes do baú é negativo;
- **peso vazio:** pese o veículo com motorista e tanque cheio, um eixo por vez;
- **limite:** o menor entre o do fabricante, o dos pneus e o da lei.

Com dois eixos juntos, use o ponto do meio e a soma dos limites. Na carreta, o apoio dianteiro é o pino-rei.

## Quando a carga não agrada

Em **Recalcular com outras opções**, marque só os veículos que quer usar ou troque entre fardos soltos e paletes. **Combinações testadas** mostra por que as opções mais baratas não serviram.

![Combinações testadas e recálculo](imagens/recalculo.png)

Se aparecer **fardos de fora**, a lista diz o motivo:

- **sem espaço:** inclua outro veículo;
- **não cabe em nenhum veículo:** confira as medidas do fardo e das portas;
- **não cabe no palete:** use fardos soltos ou um palete maior, em Ajustes.

## Ver a carga em 3D

| Ação | Como |
|---|---|
| Girar | Arraste. No celular, um dedo |
| Aproximar | Roda do mouse. No celular, dois dedos |
| Mover | Botão direito. No celular, dois dedos |
| Abrir a carga | **Separar fardos** |
| Ver a ordem | **Ver o carregamento** ou **Carregar até o passo** |
| Uma parede só | Escolha na lista ao lado |
| Um cliente só, na viagem | Escolha em **Entregas** |
| Cor por cliente ou por caixa | **Cor por entrega** |
| Uma caixa só | Escolha em **Caixas** |
| Dados de um fardo | Clique nele |

![Fardos separados](imagens/carga-separada.png)

## Carregar com o relatório

**Parede** é uma fatia da carga, da cabine para a porta. Termine uma antes de começar a próxima.

1. Comece pela parede 1, encostada na cabine.
2. Siga os números do desenho, do menor para o maior. **Esquerda e direita são de quem está na porta, olhando para dentro.**
3. Marque cada linha depois de conferir caixa e lote.
4. Se sobrar espaço até a porta, trave a carga.
5. Se o papel pedir espaço livre junto da cabine, respeite: ele protege o eixo dianteiro.

Na viagem com vários clientes, a última entrega entra primeiro.

Na carga paletizada, monte cada palete fora do veículo e coloque-o no lugar mostrado na planta.

O número da carga muda a cada cálculo. Antes de começar, confira se o do papel é o da tela.

## Dados pessoais

Quando um cliente pedir para ver, corrigir ou apagar os dados dele:

1. Abra o cadastro em **Clientes** e clique em **Cópia ou eliminação dos dados pessoais**.
2. Para entregar a cópia, **imprima** ou **baixe o arquivo**.
3. Para apagar, use o botão no fim da página. Sem pedidos, o cadastro é excluído. Com pedidos, ele perde o nome e tudo o que identifica, e o histórico continua. **Não pode ser desfeito.**

Cliente com pedido em andamento não pode ser apagado: entregue ou cancele antes.

Em **Ajustes > Privacidade** ficam o contato que aparece no aviso, o prazo de guarda, os cadastros parados há mais tempo que isso e o que já foi atendido. Quando alguém sai da empresa, desative o usuário e depois clique em **Anonimizar usuário**.

![Dados pessoais de um cliente](imagens/dados.png)

Na observação, escreva só o que ajuda na venda e na entrega. O que a empresa precisa fazer está em [lgpd.md](lgpd.md).

## Trocar a senha

Clique no seu nome, no alto. No celular, no desenho da pessoa. A troca encerra as sessões abertas em outros aparelhos.

## Quem pode o quê

O **operador** cuida de pedidos, produção, processo de fabricação, viagens, cargas, clientes, entrada de lotes e de bobinas, uso do papel e da tinta, etiquetas, aparas, situação das facas e dos clichês, sequência das máquinas, bloqueio de material e contagem. O **administrador** também altera produtos, papéis, composições, tintas, facas, clichês, preços, máquinas, veículos, saldos, ajustes e usuários, libera material bloqueado, encerra contagens, corrige horários da produção e atende pedidos sobre dados pessoais.
