# Gera src\LangData.cs a partir de src\lang\ui.txt (textos em portugues), en.txt e es.txt (traducoes).
# Formato das linhas: <numero>|<texto>   (\n = quebra de linha). O numero e o da linha em ui.txt.
# Para traduzir um texto novo: acrescente a linha em ui.txt (proximo numero), a traducao em en.txt/es.txt, e rode:
#   powershell -ExecutionPolicy Bypass -File tools\GerarIdiomas.ps1
# No codigo, o texto deve estar escrito como Lang.T("o mesmo texto em portugues").
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dir = Join-Path $root 'src\lang'
$utf8 = New-Object System.Text.UTF8Encoding($false)

function Read-Table([string]$file) {
    $t = @{}
    foreach ($line in [System.IO.File]::ReadAllLines($file, $utf8)) {
        $i = $line.IndexOf('|'); if ($i -lt 1) { continue }
        $n = 0; if (-not [int]::TryParse($line.Substring(0, $i), [ref]$n)) { continue }
        $v = $line.Substring($i + 1).Replace('\n', "`n").Replace('\r', "`r").Replace('\t', "`t")
        $t[$n] = $v
    }
    return $t
}
function CsStr([string]$s) {
    if ($null -eq $s) { $s = '' }
    $b = New-Object System.Text.StringBuilder
    foreach ($c in $s.ToCharArray()) {
        switch ($c) {
            '\' { [void]$b.Append('\\') }
            '"' { [void]$b.Append('\"') }
            "`n" { [void]$b.Append('\n') }
            "`r" { [void]$b.Append('\r') }
            "`t" { [void]$b.Append('\t') }
            default { if ([int]$c -gt 126) { [void]$b.Append('\u' + ([int]$c).ToString('X4')) } else { [void]$b.Append($c) } }
        }
    }
    return '"' + $b.ToString() + '"'
}

$pt = Read-Table (Join-Path $dir 'ui.txt'); $en = Read-Table (Join-Path $dir 'en.txt'); $es = Read-Table (Join-Path $dir 'es.txt')
$max = ($pt.Keys | Measure-Object -Maximum).Maximum
function Arr([string]$name, $tab) {
    $items = for ($i = 0; $i -le $max; $i++) {
        if ($tab.ContainsKey($i)) {
            $v = $tab[$i]
            if ($name -ne 'Pt' -and $pt.ContainsKey($i)) {
                # editores tiram os espacos do fim da linha: devolve os espacos de borda do texto original (fragmentos como "CPU " + valor)
                $orig = $pt[$i]
                $lead = $orig.Substring(0, $orig.Length - $orig.TrimStart().Length); $trail = $orig.Substring($orig.TrimEnd().Length)
                $v = $lead + $v.Trim() + $trail
            }
            CsStr $v
        } else { '""' }
    }
    "        public static readonly string[] $name = new string[] {`r`n            " + ($items -join ",`r`n            ") + "`r`n        };"
}
$cs = "namespace PCMonitor`r`n{`r`n    // Gerado por tools\GerarIdiomas.ps1 - nao editar a mao`r`n    public static class LangData`r`n    {`r`n" + (Arr 'Pt' $pt) + "`r`n" + (Arr 'En' $en) + "`r`n" + (Arr 'Es' $es) + "`r`n    }`r`n}`r`n"
[System.IO.File]::WriteAllText((Join-Path $root 'src\LangData.cs'), $cs, (New-Object System.Text.UTF8Encoding($true)))
$missEn = 0; $missEs = 0; foreach ($k in $pt.Keys) { if (-not $en.ContainsKey($k)) { $missEn++ }; if (-not $es.ContainsKey($k)) { $missEs++ } }
Write-Host "Textos: $($pt.Count)  |  sem traducao: EN $missEn, ES $missEs (os tecnicos ficam sem traducao de proposito)"
