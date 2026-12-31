# Arquitetura

```
Navegador ── HTTP ──> Web (Razor Pages) ── Refit ──> API ── Dapper ──> PostgreSQL
                                                      └── Refit ──> serviço de CEP
```

| Projeto | Responsabilidade |
|---|---|
| `Domain` | Entidades, estados, cálculo do fardo e do frete. Sem dependências |
| `Arrumacao` | Escolha de veículos e posição dos fardos. Sem dependências |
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

O primeiro cálculo depois de ligar o sistema demora mais. O limite padrão é de 10 s; ao esgotar, fica a melhor carga encontrada.

## Testes

`dotnet test` cobre o módulo de arrumação com cargas sorteadas, as regras do domínio, o caminho do lote à entrega com banco real, a disputa pelo mesmo estoque, o contrato entre Web e API e a abertura de todas as telas. Nenhum teste chama serviço externo.
