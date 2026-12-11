; Instalador do CleanerPro (Inno Setup 6.3 ou mais novo).
;
; Este arquivo fica em ASCII de proposito (o compilador le arquivos sem BOM como ANSI).
;
; Instala so para a conta atual, sem pedir administrador: o programa vai para
; %LOCALAPPDATA%\Programs\CleanerPro, com atalho no Menu Iniciar, desinstalador e entrada em
; "Aplicativos instalados". Nao instala mais nada, nao oferece programas de terceiros e nao
; altera configuracoes do Windows.
;
; A versao vem de fora (e a do CleanerPro.csproj); use o empacotar.ps1, que chama:
;   ISCC /DAppVersion=5.6.0 /DSourceExe=<publish\CleanerPro.exe> /DOutputDir=<dist> CleanerPro.iss

#ifndef AppVersion
  #error Informe a versao: ISCC /DAppVersion=X.Y.Z (ou use tools\installer\empacotar.ps1)
#endif
#ifndef SourceExe
  #define SourceExe "..\..\publish\CleanerPro.exe"
#endif
#ifndef OutputDir
  #define OutputDir "..\..\dist"
#endif

#define AppName "CleanerPro"
#define AppExe "CleanerPro.exe"
#define AppPublisher "Bruno Siqueira"
#define AppUrl "https://github.com/brunosiqp/CleanerPro"

[Setup]
; Identidade da instalacao: nunca mude este valor, ou as versoes novas deixam de atualizar a instalada.
AppId={{C1129D63-717C-4F9D-9458-7D84DB598D25}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppPublisher}
AppPublisherURL={#AppUrl}
AppSupportURL={#AppUrl}/issues
AppUpdatesURL={#AppUrl}/releases/latest
AppCopyright=Copyright (c) 2026 {#AppPublisher}
VersionInfoVersion={#AppVersion}
VersionInfoProductName={#AppName}
VersionInfoDescription=Instalador do {#AppName}
VersionInfoCompany={#AppPublisher}

; Por conta, sem elevacao. Nao ha opcao de instalar "para todos".
PrivilegesRequired=lowest
DefaultDirName={autopf}\{#AppName}
DisableProgramGroupPage=yes
DisableWelcomePage=no
UsePreviousAppDir=yes

; So Windows 10/11 de 64 bits (inclui ARM64, que roda programas x64).
MinVersion=10.0
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible

; "Aplicativos instalados"
UninstallDisplayName={#AppName}
UninstallDisplayIcon={app}\{#AppExe}

; Com o programa aberto, o instalador e o desinstalador pedem para fecha-lo antes
; (mesmo nome do mutex criado em App.xaml.cs).
AppMutex=Global\CleanerPro.SingleInstance
CloseApplications=no

SetupIconFile=..\..\src\CleanerPro\Assets\app.ico
WizardStyle=modern
Compression=lzma2
SolidCompression=yes
OutputDir={#OutputDir}
OutputBaseFilename=CleanerPro-Setup-{#AppVersion}-x64

[Languages]
Name: "brazilianportuguese"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
; Opcional e desmarcado: o unico atalho criado por padrao e o do Menu Iniciar.
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#SourceExe}"; DestDir: "{app}"; DestName: "{#AppExe}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
; O programa pede administrador (UAC) ao abrir; por isso shellexec. Nunca roda em instalacao silenciosa.
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent shellexec
