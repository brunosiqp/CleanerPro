# Changelog

Todas as mudanças relevantes do CleanerPro estão neste arquivo.

O formato segue o [Keep a Changelog](https://keepachangelog.com/pt-BR/1.1.0/) e o projeto adota o
[Versionamento Semântico](https://semver.org/lang/pt-BR/).

> As versões 5.0.0 a 5.1.2 foram numeradas retroativamente, para organizar o histórico: durante o
> desenvolvimento só a versão do assembly mudou. A partir da 5.1.3 o número do executável segue este arquivo.
> A origem do projeto é o `Ultimate_Cleaner.bat` v4.1, guardado em [`docs/legado/`](docs/legado/Ultimate_Cleaner_v4.1.bat).

## [Não lançado]

## [5.7.0] - 2026-12-17

Correções para a limpeza que "travava" em servidores (relato do NOC) e para a tela parada sem explicar a espera.

### Added
- **Sinal de vida durante a análise e a limpeza:** a tela mostra há quanto tempo a etapa está rodando, quantos itens já foram verificados e o tempo total, e o título diz em qual etapa está ("Limpando · etapa 4 de 9").
- **Aviso de espera:** se nada mudar por 20 segundos, aparece um aviso explicando o motivo (etapa sabidamente demorada ou Windows lento para responder) e pedindo para não fechar o programa. Depois de 15 minutos parado (45 nas etapas longas, como o DISM), o aviso sugere cancelar e enviar o arquivo de log.
- **Previsão antes de começar:** a confirmação lista as etapas demoradas e quanto costumam levar (DISM, Windows.old, serviços do Windows Update) e avisa quando há muitas contas na máquina.
- Durante as etapas longas, o motivo da demora fica visível abaixo da barra.
- Progresso no ícone da barra de tarefas do Windows (amarelo enquanto espera o Windows responder), para acompanhar com a janela minimizada.

### Changed
- A barra anda dentro de cada categoria, pasta por pasta (ex.: "Temporários dos usuários · pasta 37 de 212"), em vez de ficar parada até a categoria inteira acabar. Com "todos os usuários" num servidor, eram centenas de pastas sem nenhum avanço na tela.
- Religar os serviços do Windows Update e medir o espaço liberado no fim agora aparecem na tela ("Finalizando · Religando o serviço…"); antes a barra ficava em 100% sem explicação por até 2 minutos.
- O log registra quanto tempo cada categoria levou.
- O DISM deixou de repetir o aviso de duração (aparecia como nota e de novo na tela).

### Fixed
- **Janela travando com muitas contas:** cada pasta vazia de cada conta virava uma linha na lista de Atividade, e milhares de linhas deixavam a janela sem responder. Pastas vazias agora vão só para o arquivo de log, e a lista recebe as linhas em lotes, abaixo da prioridade de cliques e desenho.
- **Travamento ao ler os discos:** o app perguntava se unidades de rede e leitores de CD estavam prontos antes de descartá-las; com uma unidade de rede desconectada isso podia prender o app por muito tempo, ao abrir e no começo e no fim da limpeza.
- Ao abrir num servidor com muitas contas, os discos eram relidos uma vez por conta para decidir quais categorias aparecem; agora são lidos uma vez.
- O caminho exibido na tela era o último arquivo da etapa anterior até chegar um novo; no DISM, que não informa arquivos, ele ficava ali a etapa toda e parecia que o app tinha travado nele.
- Pastas grandes e pastas só com arquivos recentes não mostravam atividade enquanto eram percorridas.

## [5.6.0] - 2026-12-11

### Added
- **Instalador para Windows** (`CleanerPro-Setup-<versão>-x64.exe`): instala só para a conta atual, sem pedir administrador, com atalho no Menu Iniciar, desinstalador e entrada em "Aplicativos instalados". Não instala mais nada. O `CleanerPro.exe` portátil continua sendo publicado.
- **Cache do Bonnie Browser** (grupo Navegadores, modo Rápida): páginas, código e shaders de todos os perfis e partições em `%APPDATA%\Bonnie`. Cofre, bancos de dados, sessão salva, cookies, armazenamento local e extensões nunca são tocados.
- `SHA256SUMS.txt` em cada release, com o hash do instalador e do portátil.
- O CI gera o instalador, instala em modo silencioso, confere o atalho e a entrada de desinstalação, abre o executável instalado em modo demonstração e desinstala.
- Modo demonstração: `--exit` fecha o app assim que a janela abre (usado pelo teste do instalador), e o Bonnie Browser aparece na lista em qualquer máquina.

### Changed
- A release passa a ser criada pelo autor (`gh release create`) com os arquivos gerados e testados pelo CI; o CI não publica mais nada. Passo a passo em `docs/PUBLICAR.md`.
- O hash publicado mudou de `CleanerPro.exe.sha256` para `SHA256SUMS.txt`.

## [5.5.0] - 2026-12-08

### Added
- Caches e logs de Riot (Riot Client, League of Legends, VALORANT), Roblox, Minecraft, Zoom, Cursor e Postman; cache de mídia Adobe (avançado, nunca vem marcado).
- Steam: logs, despejos e cache de páginas do programa em qualquer disco. Discord PTB e Canary.
- **Logs do IIS com mais de 14 dias** (sites, FTP, HTTPERR e rastreamento de falhas), nos locais padrão e nos configurados no IIS. Entra no modo Completa; apaga só arquivos de log e mantém as pastas. As demais categorias nunca tocam nesses logs.

## [5.4.0] - 2026-12-07

### Added
- **Mais limpeza em todos os discos:** pastas `Temp`/`tmp` na raiz, sobras de instalações do Windows (`Windows.old` sem a pasta `Users`, `$WINDOWS.~BT`, fragmentos do CHKDSK) e temporários de outro Windows instalado em outro disco. Os três são avançados e nunca vêm marcados.
- Caches das lojas Epic Games, Battle.net, EA app, Ubisoft Connect (em qualquer disco) e GOG Galaxy.
- Caches de npm, pip, Yarn e NuGet movidos de lugar por variável de ambiente.

## [5.3.0] - 2026-12-04

### Added
- **Aviso de versão nova:** ao abrir, o app consulta a última release do GitHub e, se houver uma mais nova, mostra "Nova versão X disponível · Baixar" na barra inferior (abre a página da release). Dá para dispensar o aviso e para verificar de novo pela paleta Ctrl+K ("Verificar atualizações"). Só lê a API pública, sem enviar dados; sem internet nada acontece. Para desligar: variável de ambiente `CLEANERPRO_NO_UPDATE_CHECK=1`.
- O workflow de release falha se a tag não bater com a `<Version>` do projeto (evita um aviso de atualização que nunca some).

### Fixed
- README: contagem de testes do motor atualizada.

## [5.2.0] - 2026-12-04

### Added
- **Relatório anônimo:** botão "Anônimo" no Histórico e na tela de resultado gera uma cópia (TXT e JSON, em `RelatoriosAnonimizados`) sem nome do computador, dos usuários, dos discos e dos caminhos, para compartilhar.
- **Modo demonstração** (`CleanerPro.exe --demo`): discos e contas fictícios e histórico de exemplo, usado nas capturas de tela. Não toca na máquina.
- Testes da interface: `tests/CleanerPro.UiTests` instancia o ViewModel e confere totais, seleção de discos, confirmação e relatório anônimo.
- CI roda os testes da interface e o `XamlCheck`; o workflow de release assina o `.exe` quando houver certificado (ver `docs/ASSINATURA.md`).
- **Vários discos:** o app lista todos os discos do computador (HDs e SSDs internos ou externos, e pendrives como
  "removíveis") e aplica a mesma análise e limpeza a todos os que estiverem marcados. Discos fixos vêm marcados;
  removíveis, não. Pelo menos um disco fica sempre marcado.
- Lista de discos na tela de Revisão (letra, nome, uso e espaço livre) e itens "Incluir/Excluir disco" na paleta Ctrl+K.
- Categoria **Steam: bibliotecas em todos os discos**: limpa `steamapps\shadercache` e `steamapps\temp` das
  bibliotecas de cada disco (lidas de `libraryfolders.vdf`). Jogos, saves e downloads em andamento não são tocados.
- Relatório com o espaço livre de cada disco antes e depois. Relatórios antigos continuam abrindo.
- Testes de seleção de discos, proteção por disco e descoberta de bibliotecas Steam.

### Changed
- A tela de Revisão ganhou uma faixa de discos e a coluna de opções passou a rolar quando a janela é baixa.
- A Lixeira é esvaziada disco a disco (conta atual e demais contas), respeitando os discos marcados.
- Os totais da Visão geral somam os discos marcados, em vez de mostrar só o disco do sistema.
- O SafetyGuard passou a proteger `Windows`, `Program Files`, `Users`, `ProgramData`, `System Volume Information`
  e similares em qualquer disco, não só no do sistema (outra instalação do Windows, por exemplo).
- Os testes pulam os casos de link simbólico quando o Windows não dá privilégio para criá-los (antes, quebravam).

## [5.1.3] - 2026-12-02

### Changed
- Rodapé enxuto: mostra só "CleanerPro 5.1" e os ícones do GitHub e do LinkedIn. Clicar no nome abre a janela "Sobre".
- Organização do projeto: testes em `tests/`, verificador de XAML em `tools/`, histórico e `.bat` original em `docs/`.

## [5.1.2] - 2026-12-02

### Fixed
- Em servidores com muitas contas, a confirmação listava dezenas de "contas" e os botões saíam da tela. A caixa agora
  tem altura máxima, com avisos rolando e botões fixos no rodapé (o resumo final também).
- Perfis que não são de pessoas eram tratados como contas. A varredura de `C:\Users` só entra se o registro não puder
  ser lido, e são descartados perfis temporários (`TEMP`, `TEMP.DOMINIO.nnn`), pools do IIS, perfis especiais e pastas sem `AppData`.

### Changed
- A lista de contas virou um resumo ("3 nomes e mais N"); a lista completa fica no tooltip da opção.

## [5.1.1] - 2026-12-02

### Added
- Janela "Sobre" animada, com mini gráfico do logo, versão, destaques em cascata e botões de GitHub e LinkedIn do autor.
- Ícones do GitHub e do LinkedIn no rodapé.
- Itens "Sobre", "GitHub do autor" e "LinkedIn do autor" na paleta de comandos.

### Changed
- Links abrem no navegador sem herdar o modo administrador (passam pelo `explorer.exe`).

## [5.1.0] - 2026-12-01

### Changed
- A categoria de temporários por conta foi absorvida por "Temporários dos usuários" (opção **Todos os usuários**). Com isso o catálogo foi de 32 para 31 categorias; a Steam
  de todos os discos (versão não lançada abaixo) o devolve a 32.

### Added
- Opção **Todos os usuários** (ligada por padrão): as categorias por usuário valem para cada conta local, incluindo
  TEMP, navegadores, aplicativos, miniaturas, caches de GPU e relatórios de erro.
- Resolução de caminhos por conta (`%LOCALAPPDATA%`, `%APPDATA%`, `%USERPROFILE%` e `%TEMP%`).
- Contas lidas da lista oficial do Windows (`ProfileList` no registro).
- Limpeza da Lixeira de cada conta (`$Recycle.Bin\<SID>`), mexendo só nos itens `$R*` e `$I*`.
- Relatório com a lista das contas limpas.
- Barra de status com administrador, número de contas e autoria.
- Metadados do `.exe`: autor, empresa e copyright.

### Changed
- As pastas pessoais de todas as contas passaram a ser protegidas pelo SafetyGuard.

## [5.0.4] - 2026-11-30

### Changed
- Nome definitivo **CleanerPro** em tudo: projeto, namespaces, executável, janela, relatórios, mutex e pasta de dados
  (`%LOCALAPPDATA%\CleanerPro`).

### Added
- Migração automática da pasta de dados antiga na primeira abertura; relatórios antigos continuam abrindo.

## [5.0.3] - 2026-11-30

### Added
- Ferramenta `tools/XamlCheck`, que valida os valores do XAML contra os assemblies do WPF.

### Fixed
- O app fechava ao abrir com erro de `TypeConverterMarkupExtension`, causado por `FontWeight="SemiLight"`
  (inexistente no WPF); trocado por `Light`.
- A mensagem de erro mostra a causa real, a linha do XAML e o caminho do `erros.log`.
- Se a janela não abre, o app avisa e encerra, em vez de ficar rodando invisível.

## [5.0.2] - 2026-11-30

### Added
- Paleta de comandos (`Ctrl+K`) com ações, modos, opções e inclusão/exclusão de qualquer categoria pelo nome.
- Atalhos: `F5`, `Ctrl+Enter`, `Ctrl+1/2/3` e `Esc`.
- `DiskSunburst`: gráfico radial do disco, com uso no anel externo, categorias coloridas por grupo no interno,
  varredura giratória na análise, segmentos que crescem ao vivo e anel de progresso na limpeza.
- Visão geral com narrativa por estado, revisão com mini gráfico da seleção e histórico com gráfico de barras.
- Animações: números que contam até o valor, transições de tela, listas em cascata, barras que crescem, controles
  animados e luz ambiente que "respira".

### Changed
- Interface redesenhada; a navegação virou uma pílula na barra de título com indicador deslizante (efeito mola).

## [5.0.1] - 2026-11-30

### Added
- Ícone do aplicativo (anel de disco verde com brilho, de 16 a 256 px).

### Changed
- Visual mais sóbrio: paleta neutra com um único acento verde, sem degradês, e lista de categorias em formato de tabela.
- Tamanho inicial da janela proporcional à tela (escala de 125%/150% e notebooks).

### Fixed
- A janela maximizada saía da tela, cortando o topo e o rodapé. Agora trata `WM_GETMINMAXINFO` e respeita a área de trabalho.

## [5.0.0] - 2026-11-29

Reescrita completa do `Ultimate_Cleaner.bat` v4.1 como aplicativo **.NET 8 + WPF**.

### Added
- **Analisar antes de limpar:** cada categoria é medida em modo simulação antes de qualquer exclusão.
- `FileSweeper`: varredura própria que nunca segue junções/links simbólicos, preserva a pasta raiz e conta arquivos
  em uso e sem permissão.
- Filtro de 24 horas para preservar temporários recentes.
- `SafetyGuard`: bloqueia a raiz do disco, Windows, Program Files, perfis, Documentos, Desktop, Downloads e
  qualquer pasta que contenha uma delas.
- Serviços do Windows Update religados num `finally`, também em erro ou cancelamento.
- Lixeira via `SHEmptyRecycleBin` e DNS via `DnsFlushResolverCache`, com fallback para `ipconfig`.
- DISM com progresso em tempo real e espaço medido pela diferença no disco.
- Ponto de restauração opcional.
- Catálogo de 32 categorias: navegadores (Chrome, Edge, Brave, Vivaldi, Opera, Opera GX e Firefox, todos os perfis),
  aplicativos (Discord, Teams, Spotify, Steam, VS Code e Slack), GPU (NVIDIA, AMD e Intel), sistema, Windows Update
  e desenvolvimento (NuGet, npm, pip e Yarn).
- Detecção: categorias de programas não instalados ficam ocultas.
- Log por sessão, relatórios TXT e JSON e histórico em `%LOCALAPPDATA%`.
- Interface escura com menu lateral, modos Rápida/Completa/Personalizada, confirmação e resumo final.
- Executável único e autocontido (não precisa instalar o .NET), com manifesto que pede administrador.

### Fixed
- Com o filtro de 24h ligado, pastas vazias nunca eram removidas, porque apagar o conteúdo altera a data de
  modificação da pasta. Pastas passaram a usar a data de criação.

## Origem: v4.1 (`Ultimate_Cleaner.bat`)

Script `.bat` com menu no console. Limpeza **rápida** (TEMP, Windows\Temp, TEMP dos perfis, miniaturas, D3DSCache,
WER/CrashDumps, INetCache, cache de Chrome e Edge, DNS e Lixeira) e **completa** (rápida mais
SoftwareDistribution\Download, Delivery Optimization e `DISM /StartComponentCleanup`), com log e relatório TXT.

[Não lançado]: https://github.com/brunosiqp/CleanerPro/compare/v5.6.0...HEAD
[5.6.0]: https://github.com/brunosiqp/CleanerPro/releases/tag/v5.6.0
[5.5.0]: https://github.com/brunosiqp/CleanerPro/releases/tag/v5.5.0
[5.4.0]: https://github.com/brunosiqp/CleanerPro/releases/tag/v5.4.0
[5.3.0]: https://github.com/brunosiqp/CleanerPro/releases/tag/v5.3.0
[5.2.0]: https://github.com/brunosiqp/CleanerPro/releases/tag/v5.2.0
[5.1.3]: https://github.com/brunosiqp/CleanerPro/releases/tag/v5.1.3
[5.1.2]: https://github.com/brunosiqp/CleanerPro/blob/main/CHANGELOG.md#512---2026-12-02
[5.1.1]: https://github.com/brunosiqp/CleanerPro/blob/main/CHANGELOG.md#511---2026-12-02
[5.1.0]: https://github.com/brunosiqp/CleanerPro/blob/main/CHANGELOG.md#510---2026-12-01
[5.0.4]: https://github.com/brunosiqp/CleanerPro/blob/main/CHANGELOG.md#504---2026-11-30
[5.0.3]: https://github.com/brunosiqp/CleanerPro/blob/main/CHANGELOG.md#503---2026-11-30
[5.0.2]: https://github.com/brunosiqp/CleanerPro/blob/main/CHANGELOG.md#502---2026-11-30
[5.0.1]: https://github.com/brunosiqp/CleanerPro/blob/main/CHANGELOG.md#501---2026-11-30
[5.0.0]: https://github.com/brunosiqp/CleanerPro/blob/main/CHANGELOG.md#500---2026-11-29
