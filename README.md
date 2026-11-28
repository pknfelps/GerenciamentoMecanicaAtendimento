# Atendimento

O serviço administra clientes e veículos da oficina. A solução usa .NET 10 e PostgreSQL com um database de Atendimento. O vínculo é local em `vehicles.customer_document → customers.document`.

## Build e preparação do banco

~~~bash
dotnet build GerenciamentoMecanicaAtendimento.slnx -c Release
psql -X --set=ON_ERROR_STOP=on --single-transaction --dbname=atendimento --file=sql/Init.sql
~~~

Use um database vazio e a conexão administrativa desse database para a inicialização. O SQL instala os cadastros educacionais, a FK local e o controle de revisões de acesso do cliente. Configure a conexão da aplicação para o próprio database de Atendimento.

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

Os testes HTTP com persistência usam PostgreSQL 16 descartável via Testcontainers. Para executá-los com uma instância local, aponte `ATTENDANCE_TEST_DB_CONNECTION` para um database descartável e vazio. Os testes aplicam `sql/Init.sql` nesse database e simulam a resposta da AuthFunction.
