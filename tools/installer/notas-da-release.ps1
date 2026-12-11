# Confere os arquivos de uma release e escreve as notas dela (secao do CHANGELOG + bloco de download).
#
# Uso, depois de baixar os arquivos gerados pelo CI (ou de rodar o empacotar.ps1):
#   powershell -ExecutionPolicy Bypass -File tools\installer\notas-da-release.ps1 -Dir dist
#
# Confere que a pasta tem exatamente o instalador, o CleanerPro.exe e o SHA256SUMS.txt da versao do
# projeto, e que os hashes batem. So entao grava <Dir>\notas-da-release.md, para usar em:
#   gh release create vX.Y.Z ... --notes-file <Dir>\notas-da-release.md
#
# O texto fica em notas-modelo.md (UTF-8). Este arquivo fica em ASCII de proposito: o Windows
# PowerShell 5.1 le scripts sem BOM como ANSI.

[CmdletBinding()]
param(
    [string]$Dir,
    [string]$Version,
    [string]$Output
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
if (-not $Dir) { $Dir = Join-Path $repo 'dist' }
$Dir = (Resolve-Path -LiteralPath $Dir).Path
$utf8 = New-Object Text.UTF8Encoding($false)

if (-not $Version) {
    $csproj = [xml](Get-Content -LiteralPath (Join-Path $repo 'src\CleanerPro\CleanerPro.csproj') -Encoding UTF8)
    $Version = $csproj.Project.PropertyGroup | ForEach-Object { $_.SelectSingleNode('Version') } |
        Where-Object { $_ } | Select-Object -First 1 -ExpandProperty InnerText
}
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "Versao invalida: '$Version' (esperado X.Y.Z)." }

$installerName = "CleanerPro-Setup-$Version-x64.exe"
$expected = @($installerName, 'CleanerPro.exe')
$sumsPath = Join-Path $Dir 'SHA256SUMS.txt'
foreach ($name in $expected + 'SHA256SUMS.txt') {
    if (-not (Test-Path -LiteralPath (Join-Path $Dir $name))) { throw "Falta o arquivo $name em $Dir" }
}

# SHA256SUMS.txt: uma linha "<sha256>  <arquivo>" por executavel, so com LF.
$sumsText = [IO.File]::ReadAllText($sumsPath)
if ($sumsText.Contains("`r")) { throw 'SHA256SUMS.txt tem CRLF; deveria ter so LF.' }
$sumLines = @($sumsText.Split("`n") | Where-Object { $_ })
$listed = @{}
foreach ($line in $sumLines) {
    if ($line -notmatch '^([0-9a-f]{64})  (\S+)$') { throw "Linha invalida no SHA256SUMS.txt: $line" }
    $listed[$Matches[2]] = $Matches[1]
}
if ($listed.Count -ne $expected.Count) { throw "SHA256SUMS.txt deveria listar $($expected.Count) arquivos, lista $($listed.Count)." }
$unsigned = $false
foreach ($name in $expected) {
    if (-not $listed.ContainsKey($name)) { throw "SHA256SUMS.txt nao lista $name" }
    $file = Join-Path $Dir $name
    $hash = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($hash -ne $listed[$name]) { throw "O hash de $name nao bate com o SHA256SUMS.txt" }
    if ((Get-AuthenticodeSignature -LiteralPath $file).Status -ne 'Valid') { $unsigned = $true }
}
$fileVersion = [Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $Dir 'CleanerPro.exe')).FileVersion
if (-not "$fileVersion".StartsWith("$Version.")) { throw "CleanerPro.exe e da versao $fileVersion, nao da $Version." }

# Secao da versao no CHANGELOG.md
$changelog = Get-Content -LiteralPath (Join-Path $repo 'CHANGELOG.md') -Encoding UTF8
$start = -1
for ($i = 0; $i -lt $changelog.Count; $i++) {
    if ($changelog[$i] -match ('^## \[' + [regex]::Escape($Version) + '\]')) { $start = $i; break }
}
if ($start -lt 0) { throw "Secao [$Version] nao encontrada no CHANGELOG.md" }
$section = @()
for ($i = $start + 1; $i -lt $changelog.Count; $i++) {
    if ($changelog[$i] -match '^## ' -or $changelog[$i] -match '^\[[^\]]+\]: ') { break }
    $section += $changelog[$i]
}
$sectionText = ($section -join "`n").Trim()
if (-not $sectionText) { throw "A secao [$Version] do CHANGELOG.md esta vazia." }

$template = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'notas-modelo.md'), $utf8).Replace("`r`n", "`n")
$notes = foreach ($line in $template.Split("`n")) {
    if ($line.StartsWith('{{SEM_ASSINATURA}}')) {
        if ($unsigned) { $line.Substring('{{SEM_ASSINATURA}}'.Length) }
    }
    else { $line }
}
$text = ($notes -join "`n").Replace('{{CHANGELOG}}', $sectionText).Replace('{{INSTALADOR}}', $installerName).Replace('{{SHA256SUMS}}', ($sumLines -join "`n"))

if (-not $Output) { $Output = Join-Path $Dir 'notas-da-release.md' }
[IO.File]::WriteAllText($Output, $text.TrimEnd() + "`n", $utf8)

Write-Host "Arquivos conferidos em $Dir (versao $Version, $(if ($unsigned) { 'sem assinatura' } else { 'assinados' }))."
Write-Host "Notas: $Output"
