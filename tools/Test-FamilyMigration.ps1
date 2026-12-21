# Run in a fresh PowerShell 7 process. All writes stay in a unique test folder.
param([string]$Save, [string]$Family)
$ErrorActionPreference = 'Stop'
$root = Join-Path ([IO.Path]::GetTempPath()) ("vg-" + [guid]::NewGuid().ToString('N'))
New-Item $root -ItemType Directory | Out-Null
$code = Get-Content "$PSScriptRoot/../src/FamilyMigration.cs" -Raw
$code += @"
namespace VillageGenerations {
    public sealed partial class Plugin {
        private string previousGameDirectory;
        private class SaveState { public int SchemaVersion = 2; }
        private static class Logger {
            public static void LogInfo(string s) { Console.WriteLine(s); }
            public static void LogWarning(string s) { Console.WriteLine(s); }
        }
        public Plugin(string root, string legacy) { archiveRoot = root; previousGameDirectory = legacy; }
        public void Restore(string file, string dest) { RestoreFamily(file, dest); }
        public void Backup(string file, string dest) { ArchiveFamily(file, dest, File.ReadAllText(dest)); }
        public bool Create(string dest) { return PublishMissing(dest, "conflict"); }
        public string Pending(string save,string dest) {return PendingFamily(save,dest);}
        public bool Preserve(string save,string dest,string json) {return TryPreserveSnapshot(save,dest,json);}
    }
}
"@
Add-Type -CompilerOptions "/nowarn:1701,1702" -TypeDefinition $code -ReferencedAssemblies @("$PSHOME/Newtonsoft.Json.dll",'System.Console','System.Security.Cryptography','System.Linq.Expressions','System.ComponentModel.TypeConverter','System.ObjectModel','System.Runtime.Serialization.Primitives','System.ComponentModel.Primitives','System.Linq','System.Collections')
$file = "$root/sample.sav"
$old = "$root/old/BepInEx/config/VillageGenerations"
New-Item $old -ItemType Directory | Out-Null
if ($Save) { Copy-Item $Save $file } else { Set-Content $file 'revision A' }
if ($Family) { Copy-Item $Family "$old/key.json" } else { Set-Content "$old/key.json" '{"SchemaVersion":2,"FamilyLinks":[]}' }
$first = [VillageGenerations.Plugin]::new("$root/shared","$root/old")
$next = [VillageGenerations.Plugin]::new("$root/shared","")
$first.Restore($file,"$root/a/key.json")
$first.Backup($file,"$root/a/key.json")
$next.Restore($file,"$root/b/key.json")
if ((Get-FileHash "$old/key.json").Hash -ne (Get-FileHash "$root/b/key.json").Hash) { throw 'Restore mismatch' }
$conflict = "$root/c/key.json"
New-Item "$root/c" -ItemType Directory | Out-Null
Set-Content $conflict '{"FamilyLinks":[],"LastProcessedDay":999}'
$before = (Get-FileHash $conflict).Hash
$first.Restore($file,$conflict)
$next.Restore($file,$conflict)
$next.Backup($file,$conflict)
if ($next.Create($conflict) -or (Get-FileHash $conflict).Hash -ne $before) { throw 'Conflict overwritten' }
$next.Restore($file,"$root/d/key.json")
if ((Get-FileHash "$old/key.json").Hash -ne (Get-FileHash "$root/d/key.json").Hash) { throw 'Backup overwritten' }
Set-Content $file 'revision B'
$first.Restore($file,"$root/e/key.json")
if (Test-Path "$root/e/key.json") { throw 'Wrong revision' }
Set-Content "$old/bad.json" '{"SchemaVersion":999,"FamilyLinks":[]}'
try { $first.Restore($file,"$root/e/bad.json"); throw 'Accepted future schema' } catch [IO.InvalidDataException] {}
if (Test-Path "$root/e/bad.json") { throw 'Invalid data published' }
'PASS legacy, shared restore, local and archive conflicts, changed revision, future schema'
$pendingJson='{"FamilyLinks":[],"LastProcessedDay":123}'
if(!$first.Preserve($file,$conflict,$pendingJson)){throw 'Missing pending recovery'}
$pending=$first.Pending($file,$conflict)
if(!$pending -or [IO.File]::ReadAllText($pending) -ne $pendingJson){throw 'Wrong pending recovery'}
if($first.Preserve($file,$conflict,'{"FamilyLinks":[]}')){throw 'Recovered conflict overwritten'}
if((Get-FileHash $conflict).Hash -ne $before){throw 'Old local file damaged'}
Set-Content $file 'revision C'
if($first.Pending($file,$conflict)){throw 'Recovery used for wrong save'}
Set-Content $file 'revision B'
[IO.File]::SetLastWriteTimeUtc($conflict,[DateTime]::UtcNow.AddMinutes(1))
if($first.Pending($file,$conflict)){throw 'Recovery overrides later user repair'}
'PASS pending recovery matches only its exact revision, respects manual fixes and preserves conflicts'
