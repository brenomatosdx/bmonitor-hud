# Compila o programa inteiro numa pasta temporaria (nao instala nada) para conferir erros.
# Uso: powershell -ExecutionPolicy Bypass -File tools\testes\ConferirCompilacao.ps1
$raiz = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Set-Location $raiz
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$pasta = Join-Path $env:TEMP 'bmchk'
New-Item -ItemType Directory -Force $pasta | Out-Null
$fontes = Get-ChildItem src\*.cs | ForEach-Object { $_.FullName }
$refs = @('System.Windows.Forms.dll','System.Drawing.dll','System.Management.dll','System.Web.Extensions.dll','System.Security.dll','lib\LibreHardwareMonitorLib.dll','lib\HidSharp.dll','lib\RAMSPDToolkit-NDD.dll','lib\DiskInfoToolkit.dll','lib\BlackSharp.Core.dll','lib\System.Memory.dll','lib\System.Buffers.dll','lib\System.Numerics.Vectors.dll','lib\System.Runtime.CompilerServices.Unsafe.dll','System.IO.Compression.dll','System.ServiceProcess.dll','System.IO.Compression.FileSystem.dll') | ForEach-Object { '/r:' + $_ }
& $csc /nologo /target:winexe /optimize+ /win32manifest:src\app.manifest /win32icon:src\app.ico /out:"$pasta\t.exe" $refs /resource:src\phone.html,phone.html /resource:src\phone-icon.png,phone-icon.png $fontes
if ($LASTEXITCODE -ne 0) { Write-Host 'COMPILACAO FALHOU'; exit 1 }
Write-Host 'COMPILACAO OK'
