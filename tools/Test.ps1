param([switch]$Lite)
$ErrorActionPreference='Stop'
$taskRoot=Split-Path $PSScriptRoot -Parent
$taskName=if($Lite){'Onimusha-Haptics-Lite.exe'}else{'Onimusha-Haptics.exe'}
$taskFixture=Join-Path $taskRoot $(if($Lite){'.build\fixture-lite'}else{'.build\fixture-standard'})
$env:DOTNET_BUNDLE_EXTRACT_BASE_DIR=Join-Path $taskRoot '.build\bundle-cache'
$taskExe=Join-Path $taskRoot ('dist\'+$taskName)
$taskProcess=Start-Process -FilePath $taskExe -ArgumentList @('--selftest',('"'+$taskFixture+'"')) -WindowStyle Hidden -Wait -PassThru
if($taskProcess.ExitCode -ne 0){
 $taskError=Join-Path $taskFixture 'error.txt'
 if(Test-Path -LiteralPath $taskError){Get-Content -LiteralPath $taskError}
 throw ('Fixture failed: '+$taskProcess.ExitCode)
}
Get-Content -LiteralPath (Join-Path $taskFixture 'manager-check.json')
$taskWorker=Join-Path $taskFixture 'game/reframework/Onimusha-Haptics-Auto/bin/OnimushaDualSense.exe'
foreach($taskCheck in 'speaker-bank-check','engine-speaker-check','automation-check'){
 & $taskWorker $taskCheck
 if($LASTEXITCODE -ne 0){throw ('Worker check failed: '+$taskCheck)}
}
