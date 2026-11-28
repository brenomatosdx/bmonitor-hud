# Confere as traducoes (src\lang) e gera uma planilha para revisao por quem fala ingles/espanhol.
#  - confere que {0}, {1}... e as quebras de linha batem entre o portugues e cada traducao
#  - lista textos sem traducao
#  - grava dist\revisao-traducoes.csv (abre no Excel): Portugues | English | Espanol | Comentario do revisor
# Uso: powershell -ExecutionPolicy Bypass -File tools\ConferirIdiomas.ps1
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dir = Join-Path $root 'src\lang'
$u = New-Object System.Text.UTF8Encoding($false)
function ReadT($f) { $t = @{}; foreach ($l in [IO.File]::ReadAllLines($f, $u)) { $i = $l.IndexOf('|'); if ($i -lt 1) { continue }; $t[[int]$l.Substring(0, $i)] = $l.Substring($i + 1) }; $t }
$pt = ReadT "$dir\ui.txt"; $en = ReadT "$dir\en.txt"; $es = ReadT "$dir\es.txt"
$tech = '^(nvidia|dedicated|unreal|@echo|tasklist|rmdir|del /f|start ""|if not|" |Processor|% Processor|Segoe|BMonitor HUD$|Breno Matos|-install|-uninstall|/|-dup| SUB_| 2a73|--query|GPU Engine|Utilization|streamlabs)'
$problems = 0; $rows = @()
foreach ($k in ($pt.Keys | Sort-Object)) {
    $p = $pt[$k]
    if ($p -match $tech -or $p -match 'ProPrayer|Fatality|FATALITY') { continue }
    foreach ($lang in @(@('EN', $en), @('ES', $es))) {
        $t = $lang[1]
        if (-not $t.ContainsKey($k)) { Write-Host ("SEM TRADUCAO {0} #{1}: {2}" -f $lang[0], $k, $p); $problems++; continue }
        $x = $t[$k]
        $a = ([regex]::Matches($p, '\{\d+(:[^}]*)?\}') | ForEach-Object { $_.Value } | Sort-Object) -join ','
        $b = ([regex]::Matches($x, '\{\d+(:[^}]*)?\}') | ForEach-Object { $_.Value } | Sort-Object) -join ','
        if ($a -ne $b) { Write-Host ("MARCADORES DIFERENTES {0} #{1}: PT [{2}] x [{3}]" -f $lang[0], $k, $a, $b); $problems++ }
        $nl1 = ([regex]::Matches($p, '\\n')).Count; $nl2 = ([regex]::Matches($x, '\\n')).Count
        if ($nl1 -ne $nl2) { Write-Host ("QUEBRAS DE LINHA DIFERENTES {0} #{1}" -f $lang[0], $k); $problems++ }
    }
    $rows += [pscustomobject]@{ 'Portugues' = $p.Replace('\n', ' / '); 'English' = ($en[$k]).Replace('\n', ' / '); 'Espanol' = ($es[$k]).Replace('\n', ' / '); 'Comentario do revisor' = '' }
}
$out = Join-Path $root 'dist'; New-Item -ItemType Directory -Force $out | Out-Null
$csv = Join-Path $out 'revisao-traducoes.csv'
$rows | Export-Csv -Path $csv -NoTypeInformation -Encoding UTF8 -Delimiter ';'
Write-Host "Problemas encontrados: $problems"
Write-Host "Planilha para revisao: $csv ($($rows.Count) textos)"
