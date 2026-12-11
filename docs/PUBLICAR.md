# Como publicar uma versão

O CI compila, testa, gera os arquivos e testa o instalador, mas **não publica nada**: não cria release, não cria tag e
não faz commit. Quem publica é o autor, com o `gh`, a partir dos arquivos que o CI gerou para a tag.

## Arquivos de uma release

| Arquivo | Conteúdo |
|---|---|
| `CleanerPro-Setup-<versão>-x64.exe` | Instalador (Inno Setup): por conta, sem administrador, com atalho no Menu Iniciar e desinstalador. |
| `CleanerPro.exe` | Executável único portátil (o mesmo que o instalador coloca na máquina). |
| `SHA256SUMS.txt` | Uma linha `<sha256>  <arquivo>` para cada um dos dois, com final de linha LF. |

## Passo a passo

1. Atualize a versão em `src/CleanerPro/CleanerPro.csproj` (`<Version>`) e em `src/CleanerPro/app.manifest`, e escreva a
   seção da versão no `CHANGELOG.md`. Commit: `Versão X.Y.Z: resumo`.
2. Envie o commit e a tag:

   ```bat
   git push origin main
   git tag vX.Y.Z
   git push origin vX.Y.Z
   ```

3. Espere o CI da tag terminar. Ele falha se a tag não bater com a `<Version>` do projeto.

   ```bat
   gh run list --workflow ci.yml --branch vX.Y.Z --limit 1
   gh run watch <id da execução> --exit-status
   ```

4. Baixe os arquivos dessa execução, confira e gere as notas:

   ```bat
   gh run download <id da execução> --name CleanerPro-X.Y.Z --dir dist
   powershell -ExecutionPolicy Bypass -File tools\installer\notas-da-release.ps1 -Dir dist
   ```

   O script confere que a pasta tem os três arquivos da versão do projeto e que os hashes batem com o
   `SHA256SUMS.txt`, e grava `dist\notas-da-release.md` (seção do `CHANGELOG.md` mais o bloco de download).
   Antes de rodar, apague a pasta `dist` de uma versão anterior, se existir.

5. Crie a release:

   ```bat
   gh release create vX.Y.Z dist\CleanerPro-Setup-X.Y.Z-x64.exe dist\CleanerPro.exe dist\SHA256SUMS.txt --title "CleanerPro vX.Y.Z" --notes-file dist\notas-da-release.md --verify-tag
   ```

O aviso de versão nova do app lê a última release publicada; por isso a release só deve ser criada com os arquivos já
anexados (o comando acima faz as duas coisas de uma vez).

## Gerar os arquivos na sua máquina

Serve para testar o instalador antes de criar a tag. Precisa do .NET 8 SDK e do
[Inno Setup](https://jrsoftware.org/isinfo.php) 6.3 ou mais novo.

```bat
publicar.bat
powershell -ExecutionPolicy Bypass -File tools\installer\empacotar.ps1
```

Os três arquivos saem em `dist`. Os da release devem ser os do CI, que passaram pelo teste de instalação.

## O que o CI testa no instalador

O script `tools/installer/testar-instalacao.ps1` roda só no GitHub Actions (ele se recusa a rodar em outro lugar, porque
instala e desinstala o programa de verdade):

- instala em modo silencioso (`/VERYSILENT /CURRENTUSER`), sem elevação;
- confere o executável em `%LOCALAPPDATA%\Programs\CleanerPro`, o atalho do Menu Iniciar e a entrada de
  desinstalação em `HKCU` (nome, versão, editor, endereço, ícone), e que nada foi para `HKLM` nem para `Program Files`;
- abre o executável instalado com `--demo --exit` e espera ele sair com código 0;
- desinstala em modo silencioso e confere que executável, pasta, atalho e entrada sumiram.

O modo silencioso existe para esse teste. O instalador não tem telas de oferta nem componentes opcionais além do
atalho na área de trabalho, que vem desmarcado.
