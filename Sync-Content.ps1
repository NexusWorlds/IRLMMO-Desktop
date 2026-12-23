param(
    [string]$AndroidRoot = (Join-Path $PSScriptRoot '..\IRLMMO.Android'),
    [string]$EditorRoot = (Join-Path $PSScriptRoot '..\IRLMMO.GameEditor'),
    [switch]$EffectsOnly,
    [switch]$InstancesOnly,
    [switch]$UiOnly,
    [switch]$EventsOnly,
    [switch]$GatheringOnly,
    [switch]$CraftingOnly,
    [switch]$ArtIndexOnly,
    [switch]$HudVectorsOnly
)
$ErrorActionPreference = 'Stop'
if (!$EffectsOnly -and !$UiOnly -and !$EventsOnly -and !$GatheringOnly -and !$CraftingOnly -and !$ArtIndexOnly -and !$HudVectorsOnly) {
    foreach ($name in @('dungeon_gates.png','dungeon_details.png')){
        Copy-Item -LiteralPath (Join-Path $AndroidRoot "app/src/main/res/drawable-nodpi/$name") -Destination (Join-Path $PSScriptRoot "Client/$name") -Force
    }
}
if ($EffectsOnly) {
    & (Join-Path $PSScriptRoot 'Sync-Presentation.ps1') -AndroidRoot $AndroidRoot -EffectsOnly
    return
}
$content = Join-Path $PSScriptRoot 'Client\Content'
# Keep sprite overlays identical to the editor's standalone stage.
Copy-Item -LiteralPath (Join-Path $EditorRoot 'Source/MaterialColors.cs') -Destination (Join-Path $PSScriptRoot 'Client/MaterialColors.cs') -Force
Copy-Item -LiteralPath (Join-Path $EditorRoot 'Source/ActorEffect.cs') -Destination (Join-Path $PSScriptRoot 'Client/ActorEffect.cs') -Force
$ui = Join-Path $content 'ui'
$art = Join-Path $content 'art'
[void][IO.Directory]::CreateDirectory($ui)
[void][IO.Directory]::CreateDirectory($art)
$vector = Join-Path $AndroidRoot 'app\src\main\res\drawable'
$drawable = Join-Path $AndroidRoot 'app\src\main\res\drawable-nodpi'
$catalogue = Join-Path $AndroidRoot 'app\src\main\res-catalogue\drawable-nodpi'
$pendingPath = Join-Path $AndroidRoot 'config\inventory-pending.txt'
$pendingCatalogue = @(if (Test-Path -LiteralPath $pendingPath) { Get-Content -LiteralPath $pendingPath })
function Sync-AndroidArtIndex {
    # Import Android's actual key-to-drawable associations, not guesses at filenames.
    $src = Join-Path $AndroidRoot 'app\src\main\java\com\nexusworlds\irlmmo'
    $index = @{}
    foreach ($name in @('InventoryIconResolver.kt','CharacterSheetIconResolver.kt','TalentAbilityIconCatalog.kt','ProjectDrawableKeys.kt')) {
        $path = Join-Path $src $name
        if (Test-Path $path) { foreach ($m in [regex]::Matches([IO.File]::ReadAllText($path),'"([^"\r\n]+)"\s+to\s+R\.drawable\.([a-zA-Z0-9_]+)')) { $index[$m.Groups[1].Value] = $m.Groups[2].Value } }
    }
    # Android resource merging also resolves <item type="drawable"> aliases.
    # Flatten them into the index for both item keys and direct drawable requests.
    [xml]$resources = [IO.File]::ReadAllText((Join-Path $AndroidRoot 'app/src/main/res/values-nodpi/drawable_image_aliases.xml'))
    $targets = @{}
    foreach ($item in $resources.SelectNodes("/resources/item[@type='drawable']")) {
        if ($item.InnerText.Trim() -notmatch '^@drawable/([a-z0-9_]+)$') { throw "Unsupported drawable alias $($item.name)" }
        $targets[$item.name] = $Matches[1]
        $index[$item.name] = $item.name
    }
    foreach ($key in @($index.Keys)) {
        $value = $index[$key]
        $hops = 0
        while ($targets.ContainsKey($value)) {
            if (++$hops -gt $targets.Count) { throw "Cyclic drawable alias for $key" }
            $value = $targets[$value]
        }
        $index[$key] = $value
    }
    $referenced = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($key in $index.Values) { [void]$referenced.Add($key) }
    foreach ($dir in @($drawable,$catalogue,$vector)) {
        if (Test-Path $dir) { foreach ($file in [IO.Directory]::GetFiles($dir)) {
            if ($dir -eq $catalogue -and $pendingCatalogue -contains [IO.Path]::GetFileName($file)) { continue }
            if ($referenced.Contains([IO.Path]::GetFileNameWithoutExtension($file))) { [IO.File]::Copy($file,(Join-Path $art ([IO.Path]::GetFileName($file))),$true); [void]$referenced.Remove([IO.Path]::GetFileNameWithoutExtension($file)) }
        } }
    }
    foreach ($alias in $targets.Keys) {
        if ($referenced.Contains($index[$alias])) { throw "Missing Android drawable $($index[$alias]) for $alias" }
    }
    $index | ConvertTo-Json -Depth 2 | Set-Content (Join-Path $content 'art-index.json') -Encoding UTF8
}
if ($ArtIndexOnly) { Sync-AndroidArtIndex; return }
if ($CraftingOnly -or (!$GatheringOnly -and !$EventsOnly -and !$HudVectorsOnly -and !$UiOnly -and !$InstancesOnly)) {
    $drawables = Join-Path $AndroidRoot 'app/src/main/res/drawable-nodpi'
    foreach ($name in @('alchemy_pestle','alchemy_work_surface','blacksmith_anvil_work_surface','blacksmith_hammer_first_person',
        'forge_bellows_body','forge_bellows_nozzle','forge_bellows_rear','forge_work_surface','forge_work_surface_filled','forge_work_surface_pour',
        'leatherworking_knife','leatherworking_work_surface','tailoring_needle','tailoring_work_surface')) {
        [IO.File]::Copy((Join-Path $drawables "$name.webp"),(Join-Path $art "$name.webp"),$true)
    }
    if ($CraftingOnly) { & (Join-Path $PSScriptRoot 'Sync-Presentation.ps1') -AndroidRoot $AndroidRoot; return }
}
if ($GatheringOnly -or (!$EventsOnly -and !$HudVectorsOnly -and !$UiOnly -and !$InstancesOnly)) {
    $drawables = Join-Path $AndroidRoot 'app/src/main/res/drawable-nodpi'
    $tools = @('mining_pickaxe_first_person','herbalism_sickle','herbalism_leaf_particle','hud_gui_resource_leaf','fantasy_rocks_tall_01')
    foreach ($stage in 0..3) { $tools += "herbalism_harvest_stage_$stage","mining_ore_stage_$stage" }
    foreach ($name in $tools) {
        [IO.File]::Copy((Join-Path $drawables "$name.webp"),(Join-Path $art "$name.webp"),$true)
    }
    foreach ($file in 'resource_node_ore.png','resource_node_herb.png') {
        [IO.File]::Copy((Join-Path $drawables $file),(Join-Path $art $file),$true)
    }
    # InventoryIconResolver's Wild Herb is a values-nodpi alias, not a standalone image.
    [xml]$aliases = [IO.File]::ReadAllText((Join-Path $AndroidRoot 'app/src/main/res/values-nodpi/drawable_image_aliases.xml'))
    $herb = $aliases.SelectSingleNode("/resources/item[@type='drawable' and @name='icon_inventory_wild_herb']")
    if ($herb -and $herb.InnerText -match '^@drawable/(\w+)$') {
        [IO.File]::Copy((Join-Path $drawables ($Matches[1]+'.webp')),(Join-Path $art 'icon_inventory_wild_herb.webp'),$true)
    }
    if ($GatheringOnly) { & (Join-Path $PSScriptRoot 'Sync-Presentation.ps1') -AndroidRoot $AndroidRoot; return }
}
if ($EventsOnly -or (!$HudVectorsOnly -and !$UiOnly -and !$InstancesOnly)) {
    $drawables = Join-Path $AndroidRoot 'app/src/main/res/drawable-nodpi'
    foreach ($layer in @('dark','body','wisp')) {
        $file = "world_event_fog_billow_$layer.webp"
        [IO.File]::Copy((Join-Path $drawables $file),(Join-Path $art $file),$true)
    }
    foreach ($file in @('world_event_bone_rising_grave.png','world_buff_alpha_madness.webp')) {
        [IO.File]::Copy((Join-Path $drawables $file),(Join-Path $art $file),$true)
    }
    if ($EventsOnly) { & (Join-Path $PSScriptRoot 'Sync-Presentation.ps1') -AndroidRoot $AndroidRoot; return }
}
if (!$HudVectorsOnly -and !$UiOnly) {
    $instances = Join-Path $AndroidRoot 'app\src\main\res\drawable-nodpi'
    foreach ($pattern in @('ic_group_loot_pass.png','ic_group_loot_dice.png','tavern_*_v1.webp','guild_hall_*_v1.png','home_shell_*.webp','home_yard_*.webp','home_service_*.webp','home_station_*.webp','home_furniture_*.webp')) {
        foreach ($file in [IO.Directory]::GetFiles($instances,$pattern)) {
            [IO.File]::Copy($file,(Join-Path $art ([IO.Path]::GetFileName($file))),$true)
        }
    }
    $androidApp = Join-Path $AndroidRoot 'app/src'
    Copy-Item (Join-Path $androidApp 'main/assets/fantasy/snowgrounds_guide.json') (Join-Path $content 'SnowgroundsGuide.json') -Force
$tileRoot = Join-Path $androidApp 'main/assets/dungeon_tilesets/stone_dungeon_01'
    $tileDest = Join-Path $content 'dungeon_tilesets/stone_dungeon_01'
    [void][IO.Directory]::CreateDirectory($tileDest)
    $manifest = Get-Content -Raw -LiteralPath (Join-Path $tileRoot 'tileset.json') | ConvertFrom-Json
    foreach ($asset in @('tileset.json') + @($manifest.families.atlas)) {
        if ([IO.Path]::GetFileName($asset) -ne $asset) { throw 'Unexpected dungeon atlas path' }
        [IO.File]::Copy((Join-Path $tileRoot $asset),(Join-Path $tileDest $asset),$true)
    }
    $dungeon = Join-Path $androidApp 'main/assets/test_dungeon'
    $destination = Join-Path $content 'test_dungeon'
    [void][IO.Directory]::CreateDirectory((Join-Path $destination 'assets'))
    foreach ($folder in @('','assets')) {
        foreach ($file in [IO.Directory]::GetFiles((Join-Path $dungeon $folder))) {
            [IO.File]::Copy($file,(Join-Path (Join-Path $destination $folder) ([IO.Path]::GetFileName($file))),$true)
        }
    }
    $kotlin = Join-Path $androidApp 'main/java/com/nexusworlds/irlmmo'
    $sourceText = [IO.File]::ReadAllText((Join-Path $kotlin 'MerrickLines.kt'))
    $lines = [ordered]@{}
    foreach ($group in [regex]::Matches($sourceText,'(?s)val (\w+) = listOf\((.*?)\n\s*\)')) {
        $lines[$group.Groups[1].Value] = @([regex]::Matches($group.Groups[2].Value,'"([^"]+)"') | ForEach-Object { $_.Groups[1].Value })
    }
    if ($lines.Count -ne 5 -or !$lines['house']) {throw 'Unexpected MerrickLines format'}
    [IO.File]::WriteAllText((Join-Path $content 'MerrickLines.json'),($lines | ConvertTo-Json -Depth 4))
    [IO.File]::Copy((Join-Path $androidApp 'test/resources/guild-hall-v1.json'),(Join-Path $content 'guild-hall-v1.json'),$true)
    $furniture = [ordered]@{}
    $catalog = [IO.File]::ReadAllText((Join-Path $kotlin 'HomeArtCatalog.kt'))
    foreach ($item in [regex]::Matches($catalog,'"([^"]+)" to Home(?:Furnishing|Service)ArtDefinition\(\s*R.drawable.(\w+),\s*visualWidthCm = (\d+),\s*visualDepthCm = (\d+)')) {
        $furniture[$item.Groups[1].Value] = @{ key=$item.Groups[2].Value; width=[int]$item.Groups[3].Value; depth=[int]$item.Groups[4].Value }
    }
    if (!$furniture.Count) {throw 'Missing home furnishing catalogue'}
    [IO.File]::WriteAllText((Join-Path $content 'HomeArt.json'),($furniture | ConvertTo-Json -Depth 4))
    if ($InstancesOnly) { & (Join-Path $PSScriptRoot 'Sync-Presentation.ps1') -AndroidRoot $AndroidRoot; return }
}
foreach ($pattern in @('hud_*.xml','ic_achievement_unlock.xml','ic_boss_victory_trophy.xml')) {
    foreach ($file in [IO.Directory]::GetFiles($vector,$pattern)) { [IO.File]::Copy($file,(Join-Path $art ([IO.Path]::GetFileName($file))),$true) }
}
if ($HudVectorsOnly) { & (Join-Path $PSScriptRoot 'Sync-Presentation.ps1') -AndroidRoot $AndroidRoot; return }
Copy-Item -LiteralPath (Join-Path $AndroidRoot "app/src/main/java/com/nexusworlds/irlmmo/DiscordPresenceLines.kt") -Destination (Join-Path $content "DiscordPresenceLines.txt") -Force
$source = Join-Path $EditorRoot 'Source'
$layouts = [IO.Directory]::GetFiles($source, '*.json') | Where-Object {
    $_ -match '\.editor\.json$|\.layout\.json$|\.component\.json$|Combat\.actor-defaults\.json$'
}
foreach ($file in $layouts) { [IO.File]::Copy($file, (Join-Path $ui ([IO.Path]::GetFileName($file))), $true) }
# Runtime assets win wherever Android ships an actual editor document. Other
# screens use the editor source (Android embeds several through generated layouts).
$projectArt = Join-Path $content 'packs/project'
[void][IO.Directory]::CreateDirectory($projectArt)
Copy-Item (Join-Path $AndroidRoot 'app/src/main/assets/fantasy/project/*') $projectArt -Force
$runtimeUi = Join-Path $AndroidRoot 'app\src\main\assets\ui'
foreach ($file in [IO.Directory]::GetFiles($runtimeUi, '*.editor.json')) { [IO.File]::Copy($file, (Join-Path $ui ([IO.Path]::GetFileName($file))), $true) }
$tutorial = Join-Path $AndroidRoot 'app\src\main\assets\ui\Tutorials.json'
if ([IO.File]::Exists($tutorial)) { [IO.File]::Copy($tutorial, (Join-Path $ui 'Tutorials.json'), $true) }
# Both clients consume the same two packs. Process the larger Windows UI set
# separately so that its embedded icon copies also reference the packed artwork.
$packerJava=if($env:JAVA_HOME -and (Test-Path (Join-Path $env:JAVA_HOME 'bin\java.exe'))){Join-Path $env:JAVA_HOME 'bin\java.exe'}else{'java'}
$visualOutput=Join-Path $content 'packs'
& $packerJava (Join-Path $AndroidRoot 'tools\ActorPacks.java') (Join-Path $AndroidRoot 'app\src\main\assets') $visualOutput (Join-Path $AndroidRoot 'config') $ui
if ($LASTEXITCODE -ne 0) {throw 'Enemy and inventory pack verification failed.'}
foreach($name in 'enemies','inventory'){
    Copy-Item -LiteralPath (Join-Path $AndroidRoot "config\$name.sha256") -Destination (Join-Path $visualOutput "$name.sha256") -Force
}
& (Join-Path $PSScriptRoot 'Sync-Presentation.ps1') -AndroidRoot $AndroidRoot
if ($UiOnly) { return }
$images = @(foreach ($dir in @($drawable,$catalogue)) { if (Test-Path $dir) { [IO.Directory]::GetFiles($dir) | Where-Object {
    ($dir -ne $catalogue -or $pendingCatalogue -notcontains [IO.Path]::GetFileName($_)) -and
    [IO.Path]::GetFileName($_) -match '^(icon_|ability_|talent_|hud_|avatar_|portrait_|pack_|fantasy_|village_building_|bramble_guide_|combat_battleback|character_backdrop|discard_item\.)'
} } })
foreach ($file in $images) { [IO.File]::Copy($file, (Join-Path $art ([IO.Path]::GetFileName($file))), $true) }
Sync-AndroidArtIndex
& (Join-Path $PSScriptRoot 'Sync-SkillContent.ps1') -AndroidRoot $AndroidRoot
$gradle = [IO.File]::ReadAllText((Join-Path $AndroidRoot 'app\build.gradle.kts'))
$version = [regex]::Match($gradle, '(?m)^\s*versionName\s*=\s*"([^"]+)"').Groups[1].Value
$code = [regex]::Match($gradle, '(?m)^\s*versionCode\s*=\s*(\d+)').Groups[1].Value
@{ androidVersion=$version; androidCode=[int]$code; generatedUtc=[DateTime]::UtcNow.ToString('o'); layoutCount=$layouts.Count; artCount=$images.Count } |
    ConvertTo-Json | Set-Content (Join-Path $content 'baseline.json') -Encoding UTF8
