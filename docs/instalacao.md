# Instalação

## Requisitos

- Linux de 64 bits. Verificado no Fedora 45 (kernel 7.3), com Docker 29 e Compose 5.
- Git e Docker Engine com o plugin Compose. No Fedora, siga o [guia oficial](https://docs.docker.com/engine/install/fedora/) e adicione seu usuário ao grupo `docker`.
- Portas 5390, 5380 e 5435 livres, ou outras no `.env`.
- Internet para baixar as imagens e, no uso, para consultar CEP.

## Primeira vez

```bash
git clone -b prd https://github.com/SoRRiSoJa/EmbalaCaixasMVP.git
cd EmbalaCaixasMVP
./iniciar.sh          # começa vazio
./iniciar.sh --demo   # ou com uma fábrica fictícia
```

O script cria o `.env` com senhas sorteadas, monta as imagens, espera tudo responder e mostra o endereço e a senha do `admin`. As tabelas são criadas na primeira subida.

`--demo` só vale na criação do banco. **Guarde uma cópia do `.env`**: sem ele, o banco não abre.

Depois de entrar:

1. **Ajustes > Fábrica e carga:** nome, CEP, horas de saída dos veículos e medidas do palete.
2. **Ajustes > Usuários:** crie um acesso para cada pessoa. Troque a senha do `admin` clicando no nome dele, no alto.
3. **Ajustes > Privacidade:** contato e prazo de guarda. Veja [lgpd.md](lgpd.md).
4. **Produção > Máquinas**, **Estoque > Produtos**, **Viagens > Veículos** e **Clientes**.

## Configuração (`.env`)

| Variável | Para quê |
|---|---|
| `DB_SENHA` | Senha do PostgreSQL. Só vale na criação do volume |
| `JWT_CHAVE` | Assina os acessos. Mínimo de 32 caracteres; trocar encerra as sessões |
| `ADMIN_SENHA` | Senha inicial do `admin`. Só é usada na primeira subida |
| `DEMO` | `true` carrega dados fictícios, só com o banco novo |
| `SWAGGER` | `false` desliga a documentação interativa da API |
| `ARRUMACAO_NUCLEOS` | Núcleos que cada cálculo de carga pode usar. Sem valor, 4, o recomendado. Em servidor pequeno ou compartilhado, use 2. `1` desliga o paralelismo; acima de 4 quase não há ganho |
| `ARRUMACAO_INSISTENCIA` | Segundos procurando uma carga em veículos mais baratos. De 0 a 15; padrão 3 |
| `ROTAS_BUSCA` | Segundos procurando o melhor plano de viagens. De 1 a 30; padrão 12 |
| `ROTAS_URL` | Endereço do serviço de rotas. Vazio usa distância estimada. O `./mapa.sh` preenche |
| `WEB_PORTA`, `API_PORTA`, `DB_PORTA` | Portas no computador: 5390, 5380 e 5435 |
| `WEB_ENDERECO` | `0.0.0.0` atende a rede local; `127.0.0.1`, só este computador |
| `HTTPS`, `HTTPS_ENDERECO`, `HTTPS_PORTA` | Acesso cifrado. O `./https.sh` preenche; a porta padrão é 5443 |

Depois de mudar, rode `./iniciar.sh` de novo.

## Mapa de ruas (opcional)

Sem mapa, a distância é a linha reta mais 30%. Para usar as ruas:

```bash
./mapa.sh sudeste        # ou centro-oeste, nordeste, norte, sul
./mapa.sh sudeste sul    # perto de uma divisa, junte as regiões
```

| Medido no computador de desenvolvimento | `sudeste` | `sudeste sul` |
|---|---|---|
| Download | 870 MB | 1,2 GB |
| Preparo | 4 min | 4 min |
| Memória no preparo | 10 GB | 10 GB |
| Memória em uso | 3 GB | 2 GB |

Com duas regiões ou mais, as ruas residenciais ficam de fora para caber na memória. Entre cidades a cerca de 170 km, isso mudou a distância em até 4 km. Se faltar memória, o preparo para sozinho, sem afetar outros programas nem o mapa em uso.

O script baixa o mapa do OpenStreetMap pela Geofabrik e liga o OSRM neste computador. Depois disso, nenhum endereço de cliente sai da fábrica para calcular rota. O mapa precisa conter a fábrica **e** todos os clientes da viagem. Se um endereço ficar a mais de 5 km da rua mais próxima do mapa, o plano inteiro usa a estimativa e a tela avisa. Os dados da demonstração precisam de `sudeste sul`.

Para desligar, tire `rotas` de `COMPOSE_PROFILES` e apague `ROTAS_URL` do `.env` e rode `docker compose stop rotas` e `./iniciar.sh`.

O tempo do OSRM é o de um carro e é multiplicado por 1,25 (`Rotas:FatorTempoCaminhao`).

## Acesso por outros aparelhos

Na mesma rede, abra `http://IP-DO-COMPUTADOR:5390`. No Fedora, libere a porta:

```bash
sudo firewall-cmd --add-port=5390/tcp --permanent && sudo firewall-cmd --reload
```

Por HTTP, quem estiver na mesma rede pode ler o que passa, inclusive senhas. Prefira o acesso cifrado.

### Acesso cifrado (HTTPS)

```bash
./https.sh 192.168.0.10      # o IP ou o nome deste computador na rede
sudo firewall-cmd --add-port=5443/tcp --permanent && sudo firewall-cmd --reload
```

O script liga um proxy com certificado próprio, fecha a porta sem cifra para a rede e grava `certificado-embalacaixas.crt`. Instale esse arquivo em cada aparelho, como autoridade confiável, e abra `https://192.168.0.10:5443`. Sem instalar, o navegador avisa que não conhece o certificado. Use um IP fixo: se ele mudar, rode o script de novo.

Com a cifra ligada, entre sempre pelo endereço `https://`, inclusive neste computador: por HTTP, o navegador pode recusar a sessão.

Para desligar, tire `https` de `COMPOSE_PROFILES`, ponha `HTTPS=false` e `WEB_ENDERECO=0.0.0.0` no `.env` e rode `docker compose stop https` e `./iniciar.sh`.

Para publicar na internet, use um domínio com certificado público e deixe `WEB_ENDERECO=127.0.0.1`.

## Parar, atualizar e remover

```bash
docker compose stop            # para; os dados ficam
./iniciar.sh                   # liga de novo
git pull && ./iniciar.sh       # atualiza; faça um backup antes
docker compose down            # remove os contêineres; os dados ficam
```

⚠️ `docker compose down -v` **apaga o banco**.

## Backup

```bash
docker compose exec -T db pg_dump -U embalacaixas -Fc embalacaixas > embalacaixas-$(date +%F).dump
```

Para restaurar por cima do banco atual, **que é substituído**:

```bash
docker compose stop api web
docker compose exec -T db pg_restore -U embalacaixas -d embalacaixas --clean --if-exists < embalacaixas-AAAA-MM-DD.dump
docker compose start api web
```

O arquivo tem dados pessoais e não é cifrado. Guarde-o em lugar protegido, junto com o `.env`, e descarte os antigos. Restaurar traz de volta cadastros eliminados depois da cópia: veja [lgpd.md](lgpd.md#prazo-de-guarda).

## Sair da demonstração

⚠️ Apaga todos os dados. Troque para `DEMO=false` no `.env` e rode:

```bash
docker compose down
docker volume rm embalacaixas_dados
./iniciar.sh
```

## Desenvolvimento

Requer o SDK do .NET 11. O banco continua no Compose.

```bash
docker compose up -d db
export ConnectionStrings__EmbalaCaixasMVP="Host=localhost;Port=5435;Database=embalacaixas;Username=embalacaixas;Password=<DB_SENHA>"
export Jwt__Chave="<JWT_CHAVE>" Seed__AdminSenha="<ADMIN_SENHA>"
dotnet run --project EmbalaCaixasMVP.API      # http://localhost:5380, Swagger em /swagger
dotnet run --project EmbalaCaixasMVP.Web      # em outro terminal, http://localhost:5390
dotnet test                                   # cria e descarta o próprio banco
```

## Problemas comuns

| Sintoma | Causa provável |
|---|---|
| `defina DB_SENHA no arquivo .env` | Falta o `.env`. Rode `./iniciar.sh` |
| O script diz que já existe um banco, mas falta o `.env` | Traga o `.env` original de volta. Nada foi alterado |
| API reinicia com erro de senha do banco | `DB_SENHA` mudou depois que o banco foi criado. Volte a senha antiga |
| API não sobe e acusa alteração em migration | Um script já aplicado foi editado. Desfaça e crie outro |
| CEP não preenche | Sem internet ou serviço fora do ar. Preencha à mão e salve de novo depois, para localizar |
| A viagem diz "estimativa, sem mapa de ruas" | O mapa não foi instalado, está desligado ou não cobre todos os clientes |
| Porta em uso | Troque a porta no `.env` |
| 3D não abre | O navegador está sem WebGL. O relatório tem os mesmos dados |

Registros: `docker compose logs -f api web`.
