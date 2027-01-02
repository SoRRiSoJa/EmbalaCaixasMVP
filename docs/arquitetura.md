# Arquitetura

```
Navegador ── HTTP ──> Web (Razor Pages) ── Refit ──> API ── Dapper ──> PostgreSQL
                                                      ├── Refit ──> serviço de CEP
                                                      └── Refit ──> OSRM, opcional, na própria fábrica
```

| Projeto | Responsabilidade |
|---|---|
| `Domain` | Entidades, estados, cálculo do fardo, do frete e do processo de fabricação. Sem dependências |
| `Arrumacao` | Escolha de veículos e posição dos fardos. Sem dependências |
| `Roteirizacao` | Divisão dos pedidos entre os veículos e ordem de entrega. Sem dependências |
| `Application` | Casos de uso em fatias: comando ou consulta, validação e handler |
| `Infrastructure` | Dapper, transação, migrations, CEP, outbox e inbox, acesso |
| `API` | Controllers, middleware e Swagger |
| `Web` | Telas, visão 3D (three.js) e relatório (SVG feito no servidor) |
| `Tests` | xUnit, Bogus e Testcontainers |

## Decisões

- **Resultado em vez de exceção** para recusas de negócio. A API as devolve como `ProblemDetails`.
- **Transação por comando.** `TransacaoBehavior` confirma se o handler der certo e desfaz se não der.
- **Outbox e inbox no PostgreSQL**, sem servidor de mensagens. Confirmar o pedido grava `PedidoConfirmado` na mesma transação. O consumidor calcula a carga e registra a mensagem no inbox, para não repetir. Falha técnica é tentada de novo com espera crescente; falha de negócio vira aviso no pedido.
- **Idempotência** ao criar pedido, por chave enviada pela tela.
- **Migrations em SQL**, aplicadas na subida, com o hash conferido.
- **MediatR 12.5.0**, a última versão com licença Apache 2.0.
- **Dinheiro em decimal; medidas em milímetros e gramas inteiros.**

## Como a carga é arrumada

Eixos: X da frente da carroceria para a porta, Y do piso para o teto, Z da esquerda para a direita de quem olha da porta para dentro.

1. **Camadas (EB-AFIT).** Para cada orientação da carroceria, testa espessuras de camada tiradas das medidas dos fardos. A camada é preenchida pelo ponto mais recuado da borda; o que sobra na frente recebe uma camada menor.
2. **Assentamento.** O EB-AFIT original não olha para apoio nem para peso. Aqui, cada fardo desce até encostar e só fica se tiver apoio, se a pilha aguentar e se o peso couber.
3. **Complemento.** O que não ficou é testado nos vãos, com as mesmas regras.
4. **Frota.** As combinações saem de uma fila em ordem de custo. As que não têm volume ou capacidade são descartadas sem cálculo. Vence a primeira que leva tudo; se nenhuma levar, volta a melhor parcial, com o motivo de cada sobra.
5. **Sequência.** Divide a carga em paredes e ordena: o fundo antes da porta, o de baixo antes do de cima, e uma caixa por vez quando dá.
6. **Conferência.** `Verificador` refaz as contas de colisão, limites, apoio, empilhamento, peso e quantidade sem usar nada das etapas anteriores. Carga reprovada não é gravada.

Na carga paletizada, os passos 1 a 3 montam os paletes e depois arrumam os paletes no piso.

### Núcleos do processador

As seis orientações do EB-AFIT e as cinco montagens finais são independentes e rodam em paralelo. `Opcoes.LimiteNucleos` diz quantos núcleos um cálculo pode usar. Sem valor definido, vale **4**, o recomendado: acima disso quase não há ganho; `1` desliga o paralelismo, e o número nunca passa dos núcleos da máquina. No sistema, o valor vem de `ARRUMACAO_NUCLEOS`, no `.env`. A carga encontrada é a mesma com qualquer valor, desde que o tempo limite não interrompa a busca.

Mediana de 25 cálculos, com o programa já aquecido, em um Ryzen 9 5900X:

| Carga solta | 1 núcleo | 2 núcleos | 4 núcleos |
|---|---|---|---|
| 790 fardos, 5 tipos | 35 ms | 21 ms | 14 ms |
| 1.830 fardos, 5 tipos | 114 ms | 70 ms | 46 ms |
| 30 tipos | 376 ms | 207 ms | 126 ms |

As combinações de veículos são montadas uma a partir da outra, com volume, piso e peso já somados. Com 40 veículos todos diferentes, a escolha caiu de 2,1 s para 0,4 s, com o mesmo resultado.

