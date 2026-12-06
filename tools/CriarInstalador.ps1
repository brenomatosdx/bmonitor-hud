# Gera o instalador de um arquivo so: dist\release\BMonitorHUD-Setup-<versao>.exe
# Uso (na raiz do projeto, DEPOIS de tools\Empacotar.ps1, que cria dist\BMonitorHUD com o ARQUIVOS.txt):
#   powershell -ExecutionPolicy Bypass -File tools\CriarInstalador.ps1
# O .exe leva o pacote dentro e pede administrador ao abrir. Publique-o como asset EXTRA do release
# (o auto-atualizador continua usando o .zip + version.json).
param([string]$OutDir = '')
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root
Add-Type -AssemblyName System.IO.Compression.FileSystem

$base = Join-Path $root 'dist\BMonitorHUD'
if (-not (Test-Path (Join-Path $base 'BMonitorHUD.exe'))) { throw 'Rode tools\Empacotar.ps1 antes (falta dist\BMonitorHUD).' }
if (-not (Test-Path (Join-Path $base 'ARQUIVOS.txt'))) { throw 'Falta o ARQUIVOS.txt em dist\BMonitorHUD (criado pelo Empacotar.ps1).' }
$ver = [System.Reflection.AssemblyName]::GetAssemblyName((Join-Path $base 'BMonitorHUD.exe')).Version
$v = '{0}.{1}.{2}' -f $ver.Major, $ver.Minor, $ver.Build

if ($OutDir -eq '') { $OutDir = Join-Path $root 'dist\release' }
New-Item -ItemType Directory -Force $OutDir | Out-Null
$tmp = Join-Path ([System.IO.Path]::GetTempPath()) ('bmonitor-setup-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $tmp | Out-Null
try {
    # zip com barras normais (o Compress-Archive do PowerShell 5 grava barras invertidas)
    $zip = Join-Path $tmp 'pacote.zip'
    $za = [System.IO.Compression.ZipFile]::Open($zip, 'Create')
    try {
        Get-ChildItem $base -Recurse -File | Where-Object { $_.Extension -notin '.ini','.log' } | ForEach-Object {
            $rel = $_.FullName.Substring($base.Length + 1).Replace('\', '/')
            [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($za, $_.FullName, $rel, 'Optimal')
        }
    } finally { $za.Dispose() }

    [System.IO.File]::WriteAllText((Join-Path $tmp 'versao.txt'), $v)
    $out = Join-Path $OutDir "BMonitorHUD-Setup-$v.exe"
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    & $csc /nologo /target:winexe /optimize+ "/win32manifest:$root\tools\setup\setup.manifest" "/win32icon:$root\src\app.ico" "/out:$out" "/resource:$zip,pacote.zip" "/resource:$tmp\versao.txt,versao.txt" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll "$root\tools\setup\Setup.cs"
    if ($LASTEXITCODE -ne 0) { throw 'Falha ao compilar o instalador.' }
    $sha = (Get-FileHash $out -Algorithm SHA256).Hash.ToLowerInvariant()
    Write-Host "Instalador: $out"
    Write-Host ("Tamanho   : {0:N1} MB" -f ((Get-Item $out).Length / 1MB))
    Write-Host "SHA-256   : $sha"
} finally { Remove-Item $tmp -Recurse -Force -ErrorAction SilentlyContinue }
