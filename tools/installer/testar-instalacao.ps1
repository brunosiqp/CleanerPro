# Teste do instalador, feito para o GitHub Actions: instala em modo silencioso, confere o atalho, a
# entrada em "Aplicativos instalados" e que o executavel instalado abre (--demo --exit), desinstala e
# confere que nada ficou.
#
# ATENCAO: instala e desinstala o CleanerPro de verdade na conta que roda o script. Por isso so roda no
# GitHub Actions; em outra maquina ele para sem fazer nada. O modo silencioso existe so para este teste.
#
# Este arquivo fica em ASCII de proposito: o Windows PowerShell 5.1 le scripts sem BOM como ANSI.

[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Installer,
    [Parameter(Mandatory = $true)][string]$Version
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

if ($env:GITHUB_ACTIONS -ne 'true') {
    throw 'Este teste instala e desinstala o CleanerPro: ele so roda no GitHub Actions.'
}

$appId = '{C1129D63-717C-4F9D-9458-7D84DB598D25}_is1'   # AppId do CleanerPro.iss + "_is1"
$uninstallKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\$appId"
$appDir = Join-Path $env:LOCALAPPDATA 'Programs\CleanerPro'
$appExe = Join-Path $appDir 'CleanerPro.exe'
$uninstaller = Join-Path $appDir 'unins000.exe'
$shortcut = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\CleanerPro.lnk'
$logDir = Join-Path $env:RUNNER_TEMP 'cleanerpro-instalador'
New-Item -ItemType Directory -Force -Path $logDir | Out-Null

$script:failures = 0
function Check([bool]$Ok, [string]$Name) {
    Write-Host ("{0}  {1}" -f $(if ($Ok) { 'PASS' } else { 'FAIL' }), $Name)
    if (-not $Ok) { $script:failures++ }
}

function Invoke-AndWait([string]$File, [string[]]$Arguments, [int]$TimeoutSeconds) {
    $process = Start-Process -FilePath $File -ArgumentList $Arguments -PassThru
    $null = $process.Handle   # sem isso o ExitCode pode vir vazio
    if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
        try { $process.Kill() } catch { }
        throw "$([IO.Path]::GetFileName($File)) nao terminou em $TimeoutSeconds s."
    }
    return $process.ExitCode
}

function Test-MachineWideEntry {
    foreach ($root in 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall', 'HKLM:\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall') {
        if (Test-Path -LiteralPath (Join-Path $root $appId)) { return $true }
    }
    return $false
}

$Installer = (Resolve-Path -LiteralPath $Installer).Path
Check ([IO.Path]::GetFileName($Installer) -ceq "CleanerPro-Setup-$Version-x64.exe") "o instalador se chama CleanerPro-Setup-$Version-x64.exe"
Check (-not (Test-Path -LiteralPath $uninstallKey) -and -not (Test-Path -LiteralPath $appDir)) 'a maquina comeca sem o CleanerPro instalado'

