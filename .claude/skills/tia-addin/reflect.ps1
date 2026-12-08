# Zeigt Basistyp und Properties (mit Typ) von Openness-Typen, ohne TIA zu starten.
# Aufruf: powershell -NoProfile -File reflect.ps1 "Siemens.Engineering.HmiUnified.UI.Screens.HmiScreenWindow,Siemens.Engineering.HmiUnified.UI.Base.HmiScreenItemBase"
#         optional -Dir "C:\Program Files\Siemens\Automation\Portal V21\PublicAPI\V21\net48"
# Typnamen kommagetrennt in EINEM Argument (bei -File werden weitere Argumente nicht an ein Array gebunden).
param(
  [Parameter(Mandatory = $true, Position = 0)][string]$TypeNames,
  [string]$Dir = 'C:\Program Files\Siemens\Automation\Portal V21\PublicAPI\V21\net48'
)
$global:refDir = $Dir
$global:missing = @{}
[AppDomain]::CurrentDomain.add_ReflectionOnlyAssemblyResolve({ param($s, $e)
  $n = (New-Object System.Reflection.AssemblyName($e.Name)).Name
  $p = Join-Path $global:refDir "$n.dll"
  if (Test-Path $p) { return [Reflection.Assembly]::ReflectionOnlyLoadFrom($p) }
  try { return [Reflection.Assembly]::ReflectionOnlyLoad($e.Name) } catch { $global:missing[$e.Name] = 1; return $null } })
$asms = Get-ChildItem $Dir -Filter *.dll | ForEach-Object { [Reflection.Assembly]::ReflectionOnlyLoadFrom($_.FullName) }
foreach ($tn in ($TypeNames -split ',' | ForEach-Object { $_.Trim() } | Where-Object { $_ })) {
  try {
    $t = $null; foreach ($a in $asms) { $t = $a.GetType($tn); if ($t) { break } }
    if (-not $t) { "## $tn NOT FOUND"; continue }
    $bt = try { "$($t.BaseType.FullName)" } catch { "?" }
    "## $($t.FullName) : $bt"
    try {
      if ($t.IsEnum) { [Enum]::GetNames($t) | ForEach-Object { "  E $_" } }
      $t.GetProperties() | ForEach-Object {
        "  P $($_.Name) : $($_.PropertyType.ToString() -replace 'System.Collections.Generic.','') (decl $($_.DeclaringType.Name))" }
    } catch { "  ERR $_" }
  } catch { "ERR2 $tn $_" }
}
if ($global:missing.Count) { "missing: " + ($global:missing.Keys -join '; ') }
