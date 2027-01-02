# EmbalaCaixasMVP

Do pedido à entrega em uma fábrica de chapas e caixas de papelão: produtos e lotes, estoque, papel, tintas, facas, clichês, aparas, etiquetas, máquinas, fila de produção e processo de fabricação, preço, clientes, veículos e pedidos. Pedidos prontos são divididos em viagens pelo menor custo, e o sistema mostra onde vai cada fardo, em 3D e em relatório.

## Glossário

- **Caixa**: modelo fabricado, com medidas internas e onda. **Fardo**: maço de caixas desmontadas e amarradas; é o que se empilha e carrega.
- **Lote**: produção de uma caixa, contada em fardos. **Reserva**: fardos separados para um pedido confirmado que ainda estão no galpão.
- **Papel**: tipo de papel (uso, gramatura, largura). **Bobina**: um rolo dele, em quilos. **Bloqueio**: lote ou bobina parado por qualidade.
- **Composição**: papéis da chapa, de fora para dentro. **Ferramenta**: faca ou clichê; **batida** é uma chapa que passa por ela. **Apara**: papel que não virou caixa.
- **Sequência**: ordem de trabalho de cada máquina. Não é a **fila**, que decide quem recebe o estoque.
- **Operação**: o que se faz na peça (ondular, imprimir, entalhar…). **Etapa**: uma passada por uma máquina, com uma ou mais operações seguidas. **Conjunto**: parte da onduladeira.
- **Viagem**: um veículo, os pedidos que leva e a ordem de entrega. **Parada**: um cliente da viagem. **Plano**: viagens calculadas juntas.
- **Carga**: arrumação calculada para um pedido ou uma viagem. **Parede**: fatia da carroceria, da frente para a porta; é a unidade de trabalho de quem carrega.

## Regras

**Medidas.** Tudo em milímetros e gramas, inteiros. Eixos: X da frente da carroceria para a porta, Y do piso para o teto, Z da esquerda para a direita (de quem olha da porta para dentro). Tela e relatório mostram centímetros.

**Fardo.** Medidas e peso são sugeridos pela planificação da caixa normal (FEFCO 0201): comprimento C+L, largura A+L, altura 2 × espessura × quantidade. A medida real, tirada com trena, sempre vale mais.

**Estoque.** `saldo` é o que está no galpão, `reservado` é parte dele. Confirmar reserva (lote mais antigo primeiro), expedir baixa, cancelar devolve. Lotes alterados são travados em ordem de id.

**Controle do estoque.** Livre desconta o bloqueado; `bloqueado` fica na linha do lote, que é a que se trava. Fila troca de lote no bloqueio; pedido confirmado mantém a reserva e não sai. Bobina: informa-se a sobra pesada, nunca o consumo. Contas em `Giro` (ABC por peso, 90 dias; mínimo é só sugestão). Contagem soma a diferença da hora contada ao saldo de agora e não mostra o saldo a quem conta.

**Pedido.** RASCUNHO → (NA_FILA) → CONFIRMADO → EXPEDIDO → ENTREGUE; CANCELADO sai antes de expedir. Pedido em viagem expede e entrega por ela. Só se expede com carga atual, completa e com veículos disponíveis.

**Fila de produção.** Urgente, prazo, chegada. Lote novo é repartido do zero nesta ordem; pedido completo é confirmado sozinho. A trava da fila vem antes da de pedidos e lotes.

**Sequência das máquinas (`Programador`).** Simulação pura, sem banco: regra ATCS com 32 pesos, troca de máquina e limite por contagem, nunca por tempo. A ordem da fila sempre concorre. Comparação: urgentes, atraso, horas de máquina, término. Dado que falta conta como preparo completo. Adotar grava `pedido_etapa.sequencia` e não muda a divisão dos fardos.

**Papel e tinta previstos.** `Composicao.Prever` usa a conta de `Processo.NaLinha`; refile entra pela largura da bobina, perda dos Ajustes é o resto. Livre repartido na ordem da fila. Sem composição ou sem gasto da tinta, mostra o motivo e não inventa número.

**Etiquetas.** Letra e número (`L12`), Code 128 e QR Code de `/e/L12`, desenhados em `Codigos`. Sem nome de cliente. Uso interno, não é GS1.

