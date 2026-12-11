<div align="center">

<img src="src/CleanerPro/Assets/logo.png" alt="CleanerPro" width="96">

# CleanerPro

**Limpeza de disco para Windows que mede antes de apagar e nunca toca no que é seu.**

[![CI](https://github.com/brunosiqp/CleanerPro/actions/workflows/ci.yml/badge.svg)](https://github.com/brunosiqp/CleanerPro/actions/workflows/ci.yml)
[![Versão](https://img.shields.io/github/v/release/brunosiqp/CleanerPro?label=vers%C3%A3o)](https://github.com/brunosiqp/CleanerPro/releases/latest)
![.NET 8](https://img.shields.io/badge/.NET-8-512BD4)
![Windows 10/11](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4)
[![Licença](https://img.shields.io/github/license/brunosiqp/CleanerPro)](LICENSE)

</div>

## Capturas de tela

Tiradas no modo demonstração (`CleanerPro.exe --demo`): os discos, as contas e o histórico são fictícios.

<p align="center"><img src="docs/img/visao-geral.png" width="800" alt="Visão geral após a análise"></p>
<p align="center"><img src="docs/img/revisao.png" width="800" alt="Revisão: discos e categorias"></p>
<p align="center"><img src="docs/img/historico.png" width="800" alt="Histórico de limpezas"></p>

CleanerPro é a evolução do `Ultimate_Cleaner.bat` (v4.1) para um aplicativo **C# / WPF (.NET 8)** com interface
moderna, **análise antes da limpeza** e um motor mais seguro e abrangente. Vem como instalador ou como um único `.exe`
portátil; nos dois casos, sem instalar o .NET.

## O que limpa

49 categorias, agrupadas. Programas que não estão instalados ficam ocultos automaticamente.

| Grupo | Exemplos |
|---|---|
| **Sistema** | TEMP do usuário e do Windows, miniaturas, INetCache, shaders DirectX, relatórios de erro, despejos de memória, logs com mais de 7 dias, logs do IIS com mais de 14 dias, Lixeira, cache de DNS |
| **Navegadores** | Chrome, Edge, Brave, Vivaldi, Opera, Opera GX, Bonnie Browser e Firefox, em todos os perfis, incluindo caches de shader |
| **Aplicativos** | Discord, Teams (clássico e novo), Spotify, Steam (inclusive bibliotecas de jogos em outros discos), Epic Games, Battle.net, EA app, Ubisoft Connect, GOG Galaxy, Riot, Roblox, Minecraft, Zoom, VS Code, Cursor, Postman, Slack, cache de mídia Adobe (avançado) |
| **GPU** | Caches de shader NVIDIA, AMD e Intel |
| **Windows Update** | Download do Windows Update, Delivery Optimization, DISM `/StartComponentCleanup` e, como item avançado, `/ResetBase` |
| **Desenvolvimento** | Caches de NuGet, npm, pip e Yarn |

**Modos:** *Rápida* (temporários, miniaturas, Lixeira, DNS e navegadores), *Completa* (Rápida mais Windows Update, DISM,
logs, despejos, aplicativos e GPU) e *Personalizada*. Itens **Avançados** nunca são marcados automaticamente.

## Segurança

- **Analisar primeiro:** cada categoria é medida em modo simulação; nada é apagado sem confirmação.
- **Nunca segue links/junções:** remove só o link, nunca o destino.
- **SafetyGuard:** bloqueia a raiz do disco, Windows, Program Files, perfis, Documentos, Desktop, Downloads, Imagens etc.,
  e qualquer pasta que contenha uma delas.
- **Logs do IIS e do HTTP.sys:** só a categoria *Logs do IIS* (modo Completa) os apaga, e apenas arquivos de log com mais de 14 dias.
  Nenhuma outra categoria os toca. Se a sua política de auditoria exige mais tempo, desmarque o item.
- **Preserva dados pessoais:** senhas, histórico, cookies e favoritos dos navegadores não são tocados.
- **Bonnie Browser:** só as pastas de cache conhecidas de `%APPDATA%\Bonnie` (páginas, código e shaders, em todos os perfis
  e partições). O cofre, os bancos de dados, a sessão salva, os cookies e as extensões ficam na mesma pasta e nunca entram.
- **Arquivos em uso** são preservados e contados à parte.
- **Filtro de 24 h:** temporários recentes (por exemplo, de uma instalação em andamento) são mantidos.
- **Serviços religados** (`finally`) mesmo em erro, cancelamento ou ao fechar o app.
- **Ponto de restauração** opcional antes de limpar.
- ⚠️ DISM `/ResetBase` é irreversível: as atualizações instaladas deixam de poder ser desinstaladas. Por isso é avançado e opt-in.

Veja também a [política de segurança](SECURITY.md).

## Todos os usuários

Com a opção **Todos os usuários** (ligada por padrão), cada categoria por usuário é aplicada a **todas as contas locais**:
TEMP, miniaturas, caches de navegadores e aplicativos, caches de GPU, relatórios de erro e a **Lixeira de cada conta**.
As contas vêm da lista oficial do Windows (`ProfileList` no registro); perfis temporários, pools do IIS e contas de sistema
são ignorados. As pastas pessoais de todas as contas ficam protegidas, e o relatório lista as contas incluídas.
Contas com sessão aberta podem ter arquivos em uso; eles são preservados.

## Vários discos

O CleanerPro enxerga todos os discos do computador: HDs e SSDs internos, discos externos que o Windows trata como
fixos e pendrives (marcados como "removíveis"). Na tela **Revisão** cada disco aparece com letra, nome, uso e espaço livre.
Os fixos vêm marcados; a mesma análise e a mesma limpeza valem para todos os marcados. Dá para excluir um disco
(ou incluir um pendrive) com um clique, ou pela paleta `Ctrl+K`.

- **Lixeira** de cada disco marcado, da sua conta e das demais.
- **Bibliotecas Steam** em qualquer disco: só shaders compilados e temporários (`steamapps\shadercache` e `steamapps\temp`).
- Contas cujo perfil fica em outro disco entram quando esse disco está marcado.
- O **SafetyGuard** protege `Windows`, `Program Files`, `Users`, `ProgramData` e `System Volume Information` em qualquer disco.
- **Pastas `Temp` e `tmp` na raiz** de cada disco, só o que está parado há mais de 7 dias (avançado).
- **Sobras do Windows:** `Windows.old` (os documentos em `Windows.old\Users` são preservados), `$WINDOWS.~BT` e fragmentos do CHKDSK (avançado).
- **Outro Windows em outro disco** (disco antigo ou dual boot): temporários, downloads de atualização e despejos (avançado).
- **Caches movidos** de npm, pip, Yarn e NuGet por variável de ambiente.
- O relatório mostra o espaço livre de cada disco antes e depois.

Fora do que está listado, o app não apaga arquivos de um disco de dados: não há busca genérica por "lixo".

## Atalhos e paleta de comandos

| Atalho | Ação |
|---|---|
| `Ctrl+K` | Paleta de comandos |
| `F5` | Analisar |
| `Ctrl+Enter` | Limpar agora |
| `Ctrl+1` / `Ctrl+2` / `Ctrl+3` | Visão geral / Revisão / Histórico |
| `Esc` | Fecha a paleta ou a janela de diálogo |

Na **paleta (Ctrl+K)** você executa ações, troca de modo, liga opções e inclui ou exclui qualquer categoria pelo nome
(digite "chrome", por exemplo).

## Baixar e usar

Na [página de releases](https://github.com/brunosiqp/CleanerPro/releases/latest) há dois jeitos de ter o CleanerPro
(Windows 10/11 de 64 bits). É o mesmo programa nos dois:

| Arquivo | O que é |
|---|---|
| `CleanerPro-Setup-<versão>-x64.exe` | **Instalador.** Instala só para a sua conta, sem pedir administrador, com atalho no Menu Iniciar e desinstalador. |
| `CleanerPro.exe` | **Portátil.** Um único arquivo: é só baixar e abrir, de qualquer pasta ou pendrive. |
| `SHA256SUMS.txt` | Hashes SHA-256 dos dois arquivos, para conferência. |

1. Baixe o instalador ou o `CleanerPro.exe`.
2. (Opcional) confira o hash: `Get-FileHash .\CleanerPro.exe` (ou o nome do instalador) e compare com a linha do
   arquivo no `SHA256SUMS.txt`.
3. Execute. O app pede permissão de administrador (UAC) ao abrir, necessária para limpar pastas do sistema e de outras contas.
4. Clique em **Analisar**, revise e depois em **Limpar**.

### Instalador

- Instala em `%LOCALAPPDATA%\Programs\CleanerPro`, só para a conta atual. A instalação não pede administrador;
  quem pede é o programa, ao abrir.
- Cria o atalho no Menu Iniciar (o da área de trabalho é opcional e vem desmarcado), o desinstalador e a entrada em
  **Configurações → Aplicativos → Aplicativos instalados**.
- Não instala mais nada: sem programas de terceiros, sem serviços, sem iniciar com o Windows.
- Para atualizar, rode o instalador da versão nova por cima; ele substitui a anterior.
- Para remover, use **Aplicativos instalados** ou "Desinstalar" no Menu Iniciar. Os relatórios e logs em
  `%LOCALAPPDATA%\CleanerPro` são seus e ficam; apague a pasta se não quiser guardá-los.

### Aviso do SmartScreen

O instalador e o `.exe` **não são assinados digitalmente**. Por isso o Windows SmartScreen pode mostrar "O Windows
protegeu o seu PC". Clique em **Mais informações → Executar assim mesmo**, se você confia na origem. Se preferir não
confiar em um binário pronto, [compile você mesmo](#compilar): o código inteiro está aqui.

### Atualizações

Ao abrir, o CleanerPro consulta a [última release](https://github.com/brunosiqp/CleanerPro/releases/latest) no GitHub. Se houver
versão mais nova, aparece **"Nova versão X disponível · Baixar"** na barra inferior; o clique abre a página da release (o app
não se atualiza sozinho). Quem usa o instalador baixa o instalador novo e roda por cima; quem usa o portátil troca o
`CleanerPro.exe`. Nada do seu computador é enviado, e sem internet nada acontece. Para desligar, defina a variável de
ambiente `CLEANERPRO_NO_UPDATE_CHECK=1`. Também dá para verificar a qualquer momento pela paleta (`Ctrl+K` → "Verificar atualizações").

## Compilar

Requer o [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```bat
dotnet run --project src\CleanerPro
```

Para gerar o `.exe` único e autocontido (mesmo comando da release):

```bat
publicar.bat
```

Para gerar também o instalador e o `SHA256SUMS.txt` (pasta `dist`), com o [Inno Setup](https://jrsoftware.org/isinfo.php)
6.3 ou mais novo instalado:

```bat
powershell -ExecutionPolicy Bypass -File tools\installer\empacotar.ps1
```

O passo a passo de uma versão nova está em [docs/PUBLICAR.md](docs/PUBLICAR.md).

Também abre no Visual Studio 2022 pelo `CleanerPro.sln`. Os testes do motor (112) rodam em qualquer sistema:

```bat
dotnet run --project tests/CleanerPro.CoreTests -c Release
```

> Alguns testes criam links simbólicos; no Windows isso exige o Modo de Desenvolvedor ou um terminal como administrador.

### Estrutura

```
src/CleanerPro/        aplicativo WPF
├── Core/              motor de limpeza (sem dependência de UI); CategoryCatalog.cs é onde se adicionam alvos
├── ViewModels/        MVVM
├── Views/ Controls/   telas e controles (DiskSunburst, AnimatedNumber...)
└── Themes/ Assets/    estilos, ícone e logo
tests/CleanerPro.CoreTests   testes do motor
tools/XamlCheck              valida valores do XAML contra o WPF
tools/installer              instalador (Inno Setup), SHA256SUMS.txt e notas da release
docs/                        histórico, como publicar uma versão e o .bat original (v4.1)
```

## Histórico

Veja o [CHANGELOG](CHANGELOG.md) e o [histórico detalhado](docs/HISTORICO.md).

## Créditos

Desenvolvido por **Bruno Siqueira** · [GitHub](https://github.com/brunosiqp) · [LinkedIn](https://www.linkedin.com/in/bruno-siqueira-b81312230/)

---

## English summary

**CleanerPro** is a professional disk cleaner for Windows 10/11 built with C# / .NET 8 / WPF. It *analyzes before it
deletes*, shows how much each of its 49 categories can free (system temp, browser caches, apps, GPU shader caches,
Windows Update, dev caches), and never follows junctions or touches personal folders, browser passwords, history or
files in use. An "All users" option cleans every local account. Features a command palette (`Ctrl+K`), keyboard
shortcuts, and ships as a per-user installer or a single self-contained portable `.exe`.

**Download** from [Releases](https://github.com/brunosiqp/CleanerPro/releases/latest): `CleanerPro-Setup-<version>-x64.exe`
(installer: current user only, no administrator rights to install, Start Menu shortcut, uninstaller, nothing else
bundled) or `CleanerPro.exe` (portable). The executables are **not code-signed**, so SmartScreen may warn you; verify
them against `SHA256SUMS.txt` or build from source (`dotnet run --project src\CleanerPro`, .NET 8 SDK). It runs as administrator and deletes files, so please read the [security policy](SECURITY.md).
