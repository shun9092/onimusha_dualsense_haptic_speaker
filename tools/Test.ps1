$ErrorActionPreference='Stop'
$taskRoot=Split-Path $PSScriptRoot -Parent
$taskName='Onimusha-Haptics.exe'
$taskFixture=Join-Path $taskRoot '.build\fixture-standard'
$env:DOTNET_BUNDLE_EXTRACT_BASE_DIR=Join-Path $taskRoot '.build\bundle-cache'
$taskExe=Join-Path $taskRoot ('dist\'+$taskName)
$taskProcess=Start-Process -FilePath $taskExe -ArgumentList @('--selftest',('"'+$taskFixture+'"')) -WindowStyle Hidden -Wait -PassThru
if($taskProcess.ExitCode -ne 0){
 $taskError=Join-Path $taskFixture 'error.txt'
 if(Test-Path -LiteralPath $taskError){Get-Content -LiteralPath $taskError}
 throw ('Fixture failed: '+$taskProcess.ExitCode)
}
Get-Content -LiteralPath (Join-Path $taskFixture 'manager-check.json')
# Worker checks (speaker-bank-check, engine-speaker-check, ps5-haptics-check, automation-check) run inside --selftest before the full uninstall.
