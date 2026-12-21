#requires -Version 7.0
# Run in a new pwsh per build. Only reads the selected files. Round trips in RAM.
param(
    [Parameter(Mandatory)][string]$GameDirectory,
    [Parameter(Mandatory)][string]$PluginPath,
    [string]$FamilyCopy,
    [string]$FirstYearCopy,
    [switch]$Preview
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
function Assert-CareTest([bool]$Pass,[string]$Label){
    if(!$Pass){throw "Infant care regression: $Label"}
    Write-Output "PASS $Label"
}
$game=(Resolve-Path -LiteralPath $GameDirectory).Path
foreach($file in 'BepInEx/core/0Harmony.dll','BepInEx/core/BepInEx.dll',
    'Going Medieval_Data/Managed/UnityEngine.CoreModule.dll','Going Medieval_Data/Managed/UnityEngine.dll',
    'Going Medieval_Data/Managed/UnityEngine.IMGUIModule.dll','Going Medieval_Data/Managed/Assembly-CSharp.dll'){
    [void][Reflection.Assembly]::LoadFrom((Join-Path $game $file))
}
$assembly=[Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $PluginPath).Path)
$plugin=$assembly.GetType('VillageGenerations.Plugin',$true)
$flags=[Reflection.BindingFlags]'NonPublic,Static'
$create=$plugin.GetMethod('NewbornLink',$flags)
$shorten=$plugin.GetMethod('ShortenLegacyCare',$flags)
$phase=$plugin.GetMethod('ChildWorkEffect',$flags)
$parse=$plugin.GetMethod('ParseFamily',$flags)
$birth=$plugin.GetMethod('RecordedBirthDay',$flags)
$recover=$plugin.GetMethod('RecoverFirstYear',$flags)
$specs=$assembly.GetType('VillageGenerations.RuntimeEffectRegistry',$true).GetField('Specs',$flags).GetValue($null)
function Read-CareMultiplier([string]$Id,[string]$Attribute='GlobalWorkSpeed'){
    if(!$Id){return 1.0}
    $definition=@($specs|Where-Object Id -eq $Id)
    if($definition.Count -ne 1){throw "Effect $Id not found"}
    foreach($values in $definition[0].Effects){
        if($values[0][1] -eq $Attribute -and $values[1][0] -eq 'Multiplier'){
            return [double]::Parse($values[1][1],[Globalization.CultureInfo]::InvariantCulture)
        }
    }
    throw "Missing $Id / $Attribute"
}
function Get-CareSpeed($Link,[int]$Age,[long]$Day){
    $id=$phase.Invoke($null,@($Link.PSObject.BaseObject,$Age,$Day))
    return Read-CareMultiplier $id
}
function Update-CareLink($Link,[long]$Today,[int]$Season=12){
    [void]$shorten.Invoke($null,@($Link.PSObject.BaseObject,$Today,$Season))
}
function New-CareLink([long]$Day){
    return $create.Invoke($null,@('mother','father','baby',$Day))
}
function Read-CareSnapshot([string]$Json){
    return $parse.Invoke($null,@($Json))
}
function Copy-CareState($State){
    return Read-CareSnapshot ([Newtonsoft.Json.JsonConvert]::SerializeObject($State.PSObject.BaseObject))
}
$newborn=New-CareLink 33
Assert-CareTest ($newborn.BirthDay -eq 33 -and $newborn.InfantCareUntilDay -eq 45) 'fixed 12-day interval for new birth'
Assert-CareTest ($newborn.MotherId -eq 'mother' -and ($newborn.ParentIds -join ',') -eq 'mother,father') 'parent records unchanged'
foreach($ageDay in 0,1,6,11,12,13,23,24,47){
    $expected=if($ageDay -lt 12){0.0}else{0.3}
    Assert-CareTest ((Get-CareSpeed $newborn 1 (33+$ageDay)) -eq $expected) "after $ageDay elapsed days: x$expected"
}
foreach($age in 2,5,9,10,15,16){
    $expected=if($age -lt 10){0.5}else{1.0}
    Assert-CareTest ((Get-CareSpeed $newborn $age 81) -eq $expected) "age $age after birthday: x$expected"
}
Assert-CareTest ((Get-CareSpeed $newborn 2 34) -eq 0.5) 'age 2 overrides a stale care timer'
Assert-CareTest ((Read-CareMultiplier 'VG_Nursing') -eq 0.8 -and (Read-CareMultiplier 'VG_Nursing' 'Hunger') -eq 1.1) 'nursing mother work and hunger unchanged'
Assert-CareTest ((Read-CareMultiplier 'VG_InfantNutrition' 'Hunger') -eq 0.5) 'infant nutrition unchanged'
foreach($length in 6,8,12,16,24){
    $child=New-CareLink 15
    $child.InfantCareUntilDay=15+2*$length
    Update-CareLink $child 16 $length
    Assert-CareTest ($child.InfantCareUntilDay -eq 27) "fixed duration with season length $length"
}
$early=New-CareLink 18
$early.InfantCareUntilDay=24
Update-CareLink $early 23
Assert-CareTest ($early.InfantCareUntilDay -eq 24) 'never extend a shorter interval'
$early.InfantCareUntilDay=0
Update-CareLink $early 23
Assert-CareTest ($early.InfantCareUntilDay -eq 0) 'do not restart cleared care'
$legacy=New-CareLink 0
$legacy.BirthDay=$null
$legacy.InfantCareUntilDay=42
Update-CareLink $legacy 23
Assert-CareTest ($legacy.BirthDay -eq 18 -and $legacy.InfantCareUntilDay -eq 30) 'reverse only the old two-season offset'
Update-CareLink $legacy 24
Assert-CareTest ($legacy.InfantCareUntilDay -eq 30 -and $birth.Invoke($null,@($legacy,12)) -eq 18) 'repeated migration keeps original birthday'
$unverified=New-CareLink 91
$unverified.InfantCareUntilDay=115
Update-CareLink $unverified 15
Assert-CareTest ($unverified.InfantCareUntilDay -eq 115) 'future birth left alone'
if($FamilyCopy){
    $original=Read-CareSnapshot ([IO.File]::ReadAllText((Resolve-Path -LiteralPath $FamilyCopy).Path))
    $child=@($original.FamilyLinks|Where-Object ChildId -eq '88')[0]
    Assert-CareTest ($child.BirthDay -eq 18 -and $child.InfantCareUntilDay -eq 42) 'Whitley original deadline day 42'
    Update-CareLink $child 31
    Assert-CareTest ($child.InfantCareUntilDay -eq 30 -and (Get-CareSpeed $child 1 31) -eq 0.3) 'Whitley born day 18 already unlocked on day 31'
    $missing=@($original.FamilyLinks|Where-Object ChildId -eq '63')[0]
    Update-CareLink $missing 31
    Assert-CareTest ($null -eq $missing.BirthDay -and $missing.InfantCareUntilDay -eq 0) 'no invented date for incomplete record'
    if($Preview){
        $ok=$recover.Invoke($null,@($missing.PSObject.BaseObject,1,[long]18720,[long](31*1248),1248,48,12))
        Assert-CareTest ($ok -and $missing.BirthDay -eq 15 -and $missing.InfantCareUntilDay -eq 27 -and
            (Get-CareSpeed $missing 1 31) -eq 0.3) 'preview native spawn recovery applies twelve days'
    }
    $copy=Copy-CareState $original
    $after=@($copy.FamilyLinks|Where-Object ChildId -eq '88')[0]
    Update-CareLink $after 31
    Assert-CareTest ($after.InfantCareUntilDay -eq 30 -and $after.BirthDay -eq 18) 'serialized family keeps the shortened interval'
}
if($FirstYearCopy){
    $people=Read-CareSnapshot ([IO.File]::ReadAllText((Resolve-Path -LiteralPath $FirstYearCopy).Path))
    foreach($id in '144','145'){
        $link=@($people.FamilyLinks|Where-Object ChildId -eq $id)[0]
        Assert-CareTest ($link.BirthDay -eq 33 -and $link.InfantCareUntilDay -eq 57) "original second family $id"
        Update-CareLink $link 44
        Assert-CareTest ($link.InfantCareUntilDay -eq 45 -and (Get-CareSpeed $link 1 44) -eq 0.0) "$id not working at day 44"
    }
    $copy=Copy-CareState $people
    foreach($id in '144','145'){
        $child=@($copy.FamilyLinks|Where-Object ChildId -eq $id)[0]
        Update-CareLink $child 45
        Assert-CareTest ((Get-CareSpeed $child 1 45) -eq 0.3 -and (Get-CareSpeed $child 1 57) -eq 0.3) "$id works at 30% from day 45 past old deadline"
        Assert-CareTest ($child.BirthDay -eq 33 -and $child.InfantCareUntilDay -eq 45 -and (Get-CareSpeed $child 5 81) -eq 0.5) "$id birthday and child-only x4"
    }
}
