# Atendimento

O serviço administra clientes e veículos da oficina. A solução usa .NET 10 e PostgreSQL com um database de Atendimento. O vínculo é local em `vehicles.customer_document → customers.document`.

## Build e preparação do banco

~~~bash
dotnet build GerenciamentoMecanicaAtendimento.slnx -c Release
psql -X --set=ON_ERROR_STOP=on --single-transaction --dbname=mecanica_atendimento \
  --username=mecanica_atendimento_init --file=sql/Init.sql --file=sql/GrantApplicationAccess.sql
~~~

Use um database vazio com os papéis de inicialização e aplicação provisionados. O SQL instala os cadastros educacionais, a FK local e o controle de revisões de acesso do cliente. O segundo arquivo concede a `mecanica_atendimento_app` os acessos usados pelos repositórios. Configure a conexão da aplicação com esse papel no database de Atendimento. Para desenvolvimento com um único usuário local, aplique `sql/Init.sql` como o proprietário do database.

| Variável de ambiente | Finalidade |
| --- | --- |
| `ConnectionStrings__DefaultConnection` | Conexão ao PostgreSQL de Atendimento |
| `Jwt__Issuer`, `Jwt__Audience` e `Jwt__Key` | Validação do JWT atual de Mechanic. A chave vem da configuração do ambiente |
| `CustomerAccess__InvocationEndpoint` | Endpoint do emulador de Invoke em desenvolvimento, com padrão `http://127.0.0.1:3002` |
| `Runtime__Environment` | Em AWS, `hom` ou `prd` seleciona o alias `live` correspondente da AuthFunction |

~~~bash
dotnet run --project src/GerenciamentoMecanicaAtendimento --no-launch-profile -- --urls http://127.0.0.1:8080
~~~

Consulte `GET /health/live` para conferir o processo e `GET /health/ready` para conferir a conexão PostgreSQL.

## Cadastro e leitura

- `POST /Customers`, `GET /Customers`, `PATCH /Customers/{id}` e `DELETE /Customers/{id}` mantêm o contrato da API anterior. A consulta por `id` devolve o cadastro completo, incluindo `status`.
- `POST /Vehicles`, `GET /Vehicles`, `PATCH /Vehicles/{id}` e `DELETE /Vehicles/{id}` mantêm o contrato da API anterior. A consulta por `id` inclui `customerDocument` para conferir o vínculo. A busca por `licensePlate` normaliza a placa.
- O PATCH de cliente atualiza nome, telefone e e-mail. O PATCH de veículo atualiza marca, modelo e ano. A FK protege clientes que ainda possuem veículos.
- O cadastro, a alteração de nome ou e-mail e a revogação sincronizam o registro de acesso após a transação local. Um `503 CUSTOMER_ACCESS_SYNC_PENDING` indica que a mesma operação pode ser repetida para confirmar a sincronização.

## Testes

~~~bash
dotnet test GerenciamentoMecanicaAtendimento.slnx -c Release
~~~

Os testes HTTP com persistência usam PostgreSQL 16.15 descartável via Testcontainers. Eles aplicam o schema e os grants, executam os repositórios com as permissões de aplicação e simulam a resposta da AuthFunction. Para usar uma instância local, aponte `ATTENDANCE_TEST_DB_CONNECTION` para a conexão de inicialização de um database descartável e vazio. Defina também `ATTENDANCE_TEST_APP_DB_CONNECTION` para exercitar o papel de aplicação provisionado nesse database.

### Cobertura de linhas

Com o `dotnet-coverage` disponível e as dependências locais dos testes acima em execução, rode na raiz:

```sh
dotnet build GerenciamentoMecanicaAtendimento.slnx -c Release
dotnet-coverage collect "dotnet test GerenciamentoMecanicaAtendimento.slnx -c Release --no-build --no-restore" --settings coverage.config.xml --output artifacts/coverage/Atendimento.cobertura.xml --output-format cobertura
```

O relatório Cobertura conta as linhas executáveis e cobertas do assembly `GerenciamentoMecanicaAtendimento`.
O filtro exclui assemblies de teste e dependências externas. O código marcado como gerado também fica fora da medição.

## Consultas internas

O [OpenAPI das consultas internas](contracts/http/v1/attendance.openapi.yaml) descreve as respostas completas de clientes e veículos e o lote de placas para o Compositor. O lote aceita até 100 UUIDs, agrupa duplicatas e devolve os identificadores ausentes separadamente. Consultas individuais sem cadastro retornam uma lista vazia.
