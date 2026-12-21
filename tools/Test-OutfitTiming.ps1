#requires -Version 7.0
param([Parameter(Mandatory)][string]$PluginPath)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$assembly=[Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $PluginPath).Path)
$timing=$assembly.GetType('VillageGenerations.OutfitTiming',$true)
$stage=$timing.GetMethod('Stage')
$minute=$timing.GetMethod('Minute')
$count=0
function Assert-OutfitStage([long]$Start,[long]$Due,[long]$Now,[int]$Length,[int]$Expected,[long]$Next) {
    $values=[object[]]@($Start,$Due,$Now,$Length,[long]0)
    $found=$stage.Invoke($null,$values)
    if($found -ne $Expected -or $values[4] -ne $Next) {
        throw "Unexpected stage $found, next $($values[4]) at $Now for $Start-$Due day length $Length"
    }
    $script:count++
}
foreach($day in 1248,1440,997) {
    foreach($days in 1,2,3,12,30,365) {
        $start=[long]32
        $due=$start+$days
        $first=[long]($start*$day)
        $middle=[long][Math]::Ceiling(($days*$day)/3.0)+$first
        $late=[long][Math]::Ceiling(($days*$day)*2/3.0)+$first
        Assert-OutfitStage $start $due $first $day 0 $middle
        Assert-OutfitStage $start $due ($middle-1) $day 0 $middle
        Assert-OutfitStage $start $due $middle $day 1 $late
        Assert-OutfitStage $start $due ($late-1) $day 1 $late
        Assert-OutfitStage $start $due $late $day 2 ([long]::MaxValue)
        Assert-OutfitStage $start $due ($day*$due-1) $day 2 ([long]::MaxValue)
        $total=$minute.Invoke($null,[object[]]@($start,[int]($day-1),[int]$day))
        if($total -ne $first+$day-1){throw "Incorrect fractional day"}
        $count++
    }
}
Assert-OutfitStage 32 32 135 0 0 ([long]::MaxValue)
Assert-OutfitStage 32 31 135 1248 0 ([long]::MaxValue)
"PASS $count timing checks. One 1248-minute day enters middle at minute 416 and late at 832."
