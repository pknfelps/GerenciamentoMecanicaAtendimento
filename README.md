# Atendimento

Cadastro de clientes e veículos da oficina. A solução GerenciamentoMecanicaAtendimento.slnx contém a base executável .NET 10 da Fase 4.

## Projetos

- `src/GerenciamentoMecanicaAtendimento` — Cadastro de clientes e veículos da oficina.

## Build e execução local

Com o SDK do .NET 10 instalado, compile a solução a partir da raiz do repositório.

```bash
dotnet build GerenciamentoMecanicaAtendimento.slnx -c Release
```

Execute o serviço e consulte `GET /health/live` para conferir se o processo está rodando.

```bash
dotnet run --project src/GerenciamentoMecanicaAtendimento --no-launch-profile -- --urls http://127.0.0.1:8080
```
