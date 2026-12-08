# Consultor de upgrade (PCs simulados). Roda numa pasta temporaria em modo portatil (nao mexe nos dados reais).
# Uso: powershell -ExecutionPolicy Bypass -File tools\testes\TestarConsultor.ps1
$raiz = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Set-Location $raiz
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$pasta = Join-Path $env:TEMP 'bmconsultor'
if (Test-Path $pasta) { Remove-Item $pasta -Recurse -Force }
New-Item -ItemType Directory -Force $pasta | Out-Null
Set-Content (Join-Path $pasta 'portatil.txt') 'teste'
Copy-Item lib\*.dll $pasta
$fontes = @(Get-ChildItem src\*.cs | ForEach-Object { $_.FullName }) + (Join-Path $PSScriptRoot 'TestarConsultor.cs')
$refs = @('System.Windows.Forms.dll','System.Drawing.dll','System.Management.dll','System.Web.Extensions.dll','System.Security.dll','lib\LibreHardwareMonitorLib.dll','lib\HidSharp.dll','lib\RAMSPDToolkit-NDD.dll','lib\DiskInfoToolkit.dll','lib\BlackSharp.Core.dll','lib\System.Memory.dll','lib\System.Buffers.dll','lib\System.Numerics.Vectors.dll','lib\System.Runtime.CompilerServices.Unsafe.dll','System.IO.Compression.dll','System.ServiceProcess.dll','System.IO.Compression.FileSystem.dll','System.Runtime.Serialization.dll') | ForEach-Object { '/r:' + $_ }
$res = @('/resource:src\phone.html,phone.html', '/resource:src\phone-icon.png,phone-icon.png')
Get-ChildItem assets\fonts\*.ttf | ForEach-Object { $res += '/resource:' + $_.FullName + ',' + $_.Name }
$exe = Join-Path $pasta 'testeconsultor.exe'
& $csc /nologo /target:exe /nowarn:162 /main:PCMonitor.TestarConsultor /out:$exe $refs $res $fontes
if ($LASTEXITCODE -ne 0) { Write-Host 'ERRO DE COMPILACAO'; exit 2 }
$env:RAIZ = $raiz; & $exe
exit $LASTEXITCODE
