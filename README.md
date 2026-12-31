# Atendimento

## Responsabilidade

O serviço administra clientes e veículos da oficina em .NET 10 e no database PostgreSQL `mecanica_atendimento`. Mantém `customers`, `vehicles` e o controle de sincronização de acesso `customer_access_sync`. O vínculo cadastral é local: `vehicles.customer_document → customers.document`. OS e os demais serviços correlacionam os cadastros por UUID, sem consultar diretamente este banco.

O [schema e a carga educacional](sql/Init.sql) pertencem a Atendimento. BancoDados provisiona a instância RDS, o database e os papéis `mecanica_atendimento_init` e `mecanica_atendimento_app`; o deploy de Atendimento aplica seu próprio SQL. O serviço mantém imagem, Deployment, Services, ServiceAccount e overlays do namespace `atendimento`.

## Arquitetura e integrações

[Visão geral da Fase 4](https://github.com/pknfelps/GerenciamentoMecanicaInfraestrutura/blob/0f52191e1b588bad1dd8178ad263c22d4039bada/docs/arquitetura/README.md) · [Topologia e proprietários](https://github.com/pknfelps/GerenciamentoMecanicaInfraestrutura/blob/0f52191e1b588bad1dd8178ad263c22d4039bada/docs/arquitetura/topologia.md) · [Integrações HTTP/Invoke/SQS](https://github.com/pknfelps/GerenciamentoMecanicaInfraestrutura/blob/0f52191e1b588bad1dd8178ad263c22d4039bada/docs/arquitetura/integracoes.md)

| Integração | Contrato e comportamento |
| --- | --- |
| Mecânico → Atendimento | JWT `Mechanic` nas operações de clientes/veículos. O Gateway usa listener NLB 8081 → NodePort 30081 → Pod HTTP 8080. |
| OS → Atendimento | Consultas individuais de cliente/veículo por `id`, para conferir existência, situação e vínculo cadastral. |
| Compositor → Atendimento | Consultas individuais e busca de veículo por placa; o lote de placas é exclusivo de sua ServiceAccount. |
| Pagamento → Atendimento | Consulta individual de cliente por `id`, conforme a autorização interna; não recebe acesso à listagem geral ou ao lote de veículos. |
| Atendimento → AuthFunction | Invoke privado no alias `live` do ambiente, após a confirmação da alteração local do cadastro, para criar/atualizar/revogar o acesso do cliente. |

As chamadas internas usam `https://atendimento.atendimento.svc.cluster.local:8443`, token de ServiceAccount com audiência `mecanica:atendimento` e validação/autorizações via TokenReview. Os nomes autorizados estão em [WorkloadAuthorization.cs](src/GerenciamentoMecanicaAtendimento/Infrastructure/Authentication/WorkloadAuthorization.cs). O JWT é validado no Gateway/Authorizer, que sobrescreve os cabeçalhos reservados. Atendimento autentica esse contexto somente em HTTP/8080 protegido pelo ingresso do NLB; em HTTPS/8443, headers de usuário não autenticam.

### Papel na coreografia e regras cadastrais

Atendimento participa por consultas HTTP: OS verifica o cadastro antes de abrir a ordem, e o Compositor complementa as leituras dos serviços. Atendimento não possui fila de integração, outbox SQS ou worker da Saga. A coreografia mantém os efeitos de OS, Catálogo e Estoque e Pagamento junto aos dados de cada proprietário, com confirmações para liberar o avanço. [Sucesso, revisão, recusa e compensação](https://github.com/pknfelps/GerenciamentoMecanicaInfraestrutura/blob/0f52191e1b588bad1dd8178ad263c22d4039bada/docs/arquitetura/saga.md).

O cadastro, a alteração de nome/e-mail e a exclusão do cliente registram uma revisão local de sincronização antes do Invoke. `503 CUSTOMER_ACCESS_SYNC_PENDING` indica que o efeito cadastral pode já estar confirmado: a mesma operação deve ser repetida para recuperar a revisão pendente. [Implementação da sincronização](src/GerenciamentoMecanicaAtendimento/Application/CustomerService.cs).

O PATCH de cliente atualiza nome, telefone e e-mail; o de veículo atualiza marca, modelo e ano. Documento e placa identificam os cadastros e não são alterados por essas operações. A FK impede excluir um cliente enquanto existirem veículos vinculados. Consultas sem registros correspondentes retornam uma lista vazia.

## Como executar localmente

Pré-requisitos: SDK .NET 10, PostgreSQL e `psql` no PATH. A versão de referência do ambiente/testes Docker é PostgreSQL 16.15. Para os testes com Testcontainers, mantenha o Docker em modo Linux iniciado; também é possível usar um database local descartável, conforme a seção de testes. Os comandos desta seção são PowerShell, executados na raiz deste repositório.

### Preparar um database vazio e a carga

Em uma instância PostgreSQL local descartável, crie os papéis e o database com a credencial administrativa dessa instância. Os nomes abaixo devem estar disponíveis; as senhas são exemplos exclusivos do ensaio local.

```powershell
$env:PGHOST = '127.0.0.1'
$env:PGPORT = '5432' # Ajuste à porta da instância local.
psql -X --username postgres --dbname postgres --set=ON_ERROR_STOP=1
```

No console `psql`, execute:

```sql
CREATE ROLE mecanica_atendimento_init LOGIN PASSWORD 'atendimento-init-local';
CREATE ROLE mecanica_atendimento_app LOGIN PASSWORD 'atendimento-app-local';
CREATE DATABASE mecanica_atendimento OWNER mecanica_atendimento_init;
\q
```

De volta ao PowerShell, aplique o schema, os seeds e os grants em uma transação:

```powershell
$env:PGUSER = 'mecanica_atendimento_init'
$env:PGPASSWORD = 'atendimento-init-local'
psql -X --set=ON_ERROR_STOP=1 --single-transaction --dbname=mecanica_atendimento --file=sql/Init.sql --file=sql/GrantApplicationAccess.sql
if ($LASTEXITCODE -ne 0) { throw 'Falha na inicialização do database vazio.' }
$env:PGUSER = 'mecanica_atendimento_app'
$env:PGPASSWORD = 'atendimento-app-local'
psql -X --set=ON_ERROR_STOP=1 --dbname=mecanica_atendimento --file=sql/VerifyReadiness.sql
if ($LASTEXITCODE -ne 0) { throw 'O papel da aplicação não acessa o schema.' }
Remove-Item Env:PGPASSWORD
```

`Init.sql` é uma carga para database vazio, não uma migração reaplicável. Os seeds incluem o cliente `445b6ba5-523b-426f-9aaa-164754c203ca` em `Active` e o veículo `60ec3776-ac80-47b4-a3a3-dd21e3e15361`, placa `CVC2025`, ligado ao documento desse cliente. O papel app recebe os grants mínimos de [GrantApplicationAccess.sql](sql/GrantApplicationAccess.sql), incluindo o registro de revisão de acesso.

### Configurar e iniciar o host

```powershell
$env:ConnectionStrings__DefaultConnection = "Host=127.0.0.1;Port=$env:PGPORT;Database=mecanica_atendimento;Username=mecanica_atendimento_app;Password=atendimento-app-local;SSL Mode=Disable"
$env:CustomerAccess__InvocationEndpoint = 'http://127.0.0.1:3002'
Remove-Item Env:Runtime__Environment,Env:Runtime__DatabaseSecretId,Env:Runtime__JwtSecretId -ErrorAction SilentlyContinue
dotnet restore GerenciamentoMecanicaAtendimento.slnx
dotnet run --project src/GerenciamentoMecanicaAtendimento --no-launch-profile -- --urls http://127.0.0.1:8080
```

Use as referências `Runtime__*` somente no modo AWS com suas permissões/Secrets. O exemplo local fornece banco e contexto sintético do Gateway diretamente e não faz consulta de Secrets Manager. `SSL Mode=Disable` se limita ao PostgreSQL local deste ensaio; no RDS a aplicação valida CA e hostname.

| Configuração | Finalidade |
| --- | --- |
| `ConnectionStrings__DefaultConnection` | Database e papel app locais. |
| `CustomerAccess__InvocationEndpoint` | Emulador Invoke local da AuthFunction, limitado a HTTP em loopback/host de desenvolvimento. Padrão 3002. |
| `Runtime__Environment` | Em AWS, `hom`/`prd` seleciona o alias Auth correspondente. |
| `Runtime__DatabaseSecretId` | Em AWS, referência da credencial PostgreSQL própria, lida na inicialização. Sem leitura de chave JWT. |

As leituras e probes abaixo funcionam sem iniciar a AuthFunction. Alterações de cliente usam a sincronização por Invoke: prepare o emulador Auth para testar esse caminho ou espere `503 CUSTOMER_ACCESS_SYNC_PENDING` depois da gravação local. Os testes do serviço substituem essa integração por respostas simuladas, sem chamar a AWS.

### Verificar probes e consultar a carga

Em outro terminal, as três chamadas devem retornar `Healthy`, HTTP 200, após o schema estar acessível:

```powershell
Invoke-RestMethod http://127.0.0.1:8080/health/startup
Invoke-RestMethod http://127.0.0.1:8080/health/live
Invoke-RestMethod http://127.0.0.1:8080/health/ready
```

Startup/live verificam o processo; ready verifica o acesso a `customers`, `vehicles` e `customer_access_sync`. Para consultar com o perfil Mechanic no ensaio local, gere um JWT curto com os mesmos issuer/audience/chave do host:

```powershell
# Contexto sintetico do Gateway: somente neste host isolado em loopback.
$localHeaders = @{ 'X-Mecanica-User-Id'='d6221a66-8114-4d0b-b088-397b8d0d5393'; 'X-Mecanica-User-Role'='Mechanic' }
Invoke-RestMethod 'http://127.0.0.1:8080/Customers?id=445b6ba5-523b-426f-9aaa-164754c203ca' -Headers $localHeaders | Select-Object id,status
Invoke-RestMethod 'http://127.0.0.1:8080/Vehicles?licensePlate=CVC2025' -Headers $localHeaders | Select-Object id,licensePlate,customerDocument
```

As consultas devem retornar HTTP 200 e uma lista com o cliente `Active` e o veículo `CVC2025`, com os UUIDs do seed. O documento do veículo corresponde ao documento do cliente. Sem o contexto do Gateway, `/Customers` retorna 401. Esses cabeçalhos simulam a integração apenas no ensaio isolado. Em Hom/Prd, o cliente envia Bearer ao Gateway; a AuthFunction emite e o Authorizer valida o JWT. Encerre o host com `Ctrl+C` ao terminar.

## Contratos da API

| Operações | Contrato e autorização |
| --- | --- |
| `POST/GET /Customers`, `PATCH/DELETE /Customers/{id}` | Cadastro e consulta de clientes. Escrita requer `Mechanic`; consultas autorizam também os chamadores internos previstos. |
| `POST/GET /Vehicles`, `PATCH/DELETE /Vehicles/{id}` | Cadastro e consulta de veículos; filtros `id`/`licensePlate`. Mesmo perfil de escrita, com consultas internas limitadas. |
| `POST /internal/vehicles/lookup` | Lote exclusivo do Compositor, até 100 UUIDs válidos, deduplicando pedidos e separando `missing_vehicle_ids`. |

O [OpenAPI interno versionado](contracts/http/v1/attendance.openapi.yaml) detalha as consultas usadas pelos serviços. O contrato público é gerado do código por [PublicOpenApi.cs](src/GerenciamentoMecanicaAtendimento/PublicOpenApi.cs): exclui `/internal/*` e `/health/*`, declara Bearer e é publicado pelo workflow como `openapi-<sha>`.

Para inspecionar o contrato local, com as variáveis do host configuradas e o host encerrado:

```powershell
$attendanceOpenApi = Join-Path (Get-Location) 'artifacts/openapi/atendimento'
dotnet build src/GerenciamentoMecanicaAtendimento/GerenciamentoMecanicaAtendimento.csproj -c Release -p:OpenApiGenerateDocuments=true "-p:OpenApiDocumentsDirectory=$attendanceOpenApi"
```

O resultado é `artifacts/openapi/atendimento/openapi.json`, OpenAPI 3.0. A entrega deve preservar esse artefato da revisão publicada e apontá-lo na release. Ainda não há contrato/release definitiva vinculado neste README. A coleção Postman central prevista em Infraestrutura depende da REQ-11-09, e o Swagger estático da release da REQ-11-10; esses links serão adicionados quando os alvos forem publicados.

## Build e deploy

[Dockerfile](Dockerfile) · [Deployment](deploy/kubernetes/base/deployment.yaml) · [Services/ServiceAccount/configuração](deploy/kubernetes/base) · [Overlay Hom](deploy/kubernetes/overlays/hom) · [Overlay Prd](deploy/kubernetes/overlays/prd)

```powershell
dotnet build GerenciamentoMecanicaAtendimento.slnx -c Release
docker build -t mecanica/atendimento:local .
kubectl kustomize deploy/kubernetes/overlays/hom
kubectl kustomize deploy/kubernetes/overlays/prd
```

| Workflow | Finalidade e entrada |
| --- | --- |
| [CI](.github/workflows/ci.yml) | PRs para develop/main: build, testes/cobertura, SonarQube Cloud, manifestos, Dockerfile e OpenAPI por workflow reutilizável fixado em SHA. Atendimento usa `saga_sqs: false`. |
| [Deploy](.github/workflows/deploy.yml) | Manual por ambiente ou automático de push quando `DEPLOY_AUTO_HOM`/`DEPLOY_AUTO_PRD` estiver habilitado. Consome a revisão/CI aprovada, publica/reutiliza imagem por digest, inicializa o schema e verifica rollout no namespace próprio. |
| [Destroy](.github/workflows/destroy.yml) | Manual, somente fase `workload`, depois de Gateway/VPC Link removidos. Retira os recursos da aplicação e preserva o namespace da base. [Procedimento](deploy/DESTROY.md). |

`develop → hom` e `main → prd`. O deploy usa `mecanica/atendimento`, substitui `pending` pelo digest e opera namespace/Deployment/ServiceAccount `atendimento`. `AWS_ROLE_ARN` e `AWS_REGION` são configurações do Environment; OIDC identifica a pipeline, e Pod Identity identifica o runtime. A base mantém namespace, TLS, NetworkPolicy, associação AWS e listener/target group; os Services do proprietário recebem a entrada NodePort e HTTPS interno.

No Hom, o runtime lê somente `/mecanica/hom/database/atendimento` na inicialização; Prd usa referências equivalentes do seu overlay. A imagem inclui a CA regional do RDS. O Job de schema do deploy aplica `Init.sql`/`GrantApplicationAccess.sql` e verifica o acesso com [VerifyReadiness.sql](sql/VerifyReadiness.sql) antes do rollout. Mudanças na readiness devem manter essa consulta coerente. A revisão exata dos workflows reutilizáveis está no chamador versionado deste repositório.

## Testes e evidências

```powershell
dotnet test GerenciamentoMecanicaAtendimento.slnx -c Release --logger 'trx;LogFileName=atendimento.trx' --results-directory artifacts/test-results
```

A suíte cobre domínio, casos de uso, HTTP, autorização, persistência e integração com Auth simulada. Por padrão, os testes CRUD usam PostgreSQL 16.15 descartável via Testcontainers. Como alternativa, prepare outro database **vazio e descartável** e os papéis init/app na instância local; não use o database já inicializado do exemplo do host:

```powershell
psql -X --username postgres --dbname postgres --set=ON_ERROR_STOP=1 --command 'CREATE DATABASE atendimento_tests OWNER mecanica_atendimento_init;'
if ($LASTEXITCODE -ne 0) { throw 'Falha ao criar o database descartável dos testes.' }
$env:ATTENDANCE_TEST_DB_CONNECTION = "Host=127.0.0.1;Port=$env:PGPORT;Database=atendimento_tests;Username=mecanica_atendimento_init;Password=atendimento-init-local"
$env:ATTENDANCE_TEST_APP_DB_CONNECTION = "Host=127.0.0.1;Port=$env:PGPORT;Database=atendimento_tests;Username=mecanica_atendimento_app;Password=atendimento-app-local"
dotnet test GerenciamentoMecanicaAtendimento.slnx -c Release --logger 'trx;LogFileName=atendimento.trx' --results-directory artifacts/test-results
```

Crie `atendimento_tests` vazio com proprietário init antes do comando, sem aplicar o schema: a suíte o instala e aplica os grants. Uma segunda execução exige outro database vazio. Remova `ATTENDANCE_TEST_DB_CONNECTION` e `ATTENDANCE_TEST_APP_DB_CONNECTION` da sessão para voltar ao Testcontainers. Os testes validam a aplicação com o papel app quando essa conexão está configurada. Atendimento não usa `SAGA_SQS_TEST_MANIFEST`.

### Cobertura de linhas

O mínimo exigido é **80% das linhas de produção de Atendimento**. O filtro [coverage.config.xml](coverage.config.xml) mede somente `GerenciamentoMecanicaAtendimento.dll`, excluindo testes/dependências e código marcado como gerado. Com `dotnet-coverage` disponível e as dependências da rodada preparadas:

```powershell
dotnet build GerenciamentoMecanicaAtendimento.slnx -c Release
dotnet-coverage collect "dotnet test GerenciamentoMecanicaAtendimento.slnx -c Release --no-build --no-restore --logger trx --results-directory artifacts/test-results" --settings coverage.config.xml --output artifacts/coverage/Atendimento.cobertura.xml --output-format cobertura
```

O relatório informa linhas executáveis/cobertas e o percentual. Testes ignorados ou relatório ausente não substituem a evidência exigida. Quando usar a conexão externa dos testes, cada coleta também precisa começar com database vazio.

### Verificação local e versão entregue

[Registro da verificação local da REQ-11-02](docs/evidencias/req-11-02-verificacao-local.md) documenta o build, testes/cobertura, probes, consultas autenticadas e OpenAPI gerado, com versões e limites da rodada. É evidência local de desenvolvimento. A evidência do deploy em Hom está registrada abaixo; resta o vínculo definitivo de release.

A revalidação completa com Docker/PostgreSQL 16.15 aprovou os **179 testes, sem falhos ou ignorados**, com **89,84% de cobertura de linhas**. O registro distingue essa execução da conferência inicial com PostgreSQL 18.3 e preserva os relatórios das duas rodadas.

| Evidência da entrega | Estado e origem |
| --- | --- |
| Release/tag e commit integrado | Release definitiva pendente. A revisão implantada em Hom está identificada abaixo. |
| Cobertura preservada da release | [Relatório da CI em Hom](https://github.com/pknfelps/GerenciamentoMecanicaAtendimento/actions/runs/50669461103/artifacts/17383103909) conferido. Preservação na release definitiva pendente. |
| OpenAPI da release | [Contratos da revisão testada](https://github.com/pknfelps/GerenciamentoMecanicaAtendimento/actions/runs/50669461103/artifacts/17383855552) conferidos, com SHA-256 igual ao da definição de Hom. Vínculo à release definitiva pendente. |
| Imagem e deploy | Deploy e rollout de [Atendimento](https://github.com/pknfelps/GerenciamentoMecanicaAtendimento/actions/runs/50827176135/attempts/1) confirmados em Hom. SHA e digest detalhados abaixo. |
| Postman e Swagger centrais | [Coleção nativa e lock do candidato](https://github.com/pknfelps/GerenciamentoMecanicaInfraestrutura/tree/0f52191e1b588bad1dd8178ad263c22d4039bada/postman) e [Swagger público](https://pknfelps.github.io/GerenciamentoMecanicaInfraestrutura/) disponíveis. Candidato fase4-2026-12-27-rc1 com 43 operações; o aceite integrado anterior e as revisões de Hom abaixo permanecem históricos. Vínculo à release final pendente. |

### Evidências da revisão implantada em Hom (21/12/2026)

Revisão integrada [`2126c479490f61157fe8059fb73caab8d7458ae9`](https://github.com/pknfelps/GerenciamentoMecanicaAtendimento/commit/2126c479490f61157fe8059fb73caab8d7458ae9) e revisão testada `aead82578b59d87349147e787274c4430eb33b89`. A [CI do PR #16](https://github.com/pknfelps/GerenciamentoMecanicaAtendimento/actions/runs/50669461103/attempts/1) foi aprovada com Quality Gate, build, testes, manifestos e publicação do OpenAPI. Os registros originais de deploy correspondem aos SHAs e digests dos workloads conferidos em Hom em 22/12/2026.

| Componente | Testes aprovados | Cobertura de linhas |
| --- | ---: | ---: |
| Atendimento | 190, zero falhos/ignorados | 1172/1288 (90,99%) |

- [Artefato de testes e cobertura](https://github.com/pknfelps/GerenciamentoMecanicaAtendimento/actions/runs/50669461103/artifacts/17383103909), SHA-256 do ZIP `e267040a87bab391bbe1d7738505ccabace8083d05c02dbe2b7327665736f970`.
- [Artefato OpenAPI](https://github.com/pknfelps/GerenciamentoMecanicaAtendimento/actions/runs/50669461103/artifacts/17383855552), SHA-256 do ZIP `d8dd3244089c6ab954c82022c73dbd3a6dff67f886a83afe1571e5a334b8ded8`. Os documentos OpenAPI 3.0.4 correspondem aos hashes e às rotas avaliadas pelo Gateway.
  - Atendimento: 8 operações, SHA-256 `0c352b34f945ab2b157e2f92a47c56f36ab2a68e6aab3467fef0467f4d153041`.
- Atendimento: [registro do deploy](https://github.com/pknfelps/GerenciamentoMecanicaAtendimento/actions/runs/50827176135/artifacts/17449710501), imagem `sha256:9273d733d90df0ea372bc0af75549289fb55cf9f4cb14928b33f9161cddfe0c3`, rollout verificado e réplica atual pronta (1/1).

Os artefatos de CI estavam disponíveis na conferência, com retenção até 20/03/2027. Os hashes foram conferidos e as cópias foram preservadas localmente. A vinculação à release definitiva e a preservação nela permanecem pendentes. O Gateway avaliado segue no mesmo deployment.

O [modelo/checklist comuns](https://github.com/pknfelps/GerenciamentoMecanicaInfraestrutura/blob/0f52191e1b588bad1dd8178ad263c22d4039bada/docs/documentacao/README.md) orienta a conferência da versão. Os links de Infraestrutura usam uma revisão publicada, conferida na auditoria documental da REQ-11-11. A evidência integrada de cobertura/deploy segue REQ-06/REQ-08 e a conferência final REQ-11-11; esta documentação mantém explícitas as pendências.

### Pacote de cobertura conferido — REQ-06-08

SHA efetivamente testado pela CI: `7ff70d8dc8e0178b9d5adf062df007c29e07c4b4`. Candidato conferido nesta preparação: `b8ee1bedbc82c0e33b91619e2a5a8fcfe90875cc`. São revisões distintas: a comparação Git confirmou igualdade de todos os arquivos de produção, testes, projetos/dependências, filtros e demais entradas rastreadas, com exceção dos caminhos explicitamente fora da coleta listados no manifesto. As diferenças atuais são somente o pin de deploy/validação de acesso da REQ-09-02 e sua documentação; não foi alegada igualdade da árvore Git inteira.

| Componente | Testes aprovados | Linhas Cobertura | Cobertura |
| --- | ---: | ---: | ---: |
| Atendimento | 211 | 1158/1256 | 92.20% |

[Relatórios/proveniência](docs/evidencias/req-06-08-cobertura-atual.md) · [Manifesto](docs/evidencias/req-06-08-cobertura-atual.json) · [Artefato original da CI](https://github.com/pknfelps/GerenciamentoMecanicaAtendimento/actions/runs/52307207615/artifacts/18056085422). ZIP local `coverage-atendimento-7ff70d8dc8e0178b9d5adf062df007c29e07c4b4.zip`, SHA-256 `e081eb8fd3da39058ff4375b91ba9a3e5d77cf2793d5a8803dd23ab626f1ce28`; anexo na release e URL definitiva pendentes. Validação desta rodada é local sobre relatórios preservados, sem nova execução de testes da aplicação, CI, deploy ou Hom.

### Coleta local histórica — REQ-06-08 (27/12/2026)

Coleta local completa em 27/12/2026 no SHA `838e7ec6831ed7511b00ce6cf88c8dab1a1deb89`, antes desta alteração documental. SDK 10.0.402, dotnet-coverage 18.8.0 e Docker local; sem filtro de testes, sem falhas ou ignorados. Não é evidência de uma nova execução de CI ou deploy de Hom.

| Componente | Testes aprovados | Linhas cobertas / executáveis | Cobertura |
| --- | ---: | ---: | ---: |
| Atendimento | 190 | 1172/1288 | 90.99% |

[Relatório e reprodução](docs/evidencias/req-06-08-cobertura-local.md) · [Manifesto do pacote](docs/evidencias/req-06-08-cobertura-local.json). Pacote de revisão `coverage-atendimento-838e7ec6831ed7511b00ce6cf88c8dab1a1deb89.zip`, SHA-256 `59863b864e29f37a7e47fa8af015c4d66e8ae972598c4b74c4e716ef186a298c`. Publicação/anexo na release correspondente e o link definitivo continuam pendentes.

## Instrumentação dos fluxos HTTP

Verificação local atual da REQ-10-02: **190 testes completos aprovados, zero falhos/ignorados; 90,99% de cobertura**.

O [guia de observabilidade](docs/observabilidade.md) descreve identidade, configuração OTLP, propagação W3C, sanitização, testes completos e o aceite integrado da próxima subida de Hom. [Evidência da REQ-10-02](docs/evidencias/req-10-02.md).


### Vínculos da documentação — REQ-11-11

Na conferência de 27/12/2026, as referências comuns foram corrigidas para um commit publicado de Infraestrutura; o commit anterior retornava 404 no GitHub. A coleção nativa já está integrada e o Swagger público apresenta o candidato fase4-2026-12-27-rc1. A mudança é somente documental, sem novo build/teste/deploy da aplicação. Os relatórios e digests históricos acima continuam associados às revisões efetivamente testadas/implantadas; não comprovam um rollout do código atual. Releases e aceites da versão final permanecem pendentes. [Checklist e auditoria](https://github.com/pknfelps/GerenciamentoMecanicaInfraestrutura/blob/0f52191e1b588bad1dd8178ad263c22d4039bada/docs/documentacao/checklist-artefatos.md).

## Validação manual do isolamento de deploy

O workflow existente oferece `operation: validate-access` para conferir a role real no namespace próprio e a negação nos demais, usando dry-run no servidor. Somente disparo manual em `develop/hom`; o padrão continua `deploy`. [Preparação, ordem de integração e aceite pendente em Hom](docs/evidencias/req-09-02-workflows.md).

## Gates de prontidão da subida

Os contratos da REQ-09-12 distinguem base, dados, aplicações e entrada pública e bloqueiam o avanço diante de dependência incompleta ou de outra revisão. [Alterações deste proprietário, integração e aceite em Hom](docs/evidencias/req-09-12-prontidao.md).

## Coordenação do ciclo de ambiente

A [preparação da REQ-08-10](docs/evidencias/req-08-10-coordenacao.md) integra as entradas proprietárias ao coordenador com revisão congelada e trava global. O aceite integrado fica para o próximo ciclo autorizado de Hom.

## Autenticação por contexto do Gateway — REQ-03-22

O runtime aceita um UUID e um papel reconhecido, únicos, somente no listener HTTP/8080. O ingresso desse listener é restrito ao NLB privado. HTTPS/8443 mantém ServiceAccount/TokenReview e rejeita contexto de usuário. Não há validação local ou leitura do segredo de assinatura JWT nos microsserviços. [Contrato, limites e validações locais](docs/evidencias/req-03-22-contexto-gateway.md). O aceite real depende do próximo deploy autorizado de Hom.

### Anexos do ciclo de entrega — REQ-08-12

[Deploy/CI, SHAs, digests e anexos preparados](docs/evidencias/req-08-12-ciclo-entrega.md) · [Manifesto e publicação pendente](docs/evidencias/req-08-12-ciclo-entrega.json). Evidências históricas de Hom preservadas; links definitivos de release serão preenchidos após autorização/publicação.