# ---- Instalar ----
$code = Invoke-AndWait $Installer @('/VERYSILENT', '/CURRENTUSER', '/SUPPRESSMSGBOXES', '/NORESTART', "/LOG=`"$logDir\instalar.log`"") 300
Check ($code -eq 0) "instalacao silenciosa termina com codigo 0 (veio $code)"

Check (Test-Path -LiteralPath $appExe) "executavel em $appExe"
Check (Test-Path -LiteralPath $uninstaller) 'desinstalador ao lado do executavel'
if (Test-Path -LiteralPath $appExe) {
    $fileVersion = [Diagnostics.FileVersionInfo]::GetVersionInfo($appExe).FileVersion
    Check ("$fileVersion".StartsWith("$Version.")) "o executavel instalado e da versao $Version (veio $fileVersion)"
}

Check (Test-Path -LiteralPath $shortcut) 'atalho no Menu Iniciar da conta'
if (Test-Path -LiteralPath $shortcut) {
    $target = (New-Object -ComObject WScript.Shell).CreateShortcut($shortcut).TargetPath
    Check ($target -ieq $appExe) "o atalho aponta para o executavel instalado ($target)"
}
Check (-not (Test-Path -LiteralPath (Join-Path ([Environment]::GetFolderPath('Desktop')) 'CleanerPro.lnk'))) 'nenhum atalho na area de trabalho sem pedir'

Check (Test-Path -LiteralPath $uninstallKey) 'entrada em "Aplicativos instalados" (HKCU)'
if (Test-Path -LiteralPath $uninstallKey) {
    $entry = Get-ItemProperty -LiteralPath $uninstallKey
    $value = { param($n) if ($entry.PSObject.Properties[$n]) { [string]$entry.$n } else { '' } }
    Check ((& $value 'DisplayName') -eq 'CleanerPro') "nome: $(& $value 'DisplayName')"
    Check ((& $value 'DisplayVersion') -eq $Version) "versao: $(& $value 'DisplayVersion')"
    Check ((& $value 'Publisher') -eq 'Bruno Siqueira') "editor: $(& $value 'Publisher')"
    Check ((& $value 'URLInfoAbout') -eq 'https://github.com/brunosiqp/CleanerPro') "endereco: $(& $value 'URLInfoAbout')"
    Check ((& $value 'DisplayIcon') -ieq $appExe) "icone: $(& $value 'DisplayIcon')"
    Check ((& $value 'InstallLocation').TrimEnd('\') -ieq $appDir) "pasta: $(& $value 'InstallLocation')"
    Check ((& $value 'UninstallString').Trim('"') -ieq $uninstaller) "desinstalador: $(& $value 'UninstallString')"
}
Check (-not (Test-MachineWideEntry)) 'nada registrado para a maquina inteira (HKLM)'
$programFiles = @($env:ProgramFiles, ${env:ProgramFiles(x86)}) | Where-Object { $_ } | ForEach-Object { Join-Path $_ 'CleanerPro' }
Check (-not ($programFiles | Where-Object { Test-Path -LiteralPath $_ })) 'nada instalado em Program Files'

# ---- O executavel instalado abre e fecha sozinho (modo demonstracao: nao limpa nada) ----
if (Test-Path -LiteralPath $appExe) {
    $env:CLEANERPRO_NO_UPDATE_CHECK = '1'
    try {
        $code = Invoke-AndWait $appExe @('--demo', '--exit') 180
        Check ($code -eq 0) "CleanerPro.exe --demo --exit abre a janela e sai com codigo 0 (veio $code)"
    }
    catch {
        Check $false "CleanerPro.exe --demo --exit: $($_.Exception.Message)"
    }
}

# ---- Desinstalar ----
if (Test-Path -LiteralPath $uninstaller) {
    $code = Invoke-AndWait $uninstaller @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', "/LOG=`"$logDir\desinstalar.log`"") 300
    Check ($code -eq 0) "desinstalacao silenciosa termina com codigo 0 (veio $code)"

    # O desinstalador termina de se apagar por uma copia temporaria; espera um pouco por ela.
    $deadline = (Get-Date).AddSeconds(90)
    while ((Get-Date) -lt $deadline -and ((Test-Path -LiteralPath $appDir) -or (Test-Path -LiteralPath $uninstallKey) -or (Test-Path -LiteralPath $shortcut))) {
        Start-Sleep -Seconds 2
    }
}
Check (-not (Test-Path -LiteralPath $appExe)) 'depois de desinstalar: executavel removido'
Check (-not (Test-Path -LiteralPath $appDir)) 'depois de desinstalar: pasta do programa removida'
Check (-not (Test-Path -LiteralPath $shortcut)) 'depois de desinstalar: atalho removido'
Check (-not (Test-Path -LiteralPath $uninstallKey)) 'depois de desinstalar: saiu de "Aplicativos instalados"'

Write-Host ''
if ($script:failures -gt 0) {
    foreach ($log in Get-ChildItem -LiteralPath $logDir -Filter *.log -ErrorAction SilentlyContinue) {
        Write-Host "----- $($log.Name) (final) -----"
        Get-Content -LiteralPath $log.FullName -Tail 60 | ForEach-Object { Write-Host $_ }
    }
    throw "$($script:failures) verificacao(oes) falharam no teste do instalador."
}
Write-Host 'INSTALADOR: TODAS AS VERIFICACOES PASSARAM'