**Processo de fabricação (`Domain/Producao`).** O produto define as operações, em ordem fixa; `Processo.Montar` escolhe as máquinas pelo menor tempo (preparo + produção), testando todos os caminhos. Conjunto não é etapa: limita a linha e a para em manutenção. Gravado em `pedido_etapa` na entrada na fila; antes é prévia; o tempo é recalculado com o que falta até a etapa começar. Custo por hora é só informativo. Largura atravessa a máquina, comprimento avança. Tipo novo de máquina: `CatalogoMaquinas`, o enum e o `check` da tabela.

**Registro das etapas.** Iniciar, pausar, retomar, concluir e desfazer, na ordem (`ProcessoServico.Acoes`). Uma etapa aberta por máquina: trava da linha e índice único parcial. O início copia fardos e previsto; etapa iniciada não troca de máquina. `rodada`: passada nova para o que faltou, sem apagar a anterior. Concluir não mexe no estoque; quem mexe é o lote. Pausa tem motivo e sai do tempo real; só `OUTRO_PEDIDO` libera a máquina (`maquina_livre`) e não conta como parada. Hora errada: só o administrador corrige (`CorrigirHorarios`), com motivo; a anterior fica em `etapa_correcao`.

**Preço.** Por peça: o do pedido, o do produto ou área × tabela por m². Preço e IPI são copiados para o pedido ao salvar.

**Viagem (`EmbalaCaixasMVP.Roteirizacao`, sem dependências).** Até 12 pedidos: Held-Karp, partição e A* sobre as ordens, com prova. Acima: pedaços, sem prova; de 40 a 90, `Recozimento` antes dos pedaços (faixa medida: não alargar sem medir). O limite inferior (`CustoMinimo`) só pode usar o que nenhuma arrumação fura (`Limites`): recusa da heurística nunca vira prova. `Cabe` é chamado por várias threads ao mesmo tempo; `Divisao` refaz só o que a recusa mudou.

**Horário de recebimento.** Do cliente: até dois períodos e os dias. Vale a chegada; quem chega antes espera, e a espera custa. A hora de saída é escolhida pelo cálculo, entre a primeira do plano e a última dos ajustes. O limite pode ignorar espera, nunca inventar.

**Eixos.** Seis campos no veículo, todos ou nenhum. Conferidos a cada fardo e, pelo `Verificador`, em cada trecho.

**Arrumação (`EmbalaCaixasMVP.Arrumacao`, sem dependências).**
1. EB-AFIT: camadas com espessura escolhida pelas medidas dos fardos, seis orientações da carroceria, camada dentro de camada, preenchimento pelo ponto mais recuado da borda.
2. Assentamento: cada fardo desce até encostar e só fica se tiver apoio mínimo, se a pilha aguentar e se o peso total couber.
3. Complemento: o que sobrou entra nos vãos, com as mesmas regras.
4. Frota: combinações em ordem de custo; vence a primeira que leva tudo. Se nenhuma levar, devolve a melhor parcial e o que ficou de fora.
5. Sequência: fundo antes da porta, baixo antes de cima; numeração por parede. Em cada parede, termina uma caixa antes de passar para outra, quando dá.

Orientações e montagens rodam em paralelo, até `Opcoes.LimiteNucleos` (padrão 4). O número de núcleos não pode mudar a carga: resultado sempre na ordem original, nunca na de chegada. A insistência é limitada por tempo e só troca a carga por outra mais barata.

Entregas entram na ordem inversa, e nenhum fardo fica no caminho de quem desce antes. Palete não mistura paradas.

O `Verificador` confere o resultado por um caminho independente (colisão, limites, apoio, peso) antes de gravar. É heurística: não promete o ótimo.

**Paletizada.** O mesmo algoritmo monta os paletes e depois arruma os paletes no veículo.

**Privacidade (LGPD, `docs/lgpd.md`).** Dado pessoal só em `cliente`, na observação do pedido e em `usuario`; outra tabela guarda o número. Campo pessoal novo entra na cópia (`CopiaDados`), na anonimização e no teste que procura sobras. Eliminar: exclui sem pedidos, anonimiza com pedidos, recusa com pedido aberto. Nada é apagado sozinho. `privacidade_registro` nunca guarda nome. Registro técnico não leva nome, documento, CEP nem busca. Lista mostra o CPF com `Documento.Ocultar`. Trocar a senha invalida os tokens anteriores (`senha_em`).

