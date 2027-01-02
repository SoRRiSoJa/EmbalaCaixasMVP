# EmbalaCaixasMVP

Do pedido à entrega em uma fábrica de chapas e caixas de papelão. O que falta no estoque entra na fila de produção. O que está pronto é dividido entre os veículos, com **a ordem de entrega que custa menos** e **o lugar de cada fardo**, em 3D e em um relatório para quem carrega.

![Carga em 3D, com os fardos coloridos por tipo de caixa](docs/imagens/carga.png)

| Fardos separados | Carregamento passo a passo |
|---|---|
| ![Carga com os fardos afastados](docs/imagens/carga-separada.png) | ![Carga até o passo 130](docs/imagens/carga-passo.png) |

[Instalar](#instalar) · [Guia de uso](docs/guia-de-uso.md) · [Arquitetura](docs/arquitetura.md) · [Privacidade e LGPD](docs/lgpd.md) · [ERS em PDF](docs/ers/ERS-EmbalaCaixasMVP-1.10.pdf)

## O que faz

![Viagem com duas entregas: ordem, rota, custo por pedido e margem do plano](docs/imagens/viagem.png)

- **Planeja as viagens.** Junta pedidos de vários clientes, escolhe os veículos e a ordem de entrega pelo menor custo de saída, quilômetro e hora. Só aceita a rota se a carga couber em 3D, com o fardo de cada cliente livre para descer na vez dele.
- **Chega quando o cliente recebe.** Cada cliente tem até dois períodos por dia e os dias da semana. O plano define a hora de saída de cada veículo e mostra a de chegada.
- **Diz o quanto o plano é bom.** Mostra se o custo é comprovadamente o menor ou quanto ainda se poderia economizar, no máximo.
- **Confere o peso por eixo** na saída e depois de cada entrega.
- **Organiza a produção.** Pedido sem estoque entra na fila; quando o lote é registrado, os fardos vão para quem está na frente.
- **Define o processo de fabricação.** Com as máquinas cadastradas, mostra por quais delas cada pedido passa, em que ordem e em quanto tempo. Se uma não serve, diz o motivo.
- **Acompanha a fabricação.** Registra o início, as pausas com motivo e o fim de cada etapa. Mostra em que máquina cada pedido está, compara o tempo previsto com o real e aponta o que mais para cada máquina. O administrador corrige horários errados, e os anteriores ficam guardados.
- **Sugere a ordem de trabalho das máquinas.** Simula a fábrica e mostra, ao lado da ordem da fila, uma que atrasa menos e troca menos de papel, tinta, faca e medida. Quem programa confere e decide.
- **Prevê o papel e a tinta.** Pela composição da chapa, calcula quanto cada pedido ainda vai usar e a partir de qual deles falta.
- **Cuida das facas e dos clichês.** Diz onde estão, conta as batidas e avisa a hora de revisar.
- **Mede as aparas.** Mostra de onde vem a perda e quanto ela pesa no papel usado.
- **Calcula o preço** pela área da peça e pela tabela por m², com desconto, frete e IPI estimado, e mostra quanto a entrega pesa em cada pedido.
- **Arruma os fardos.** Respeita as medidas do baú e da porta, o apoio, o limite de cada pilha e a capacidade. Fardos soltos ou sobre paletes.
- **Mostra em 3D.** Girar, aproximar, separar os fardos, ver uma parede por vez e acompanhar o carregamento.
- **Imprime o relatório.** Desenho numerado de cada parede, com caixa, lote e espaço para conferir.
- **Controla o estoque.** Lotes contados em fardos, com endereço no galpão, reserva do mais antigo para o mais novo, baixa na expedição e histórico.
- **Controla o papel.** Cada bobina é pesada na chegada e quando sai da máquina. O sistema calcula o que foi usado, quantos metros restam e qual bobina usar primeiro.
- **Etiqueta tudo.** Lotes, bobinas, tintas, facas, clichês e produtos ganham código de barras e QR Code. O celular lê e abre o cadastro.
- **Segura o que tem defeito.** Lote ou bobina bloqueado por qualidade não é reservado, usado nem expedido até alguém decidir.
- **Avisa o que repor.** Junta a falta da fila de produção com o estoque mínimo e sugere esse mínimo pelas saídas de 90 dias. Mostra também o que gira, pela curva ABC, e o que está parado.
- **Conta sem parar a fábrica.** Monta listas curtas com o que está mais atrasado para contar e acerta as diferenças que o administrador aprovar.
- **Ajuda a cumprir a LGPD.** Aviso de privacidade, cópia dos dados de um cliente para entregar a ele, eliminação ou anonimização, prazo de guarda e registro de cada atendimento.
- **Preenche o endereço pelo CEP** e usa a localização para estimar o custo da viagem.

![Processo de fabricação de um pedido: etapas, máquinas, tempos e andamento](docs/imagens/processo.png)

| Trabalho por máquina | Máquinas cadastradas |
|---|---|
| ![Fila de cada máquina, com botões para iniciar, pausar e concluir](docs/imagens/por-maquina.png) | ![Lista de máquinas com medidas, velocidade e preparo](docs/imagens/maquinas.png) |

| Sequência sugerida para as máquinas | Papel e tinta da fila |
|---|---|
| ![Ordem da fila e sugerida, com atrasos, preparo e horas de máquina](docs/imagens/programacao.png) | ![Papéis e tintas que a fila vai usar, com a falta de cada pedido](docs/imagens/materiais.png) |

| Etiquetas | Aparas |
|---|---|
| ![Etiquetas de um lote, com QR Code e código de barras](docs/imagens/etiquetas.png) | ![Aparas por origem, comparadas com o papel usado](docs/imagens/aparas.png) |

| O que produzir e comprar | Contagem do estoque |
|---|---|
| ![Produtos e papéis abaixo do mínimo, com a quantidade a repor](docs/imagens/reposicao.png) | ![Lista de contagem com as diferenças para conferir](docs/imagens/contagem.png) |

| Cópia dos dados de um cliente | Ajustes de privacidade |
|---|---|
| ![Dados pessoais de um cliente, prontos para imprimir ou baixar](docs/imagens/dados.png) | ![Contato, prazo de guarda e atendimentos registrados](docs/imagens/privacidade.png) |

<p>
  <img src="docs/imagens/relatorio-1.png" width="48%" alt="Relatório: resumo do veículo, carga em perspectiva e instruções">
  <img src="docs/imagens/relatorio-2.png" width="48%" alt="Relatório: paredes com o número do passo em cada fardo">
</p>

## Instalar

Precisa de Git e Docker com o plugin Compose.

```bash
git clone -b prd https://github.com/SoRRiSoJa/EmbalaCaixasMVP.git
cd EmbalaCaixasMVP
./iniciar.sh --demo
```

O comando cria as senhas, sobe tudo e mostra o endereço, **http://localhost:5390**, e a senha do usuário `admin`. `--demo` carrega uma fábrica fictícia com pedidos prontos para ver; sem ele, o sistema começa vazio.

Portas, backup, atualização e problemas comuns estão em [docs/instalacao.md](docs/instalacao.md).

## Usar só os módulos de cálculo

`EmbalaCaixasMVP.Arrumacao` não depende de nada do resto. Recebe uma lista de veículos e uma de fardos, em milímetros e gramas:

```csharp
var plano = Planejador.Planejar(
    [new Veiculo(1, "VUC", new Medidas(4300, 2100, 2100), CapacidadeKg: 3000, Custo: 320)],
    [new Fardo(1, "CX 10", new Medidas(700, 600, 200), PesoGramas: 9500, Quantidade: 80, EmpilhamentoMaximo: 12)],
    new Opcoes(), CancellationToken.None);

foreach (var f in plano.Veiculos[0].Fardos)
    Console.WriteLine($"{f.Sequencia}: parede {f.Parede}, nível {f.Nivel}, x {f.X}, y {f.Y}, z {f.Z}");
```

`EmbalaCaixasMVP.Roteirizacao` também é independente: recebe entregas, veículos e a matriz de distâncias, e pergunta a quem chama se cada carga cabe.

Pela API, a arrumação está em `POST /api/v1/arrumacoes/simular`. O método está explicado em [docs/arquitetura.md](docs/arquitetura.md#como-a-carga-é-arrumada).

## O que é garantido

A arrumação em 3D e a divisão de pedidos entre veículos são problemas [NP-difíceis](https://arxiv.org/pdf/2101.00441): nenhum método conhecido garante a melhor resposta para qualquer tamanho em tempo útil. O sistema garante isto:

- **Toda carga gravada é válida.** Um verificador separado confere colisão, apoio, pilha, peso, eixos e caminho de descarga.
- **Até 12 pedidos por vez, o plano vem com prova ou com margem.** "Menor custo comprovado" quer dizer que nenhuma outra divisão dos mesmos pedidos custa menos, com aquelas distâncias, custos, horários de recebimento e duração máxima. Sem a prova, a tela mostra a maior economia que ainda seria possível.
- **Com mais de 12 pedidos, não há prova.** É o melhor plano achado no tempo de busca. De 40 a 90 pedidos, a busca é sorteada, e planejar de novo pode dar outro plano.

Em 100 cargas sorteadas de um pedido só, com a frota de demonstração, 47 saíram com prova. Nas outras, sobra dúvida porque o limite usado na prova é otimista.

## Limites

- O peso por eixo depende dos dados do veículo, tirados do manual e da balança. Sem eles, só o peso total é conferido. A conta não substitui a pesagem.
- Sem o mapa de ruas, a distância é a linha reta mais 30%. Com ele (`./mapa.sh`), a rota é a de um carro: restrição a caminhão, pedágio e trânsito não entram.
- O horário de recebimento vale para a chegada: a descarga pode passar do fim. Ele só é usado no planejamento de viagens; na carga própria de um pedido, aparece como aviso.
- O processo de fabricação escolhe o caminho de menor tempo para cada pedido. Quem olha a fila das máquinas é a **sequência sugerida**: uma simulação, que não promete a melhor ordem e só muda quando alguém a adota de novo. Ela supõe que toda máquina tem quem a opere.
- Os tempos valem o que vale o cadastro de velocidade e preparo. A sequência os corrige pelo tempo real quando a máquina tem cinco etapas medidas em 30 dias. O tempo real desconta só as pausas registradas.
- O mínimo sugerido supõe que os próximos meses repetem os últimos 90 dias. Venda de época ou um pedido grande e isolado distorce a conta.
- O papel e a tinta previstos são estimativas; o estoque segue a balança. A previsão não escolhe outra largura de bobina nem junta pedidos diferentes lado a lado na onduladeira.
- A etiqueta é de uso interno e não segue o padrão logístico GS1.
- Um pedido não é dividido entre viagens.
- O IPI é uma estimativa para a proposta. Não há faturamento nem nota fiscal.
- Nenhum veículo real foi carregado com o relatório até agora. Confira as primeiras cargas na doca.
- O acesso começa por HTTP. `./https.sh` liga a cifra na rede da fábrica, com um certificado próprio que precisa ser instalado em cada aparelho. Publicar na internet pede um domínio e mais cuidados.
- O sistema dá os meios para cumprir a LGPD, mas quem responde pelos dados é a empresa. O que ela precisa fazer está em [docs/lgpd.md](docs/lgpd.md).

## Tecnologia

.NET 11, ASP.NET Core, Razor Pages, PostgreSQL 19, Dapper, MediatR 12.5, FluentValidation, Refit, Serilog, three.js, xUnit, Bogus e Testcontainers. Clean Architecture com CQRS.

```bash
dotnet test      # precisa do Docker em execução
```

O desenvolvimento acontece em `test`. A `prd` só recebe pull requests de `test`, e a `main` guarda a estrutura inicial.

## Origem do algoritmo

O módulo adapta o **EB-AFIT**, descrito por Erhan Baltacıoğlu em 2001 no Air Force Institute of Technology. O código foi escrito de novo para este projeto. Serviram de estudo:

- [3DContainerPacking](https://github.com/SoRRiSoJa/3DContainerPacking), de David Chapman, em C#
- [3d-bin-pack](https://github.com/wknechtel/3d-bin-pack), de Bill Knechtel, em C
- [3dbinpackingjs](https://github.com/keremdemirer/3dbinpackingjs), de Kerem Demirer, com visão 3D no navegador

A fonte Public Sans (OFL), os ícones Lucide (ISC) e o three.js (MIT) vão junto, com as licenças em `EmbalaCaixasMVP.Web/wwwroot`.
