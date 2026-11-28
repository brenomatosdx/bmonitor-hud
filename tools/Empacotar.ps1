# Gera os arquivos de um release: dist\release\BMonitorHUD-<versao>.zip e dist\release\version.json (com SHA-256 e novidades).
# Uso (na raiz do projeto):  powershell -ExecutionPolicy Bypass -File tools\Empacotar.ps1
# Antes: escreva as novidades para o usuario final em tools\notas\<versao>.txt (uma linha por novidade).
# Depois publique os DOIS arquivos como assets de um release com a tag v<versao> (ex.: v2.7.1) no GitHub.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

cmd /c "`"$root\Compilar.bat`" nopause"
if ($LASTEXITCODE -ne 0) { throw 'Falha na compilacao.' }

$exe = Join-Path $root 'dist\BMonitorHUD\BMonitorHUD.exe'
$ver = [System.Reflection.AssemblyName]::GetAssemblyName($exe).Version
$v = '{0}.{1}.{2}' -f $ver.Major, $ver.Minor, $ver.Build

# Novidades da versao (obrigatorio: sem notas nao ha release)
$notasArq = Join-Path $root "tools\notas\$v.txt"
if (-not (Test-Path $notasArq)) { throw "Escreva as novidades da versao em tools\notas\$v.txt (uma linha por novidade) e rode de novo." }
$notas = @([System.IO.File]::ReadAllLines($notasArq, [System.Text.Encoding]::UTF8) | ForEach-Object { $_.Trim() } | Where-Object { $_.Length -gt 0 })
if ($notas.Count -eq 0) { throw "tools\notas\$v.txt esta vazio." }
# vai dentro do pacote (mostrado uma vez depois da atualizacao)
[System.IO.File]::WriteAllLines((Join-Path $root 'dist\BMonitorHUD\NOVIDADES.txt'), $notas, (New-Object System.Text.UTF8Encoding($false)))

# lista dos arquivos do pacote (usada pelo instalador: so estes arquivos sao copiados e apagados)
$base = Join-Path $root 'dist\BMonitorHUD'
$lista = Get-ChildItem $base -Recurse -File | Where-Object { $_.Extension -notin '.ini','.log' -and $_.Name -ne 'ARQUIVOS.txt' } | ForEach-Object { $_.FullName.Substring($base.Length + 1) }
[System.IO.File]::WriteAllLines((Join-Path $base 'ARQUIVOS.txt'), $lista, (New-Object System.Text.UTF8Encoding($false)))

$out = Join-Path $root 'dist\release'
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
New-Item -ItemType Directory $out | Out-Null

$zip = Join-Path $out "BMonitorHUD-$v.zip"
Compress-Archive -Path (Join-Path $root 'dist\BMonitorHUD\*') -DestinationPath $zip
$sha = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLowerInvariant()

# version.json: versao, arquivo, hash e as novidades (mostradas antes de instalar)
$obj = [ordered]@{ version = $v; file = (Split-Path $zip -Leaf); sha256 = $sha; notes = $notas }
$json = $obj | ConvertTo-Json -Compress
[System.IO.File]::WriteAllText((Join-Path $out 'version.json'), $json, (New-Object System.Text.UTF8Encoding($false)))

# instalador de um arquivo so (asset EXTRA para quem baixa pela primeira vez; o auto-atualizador usa o .zip)
try { & (Join-Path $PSScriptRoot 'CriarInstalador.ps1') -OutDir $out } catch { Write-Host "AVISO: o instalador nao foi gerado: $($_.Exception.Message)" }

Write-Host "Versao : $v"
Write-Host "SHA-256: $sha"
Write-Host "Novidades: $($notas.Count) item(ns)"
Write-Host "Arquivos em $out - publique ambos no release v$v"
