#requires -Version 7.0
# Run in a fresh pwsh for each game + plugin combination. No game or save writes.
param(
    [Parameter(Mandatory)][string]$GameDirectory,
    [Parameter(Mandatory)][string]$PluginPath
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
function Assert-AgeCase([bool]$Pass, [string]$Case) {
    if (!$Pass) {throw "Birthday regression in $Case"}
    Write-Output "PASS $Case"
}
$game=(Resolve-Path -LiteralPath $GameDirectory).Path
$core=Join-Path $game 'BepInEx/core'
$managed=Join-Path $game 'Going Medieval_Data/Managed'
foreach ($file in 'Mono.Cecil.dll','0Harmony.dll','BepInEx.dll') {
    [void][Reflection.Assembly]::LoadFrom((Join-Path $core $file))
}
foreach ($file in 'UnityEngine.CoreModule.dll','UnityEngine.dll','Assembly-CSharp.dll') {
    [void][Reflection.Assembly]::LoadFrom((Join-Path $managed $file))
}
$assembly=[Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $PluginPath).Path)
$plugin=$assembly.GetType('VillageGenerations.Plugin',$true)
$mode=$plugin.GetNestedType('AgingMode','NonPublic')
$record=$plugin.GetNestedType('AgingRecord','NonPublic')
$flags=[Reflection.BindingFlags]'NonPublic,Static'
$method=$plugin.GetMethod('ProjectChildAge',$flags)
$next=$plugin.GetMethod('NextAge',$flags)
$normal=[Enum]::Parse($mode,'Normal')
$children=[Enum]::Parse($mode,'ChildrenOnly')
$everyone=[Enum]::Parse($mode,'Everyone')
function Test-AgeProjection([int]$Age, [long]$Anniversary, [long]$Day, [int]$Year, $Mode, [int]$Expected) {
    $data=[Activator]::CreateInstance($record,$true)
    $data.EffectiveAge=$Age
    $data.LastAnniversary=$Anniversary
    $actual=$method.Invoke($null,@($data,$Day,$Year,$Mode))
    Assert-AgeCase ($actual -eq $Expected -and $data.EffectiveAge -eq $Age -and $data.LastAnniversary -eq $Anniversary) "age $Age, anniversary $Anniversary, day $Day, year $Year, mode $Mode, expected $Expected"
}
# A zero result means leave the native age alone (adult or unusable evidence).
Test-AgeProjection 1 33 80 48 $children 1
Test-AgeProjection 1 33 81 48 $children 5
Test-AgeProjection 1 33 81 48 $normal 2
Test-AgeProjection 5 81 81 48 $children 5
Test-AgeProjection 5 81 225 48 $children 17
Test-AgeProjection 17 225 273 48 $children 18
Test-AgeProjection 18 273 321 48 $children 19
Test-AgeProjection 21 417 465 48 $children 0
Test-AgeProjection 22 465 465 48 $children 0
Test-AgeProjection 19 321 369 48 $everyone 0
Test-AgeProjection 0 33 81 48 $children 0
Test-AgeProjection 1 -1 81 48 $children 0
Test-AgeProjection 1 83 81 48 $children 0
Test-AgeProjection 1 33 81 0 $children 0
Assert-AgeCase ($next.Invoke($null,@(21,$everyone)) -eq 25) 'Everyone crosses the native minimum'
Assert-AgeCase ($next.Invoke($null,@(22,$children)) -eq 23) 'grown child ages once'

# Check the actual reference assembly for the expected birthday event order.
$module=[Mono.Cecil.ModuleDefinition]::ReadModule((Join-Path $managed 'Assembly-CSharp.dll'))
try {
    $change=@($module.GetType('NSMedieval.State.HumanoidInstance').Methods | Where-Object Name -eq OnChangeDate)
    Assert-AgeCase ($change.Count -eq 1) 'one native date callback'
    $events=@($change[0].Body.Instructions |
        Where-Object {$_.Operand -and $_.Operand.ToString() -match 'CreatureInfoBase::SetAge\(System.Int32\)|^general_birthday_today$|CreatureBase::LogLifeEvent|HumanoidInstance::HandleBirthdayPerk|HumanoidInstance::HandleAgeEffectors'})
    $order=($events | ForEach-Object {$_.Operand.ToString()}) -join ' '
    Assert-AgeCase ($events.Count -eq 5 -and $order -match 'SetAge.*general_birthday_today.*LogLifeEvent.*HandleBirthdayPerk.*HandleAgeEffectors') 'birthday message precedes perk and age effects'
} finally {
    $module.Dispose()
}
