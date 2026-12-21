#requires -Version 7.0
# Run in a new PowerShell process. Compiles the real two snapshot methods and
# migration logic with local fault points. All I/O uses a freshly generated folder.
[CmdletBinding()]
param([switch]$Interruptions,[switch]$Preview)
$ErrorActionPreference = 'Stop'
$root=Join-Path ([IO.Path]::GetTempPath()) ("vg-snapshot-"+[guid]::NewGuid().ToString('N'))
[void](New-Item $root -ItemType Directory)
$plugin=Get-Content "$PSScriptRoot/../src/Plugin.cs" -Raw
$first=$plugin.IndexOf('private static void CommitFamilyJson(')
$end=$plugin.IndexOf('private static int CountPendingPregnancies(')
if($first -lt 0 -or $end -le $first){throw 'Snapshot implementation not found.'}
$methods=$plugin.Substring($first,$end-$first)
$code=Get-Content "$PSScriptRoot/../src/FamilyMigration.cs" -Raw
$code+=@"
namespace VillageGenerations {
    public sealed partial class Plugin {
        private string previousGameDirectory="";
        private string lastSnapshotSave;
        public int SnapshotSequence;
        private string local;
        private static string fault;
        public static string LastError;
        public static string LastWarning;
        private class SaveState {
            public int SchemaVersion=2;
            public int LastProcessedDay;
            public string[] FamilyLinks=new string[0];
        }
        private static class Logger {
            public static void LogInfo(string message) {}
            public static void LogWarning(string message) {LastWarning=message;}
            public static void LogError(string message) {LastError=message;}
        }
        public Plugin(string dir){
            archiveRoot=Path.Combine(dir,"shared");
            local=Path.Combine(dir,"local","state.json");
        }
        private string GetStatePath(string savePath){return local;}
        public void Store(string save,int day,string scenario){
            LastWarning=LastError=null;
            fault=scenario;
            try{WriteStateSnapshot(save,new SaveState{LastProcessedDay=day});}
            finally{fault="";}
        }
        public string Pending(string save){return PendingFamily(save,local);}
        public string Archive(string save){return ArchivePath(save,local);}
        __SNAPSHOT_METHODS__
    }
}
"@
$code=$code.Replace('__SNAPSHOT_METHODS__',$methods)
if(([regex]::Matches($code,'File\.WriteAllText\(')).Count -ne 3){throw 'Review the snapshot fault points.'}
if($Preview){$code="#define VG_NEXT`n"+$code}
$code=$code.Replace('File.WriteAllText(','FaultWrite(').Replace('File.Replace(','FaultReplace(').Replace('File.Move(','FaultMove(')
$code+=@'
namespace VillageGenerations {
    public sealed partial class Plugin {
        private static void Interrupt(string stage) {
            if(fault=="exit-"+stage && Environment.GetEnvironmentVariable("VG_SNAPSHOT_TEST_CHILD")=="yes")
                Environment.Exit(73);
        }
        private static void FaultWrite(string name,string value) {
            bool local=Path.GetFileName(name).StartsWith("state.json.");
            bool stage=name.EndsWith(".txn");
            if(stage && fault=="exit-torn"){
                File.WriteAllText(name,value.Substring(0,value.Length/2));
                Interrupt("torn");
                throw new InvalidOperationException("Subprocess exit hook not enabled");
            }
            if(local && fault=="exit-partial"){
                File.WriteAllText(name,value.Substring(0,value.Length/2));
                Interrupt("partial");
                throw new InvalidOperationException("Subprocess exit hook not enabled");
            }
            if(fault=="both-full" || (fault=="primary-full" && local) || (fault=="archive-full" && !local)) {
                File.WriteAllText(name,value.Substring(0,value.Length/2));
                throw new IOException("Synthetic disk full after partial write",unchecked((int)0x80070070));
            }
            File.WriteAllText(name,value);
            if(stage) Interrupt("ready");
            else if(local) Interrupt("staged");
            else if(fault=="exit-pending") Interrupt("pending");
            else Interrupt("archive");
        }
        private static void FaultReplace(string from,string to,string backup) {
            if(fault=="denied")throw new UnauthorizedAccessException("Synthetic replace denied");
            if(fault=="locked")throw new IOException("Synthetic sharing violation",unchecked((int)0x80070020));
            if(fault=="exit-pending" || fault=="exit-recovered")throw new IOException("Synthetic lock before pending recovery");
            File.Replace(from,to,backup);
            Interrupt("installed");
        }
        private static void FaultMove(string from,string to) {
            if(from.EndsWith(".txn")) Interrupt("archive");
            if(fault=="first-move" && to.EndsWith("state.json"))throw new IOException("Synthetic install failure");
            File.Move(from,to);
            if(fault=="exit-recovered") Interrupt("recovered");
        }
    }
}
'@
$references=@("$PSHOME/Newtonsoft.Json.dll",'System.Console','System.Security.Cryptography','System.Linq.Expressions','System.ComponentModel.TypeConverter','System.ObjectModel','System.Runtime.Serialization.Primitives','System.ComponentModel.Primitives','System.Linq','System.Collections')
$dll=Join-Path $root 'SnapshotFixture.dll'
if($Interruptions){
    Add-Type -CompilerOptions '/nowarn:1701,1702' -TypeDefinition $code -ReferencedAssemblies $references -OutputAssembly $dll
    [void][Reflection.Assembly]::LoadFrom($dll)
} else {
    Add-Type -CompilerOptions '/nowarn:1701,1702' -TypeDefinition $code -ReferencedAssemblies $references
}
foreach($case in @('ok','primary-full','both-full','denied','locked','archive-full','first-move')){
    $dir=Join-Path $root $case
    [void](New-Item $dir -ItemType Directory)
    $runner=[VillageGenerations.Plugin]::new($dir)
    $save=Join-Path $dir 'village.sav'
    $local=Join-Path $dir 'local/state.json'
    if($case -ne 'first-move'){
        [IO.File]::WriteAllText($save,'native-v1')
        $runner.Store($save,10,'ok')
        if($runner.SnapshotSequence -ne 1 -or !(Test-Path -LiteralPath $runner.Archive($save))){throw 'Invalid baseline.'}
        $original=(Get-FileHash -LiteralPath $local).Hash
    }
    $count=$runner.SnapshotSequence
    [IO.File]::WriteAllText($save,'native-v2')
    $native=(Get-FileHash -LiteralPath $save).Hash
    $runner.Store($save,11,$case)
    $pending=$runner.Pending($save)
    if((Get-FileHash -LiteralPath $save).Hash -ne $native){throw 'Native save was modified.'}
    if(Get-ChildItem -LiteralPath $dir -File -Recurse |Where-Object {$_.Extension -in '.txn','.tmp'}){throw "Orphan temporary file $case"}
    if($case -eq 'both-full'){
        if($runner.SnapshotSequence -ne $count -or $pending -or ![VillageGenerations.Plugin]::LastError){throw 'False success on loss of both locations.'}
    }else{
        if($runner.SnapshotSequence -ne ($count+1) -or [VillageGenerations.Plugin]::LastError){throw "Missing commit $case"}
    }
    if($case -in @('ok','archive-full')){
        if($pending -or (Get-Content $local -Raw|ConvertFrom-Json).LastProcessedDay -ne 11){throw "Primary did not update $case"}
        if($case -eq 'archive-full' -and (![VillageGenerations.Plugin]::LastWarning -or (Test-Path -LiteralPath $runner.Archive($save)))){throw 'Archive failure was hidden.'}
    }else{
        if($case -eq 'first-move'){
            if(Test-Path -LiteralPath $local){throw 'A failed first install left a primary file.'}
        }elseif((Get-FileHash -LiteralPath $local).Hash -ne $original){throw "Old file changed $case"}
        if($case -ne 'both-full'){
            if(!$pending -or (Get-Content $pending -Raw|ConvertFrom-Json).LastProcessedDay -ne 11){throw "No usable fallback $case"}
            [IO.File]::WriteAllText($save,'native-v3')
            if($runner.Pending($save)){throw 'Mismatched fallback selected.'}
        }
    }
    "PASS fault scenario $case"
}
if(!$Interruptions){return}
# Only the child, in this newly allocated test directory, exits mid-write.
# In particular, never target a game process or any existing save.
$child=Join-Path $root 'interrupted-save.ps1'
@'
param([ValidateSet("partial","staged","installed","archive","pending","recovered","torn","ready")][string]$Stage)
$ErrorActionPreference="Stop"
$dir=Join-Path $PSScriptRoot ("exit-"+$Stage)
if(!(Test-Path -LiteralPath "$dir/fixture.txt")){throw "Not a snapshot fixture."}
[void][Reflection.Assembly]::LoadFrom("$PSScriptRoot/SnapshotFixture.dll")
$env:VG_SNAPSHOT_TEST_CHILD="yes"
$app=[VillageGenerations.Plugin]::new($dir)
$app.Store("$dir/village.sav",11,"exit-"+$Stage)
throw "Exit point was not reached."
'@ | Set-Content -LiteralPath $child -Encoding utf8NoBOM
$shell=(Get-Process -Id $PID).Path
$points=@('partial','staged','installed','archive','pending','recovered')
if($Preview){$points+=@('torn','ready')}
foreach($point in $points){
    $dir=Join-Path $root "exit-$point"
    [void](New-Item $dir -ItemType Directory)
    [IO.File]::WriteAllText("$dir/fixture.txt","Generated for isolated interruption test")
    $save=Join-Path $dir 'village.sav'
    $local=Join-Path $dir 'local/state.json'
    $runner=[VillageGenerations.Plugin]::new($dir)
    [IO.File]::WriteAllText($save,"native-v1")
    $runner.Store($save,10,'ok')
    $old=(Get-FileHash $local).Hash
    $archive1=$runner.Archive($save)
    $base=(Get-FileHash $archive1).Hash
    [IO.File]::WriteAllText($save,"native-v2")
    $native=(Get-FileHash $save).Hash
    [IO.File]::SetLastWriteTimeUtc($local,[DateTime]::UtcNow.AddMinutes(-1))
    & $shell -NoLogo -NoProfile -NonInteractive -File $child -Stage $point
    if($LASTEXITCODE -ne 73){throw "Unexpected exit in $point ($LASTEXITCODE)"}
    $newReader=[VillageGenerations.Plugin]::new($dir)
    if($point -eq 'torn'){
        try{$newReader.Pending($save);throw "Torn transaction accepted"}catch [IO.InvalidDataException]{}
        if((Get-FileHash $local).Hash -ne $old -or (Get-FileHash $save).Hash -ne $native){throw 'Torn transaction changed originals'}
        "PASS torn stage refused, primary and native unchanged"
        continue
    }
    $fallback=$newReader.Pending($save)
    $day=(Get-Content $local -Raw|ConvertFrom-Json).LastProcessedDay
    $expected=if($point -in 'installed','archive'){11}else{10}
    if($day -ne $expected -or ($day -eq 10 -and (Get-FileHash $local).Hash -ne $old)){throw "Primary $point"}
    if((Get-FileHash $archive1).Hash -ne $base -or (Get-FileHash $save).Hash -ne $native){throw "Source changed at $point"}
    $needPending=($point -eq 'recovered') -or ($Preview -and $day -eq 10)
    if($needPending -ne [bool]$fallback){throw "Unexpected recovery status $point"}
    if($fallback -and (Get-Content $fallback -Raw|ConvertFrom-Json).LastProcessedDay -ne 11){throw "Incorrect fallback day"}
    $temps=@(Get-ChildItem -LiteralPath $dir -Filter '*.tmp' -Recurse).Count
    $usable=if($fallback -or $day -eq 11){"current"}else{"prior only"}
    "PASS exit $point | primary day $day | fallback $([bool]$fallback) | orphan tmp $temps | $usable"
    if($Preview -and $fallback){
        [IO.File]::WriteAllText($save,'native-v3')
        if($newReader.Pending($save)){throw "Applied transaction to a different revision"}
        [IO.File]::WriteAllText($save,'native-v2')
        [IO.File]::SetLastWriteTimeUtc($local,[DateTime]::UtcNow.AddMinutes(2))
        if($newReader.Pending($save)){throw "Ignored later local repair"}
    }
}
