# Monta os arquivos de uma release a partir do executavel ja publicado (publicar.bat):
#
#   dist\CleanerPro-Setup-<versao>-x64.exe   instalador (Inno Setup, por conta, sem administrador)
#   dist\CleanerPro.exe                      executavel unico portatil
#   dist\SHA256SUMS.txt                      "<sha256>  <arquivo>" dos dois, com final de linha LF
#
# Uso:  powershell -ExecutionPolicy Bypass -File tools\installer\empacotar.ps1
#
# Precisa do Inno Setup 6.3 ou mais novo (https://jrsoftware.org/isinfo.php). No GitHub Actions ele ja
# vem na imagem; se faltar, e instalado pelo Chocolatey (so la, nunca na sua maquina).
#
# Assinatura (opcional): com CODESIGN_PFX_BASE64 e CODESIGN_PFX_PASSWORD no ambiente, o executavel e o
# instalador sao assinados antes do calculo dos hashes. Veja docs\ASSINATURA.md.
#
# Este arquivo fica em ASCII de proposito: o Windows PowerShell 5.1 le scripts sem BOM como ANSI.

[CmdletBinding()]
param(
    [string]$PublishDir,
    [string]$OutputDir,
    [string]$Version
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
if (-not $PublishDir) { $PublishDir = Join-Path $repo 'publish' }
if (-not $OutputDir) { $OutputDir = Join-Path $repo 'dist' }

function Get-ProjectVersion {
    $csproj = [xml](Get-Content -LiteralPath (Join-Path $repo 'src\CleanerPro\CleanerPro.csproj') -Encoding UTF8)
    $csproj.Project.PropertyGroup | ForEach-Object { $_.SelectSingleNode('Version') } |
        Where-Object { $_ } | Select-Object -First 1 -ExpandProperty InnerText
}

function Find-InnoCompiler {
    $command = Get-Command 'iscc.exe' -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($command) { return $command.Source }
    $bases = @(${env:ProgramFiles(x86)}, $env:ProgramFiles, (Join-Path $env:LOCALAPPDATA 'Programs')) | Where-Object { $_ }
    foreach ($base in $bases) {
        $found = Get-ChildItem -Path $base -Directory -Filter 'Inno Setup *' -ErrorAction SilentlyContinue |
            Sort-Object Name -Descending |
            ForEach-Object { Join-Path $_.FullName 'ISCC.exe' } |
            Where-Object { Test-Path -LiteralPath $_ } |
            Select-Object -First 1
        if ($found) { return $found }
    }
    return $null
}

function Invoke-CodeSign([string]$File) {
    if (-not $env:CODESIGN_PFX_BASE64) { return $false }
    $pfx = Join-Path ([IO.Path]::GetTempPath()) ("codesign-" + [guid]::NewGuid().ToString('N') + '.pfx')
    try {
        [IO.File]::WriteAllBytes($pfx, [Convert]::FromBase64String($env:CODESIGN_PFX_BASE64))
        $signtool = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin" -Recurse -Filter signtool.exe |
            Where-Object { $_.FullName -match 'x64' } | Sort-Object FullName | Select-Object -Last 1
        if (-not $signtool) { throw 'signtool.exe nao encontrado (Windows SDK).' }
        & $signtool.FullName sign /f $pfx /p $env:CODESIGN_PFX_PASSWORD /fd SHA256 /tr http://timestamp.digicert.com /td SHA256 $File | Write-Host
        if ($LASTEXITCODE -ne 0) { throw "Falha ao assinar $File" }
    }
    finally {
        Remove-Item -LiteralPath $pfx -Force -ErrorAction SilentlyContinue
    }
    return $true
}

if (-not $Version) { $Version = Get-ProjectVersion }
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "Versao invalida: '$Version' (esperado X.Y.Z)." }

$sourceExe = Join-Path $PublishDir 'CleanerPro.exe'
if (-not (Test-Path -LiteralPath $sourceExe)) { throw "Nao achei $sourceExe. Rode o publicar.bat antes." }

$fileVersion = [Diagnostics.FileVersionInfo]::GetVersionInfo($sourceExe).FileVersion
if (-not "$fileVersion".StartsWith("$Version.")) {
    throw "O executavel publicado e da versao $fileVersion, nao da $Version. Rode o publicar.bat de novo."
}

$iscc = Find-InnoCompiler
if (-not $iscc -and $env:GITHUB_ACTIONS -eq 'true') {
    Write-Host 'Inno Setup nao encontrado na imagem; instalando pelo Chocolatey.'
    choco install innosetup -y --no-progress
    if ($LASTEXITCODE -ne 0) { throw 'Falha ao instalar o Inno Setup.' }
    $iscc = Find-InnoCompiler
}
if (-not $iscc) { throw 'Inno Setup (ISCC.exe) nao encontrado. Instale a versao 6.3 ou mais nova: https://jrsoftware.org/isinfo.php' }
Write-Host "Inno Setup: $iscc"

New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null
$OutputDir = (Resolve-Path -LiteralPath $OutputDir).Path
$portable = Join-Path $OutputDir 'CleanerPro.exe'
$installer = Join-Path $OutputDir "CleanerPro-Setup-$Version-x64.exe"
$sums = Join-Path $OutputDir 'SHA256SUMS.txt'
Remove-Item -LiteralPath $portable, $installer, $sums -Force -ErrorAction SilentlyContinue

Copy-Item -LiteralPath $sourceExe -Destination $portable
$signed = Invoke-CodeSign $portable

# O instalador embute o mesmo arquivo que vai para a release (ja assinado, se houver certificado).
& $iscc /Qp "/DAppVersion=$Version" "/DSourceExe=$portable" "/DOutputDir=$OutputDir" (Join-Path $PSScriptRoot 'CleanerPro.iss')
if ($LASTEXITCODE -ne 0) { throw "O Inno Setup falhou (codigo $LASTEXITCODE)." }
if (-not (Test-Path -LiteralPath $installer)) { throw "O instalador nao foi gerado: $installer" }
if ($signed) { [void](Invoke-CodeSign $installer) }

$lines = foreach ($file in $installer, $portable) {
    $hash = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $([IO.Path]::GetFileName($file))"
}
[IO.File]::WriteAllText($sums, (($lines -join "`n") + "`n"), (New-Object Text.ASCIIEncoding))

Write-Host ''
Write-Host "Pronto ($(if ($signed) { 'assinado' } else { 'sem assinatura' })):"
Get-ChildItem -LiteralPath $OutputDir -File | ForEach-Object { Write-Host ("  {0,12:N0}  {1}" -f $_.Length, $_.FullName) }
Write-Host ''
Get-Content -LiteralPath $sums | ForEach-Object { Write-Host "  $_" }
