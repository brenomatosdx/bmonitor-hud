# Sobe a versao do programa em passos pequenos: 2.7.0 -> 2.7.1 -> ... -> 2.7.9 -> 2.8.0 -> ... -> 2.9.9 -> 3.0.0
# Uso (na raiz do projeto):  powershell -ExecutionPolicy Bypass -File tools\SubirVersao.ps1
# Opcional:  -Mostrar  (so mostra a versao atual e a proxima, sem alterar nada)
param([switch]$Mostrar)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$arq = Join-Path $root 'src\BMonitorHUD.cs'
$enc = New-Object System.Text.UTF8Encoding($true)
$txt = [System.IO.File]::ReadAllText($arq, $enc)

$m = [regex]::Match($txt, 'AssemblyVersion\("(\d+)\.(\d+)\.(\d+)\.0"\)')
if (-not $m.Success) { throw 'AssemblyVersion nao encontrada em src\BMonitorHUD.cs' }
$maj = [int]$m.Groups[1].Value; $min = [int]$m.Groups[2].Value; $pat = [int]$m.Groups[3].Value
$atual = "$maj.$min.$pat"

$pat++
if ($pat -gt 9) { $pat = 0; $min++ }   # a versao do meio pode passar de 9 (2.11.x); so o ultimo numero vira
$nova = "$maj.$min.$pat"

if ($Mostrar) { Write-Host "Atual: $atual  ->  proxima: $nova"; return }

$txt = $txt.Replace("AssemblyVersion(`"$atual.0`")", "AssemblyVersion(`"$nova.0`")").Replace("AssemblyFileVersion(`"$atual.0`")", "AssemblyFileVersion(`"$nova.0`")")
[System.IO.File]::WriteAllText($arq, $txt, $enc)
Write-Host "Versao: $atual  ->  $nova"
