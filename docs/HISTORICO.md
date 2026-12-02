# Histórico do CleanerPro

Registro de tudo o que foi feito, versão por versão. As versões de **5.0.0 a 5.1.2** foram
numeradas depois, para organizar o histórico: durante o desenvolvimento só o assembly mudou
(5.0.0 → 5.1.0). A partir da **5.1.3** o número do executável segue este documento.

Todas as datas são de 2026. Os testes foram feitos pelo autor em Windows 10/11 e num servidor Windows com dezenas de contas.

---

## v4.1 — Ultimate_Cleaner.bat (ponto de partida)

Script `.bat` com menu no console, guardado em `docs/legado/Ultimate_Cleaner_v4.1.bat`.

- Limpeza **rápida**: TEMP, Windows\Temp, TEMP dos perfis, miniaturas, D3DSCache, WER/CrashDumps,
  INetCache, cache de Chrome e Edge, DNS e Lixeira.
- Limpeza **completa**: rápida + SoftwareDistribution\Download, Delivery Optimization e
  `DISM /StartComponentCleanup`, parando e religando `wuauserv`, `bits` e `dosvc`.
- Log e relatório TXT na pasta do script.

---

## v5.0.0 — 29/11 — Conversão para C# / WPF

Reescrita completa como aplicativo **.NET 8 + WPF**, com o nome provisório *Windows Cleaner Pro*.

**Motor de limpeza (Core)**
- **Analisar antes de limpar:** cada categoria é medida (modo simulação) antes de qualquer exclusão.
- **FileSweeper:** varredura própria que nunca segue junções/links simbólicos (remove só o link),
  preserva a pasta raiz e conta arquivos em uso e sem permissão.
- **Filtro de 24h:** preserva temporários recentes (instalações em andamento).
- **SafetyGuard:** bloqueia a raiz do disco, Windows, Program Files, perfis, Documentos, Desktop, Downloads
  etc., e qualquer pasta que contenha uma delas.
- **Serviços:** Windows Update e afins religados num `finally` (também em erro ou cancelamento).
- **Lixeira** via `SHEmptyRecycleBin`; **DNS** via `DnsFlushResolverCache`, com fallback para ipconfig.
- **DISM** com progresso em tempo real (lê a saída com `/English`) e espaço medido pela diferença no disco.
- **Ponto de restauração** opcional.
- **Catálogo:** 32 categorias.
  - Navegadores: Chrome, Edge, Brave, Vivaldi, Opera, Opera GX e Firefox, todos os perfis.
  - Apps: Discord, Teams, Spotify, Steam, VS Code e Slack.
  - GPU: NVIDIA, AMD e Intel.
  - Sistema: despejos de memória e logs com mais de 7 dias.
  - Windows Update: Delivery Optimization (incluindo a pasta NetworkService) e DISM `/ResetBase` (avançado).
  - Desenvolvimento: caches de NuGet, npm, pip e Yarn.
- **Detecção:** categorias de programas não instalados ficam ocultas.
- **Registros:** log por sessão, relatórios TXT e JSON e histórico em `%LOCALAPPDATA%`.

**Interface:** tema escuro com degradê azul/roxo, menu lateral (Painel, Limpeza, Histórico),
modos Rápida/Completa/Personalizada, confirmação e resumo final.

**Distribuição:** `.exe` único autocontido (não precisa instalar o .NET); manifesto pedindo administrador.

**Correção encontrada pelos testes:** com o filtro de 24h ligado, pastas vazias nunca eram removidas,
porque apagar o conteúdo altera a data de modificação da pasta. Pastas passaram a usar a data de criação.

## v5.0.1 — 30/11 — Janela, ícone e visual mais sóbrio

- **Corrigido:** a janela maximizada saía da tela (cortava o topo e o rodapé). Agora trata `WM_GETMINMAXINFO`
  e limita a janela à área de trabalho do monitor.
- **Tamanho inicial** proporcional à tela (funciona com escala de 125%/150% e em notebooks).
- **Ícone do app:** anel de disco verde com um brilho, de 16 a 256 px.
- **Visual:** paleta neutra com um único acento verde, sem degradês, e a lista de categorias em formato de tabela.

## v5.0.2 — 30/11 — Interface premium e animada

Redesenho completo da interface:

- **Navegação:** pílula na barra de título com indicador deslizante (efeito mola), substituindo o menu lateral.
- **Paleta de comandos (Ctrl+K):** ações, modos, opções e incluir/excluir qualquer categoria pelo nome.
- **Atalhos:** F5, Ctrl+Enter, Ctrl+1/2/3 e Esc.
- **DiskSunburst:** gráfico radial do disco.
  - Anel externo: uso do disco.
  - Anel interno: categorias coloridas por grupo.
  - Varredura giratória na análise, segmentos que crescem ao vivo e destaque com mola ao passar o mouse.
  - Anel de progresso na limpeza.