Write-Host "Imported $($layouts.Count) editor definitions and $($images.Count) Android art files ($version / $code)."
# Reuse the original Android LayerLab atlas and exactly the runtime dependency versions
# from the Android Gradle build. No independently authored character artwork.
$avatarSource=Join-Path $AndroidRoot 'app\src\main\assets\avatar\layerlab'
$avatar=Join-Path $content 'avatar\layerlab'
$runtime=Join-Path $content 'spine-runtime'
[void][IO.Directory]::CreateDirectory($avatar)
[void][IO.Directory]::CreateDirectory($runtime)
Add-Type -AssemblyName WindowsBase
Add-Type -AssemblyName PresentationCore
foreach ($file in Get-ChildItem -LiteralPath $avatarSource -File) {
    $target=Join-Path $avatar $file.Name
    [IO.File]::Copy($file.FullName,$target,$true)
    if ($file.Extension -eq '.webp') {
        $png="$target.png"
        if (!(Test-Path -LiteralPath $png) -or (Get-Item -LiteralPath $png).LastWriteTimeUtc -lt $file.LastWriteTimeUtc) {
            $frame=[Windows.Media.Imaging.BitmapFrame]::Create([Uri]::new($file.FullName),[Windows.Media.Imaging.BitmapCreateOptions]::PreservePixelFormat,[Windows.Media.Imaging.BitmapCacheOption]::OnLoad)
            $encoder=[Windows.Media.Imaging.PngBitmapEncoder]::new()
            $encoder.Frames.Add($frame)
            $stream=[IO.File]::Create($png)
            try {$encoder.Save($stream)} finally {$stream.Dispose()}
        }
    }
}
$spineJars=@()
foreach($dependency in @(
    @{path='com.esotericsoftware.spine\spine-libgdx\4.2.12';name='spine-libgdx-4.2.12.jar'},
    @{path='com.badlogicgames.gdx\gdx\1.14.0';name='gdx-1.14.0.jar'}
)) {
    $dest=Join-Path $runtime $dependency.name
    $cached=Get-ChildItem -LiteralPath (Join-Path $env:USERPROFILE ('.gradle\caches\modules-2\files-2.1\'+$dependency.path)) -Recurse -Filter $dependency.name -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($cached) {[IO.File]::Copy($cached.FullName,$dest,$true)}
    if (!(Test-Path -LiteralPath $dest)) {throw "Missing Android runtime $($dependency.name). Build Android first to populate Gradle's cache."}
    $spineJars+=$dest
}
$javac=if($env:JAVA_HOME -and (Test-Path (Join-Path $env:JAVA_HOME 'bin\javac.exe'))){Join-Path $env:JAVA_HOME 'bin\javac.exe'}else{'javac'}
& $javac -encoding UTF-8 -cp ($spineJars -join ';') -d $runtime (Join-Path $PSScriptRoot 'Renderer\AvatarRenderer.java') (Join-Path $PSScriptRoot 'Renderer\CreatureFrameBaker.java') (Join-Path $AndroidRoot 'app\src\main\java\com\nexusworlds\irlmmo\ActorPack.java') (Join-Path $AndroidRoot 'app\src\main\java\com\nexusworlds\irlmmo\EquipmentDyes.java') (Join-Path $AndroidRoot 'app\src\main\java\com\nexusworlds\irlmmo\VisualFx.java')
if ($LASTEXITCODE -ne 0) {throw 'Android Spine rendering adapter did not compile.'}
Write-Host 'Imported the original Android animated character atlas and Spine rendering runtime.'
# Creature graphics are also authoritative Android content, including the metadata
# that defines frame timing, scale, direction and the foot anchor.
$creatureSource=[IO.Path]::GetFullPath((Join-Path $AndroidRoot 'app\src\main\assets\creatures'))
$creatureTarget=Join-Path $content 'creatures'
foreach($f in Get-ChildItem -LiteralPath $creatureSource -Recurse -File){
    $relative=$f.FullName.Substring($creatureSource.Length).TrimStart('\','/')
    $dest=Join-Path $creatureTarget $relative
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($dest))
    if(!(Test-Path -LiteralPath $dest) -or (Get-Item -LiteralPath $dest).Length -ne $f.Length -or (Get-Item -LiteralPath $dest).LastWriteTimeUtc -lt $f.LastWriteTimeUtc){
        [IO.File]::Copy($f.FullName,$dest,$true)
    }
}
# Reuse the Spine rigs for map pets as well. The original WebP atlas pages are
# converted losslessly into PNG for the software Spine adapter. Produce a
# desktop animation-frame cache at sync, not on the live movement thread.
$catalog=Get-Content -LiteralPath (Join-Path $creatureTarget 'creature_visual_catalog.json') -Raw | ConvertFrom-Json
foreach($definition in $catalog.entries | Where-Object renderer -eq 'spine'){
    $assetRoot=Join-Path $content $definition.assetRoot
    foreach($page in Get-ChildItem -LiteralPath $assetRoot -File -Filter '*.webp'){
        $png=$page.FullName+'.png'
        if(!(Test-Path -LiteralPath $png) -or (Get-Item -LiteralPath $png).LastWriteTimeUtc -lt $page.LastWriteTimeUtc){
            $frame=[Windows.Media.Imaging.BitmapFrame]::Create([Uri]::new($page.FullName),[Windows.Media.Imaging.BitmapCreateOptions]::PreservePixelFormat,[Windows.Media.Imaging.BitmapCacheOption]::OnLoad)
            $encoder=[Windows.Media.Imaging.PngBitmapEncoder]::new()
            $encoder.Frames.Add($frame)
            $stream=[IO.File]::Create($png)
            try{$encoder.Save($stream)}finally{$stream.Dispose()}
        }
    }
}
$java=if($env:JAVA_HOME -and (Test-Path (Join-Path $env:JAVA_HOME 'bin\java.exe'))){Join-Path $env:JAVA_HOME 'bin\java.exe'}else{'java'}
& $java '-Djava.awt.headless=true' -cp ((@($runtime)+$spineJars) -join ';') CreatureFrameBaker $content
if($LASTEXITCODE -ne 0){throw 'Android Spine creature frame generation failed.'}
& $java (Join-Path $AndroidRoot 'tools\ActorPacks.java') $content (Join-Path $content 'packs') windows
if($LASTEXITCODE -ne 0){throw 'Actor pack generation failed.'}
$licenseRoot=Join-Path $AndroidRoot 'app\src\main\assets\licenses'
if(Test-Path -LiteralPath $licenseRoot){
    $licenses=Join-Path $content 'licenses'
    [void][IO.Directory]::CreateDirectory($licenses)
    foreach($file in Get-ChildItem -LiteralPath $licenseRoot -File){[IO.File]::Copy($file.FullName,(Join-Path $licenses $file.Name),$true)}
}