O primeiro cálculo depois de ligar o sistema demora mais. O limite padrão é de 10 s; ao esgotar, fica a melhor carga encontrada.

### Insistência

Quando uma combinação mais barata não foi descartada com certeza, o cálculo volta a ela por até 3 s (`ARRUMACAO_INSISTENCIA`), com outras arrumações: camadas que não foram finalistas e pilhas encaixadas no piso (MaxRects) em ordens sorteadas com semente fixa. Em 100 cargas sorteadas com a frota de demonstração, 14 ficaram mais baratas, e o custo somado caiu 2,1%. Como esta etapa é limitada por tempo, uma máquina mais lenta pode achar menos.

### Peso por eixo

O peso em cada eixo sai do equilíbrio de momentos entre os dois apoios, somado à tara. É conferido a cada fardo colocado. Como a última entrega entra primeiro, os pesos durante o carregamento são os mesmos da viagem ao contrário: respeitar o limite aqui vale para todos os trechos. Se o eixo dianteiro limita, a carga recua da cabine, e o papel avisa para travar.

Os limites são os do cadastro. Referência para o preenchimento, na [Resolução CONTRAN 882/2021](https://www.normasbrasil.com.br/norma/resolucao-882-2021_425133.html), alterada depois:

| Eixo | Limite |
|---|---|
| Simples, 2 pneus | 6 t |
| Simples, 4 pneus | 10 t |
| Duplo em tandem | 17 t |
| Triplo em tandem | 25,5 t |

Vale o menor entre a lei, o fabricante e os pneus. A tolerância da balança não pode ser usada para carregar mais.

## Como o processo de fabricação é escolhido

O produto define as operações, sempre nesta ordem: fabricar a chapa, imprimir, entalhar ou cortar com faca, colar ou grampear, amarrar e paletizar. Cada máquina faz uma ou mais operações seguidas: a FFG imprime, entalha e cola em uma passada.

1. **Conferência.** Para cada máquina e cada grupo de operações seguidas, `Processo.Avaliar` confere situação, onda, cores e tamanho. Se não serve, devolve o motivo.
2. **Tempo.** Preparo mais quantidade dividida pela velocidade. A onduladeira conta metros de linha: quantas chapas cabem lado a lado na largura, e o avanço de cada fileira.
3. **Caminho.** Como a ordem é fixa, a programação dinâmica testa todos os caminhos e fica com o de menor tempo. No empate, o de menos passadas.

- **Conjuntos da onduladeira** não são etapas. Limitam a linha: vale o mais lento, o mais estreito, e um parado para todos.
- **Maleta** entra com as ondas no sentido do avanço e não gira. Chapa e corte e vinco podem girar.
- **Peça depois da faca** já não tem o tamanho da chapa quando sai mais de uma por vez; aí o tamanho não é conferido na coladeira.
- **Troca à mão** fixa a máquina de uma operação, e o resto é calculado em volta dela.

O processo é gravado em `pedido_etapa` quando o pedido entra na fila. Até a etapa começar, os tempos são recalculados na consulta, com o que ainda falta produzir.

### Registro das etapas

O início copia para a etapa os fardos e o tempo previsto naquela hora: mudar o cadastro depois não altera a comparação com o real. As etapas que já começaram formam um prefixo fixo, e trocar ou refazer só recalcula as operações seguintes.

Cada máquina faz um trabalho por vez. O comando trava a linha da máquina para responder com clareza, e um índice único parcial garante a regra no banco. A tela envia a máquina que mostrava; se o processo mudou, o registro é recusado.

As pausas ficam em `etapa_pausa`, no máximo uma aberta por etapa. O tempo real é o de relógio menos a soma delas. A pausa por `OUTRO_PEDIDO` marca `maquina_livre`, e o índice único deixa de contar aquela etapa: outro pedido pode começar, e a volta espera a máquina desocupar. Essa pausa não entra na soma de paradas, porque a máquina segue trabalhando.

A correção de horário (`CorrigirHorarios`, só para o administrador) troca as horas de uma etapa e das suas pausas, sem criar nem apagar registro. Confere a ordem dentro da etapa, as etapas vizinhas e a ocupação da máquina por outros pedidos. Cada hora trocada vira uma linha em `etapa_correcao`, com a anterior, a nova, o motivo e quem mudou. A tela trabalha em minutos: a hora que continua no mesmo minuto fica intacta. Uma etapa reaberta já pode cruzar com outra na mesma máquina; por isso só se recusa a correção que aumenta o cruzamento.

Quando todas as etapas terminam e ainda faltam fardos, uma passada nova (`rodada`) recomeça o processo sem apagar a anterior.

A escolha olha um pedido por vez. Quem olha a fila inteira é a sequência, a seguir.

## Como a sequência das máquinas é sugerida

O problema é o de oficina flexível com preparo que depende do produto anterior, também NP-difícil. `Programador` simula a fábrica, sem depender de banco nem de relógio:

1. **O que pode entrar.** Produto sem papel, com faca ou clichê em manutenção ou sem máquina fica fora, com o motivo. O que já começou ocupa a máquina pelo tempo que falta.
2. **Simulação.** Quando uma máquina fica livre, escolhe entre as etapas que já podem começar nela pela regra ATCS: `ln(peso ÷ produção) − folga ÷ (k₁ × produção média) − preparo ÷ (k₂ × preparo médio)`.
3. **Pesos.** São 32 combinações de k₁, k₂ e de urgente à frente ou não, mais a ordem da fila.
4. **Troca de máquina.** Com a melhor combinação, experimenta outro caminho para um produto por vez, enquanto melhorar. O limite é de 500 simulações: uma contagem, e não um tempo, para o resultado não depender do computador.
5. **Comparação**, nesta ordem: término dos urgentes, soma dos atrasos, horas de máquina, término de todos.

- **Preparo** (`Programador.Preparar`): nenhum para o mesmo produto; parcial quando tudo o que a etapa usa já está montado; completo no resto. Tinta mais clara no lugar de uma mais escura soma a lavagem. Dado que falta conta como diferente, e a tela lista o que falta.
- **Tempo** em minutos de trabalho; `Expediente` converte para o relógio, pulando noites e folgas. O real dividido pelo previsto dos últimos 30 dias corrige cada máquina, de 0,5 a 3 vezes, com cinco etapas ou mais.
- **Adotar** recalcula sob a trava da fila e grava `pedido_etapa.sequencia`. Só ordena o trabalho das máquinas: a divisão dos fardos continua na ordem da fila.

Em 180 filas sorteadas, com máquinas como as da demonstração, médias da ordem da fila para a sugerida:

| Pedidos | Prazos | Atrasados | Soma dos atrasos | Preparo |
|---|---|---|---|---|
| 10 | apertados | 6,1 → 4,3 | 11,0 h → 6,6 h | −15% |
| 10 | folgados | 1,5 → 1,3 | 2,0 h → 1,9 h | −24% |
| 20 | apertados | 9,6 → 6,0 | 20,1 h → 11,0 h | −10% |
| 20 | folgados | 1,8 → 1,7 | 3,7 h → 2,6 h | −20% |
| 40 | apertados | 19,3 → 8,4 | 53,0 h → 20,8 h | −12% |
| 40 | folgados | 2,7 → 2,3 | 7,0 h → 5,8 h | −17% |

Melhorou em 177 e ficou igual em 3; o cálculo levou até 0,2 s. É simulação com o próprio modelo, e não medida de uma fábrica.

**Fora do modelo:** operadores, começar uma etapa antes de a anterior terminar, e juntar pedidos diferentes lado a lado na onduladeira.

## Papel e tinta previstos

`Composicao.Prever` usa a mesma conta da onduladeira no processo (`Processo.NaLinha`): metros de linha × largura da bobina × gramatura de cada papel, com o miolo multiplicado pelo fator da onda. Assim o refile já entra, e a perda dos Ajustes cobre só acerto, defeito e refugo. A tinta é área × cobertura × gasto por m² do cadastro; sem o gasto, não há previsão, porque o valor muda com o cilindro anilox e a tinta.

`MateriaisServico` reparte o livre pela ordem da fila. Conta só o que falta produzir, e uma etapa concluída já não pede material.

## Etiquetas

O código é uma letra e o número do cadastro (`L12`, `B7`). O QR Code leva o endereço `/e/L12`, que a câmera do celular abre sozinha. `Codigos` desenha os dois em SVG no servidor, sem biblioteca: Code 128 e QR Code com correção M, nas versões 1 a 6. Nos testes, quem lê é o ZXing.Net (Apache 2.0), que não vai para o sistema.

## Como as viagens são planejadas

O problema é o de rotas com carga em três dimensões e frota variada (3L-CVRP). Rota e carga são decididas juntas: a mais curta não serve se o fardo do primeiro cliente fica atrás do segundo.

1. **Distâncias.** Uma tabela de todos os pontos para todos, do OSRM ou estimada.
2. **Menor caminho de cada conjunto de pedidos**, em cada tipo de veículo, por programação dinâmica (Held-Karp).
3. **Divisão dos pedidos entre os veículos**, também por programação dinâmica, sem deixar combinação de fora.
4. **Carga.** Só os conjuntos escolhidos são arrumados em 3D. Se um não couber naquela ordem, o **A\*** dá a próxima ordem de visita mais barata, e a divisão é refeita. O custo só sobe, então a primeira divisão em que tudo cabe é a melhor entre as testadas.
5. **Insistência.** Sobrando tempo, as cargas recusadas que dariam um plano mais barato ganham mais tentativas.
6. **Prova.** O limite, que é a divisão do passo 3, antes de testar cargas, usa só limites certos: volume aproveitável, piso exigido pelas pilhas, peso, duração e horário de recebimento. Nenhum plano custa menos que ela. Se o custo final for igual, é o menor.

Acima de 12 pedidos, o plano começa por vizinhança, e grupos de viagens próximas são refeitos com o mesmo método até nenhum melhorar.

### Recozimento, de 40 a 90 pedidos

Os grupos só mexem em viagens vizinhas. De 40 a 90 pedidos, antes deles, o recozimento simulado (`Recozimento`) usa até 70% do tempo para procurar planos mexendo em todas as viagens:

- **Movimento.** Tira até dez pedidos vizinhos das suas viagens e põe cada um onde sai mais barato. No começo, aceita planos até um pouco piores, para não ficar preso no primeiro que achou.
- **Carga.** Testar cargas é o que mais demora. Por isso a carga só é testada se o plano já seria aceito, e um previsor, que aprende com as respostas, evita propor viagens que não devem caber. Nenhuma viagem entra no plano sem a carga conferida.
- **Núcleos.** Uma busca por núcleo; de tempos em tempos, metade delas volta ao melhor plano. A busca é sorteada e para pelo relógio: planejar de novo os mesmos pedidos pode dar outro plano.

Custo em relação ao método sem recozimento, com os mesmos 12 s de busca e 5 núcleos:

| Pedidos | Roteirizador, 8 sorteios | Sistema completo, 6 sorteios |
|---|---|---|
| 40 | −3,5% | |
| 45 | | −2,4% |
| 60 | −3,2% | −3,9% |
| 90 | −6,0% | −4,6% |

O ganho varia de um conjunto para outro: no sistema completo, de 11,2% menor a 2,3% maior, e menor em 16 dos 18. Com 20 e 30 pedidos não houve diferença. Com 120, um dos sorteios deixou pedidos de fora, e por isso há um máximo.

### Desempenho e paralelismo

- **Divisão incremental.** A cada carga recusada, só se refaz a parte da tabela que dependia daquele conjunto. O que era recalculado por inteiro levava 8,1 s de um plano grande; passou a 0,7 s.
- **Núcleos.** Acima de 12 pedidos, os grupos são resolvidos em paralelo. Até 12, as próximas cargas prováveis são adiantadas nos núcleos ociosos. O total respeita `ARRUMACAO_NUCLEOS`.
- **Carga que só interessa inteira** para de ser calculada assim que um fardo fica de fora.

Em 24 problemas sorteados, de 20 a 60 pedidos, com os mesmos 12 s de busca, são testadas de 1,7 a 3,8 vezes mais cargas. Os pedidos que ficavam de fora por falta de tempo caíram de 344 para nenhum. Nos problemas em que o método anterior já atendia todos, o custo ficou quase igual, entre 0,8% menor e 1,3% maior na média de cada tamanho: o ganho é atender tudo, não pagar menos. De 4 para 12 núcleos quase não há ganho.

### Horário de recebimento

Cada cliente vira uma lista de períodos, em segundos desde a primeira saída possível. Quem chega antes espera, e a espera custa como hora de viagem.

- **Hora de saída.** Não é fixa: cada caminho guarda os intervalos de saída possíveis e quanto cada um demora. De várias saídas que terminam juntas, fica a mais tardia, que espera menos. Entre as de mesmo custo, a viagem usa a mais cedo, para sobrar folga na estrada.
- **Limite.** A programação dinâmica ignora a espera e, por isso, nunca passa do custo verdadeiro. Outra, de trás para a frente, dá a última hora em que ainda se alcança quem falta e corta cedo o que não tem saída.
- **Ordem.** O A\* soma a espera já inevitável. Ela só cresce ao longo do caminho, então as ordens continuam saindo da mais barata para a mais cara.

Se o A\* passar de 60 mil passos em um conjunto, usa o melhor caminho aproximado, e o limite continua valendo. O resultado foi comparado com a busca por todas as combinações e horas de saída em 60 problemas sorteados.

### Onde o A\* entra

O A\* é ótimo para achar **um** caminho. Dividir pedidos entre veículos não é um caminho, e aplicado sozinho ele teria de guardar combinações demais. Aqui ele enumera as ordens de visita, da mais barata para a mais cara, com a estimativa do passo 2, que sem horários de recebimento é exata. Entre um endereço e outro, quem calcula é o OSRM, que prepara o mapa antes e responde a tabela inteira de uma vez.

| Alternativa | Por que não |
|---|---|
| A\* rua a rua | Um cálculo por par de pontos; o OSRM já faz isso com o mapa preparado |
| Busca genética | Nos protótipos com 45 e 60 pedidos, ficou atrás do recozimento na maioria das comparações: combina planos inteiros, e cada um pede muitas cargas novas em 3D |
| [Branch-and-cut exato](https://arxiv.org/abs/2402.14868) | Prova o ótimo, mas exige um resolvedor de programação inteira |

## Estoque

- **`bloqueado` fica na linha do lote e da bobina**, e não só no histórico. Quem reserva trava o lote e lê a linha atual; uma consulta a outra tabela poderia ver o estado anterior ao da trava.
- **Bloqueio e fila.** O lote bloqueado entra na divisão da fila com zero livre: devolve o que tinha reservado e não recebe de novo. Pedido confirmado mantém a reserva, e a baixa recusa a saída. Trocar o lote sozinho mudaria a carga já calculada.
- **Bobina por peso.** O comando recebe a sobra, e não o consumo. Assim, um reenvio é recusado em vez de descontar duas vezes.
- **Mínimo sugerido:** `média × prazo + 1,645 × desvio × √prazo`, com as saídas por dia dos últimos 90 dias, contando os dias sem saída. O fator cobre 95% dos prazos se a saída diária seguir a curva normal, o que é aproximação para venda irregular. Por isso, a tela sugere e não altera.
- **Curva ABC por peso**, e não por valor: nem todo produto tem preço, e o papel é a maior parte do custo.
- **Contagem.** Cada item guarda o saldo do sistema na hora em que foi contado. O acerto soma a diferença ao saldo atual, sob a mesma trava da fila, e passa pelas regras do ajuste: o saldo não fica abaixo do reservado.

## Banco de dados

As listas escolhem primeiro a página e só depois calculam os detalhes das suas linhas. Medido com 60 mil pedidos, 1,5 mil clientes e 30 mil lotes, com as respostas idênticas às de antes:

| Consulta | Antes | Depois |
|---|---|---|
| Pedidos, primeira página | 3,8 s | 0,04 s |
| Pedidos, página 500 | 3,9 s | 0,1 s |
| Viagens | 0,25 s | 0,01 s |

As demais consultas já respondiam em até 0,07 s. Entregar um lote esperado por 300 pedidos leva 0,2 s.

## Privacidade

- **Dados pessoais ficam em `cliente`**, na observação do pedido e em `usuario`. As outras tabelas guardam só o número. Assim, eliminar é alterar poucas linhas, e um teste procura o que poderia ter sobrado.
- **Eliminar** exclui o cliente sem pedidos. Com pedidos, apaga o que identifica e mantém o histórico. Cliente com pedido em andamento é recusado, com a linha travada.
- **`privacidade_registro`** guarda o que foi feito, quando, por quem e o número do cadastro, nunca o nome.
- **Sessão.** O token é recusado se foi emitido antes da última troca de senha (`senha_em`).
- **HTTPS opcional**, por um proxy Caddy no perfil `https` do Compose. Com ele, o cookie só viaja cifrado.

O que a lei pede e como o sistema atende está em [lgpd.md](lgpd.md).

## Testes

`dotnet test` cobre o módulo de arrumação com cargas sorteadas, o roteirizador contra a busca por todas as combinações em problemas pequenos, as regras do domínio, o processo de fabricação contra a busca por todos os caminhos em 200 fábricas sorteadas, o caminho do lote à entrega com banco real, a sequência das máquinas em filas sorteadas, a disputa pelo mesmo estoque, o contrato entre Web e API e a abertura de todas as telas. Nenhum teste chama serviço externo.
