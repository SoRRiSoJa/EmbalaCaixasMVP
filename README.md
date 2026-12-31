# EmbalaCaixasMVP

Gestão da expedição de uma fábrica de caixas de papelão. Controla caixas, lotes, estoque, clientes, veículos e pedidos. Quando um pedido é confirmado, o sistema escolhe os veículos e mostra **onde vai cada fardo**, em 3D e em um relatório para quem carrega.

![Carga em 3D, com os fardos coloridos por tipo de caixa](docs/imagens/carga.png)

| Fardos separados | Carregamento passo a passo |
|---|---|
| ![Carga com os fardos afastados](docs/imagens/carga-separada.png) | ![Carga até o passo 130](docs/imagens/carga-passo.png) |

[Instalar](#instalar) · [Guia de uso](docs/guia-de-uso.md) · [Arquitetura](docs/arquitetura.md) · [ERS em PDF](docs/ers/ERS-EmbalaCaixasMVP-1.0.pdf)

## O que faz

- **Escolhe os veículos.** Testa as combinações da frota, da mais barata para a mais cara, e fica com a primeira que leva tudo.
- **Arruma os fardos.** Respeita as medidas do baú e da porta, o apoio, o limite de cada pilha e a capacidade. Fardos soltos ou sobre paletes.
- **Mostra em 3D.** Girar, aproximar, separar os fardos, ver uma parede por vez e acompanhar o carregamento.
- **Imprime o relatório.** Desenho numerado de cada parede, com caixa, lote e espaço para conferir.
- **Controla o estoque.** Lotes contados em fardos, reserva do mais antigo para o mais novo, baixa na expedição e histórico.
- **Preenche o endereço pelo CEP** e usa a localização para estimar o custo da viagem.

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

## Usar só o módulo de arrumação

`EmbalaCaixasMVP.Arrumacao` não depende de nada do resto. Recebe uma lista de veículos e uma de fardos, em milímetros e gramas:

```csharp
var plano = Planejador.Planejar(
    [new Veiculo(1, "VUC", new Medidas(4300, 2100, 2100), CapacidadeKg: 3000, Custo: 320)],
    [new Fardo(1, "CX 10", new Medidas(700, 600, 200), PesoGramas: 9500, Quantidade: 80, EmpilhamentoMaximo: 12)],
    new Opcoes(), CancellationToken.None);

foreach (var f in plano.Veiculos[0].Fardos)
    Console.WriteLine($"{f.Sequencia}: parede {f.Parede}, nível {f.Nivel}, x {f.X}, y {f.Y}, z {f.Z}");
```

Pela API, a mesma função está em `POST /api/v1/arrumacoes/simular`. O método está explicado em [docs/arquitetura.md](docs/arquitetura.md#como-a-carga-é-arrumada).

## Limites

- É uma heurística: a carga é válida e conferida, mas pode não ser a melhor possível.
- Não calcula peso por eixo. Caixas de roda e reforços devem ser descontados nas medidas do veículo.
- Cada carga leva um pedido só. Não há preço, faturamento nem nota fiscal.
- Nenhum veículo real foi carregado com o relatório até agora. Confira as primeiras cargas na doca.
- O acesso é por HTTP. Para usar pela internet, ponha HTTPS na frente.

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
