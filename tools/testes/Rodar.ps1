# Compila e roda os testes automaticos (logica pura: botoes, protocolo e cliente do OBS).
# Uso: powershell -ExecutionPolicy Bypass -File tools\testes\Rodar.ps1
$ErrorActionPreference = 'Stop'
$raiz = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Set-Location $raiz
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$pasta = Join-Path $env:TEMP 'bmtests'
New-Item -ItemType Directory -Force $pasta | Out-Null
$exe = Join-Path $pasta 'testes.exe'
if (Test-Path $exe) { Remove-Item $exe -Force }
# arquivos do programa que entram nos testes (as tarefas seguintes acrescentam)
$Fontes = @('src\Deck.cs','src\Presets.cs','src\Obs.cs','src\ObsClient.cs','src\SysVol.cs')
& $csc /nologo /codepage:65001 /out:$exe /r:System.Web.Extensions.dll /r:System.Security.dll tools\testes\Testes.cs tools\testes\FakeObs.cs $Fontes
if ($LASTEXITCODE -ne 0) { Write-Host 'ERRO DE COMPILACAO'; exit 2 }
& $exe
exit $LASTEXITCODE



