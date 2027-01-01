# Privacidade e LGPD

O que o sistema faz para cumprir a Lei Geral de Proteção de Dados (Lei 13.709/2018) e o que fica com a empresa que o usa. Nenhum software cumpre a lei sozinho: a empresa é a controladora dos dados e responde por eles. Este texto é um ponto de partida, não um parecer. Revise-o com quem cuida do jurídico.

## Antes de usar com clientes de verdade

1. Em **Ajustes > Privacidade**, informe um contato para assuntos de privacidade e, se houver, o encarregado.
2. Abra o **Aviso de privacidade** e confira se ele descreve o que a empresa faz. Use o complemento para o que faltar.
3. Confirme o prazo de guarda com a contabilidade e o jurídico. O padrão, 60 meses, é só uma sugestão.
4. Confirme as bases legais da tabela abaixo.
5. Crie um usuário por pessoa. Conta compartilhada tira o valor do histórico.
6. Ligue o acesso cifrado com `./https.sh` se outros aparelhos usam o sistema. Veja [instalacao.md](instalacao.md#acesso-cifrado-https).
7. Defina quem guarda as cópias de segurança, onde e por quanto tempo.

## Registro das operações (art. 37)

| Dados | De quem | Para quê | Base legal sugerida | Quem acessa |
|---|---|---|---|---|
| Nome, CPF ou CNPJ, contato, telefone, e-mail | Clientes e pessoas de contato | Vender e falar sobre o pedido | Contrato (art. 7º, V); para contatos de empresas, legítimo interesse (art. 7º, IX) | Usuários do sistema |
| Endereço, localização do CEP, horário de recebimento | Clientes | Planejar e fazer a entrega | Contrato (art. 7º, V) | Usuários e quem entrega |
| Pedidos, preços e observações | Clientes | Cumprir e comprovar a venda | Contrato; obrigação legal (art. 7º, II) no que a lei manda guardar | Usuários |
| Usuário, senha cifrada com PBKDF2, nível de acesso | Quem trabalha na empresa | Controlar o acesso | Legítimo interesse (art. 7º, IX) | Administrador; a senha, ninguém |
| Autoria e hora de lotes, etapas, pausas e correções | Quem trabalha na empresa | Organizar e conferir a produção | Legítimo interesse (art. 7º, IX) | Usuários |

Os tempos registrados servem para comparar máquinas. Se a empresa quiser usá-los para avaliar pessoas, a finalidade muda: avise antes e reveja a base legal.

O sistema não pede dados sensíveis nem de crianças, e não decide nada sobre pessoas. As observações são texto livre: não anote ali saúde, religião ou opinião.

**Compartilhamento.** Fora da empresa, o sistema envia só o número do CEP ao serviço de consulta, sem o nome. O botão que abre a rota em um mapa da internet envia as coordenadas quando alguém clica. O cálculo de distâncias é feito no próprio computador.

## Como atender um pedido

Confirme a identidade de quem pede. O acesso simplificado é imediato, e a declaração completa sai em até 15 dias (art. 19). O atendimento não tem custo (art. 18, § 5º).

| Direito | Onde |
|---|---|
| Saber se há dados e receber uma cópia | **Clientes > cadastro > Cópia ou eliminação dos dados pessoais**: imprima ou baixe o arquivo |
| Levar os dados para outro fornecedor | O mesmo arquivo, em JSON, que outro sistema lê |
| Corrigir | No cadastro do cliente |
| Eliminar ou anonimizar | Na mesma tela da cópia. Sem pedidos, o cadastro é excluído; com pedidos, perde a identificação |
| Parar de usar sem apagar | Desmarque **Cliente ativo**: ele sai das listas e dos pedidos novos |
| Saber com quem foram compartilhados | No aviso de privacidade e na cópia |
| Pessoa que saiu da empresa | **Ajustes > Usuários**: desative e depois anonimize |

Só o administrador vê a cópia e elimina dados. Cada atendimento fica registrado em **Ajustes > Privacidade**, com a hora, o número do cadastro e quem fez, sem o nome do titular.

### O que a anonimização faz

Apaga nome, documento, contatos, endereço, CEP, localização, horário e observações, inclusive as dos pedidos. Ficam produtos, quantidades, valores, datas, cidade e estado. Não pode ser desfeita no sistema.

Isso não alcança o que está fora dele: **notas fiscais, papéis impressos e cópias de segurança**. Enquanto a empresa puder ligar o número do pedido a uma nota, os dados ainda podem ser considerados pessoais (art. 12). A lei permite guardar o que outra obrigação legal exige (art. 16, I).

## Prazo de guarda

**Ajustes > Privacidade** lista os clientes sem pedido em andamento e sem movimento além do prazo. Nada é apagado sozinho, porque pode haver cobrança, garantia ou processo que o sistema não conhece. Reveja a lista uma vez por ano, ao menos.

**Cópias de segurança** guardam os dados já eliminados. Descarte as antigas em prazo definido. Antes de restaurar uma, anote os atendimentos da tela de privacidade: a restauração traz de volta o que foi eliminado depois dela, e é preciso eliminar de novo.

## Segurança (art. 46)

| Medida | Como |
|---|---|
| Acesso | Uma conta por pessoa, dois níveis, limite de tentativas de entrada |
| Senha | Guardada com PBKDF2. Cada pessoa troca a sua, e a troca encerra as outras sessões |
| Sessão | Cookie cifrado, que os scripts da página não leem. Dura 10 horas |
| Rede | API e banco só respondem no próprio computador. HTTPS com `./https.sh` |
| Listas | O CPF aparece com os dígitos do começo e do fim escondidos |
| Registros técnicos | Não levam nome, documento, CEP nem texto de busca. Os antigos são descartados |

**O banco e as cópias não são cifrados pelo sistema.** Use um disco cifrado no computador e guarde as cópias e o `.env` em lugar protegido.

## Se houver um incidente

Vazamento, perda ou acesso indevido com risco relevante às pessoas precisa ser comunicado à ANPD e a elas em **3 dias úteis** (Resolução CD/ANPD 15/2024). Agentes de pequeno porte podem ter o prazo em dobro.

1. Contenha: desligue o acesso da rede (`WEB_ENDERECO=127.0.0.1`), troque as senhas e a `JWT_CHAVE`, que encerra todas as sessões.
2. Preserve: guarde uma cópia do banco e `docker compose logs`.
3. Avalie que dados e quantas pessoas foram atingidos.
4. Comunique e guarde o registro do incidente por ao menos 5 anos, mesmo que não precise ser comunicado.

## Empresas de pequeno porte

A Resolução CD/ANPD 2/2022 permite um registro simplificado e dispensa o encarregado, desde que haja um canal de contato. Nem toda empresa pequena se enquadra: confira as exceções.

## Fontes

- [Lei 13.709/2018, texto compilado](https://planalto.gov.br/ccivil_03/_ato2015-2018/2018/lei/L13709compilado.htm)
- [Resolução CD/ANPD 2/2022, agentes de pequeno porte](https://www.gov.br/anpd/pt-br/acesso-a-informacao/institucional/atos-normativos/regulamentacoes_anpd/resolucao-cd-anpd-no-2-de-27-de-janeiro-de-2022)
- [Resolução CD/ANPD 15/2024, comunicação de incidente](https://www.legisweb.com.br/legislacao/?id=458235)
