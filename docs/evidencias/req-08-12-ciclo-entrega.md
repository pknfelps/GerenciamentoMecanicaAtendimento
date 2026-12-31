# REQ-08-12 — Evidências de entrega de Atendimento

[Manifesto local](req-08-12-ciclo-entrega.json) · [Cobertura e proveniência](req-06-08-cobertura-atual.md) · [Relatório central base integrado](https://github.com/pknfelps/GerenciamentoMecanicaInfraestrutura/blob/1dabf4a84b22e2a8fd51d4f70bc10448e08fdc01/docs/evidencias/req-06-08.md). [Relatório final do ciclo por commit](https://github.com/pknfelps/GerenciamentoMecanicaInfraestrutura/blob/152c4faa58f69d7be21559b6a168848a7f6d51fc/docs/evidencias/req-08-12.md). O commit está preparado localmente; o link ficará acessível após push e deve ser integrado antes da publicação.

## Deploy efetivamente avaliado em Hom

| Componente | Commit implantado | Digest | Deployment / execução |
| --- | --- | --- | --- |
| atendimento | `67500799c57d05e8e0c11e3aec9cc2012e6ad271` | `sha256:41582e7963c5f77bf3a9cf53b069e5f4b784f68b1cfdd06e0d62b1812ce7546d` | [atendimento/atendimento](https://github.com/pknfelps/GerenciamentoMecanicaAtendimento/actions/runs/52364007788/attempts/1) |

O manifesto registra os links reais de CI, commit testado e artefato de cobertura do recibo de cada deploy. O pacote de cobertura separado usa a fonte já conferida na REQ-06-08: `7ff70d8dc8e0178b9d5adf062df007c29e07c4b4`. Em Pagamento a CI citada pelo último deploy é posterior à CI preservada no pacote de cobertura; os dois SHAs e as métricas permanecem separados. Não se declara que são a mesma execução.

BDD integrado [52976524093](https://github.com/pknfelps/GerenciamentoMecanicaInfraestrutura/actions/runs/52976524093): **2/2 aprovados**, com Mercado Pago simulado. Pagamento foi restaurado para Staging ao final; sua revisão de Deployment mudou de 3 para 4, mantendo a imagem do rollout. O ambiente foi descartado posteriormente. Estes são resultados anteriores, sem nova execução ou cobrança nesta preparação.

Candidato integrado antes desta alteração documental: `eb77851af96c851fdac52d2f9ed4cef04ca26c0a`. Os inputs de cobertura continuam equivalentes; as diferenças adicionais desde o candidato da REQ-06-08 são README/docs, listadas no manifesto. O SHA da futura tag permanece **a selecionar**, sem confundir candidato com revisão implantada. Nova validação remota que exigisse subir Hom está formalmente dispensada pelo usuário; testes locais por alteração de código continuam pertinentes.

## Anexos locais e publicação

| Arquivo | SHA-256 | Diretório |
| --- | --- | --- |
| `evidence-atendimento-hom-2026-12-31.zip` | `28dc1c3ae41fbefcc9e38c051a0f418461ed7e3841ebe1e0f0fc4111778ddcda` | `artifacts/req-08-12/release-assets/` |
| `coverage-atendimento-7ff70d8dc8e0178b9d5adf062df007c29e07c4b4.zip` | `e081eb8fd3da39058ff4375b91ba9a3e5d77cf2793d5a8803dd23ab626f1ce28` | `artifacts/req-06-08/release-assets/` |

Cópias locais no proprietário e em Infraestrutura; cada ZIP tem sidecar `.sha256`. Binários ignorados pelo Git. O pacote de entrega conserva recibos originais de deploy com hashes/origem; o de cobertura conserva os relatórios/TRXs e sua proveniência. As URLs de Actions são históricas e os artefatos podem expirar; os ZIPs locais preservam seus bytes.

Próxima etapa: integrar documentação, aprovar versão/SHAs, criar tags/releases **somente quando autorizado**, anexar os dois ZIPs e sidecars e preencher URLs reais no manifesto/README. Release e downloads estão `null`; não há link fictício nem publicação realizada. O relatório e anexo centrais de Infraestrutura devem ser vinculados pela URL imutável da publicação. O README aponta para esta preparação enquanto isso.
