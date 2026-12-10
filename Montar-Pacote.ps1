# Monta o pacote unico do Newtec Folder Check: programa + IA + ffmpeg, tudo na mesma pasta.
# Uso:  .\Montar-Pacote.ps1            (usa dotnet do PATH ou C:\Program Files\dotnet)
param(
    [string]$Saida = (Join-Path $PSScriptRoot 'NewtecFolderCheck')
)
$ErrorActionPreference = 'Stop'
$dotnet = (Get-Command dotnet -ErrorAction SilentlyContinue).Source
if (-not $dotnet) { $dotnet = 'C:\Program Files\dotnet\dotnet.exe' }

# O numero do pacote (pasta ...-v43) vira o 3o numero da versao mostrada no titulo: 4.1.43
$numPacote = if ((Split-Path $Saida -Leaf) -match 'v(\d+)$') { $Matches[1] } else { '0' }
& $dotnet publish (Join-Path $PSScriptRoot 'VDF-source\VDF.GUI\VDF.GUI.csproj') -c Release -v q --self-contained -r win-x64 -o $Saida "-p:Version=4.1.$numPacote" "-p:AssemblyVersion=4.1.$numPacote.0" "-p:FileVersion=4.1.$numPacote.0"
if ($LASTEXITCODE -ne 0) { throw 'Falha ao compilar.' }

# IA (modelo DINOv2 + ONNX Runtime) ja baixada em Recursos\ai
Copy-Item (Join-Path $PSScriptRoot 'Recursos\ai') (Join-Path $Saida 'ai') -Recurse -Force

# ffmpeg / ffprobe: usa Recursos\ffmpeg se existir, senao os que estiverem instalados no PC
$ff = Join-Path $PSScriptRoot 'Recursos\ffmpeg'
if (-not (Test-Path (Join-Path $ff 'ffmpeg.exe'))) {
    $cmd = Get-Command ffmpeg -ErrorAction Stop
    $ff = Split-Path $cmd.Source
}
New-Item -ItemType Directory -Force (Join-Path $Saida 'bin') | Out-Null
Get-ChildItem $ff -File | Copy-Item -Destination (Join-Path $Saida 'bin') -Force
Write-Host "Pacote pronto em: $Saida"

# Licenca (AGPL-3.0): o texto da licenca e o aviso de origem acompanham o programa, sem aparecer na interface.
Copy-Item (Join-Path $PSScriptRoot 'VDF-source\LICENSE') (Join-Path $Saida 'LICENSE.txt') -Force
@"
Newtec Folder Check
Baseado no Video Duplicate Finder (https://github.com/0x90d/videoduplicatefinder), licenciado sob a GNU Affero General Public License v3.
O texto completo da licenca esta em LICENSE.txt. Ao distribuir este programa, o codigo-fonte correspondente deve ser disponibilizado.
"@ | Set-Content (Join-Path $Saida 'AVISO-LICENCA.txt') -Encoding utf8
Copy-Item (Join-Path $PSScriptRoot 'AVISOS-TERCEIROS.txt') (Join-Path $Saida 'AVISOS-TERCEIROS.txt') -Force

