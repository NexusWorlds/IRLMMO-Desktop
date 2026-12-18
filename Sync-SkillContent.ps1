param([string]$AndroidRoot = (Join-Path $PSScriptRoot '..\IRLMMO.Android'))
$ErrorActionPreference = 'Stop'
$src = Join-Path $AndroidRoot 'app\src\main\java\com\nexusworlds\irlmmo'
$content = Join-Path $PSScriptRoot 'Client\Content'
$source = [IO.File]::ReadAllText((Join-Path $src 'TalentAbilityIconCatalog.kt'))
$stable = @{}; $ids = @{}; $labels = @{}
foreach ($m in [regex]::Matches($source, '"([^"\r\n]+)"\s+to\s+R\.drawable\.([a-zA-Z0-9_]+)')) { $stable[$m.Groups[1].Value] = $m.Groups[2].Value }
foreach ($m in [regex]::Matches($source, '"([a-z0-9_]+)"\s+to\s+"([a-z0-9_]+)"')) {
    if ($stable.ContainsKey($m.Groups[2].Value)) { $ids[$m.Groups[1].Value] = $stable[$m.Groups[2].Value] }
}
# Runtime companion ability IDs have an explicit when-clause instead of an alias.
foreach ($m in [regex]::Matches($source, '(?m)^\s*((?:"[a-z0-9_]+"\s*,\s*)*"[a-z0-9_]+")\s*->\s*R\.drawable\.([a-z0-9_]+)')) {
    foreach ($id in [regex]::Matches($m.Groups[1].Value,'"([a-z0-9_]+)"')) { $ids[$id.Groups[1].Value] = $m.Groups[2].Value }
}
$tactics = [IO.File]::ReadAllText((Join-Path $src 'CombatTacticalPresentation.kt'))
$constants = @{}
foreach ($m in [regex]::Matches($tactics,'private const val (\w+) = "([a-z0-9_]+)"')) { $constants[$m.Groups[1].Value]=$m.Groups[2].Value }
$buttonBody = [regex]::Match($tactics,'(?s)fun buttonLabel\(.*?= when \(id\) \{(.*?)\r?\n    \}').Groups[1].Value
foreach ($m in [regex]::Matches($buttonBody,'(?m)^\s*(?:"([a-z0-9_]+)"|([A-Z_]+))\s*->\s*"([^"\r\n]+)"')) {
    $id=if($m.Groups[1].Success){$m.Groups[1].Value}else{$constants[$m.Groups[2].Value]}
    if($id){$labels[$id]=$m.Groups[3].Value}
}
$effectSource=[IO.File]::ReadAllText((Join-Path $src 'CombatBattleViews.kt'))
$effectStart=$effectSource.IndexOf('internal object CombatEffectIconCatalog')
$effectMap=@{}
if($effectStart -ge 0){
    $effectBody=[regex]::Match($effectSource.Substring($effectStart),'(?s)private val icons = mapOf\((.*?)\r?\n    \)').Groups[1].Value
    foreach($m in [regex]::Matches($effectBody,'"([^"\r\n]+)"\s+to\s+R\.drawable\.([a-zA-Z0-9_]+)')){$effectMap[$m.Groups[1].Value]=$m.Groups[2].Value}
}
foreach($note in @('Root','Third','Fifth')){$labels['bard_'+$note.ToLowerInvariant()+'_note']=$note}
@{stableKeys=$stable;abilityIds=$ids;buttonLabels=$labels;effectIcons=$effectMap} | ConvertTo-Json -Depth 4 | Set-Content (Join-Path $content 'skill-presentation.json') -Encoding UTF8
# The same raster files are used by the Android runtime and JSON editor preview.
$res=Join-Path $AndroidRoot 'app\src\main\res\drawable-nodpi'
$dest=Join-Path $content 'art'
$casts=[IO.File]::ReadAllText((Join-Path $src 'CombatCastViews.kt'))
$castArt=@([regex]::Matches($casts,'R\.drawable\.(\w+)') | ForEach-Object {$_.Groups[1].Value})
foreach($key in @($stable.Values)+@($ids.Values)+@($effectMap.Values)+$castArt+@('ability_consumable','ability_retreat') | Sort-Object -Unique){
    foreach($file in [IO.Directory]::GetFiles($res,"$key.*")){[IO.File]::Copy($file,(Join-Path $dest ([IO.Path]::GetFileName($file))),$true)}
}
Write-Host "Imported $($stable.Count) skill artwork mappings, $($ids.Count) ability IDs and $($labels.Count) combat labels from Android."

