#requires -Version 7.0
<#
Creates a new, checked snapshot without starting the game or writing to the
profile. The input is the WHOLE Going Medieval profile, not a village folder.
Backups do not isolate a test. Keep test players on a separate persistent path.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ProfileDirectory,
    [Parameter(Mandatory)][string[]]$GameDirectory,
    [Parameter(Mandatory)][string]$BackupDirectory
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
function Assert-PlainPath([string]$Target) {
    $item = Get-Item -LiteralPath $Target -Force
    while ($null -ne $item) {
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw "Link or junction in path $($item.FullName)"
        }
        if ($item -is [IO.DirectoryInfo]) { $item = $item.Parent } else { $item = $item.Directory }
    }
}
function Resolve-PlainFolder([string]$Value) {
    $dir = Get-Item -LiteralPath $Value -Force
    if (!$dir.PSIsContainer) { throw "Expected a directory at $Value" }
    Assert-PlainPath $dir.FullName
    return $dir.FullName
}
function Assert-GameClosed {
    if (Get-Process -Name 'Going Medieval' -ErrorAction SilentlyContinue) {
        throw 'Please exit Going Medieval first.'
    }
}
function Get-PlainFiles([string]$Folder) {
    foreach ($item in Get-ChildItem -LiteralPath $Folder -Force) {
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Link in source $($item.FullName)" }
        if ($item.PSIsContainer) { Get-PlainFiles $item.FullName }
        else { $item }
    }
}
Assert-GameClosed
$profileRoot = Resolve-PlainFolder $ProfileDirectory
$games = @($GameDirectory | ForEach-Object { Resolve-PlainFolder $_ } | Select-Object -Unique)
if ($games.Count -eq 0) { throw 'At least one game folder is required.' }
$backupRoot = Resolve-PlainFolder $BackupDirectory
foreach ($dir in @($profileRoot) + $games) {
    $rel = [IO.Path]::GetRelativePath($dir,$backupRoot)
    if (![IO.Path]::IsPathRooted($rel) -and $rel -notmatch '^\.\.([\\/]|$)') {
        throw "Backup destination is inside $dir"
    }
}
$saves = Resolve-PlainFolder (Join-Path $profileRoot 'VillageSaves')
if (!(Test-Path -LiteralPath "$saves/VillageSavesList.sav" -PathType Leaf)) { throw 'Missing village index.' }
foreach ($dir in $games) {
    if (!(Test-Path -LiteralPath "$dir/Going Medieval.exe" -PathType Leaf)) { throw "Unknown game directory $dir" }
}
function Get-BackupInputs {
    $roots = [ordered]@{
        'Player/VillageSaves' = $saves
        'Player/VillageGenerations' = "$profileRoot/VillageGenerations"
    }
    for ($i = 0; $i -lt $games.Count; $i++) {
        $configDir = "$($games[$i])/BepInEx/config"
        $roots["Game-$i/config/VillageGenerations"] = "$configDir/VillageGenerations"
        $roots["Game-$i/config/local.villagegenerations.goingmedieval.cfg"] = "$configDir/local.villagegenerations.goingmedieval.cfg"
    }
    foreach ($entry in $roots.GetEnumerator()) {
        if (!(Test-Path -LiteralPath $entry.Value)) { continue }
        Assert-PlainPath $entry.Value
        $src = Get-Item -LiteralPath $entry.Value -Force
        if (!$src.PSIsContainer) {
            [pscustomobject]@{Source=$src.FullName; Relative=$entry.Key}
            continue
        }
        foreach ($file in Get-PlainFiles $src.FullName) {
            $rel = [IO.Path]::GetRelativePath($src.FullName,$file.FullName)
            [pscustomobject]@{Source=$file.FullName; Relative=Join-Path $entry.Key $rel}
        }
    }
}
$files = @(Get-BackupInputs)
if ($files.Count -eq 0) { throw 'Empty backup input.' }
$label = 'VillageProfile-{0}-{1}' -f (Get-Date -Format 'yyyyMMdd-HHmmss'),[guid]::NewGuid().ToString('N').Substring(0,8)
$outDir = (New-Item -ItemType Directory -Path (Join-Path $backupRoot $label)).FullName
$manifest = foreach ($item in $files) {
    $to = Join-Path $outDir $item.Relative
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($to))
    $expected = (Get-FileHash -LiteralPath $item.Source -Algorithm SHA256).Hash
    [IO.File]::Copy($item.Source,$to,$false)
    if ((Get-FileHash -LiteralPath $to -Algorithm SHA256).Hash -ne $expected) {
        throw "Copied checksum mismatch $to"
    }
    [pscustomobject]@{Source=$item.Source; Relative=$item.Relative; SHA256=$expected}
}
Assert-GameClosed
$final = @(Get-BackupInputs)
if (Compare-Object -ReferenceObject $files -DifferenceObject $final -Property Source,Relative) {
    throw 'The profile file list changed while copying. Snapshot incomplete.'
}
foreach ($row in $manifest) {
    if ((Get-FileHash -LiteralPath $row.Source -Algorithm SHA256).Hash -ne $row.SHA256) {
        throw "Source changed while copying $($row.Source)"
    }
}
Assert-GameClosed
$manifest | Export-Csv -LiteralPath "$outDir/verified.csv" -NoTypeInformation -Encoding utf8BOM
[pscustomobject]@{Snapshot=$outDir; Verified=$files.Count; GameFolders=$games.Count}
