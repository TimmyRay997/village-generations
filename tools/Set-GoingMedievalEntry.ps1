param([Parameter(Mandatory=$true)][string]$GameDirectory)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $GameDirectory).Path
if (Get-Process -Name 'Going Medieval' -ErrorAction SilentlyContinue) {
    throw 'Close Going Medieval before editing the loader configuration.'
}
foreach ($file in 'Going Medieval.exe','Going Medieval_Data/Managed/Assembly-CSharp.dll','BepInEx/core/BepInEx.dll') {
    if (!(Test-Path -LiteralPath (Join-Path $root $file) -PathType Leaf)) {
        throw "Missing $file. Check the game directory and BepInEx installation."
    }
}
$path = Join-Path $root 'BepInEx/config/BepInEx.cfg'
if (!(Test-Path -LiteralPath $path)) {
    # A new installation can use the correct entry point on its first launch.
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path)) | Out-Null
    $initial = @'
[Preloader.Entrypoint]
Assembly = Assembly-CSharp.dll
Type = MainMenuView
Method = Start
'@
    $stream = [IO.File]::Open($path, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
    try {
        $bytes = [Text.Encoding]::UTF8.GetBytes($initial + [Environment]::NewLine)
        $stream.Write($bytes, 0, $bytes.Length)
    }
    finally { $stream.Dispose() }
    Write-Output 'Created BepInEx.cfg with MainMenuView.Start for the first launch.'
    return
}
$source = [IO.File]::ReadAllText($path)
$section = [regex]::Matches($source, '(?ms)^\[Preloader\.Entrypoint\][ \t]*\r?\n.*?(?=^\[|\z)')
if ($section.Count -ne 1) { throw 'Expected one [Preloader.Entrypoint] section.' }
$original = $section[0].Value
$updated = $original
$defaults = @{Assembly='UnityEngine.CoreModule.dll'; Type='Application'; Method='.cctor'}
$target = @{Assembly='Assembly-CSharp.dll'; Type='MainMenuView'; Method='Start'}
foreach ($key in $defaults.Keys) {
    $pattern = "(?m)^([ \t]*$key[ \t]*=[ \t]*)([^\r\n]*)"
    $lines = [regex]::Matches($original, $pattern)
    if ($lines.Count -ne 1) { throw "Missing or duplicate entry: $key" }
    $current = $lines[0].Groups[2].Value.Trim()
    if ($current -cne $defaults[$key] -and $current -cne $target[$key]) {
        throw "Custom $key setting detected. Check compatibility with other mods first."
    }
    $updated = [regex]::Replace($updated, $pattern, '${1}' + $target[$key])
}
if ($updated -ceq $original) {
    Write-Output 'MainMenuView.Start is already configured.'
    return
}
$backup = $path + '.vg-' + [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmssfff') + '.bak'
$temporary = $path + '.' + [Guid]::NewGuid().ToString('N') + '.tmp'
try {
    [IO.File]::WriteAllText($temporary, $source.Replace($original, $updated), [Text.UTF8Encoding]::new($false))
    [IO.File]::Replace($temporary, $path, $backup)
    Write-Output "Using MainMenuView.Start. Original configuration: $backup"
}
finally {
    if ([IO.File]::Exists($temporary)) { [IO.File]::Delete($temporary) }
}
