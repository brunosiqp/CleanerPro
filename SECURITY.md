# Política de segurança

## O que você precisa saber antes de usar

O CleanerPro **roda como administrador** (o manifesto pede elevação via UAC) e **apaga arquivos**: temporários, caches,
Lixeira, e, com a opção "Todos os usuários", dados de cache de outras contas locais. Para reduzir o risco:

- ele analisa antes de limpar e pede confirmação;
- bloqueia pastas protegidas (SafetyGuard) e nunca segue links/junções;
- não toca em Documentos, Desktop, Downloads, senhas, histórico e favoritos dos navegadores.

Mesmo assim, o uso é por sua conta e risco. Revise a lista antes de confirmar e prefira criar o ponto de restauração
opcional. `DISM /ResetBase` é irreversível.

## Binário não assinado

O `.exe` das releases **não tem assinatura digital**. Confira o hash SHA-256 publicado em cada release
(`Get-FileHash .\CleanerPro.exe`) ou compile a partir do código-fonte.

## Reportando uma vulnerabilidade

Se você encontrou uma falha de segurança (por exemplo, um caminho que escapa do SafetyGuard, escalonamento de privilégio
ou exclusão fora do escopo), **não abra uma issue pública**. Use o
[relato privado de vulnerabilidades do GitHub](https://github.com/brunosiqp/CleanerPro/security/advisories/new)
ou fale com o autor pelo [LinkedIn](https://www.linkedin.com/in/bruno-siqueira-b81312230/).

Inclua a versão, os passos para reproduzir e o impacto. A resposta é feita em melhor esforço.

## Versões suportadas

Apenas a versão mais recente recebe correções.
