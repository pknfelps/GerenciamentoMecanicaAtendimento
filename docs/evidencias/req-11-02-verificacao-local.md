# Verificação local de Atendimento — REQ-11-02

[README](../../README.md) · [Tarefa no Notion](https://app.notion.com/p/42490f7d0db68128b4badfb71a0a795b)

Rodada de 15/12/2026, executada no checkout principal sobre o código de `75b803e076cbbeedcaed2cbc679d48daa1fe82d2`, antes da alteração documental desta tarefa. O código da aplicação/testes/SQL não foi alterado. Esta evidência confere os comandos e o comportamento local; não identifica uma release publicada ou um deploy AWS.

## Ambiente e isolamento

| Item | Valor observado |
| --- | --- |
| Sistema / SDK | Windows, .NET SDK 10.0.301, aplicação/testes net10.0. |
| Banco desta rodada | PostgreSQL 18.3 instalado localmente, em instância temporária com porta dinâmica e escuta somente em `127.0.0.1`. |
| Referência do projeto | PostgreSQL 16.15 no RDS/Testcontainers. O Docker estava desligado; a rodada usou a alternativa de conexão local, sem certificar a imagem PostgreSQL 16.15. |
| Databases | Um database para o host com seed; outro vazio para a suíte CRUD. Ambos temporários, com papéis init/app separados. |
| Runtime externo | Banco/JWT locais; nenhuma referência de Secret/ambiente AWS. Auth/TokenReview são simulados nas suítes que os exercitam. |
| Cobertura | `dotnet-coverage` 18.8.0 com `coverage.config.xml` do repositório. |

O schema/carga/grants foram aplicados em uma transação no database do host. A suíte recebeu `ATTENDANCE_TEST_DB_CONNECTION` e `ATTENDANCE_TEST_APP_DB_CONNECTION`; instalou o schema no database vazio e executou a aplicação com o papel app. O host e o PostgreSQL temporários foram encerrados ao final, sem usar serviços de banco existentes.

## Resultados

| Verificação | Resultado |
| --- | --- |
| `dotnet build GerenciamentoMecanicaAtendimento.slnx -c Release` | Aprovado, zero erros e zero avisos. |
| Suíte completa com cobertura | 179 testes executados e aprovados; zero falhos e zero ignorados. |
| Cobertura de `GerenciamentoMecanicaAtendimento` | 981 linhas cobertas de 1.092 executáveis, **89,84%**, acima de 80%. |
| `/health/startup`, `/health/live`, `/health/ready` | HTTP 200, corpo `Healthy` em cada chamada. |
| `GET /Customers` sem Bearer | HTTP 401. |
| `GET /Customers?id=445b6ba5-523b-426f-9aaa-164754c203ca` | HTTP 200 com JWT Mechanic local e exatamente um registro com o UUID esperado e campo de situação. |
| `GET /Vehicles?licensePlate=CVC2025` | HTTP 200 com JWT Mechanic local e exatamente um registro com o UUID esperado e campo de placa. |
| Geração do OpenAPI público | Aprovada em OpenAPI 3.0, com quatro paths públicos. Não inclui `/health/*` ou `/internal/*`. |
| Renderização Kubernetes | Overlays Hom e Prd aprovados por `kubectl kustomize`, sem aplicação no cluster. |
| Documentação | Seis seções na ordem do modelo, 24 referências e dez blocos PowerShell conferidos. O gerador de JWT do README foi executado em memória e seus claims locais verificados. |

O JWT de verificação foi gerado em memória com valores exclusivos do ensaio. Token, assinatura e chave de ambiente real não constam neste registro.

## Comandos e saídas locais

Na raiz de Atendimento, com o database dos testes vazio e as conexões de teste preparadas:

```powershell
dotnet build GerenciamentoMecanicaAtendimento.slnx -c Release
dotnet-coverage collect "dotnet test GerenciamentoMecanicaAtendimento.slnx -c Release --no-build --no-restore --logger trx --results-directory artifacts/req-11-02/test-results" --settings coverage.config.xml --output artifacts/req-11-02/atendimento.cobertura.xml --output-format cobertura
```

O host foi iniciado pelo DLL Release com as configurações locais do README, consultado por HTTP em loopback e encerrado antes da geração do contrato. O build do OpenAPI usou `OpenApiGenerateDocuments=true` e `OpenApiDocumentsDirectory` absoluto para a pasta de evidência.

| Saída local, ignorada pelo Git | Uso |
| --- | --- |
| `artifacts/req-11-02/verification.json` | Versões, commit de origem, contagens e resultados das chamadas, sem token ou corpo cadastral. |
| `artifacts/req-11-02/test-results/*.trx` | Resultado completo dos 179 testes. |
| `artifacts/req-11-02/atendimento.cobertura.xml` | Contagens de linhas e detalhamento do assembly de produção. |
| `artifacts/req-11-02/tests-coverage.log` | Saída da coleta e resumo da suíte. |
| `artifacts/req-11-02/openapi/openapi.json` | Contrato gerado localmente, SHA-256 `0c352b34f945ab2b157e2f92a47c56f36ab2a68e6aab3467fef0467f4d153041`. |

Os arquivos completos são resultados locais, não assets de release já publicados. Este resumo versionado preserva a rastreabilidade da conferência documental e orienta onde localizar as saídas na máquina da rodada. Uma nova execução deve usar outro database de testes vazio e registrar suas próprias contagens.

## Pendências da versão entregue

A documentação foi aplicada ao modelo de seis seções e verificada localmente. Permanecem pendentes a release definitiva, o relatório de cobertura preservado dessa versão, seu OpenAPI e o registro do deploy em Hom com SHA/digest/execução/rollout. A coleção Postman central e o Swagger de release seguem REQ-11-09/REQ-11-10.

Não houve consulta/acompanhamento de CI, push, PR, publicação de release, provisionamento ou chamada ao ambiente AWS nesta tarefa. A integração real com Auth, IAM/Pod Identity/TokenReview e o caminho Gateway/NLB continuam nas validações próprias de Hom. A REQ-11-02 permanece em revisão enquanto faltar o vínculo de evidências da versão entregue.

## Revalidação completa com Docker — 15/12/2026

Após a orientação de iniciar o Docker quando necessário, a solução completa foi executada novamente, sem filtro de testes e sem as variáveis de conexão externa. Código verificado: `91d12c3c8a38eb3502318097bc60621382d8a80d`. O Testcontainers criou PostgreSQL **16.15**, imagem `postgres@sha256:ca0bd484cb98bf4b24eb1010e73fb3fcbd6714d240fbc1a10eea5b7dbecb641d`, e encerrou o container ao final.

Resultado: **179 testes aprovados, zero falhos e zero ignorados**. Cobertura do assembly de produção: **981/1.092 linhas, 89,84%**, com o filtro versionado e `dotnet-coverage` 18.8.0. Nenhum ajuste de aplicação, SQL ou teste foi necessário. Esta rodada supre a conferência da versão PostgreSQL de referência; as verificações HTTP/OpenAPI anteriores permanecem identificadas como a rodada nativa acima.

```powershell
Remove-Item Env:ATTENDANCE_TEST_DB_CONNECTION,Env:ATTENDANCE_TEST_APP_DB_CONNECTION -ErrorAction SilentlyContinue
dotnet-coverage collect 'dotnet test GerenciamentoMecanicaAtendimento.slnx -c Release --logger trx --results-directory artifacts/req-11-02/docker-20261215/test-results' --settings coverage.config.xml --output artifacts/req-11-02/docker-20261215/atendimento.cobertura.xml --output-format cobertura
```

TRX, log original, Cobertura XML e `verification-docker.json` estão em `artifacts/req-11-02/docker-20261215/`, ignorados pelo Git, separados da execução nativa. A revalidação aprova a suíte local completa e o mínimo de cobertura; release e evidência de deploy em Hom continuam pendentes, sem conclusão desses aceites.
