# Atualiza src\lang\ui.txt com TODOS os textos que o codigo passa por Lang.T("..."), mantendo as traducoes ja feitas
# (casadas pelo texto em portugues) e escrevendo em src\lang\falta.txt o que ainda precisa de traducao.
# Fluxo para um texto novo:  1) escreva Lang.T("texto") no codigo  2) rode este script  3) traduza as linhas de falta.txt
# acrescentando-as em en.txt e es.txt (mesmo numero)  4) rode tools\GerarIdiomas.ps1 e compile.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dir = Join-Path $root 'src\lang'
$u = New-Object System.Text.UTF8Encoding($false)
function Dec([string]$x) { $x = [regex]::Replace($x, '\\u([0-9A-Fa-f]{4})', { param($m) [string][char][Convert]::ToInt32($m.Groups[1].Value, 16) }); $x.Replace('\n', "`n").Replace('\r', "`r").Replace('\t', "`t").Replace('\"', '"').Replace('\\', '\') }
function Enc([string]$x) { $x.Replace("`n", '\n').Replace("`r", '\r').Replace("`t", '\t') }
function ReadT($f) { $t = @{}; foreach ($l in [IO.File]::ReadAllLines($f, $u)) { $i = $l.IndexOf('|'); if ($i -lt 1) { continue }; $t[[int]$l.Substring(0, $i)] = $l.Substring($i + 1).Replace('\n', "`n").Replace('\r', "`r").Replace('\t', "`t") }; $t }

$ui = ReadT "$dir\ui.txt"; $en = ReadT "$dir\en.txt"; $es = ReadT "$dir\es.txt"
$enMap = New-Object 'System.Collections.Generic.Dictionary[string,string]'; $esMap = New-Object 'System.Collections.Generic.Dictionary[string,string]'
foreach ($k in $ui.Keys) { if ($en.ContainsKey($k)) { $enMap[$ui[$k]] = $en[$k] }; if ($es.ContainsKey($k)) { $esMap[$ui[$k]] = $es[$k] } }

$keys = New-Object System.Collections.Generic.List[string]; $seen = New-Object 'System.Collections.Generic.HashSet[string]'
foreach ($f in (Get-ChildItem "$root\src\*.cs" | Where-Object { $_.Name -ne 'LangData.cs' -and $_.Name -ne 'Lang.cs' })) {
    $t = [IO.File]::ReadAllText($f.FullName, $u)
    foreach ($m in [regex]::Matches($t, 'Lang\.T\(\s*"((?:[^"\\\r\n]|\\.)*)"\s*\)')) { $d = Dec $m.Groups[1].Value; if ($seen.Add($d)) { $keys.Add($d) } }
}
$o1 = @(); $o2 = @(); $o3 = @(); $miss = @()
for ($i = 0; $i -lt $keys.Count; $i++) {
    $k = $keys[$i]; $o1 += "$i|" + (Enc $k)
    if ($enMap.ContainsKey($k)) { $o2 += "$i|" + (Enc $enMap[$k]) } else { $miss += "$i|" + (Enc $k) }
    if ($esMap.ContainsKey($k)) { $o3 += "$i|" + (Enc $esMap[$k]) }
}
[IO.File]::WriteAllLines("$dir\ui.txt", $o1, $u); [IO.File]::WriteAllLines("$dir\en.txt", $o2, $u); [IO.File]::WriteAllLines("$dir\es.txt", $o3, $u)
[IO.File]::WriteAllLines("$dir\falta.txt", $miss, $u)
Write-Host "Textos: $($keys.Count)  |  sem traducao (ver src\lang\falta.txt): $($miss.Count)"