- **Telas:**
  - Visão geral com narrativa por estado (pronto → analisando → pronto para limpar → concluído)
    e botão principal que muda conforme o estado.
  - Revisão com mini gráfico da seleção.
  - Histórico com gráfico de barras.
- **Animações:**
  - Números que contam até o valor (`AnimatedNumber`).
  - Transições de tela e listas em cascata (`Motion`).
  - Barras que crescem.
  - Botões, caixas de seleção e interruptores animados.
  - Luz ambiente que "respira".

## v5.0.3 — 30/11 — Correção de abertura

- **Corrigido:** o app fechava ao abrir com um erro de `TypeConverterMarkupExtension`. A causa era
  `FontWeight="SemiLight"`, que não existe no WPF; foi trocado por `Light`.
- **Mensagem de erro:** passou a mostrar a causa real, a linha do XAML e o caminho do `erros.log`.
- **Falha ao abrir:** se a janela não abrir, o app avisa e encerra, em vez de ficar rodando invisível.
- **Ferramenta `tools/XamlCheck`:** valida os valores do XAML contra os assemblies do WPF.

## v5.0.4 — 30/11 — Nome definitivo: CleanerPro

- **Renomeado** para **CleanerPro** em tudo: projeto, namespaces, executável, janela, relatórios,
  mutex e pasta de dados (`%LOCALAPPDATA%\CleanerPro`).
- **Migração automática:** a pasta de dados antiga é movida na primeira abertura, e os relatórios
  antigos continuam abrindo.

## v5.1.0 — 01/12 — Todos os usuários da máquina

- **Opção "Todos os usuários" (ligada por padrão):** todas as categorias por usuário valem para cada conta local.
  Isso inclui TEMP, navegadores, apps, miniaturas, caches de GPU e relatórios de erro.
- **Resolução de caminhos por conta:** `%LOCALAPPDATA%`, `%APPDATA%`, `%USERPROFILE%` e `%TEMP%`
  apontam para as pastas de cada conta (`PathUtil.UseProfile`).
- **Contas:** lidas da lista oficial do Windows (`ProfileList` no registro).
- **Lixeira de cada conta:** pastas `$Recycle.Bin\<SID>` de cada disco, mexendo só nos itens `$R*` e `$I*`.
- **Proteção:** as pastas pessoais de todas as contas entraram no SafetyGuard.
- **Relatório:** lista as contas limpas.
- **Barra de status:** administrador, número de contas e "Desenvolvido por Bruno Siqueira".
- **Metadados do .exe:** autor, empresa e copyright.

## v5.1.1 — 02/12 — Sobre o CleanerPro

- **Janela "Sobre"** animada:
  - mini gráfico com o logo, que se desenha a cada abertura;
  - versão, uma frase sobre o projeto e três destaques em cascata;
  - autor com botões de GitHub e LinkedIn.
- **Rodapé:** ícones do GitHub e do LinkedIn.
- **Links:** abrem no navegador sem herdar o modo administrador (passam pelo `explorer.exe`).
- **Paleta de comandos:** itens "Sobre", "GitHub do autor" e "LinkedIn do autor".

## v5.1.2 — 02/12 — Servidores com muitas contas

- **Corrigido:** em um servidor, a confirmação listava 94 "contas" e os botões saíam da tela.
  - A caixa agora tem altura máxima, com avisos rolando e botões fixos no rodapé (o resumo final também).
  - A lista virou um resumo ("3 nomes e mais N"); a lista completa fica no tooltip da opção.
- **Corrigido:** perfis que não são de pessoas eram tratados como contas. A varredura de `C:\Users` só entra
  se o registro não puder ser lido, e são descartados:
  - perfis temporários (`TEMP`, `TEMP.DOMINIO.nnn`);
  - pools do IIS (`.NET v4.5`, `Classic .NET AppPool`);
  - perfis especiais e pastas sem `AppData`.

## v5.1.3 — 02/12 — Rodapé enxuto

- **Rodapé** mostra só "CleanerPro 5.1" e os ícones do GitHub e do LinkedIn. Clicar no nome abre a janela
  "Sobre", com o crédito do autor.
- **Organização do projeto:** testes em `tests/`, verificador de XAML em `tools/`, este histórico e o `.bat`
  original em `docs/`.

---

## Verificações usadas no desenvolvimento

| Verificação | Comando |
|---|---|
| Build | `dotnet build CleanerPro.sln -c Release` |
| Testes do motor (33) | `dotnet run --project tests/CleanerPro.CoreTests -c Release` |
| Valores do XAML | `dotnet run --project tools/XamlCheck -c Release -- <ref WPF> src/CleanerPro` |
| Executável | `publicar.bat` (ou o `dotnet publish` dentro dele) |

**Não coberto por testes automatizados:** a interface em si (layout, animações), que foi validada pelo autor
rodando no Windows e mandando prints.
