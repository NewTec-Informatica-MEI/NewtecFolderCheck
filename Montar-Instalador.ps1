# Gera o instalador offline (Setup.exe) do Newtec Folder Check.
# Uso:  .\Montar-Instalador.ps1            -> Instalador\Saida\NewtecFolderCheck-Setup-<versao>.exe
param([string]$Versao = '4.1.0')
$ErrorActionPreference = 'Stop'
$iscc = 'C:\Program Files (x86)\Inno Setup 6\ISCC.exe'
if (-not (Test-Path $iscc)) { $iscc = 'C:\Program Files\Inno Setup 6\ISCC.exe' }
if (-not (Test-Path $iscc)) { throw 'Inno Setup 6 nao encontrado (https://jrsoftware.org/isdl.php).' }

$pacote = Join-Path $PSScriptRoot 'NewtecFolderCheck-build'
if (Test-Path $pacote) { Remove-Item $pacote -Recurse -Force }
& (Join-Path $PSScriptRoot 'Montar-Pacote.ps1') -Saida $pacote
# arquivos de estado/depuracao nao entram no instalador
Get-ChildItem $pacote -File | Where-Object { $_.Name -match '^(Settings\.json|ScannedFiles.*|log\.txt|BlacklistedGroups\.json|IgnoredMissing.*|PendingScans\.json)$|\.pdb$' } | Remove-Item -Force

& $iscc "/DPastaPacote=$pacote" "/DVersao=$Versao" (Join-Path $PSScriptRoot 'Instalador\NewtecFolderCheck.iss')
if ($LASTEXITCODE -ne 0) { throw 'Falha ao compilar o instalador.' }
Write-Host "Instalador pronto em: $(Join-Path $PSScriptRoot 'Instalador\Saida')"