**Mensageria.** Confirmar o pedido publica `PedidoConfirmado` no outbox; o consumidor (inbox) calcula a carga. Falha de negócio vira aviso no pedido, não exceção repetida.

## Arquitetura

```
EmbalaCaixasMVP.Domain          entidades, enums, Result, cálculo do fardo — sem dependências
EmbalaCaixasMVP.Arrumacao       módulo de arrumação de carga, reutilizável — sem dependências
EmbalaCaixasMVP.Roteirizacao    divisão dos pedidos em viagens e ordem de entrega — sem dependências
EmbalaCaixasMVP.Application     slices (comando/consulta, validator, handler), DTOs, interfaces
EmbalaCaixasMVP.Infrastructure  Dapper, UnitOfWork, migrator, CEP e OSRM (Refit), outbox/inbox, JWT
EmbalaCaixasMVP.API             controllers, middleware, Swagger, composition root
EmbalaCaixasMVP.Web             Razor Pages; fala com a API só por Refit; visão 3D em three.js
EmbalaCaixasMVP.Tests           xUnit + Bogus; integração com Testcontainers
Sql/migrations, Sql/seeds       docs/
```

Convenções:
- Falha de negócio esperada é `Resultado`, não exceção.
- Comando que grava implementa `ICommand<T>`: o `TransacaoBehavior` só confirma se der certo. O que não pode repetir implementa `IIdempotente`.
- Mapeamento Entity ↔ DTO manual. **Sem AutoMapper e sem EF Core.** Toda chamada HTTP de saída passa por Refit.
- MediatR fica na 12.5.0, a última Apache 2.0.
- Options tipadas com validação na subida.
- Lista com contas por linha usa `PaginarAsync` com detalhes: escolhe a página antes de calcular.
- Migration aplicada não se edita; cria-se outra. O migrator confere o hash.
- `TelasTests` abre todas as telas; página nova com parâmetro precisa de um endereço em `exemplos`.
- Teste nunca chama serviço externo.
- Domínio em português; banco em snake_case. Texto de tela usa a palavra do ofício.
- Não citar empresas, clientes reais nem produtos de terceiros na documentação e nas telas. Exceção: componentes que o sistema usa, com as licenças, e os três projetos de estudo citados no README e na ERS.
- Regra de CSS para celular usa `@media screen`, para não valer no papel A4 do relatório.
- Tela nova: conferir em 390 e 1.280 pontos, sem rolagem lateral. Skill de design: `taste-skill`, instalada em `.claude/skills`, fora do git.

## Etapas

- [x] Estrutura, branches e plano
- [x] Módulo de arrumação com testes
- [x] Banco: migrations e seeds
- [x] Domain, Application e Infrastructure
- [x] API com Swagger
- [x] Web: cadastros, pedido, visão 3D, relatório
- [x] Testes de integração e de telas
- [x] ERS, README, instalação e guia de uso
- [x] Publicação no GitHub
- [x] 1.1: fila de produção, preço, peso por eixo, viagens com vários clientes, prova de custo
- [x] 1.2: horário de recebimento por cliente
- [x] 1.3: máquinas e processo de fabricação
- [x] 1.4: início e fim de cada etapa, previsto e real
- [x] 1.5: pausa com motivo
- [x] 1.6: correção de horário dos registros
- [x] 1.7: desempenho das viagens e das listas, privacidade (LGPD), troca de senha e HTTPS opcional
- [x] 1.8: recozimento simulado nos planos de 40 a 90 pedidos
- [x] 1.9: papel em bobinas, endereço, bloqueio, reposição, giro e contagem
- [x] 1.10: etiquetas, composição e previsão de papel, facas e clichês, tintas, aparas e sequência das máquinas

## Git

`main` só tem a estrutura. Todo desenvolvimento em `test`. `prd` recebe apenas merge/PR de `test`, nunca commit direto.

## Comandos

```bash
./iniciar.sh                     # cria o .env na primeira vez e sobe tudo
docker compose up -d --build     # web 5390, api 5380 (Swagger em /swagger), db 5435
./mapa.sh sudeste                # opcional: distâncias pelas ruas (OSRM)
./https.sh IP-OU-NOME            # opcional: acesso cifrado (Caddy, perfil https)
dotnet build
dotnet test                      # a integração precisa do Docker
docs/ers/fonte/gerar.sh          # PDF da ERS
```
