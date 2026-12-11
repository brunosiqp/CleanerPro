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

O instalador e o `.exe` das releases **não têm assinatura digital**. Confira o hash SHA-256 de cada um com o
`SHA256SUMS.txt` publicado na release (`Get-FileHash .\CleanerPro.exe`) ou compile a partir do código-fonte.

## Instalador

O instalador é por conta e não pede administrador: o programa fica em `%LOCALAPPDATA%\Programs\CleanerPro`, uma pasta
em que a sua própria conta pode escrever, como acontece com o `.exe` portátil guardado em Downloads. Como o CleanerPro
pede elevação ao abrir, um programa malicioso que já esteja rodando na sua conta poderia trocar esse arquivo e esperar
você aprovar o UAC. Confira o nome do programa na janela do UAC e, em máquinas compartilhadas ou administradas, prefira
guardar o `.exe` portátil em uma pasta em que só administradores escrevem.

## Reportando uma vulnerabilidade

Se você encontrou uma falha de segurança (por exemplo, um caminho que escapa do SafetyGuard, escalonamento de privilégio
ou exclusão fora do escopo), **não abra uma issue pública**. Use o
[relato privado de vulnerabilidades do GitHub](https://github.com/brunosiqp/CleanerPro/security/advisories/new)
ou fale com o autor pelo [LinkedIn](https://www.linkedin.com/in/bruno-siqueira-b81312230/).

Inclua a versão, os passos para reproduzir e o impacto. A resposta é feita em melhor esforço.

## Versões suportadas

Apenas a versão mais recente recebe correções.
