param([switch]$Lite,[switch]$SkipNative)
$ErrorActionPreference='Stop'
$taskRoot=Split-Path $PSScriptRoot -Parent
$taskFlavor=if($Lite){'lite'}else{'standard'}
$taskStage=Join-Path $taskRoot ('.build\'+$taskFlavor)
$taskAsset=Join-Path $taskRoot 'assets'
$taskNative=Join-Path $taskAsset 'native\OnimushaHapticsLoader.dll'
$null=New-Item -ItemType Directory -Force -Path (Split-Path $taskNative -Parent),$taskStage
if(-not $SkipNative){
 & (Join-Path $taskRoot 'src\Native\Build.cmd') $taskNative
 if($LASTEXITCODE -ne 0){throw 'Native loader build failed. Install Visual Studio C++ x64 Build Tools.'}
}
if(-not(Test-Path -LiteralPath $taskNative)){throw 'Native loader is missing.'}
$taskSpeaker=Join-Path $taskAsset 'native\OnimushaEngineSpeaker.dll'
if(-not $SkipNative){
 & (Join-Path $taskRoot 'src\EngineSpeakerNative\Build.cmd') $taskSpeaker
 if($LASTEXITCODE -ne 0){throw 'Engine speaker plugin build or native tests failed.'}
}
if(-not(Test-Path -LiteralPath $taskSpeaker)){throw 'Engine speaker plugin is missing.'}
$taskPA=Join-Path $taskAsset 'bin\libportaudio64bit.dll'
if((Get-FileHash -LiteralPath $taskPA).Hash -ne 'ec080194f01e4095c7fb43dbd7ed05af922c5b34295056a9ff56782741d65481'){throw 'PortAudio checksum mismatch'}
$env:NUGET_PACKAGES=Join-Path $taskRoot '.build\nuget-packages'
$env:NUGET_HTTP_CACHE_PATH=Join-Path $taskRoot '.build\nuget-http'
$taskSelf=if($Lite){'false'}else{'true'}
$taskWorker=Join-Path $taskStage 'worker'
& dotnet publish (Join-Path $taskRoot 'src\Worker\OnimushaDualSense.csproj') -c Release -r win-x64 --self-contained $taskSelf -p:UseAppHost=true -p:NuGetAudit=false -o $taskWorker
if($LASTEXITCODE -ne 0){throw 'Worker publish failed'}
& python (Join-Path $taskRoot 'src\Manager\package_payload.py') --worker-bin $taskWorker --package $taskAsset --defense (Join-Path $taskAsset 'bin\defense_haptics.json') --output (Join-Path $taskRoot 'src\Manager\payload.zip')
if($LASTEXITCODE -ne 0){throw 'Payload generation failed'}
& dotnet publish (Join-Path $taskRoot 'src\Manager\Manager.csproj') -c Release --self-contained $taskSelf -p:NuGetAudit=false -o (Join-Path $taskStage 'app')
if($LASTEXITCODE -ne 0){throw 'Manager publish failed'}
$taskDist=Join-Path $taskRoot 'dist';$null=New-Item -ItemType Directory -Force -Path $taskDist
$taskName=if($Lite){'Onimusha-Haptics-Lite.exe'}else{'Onimusha-Haptics.exe'}
$taskExe=Join-Path $taskDist $taskName
Copy-Item -LiteralPath (Join-Path $taskStage 'app\Onimusha-Haptics.exe') -Destination $taskExe -Force
((Get-FileHash -LiteralPath $taskExe).Hash.ToLowerInvariant()+'  '+$taskName)|Set-Content -LiteralPath ($taskExe+'.sha256') -Encoding ASCII
Write-Host ('Built: '+$taskExe)
