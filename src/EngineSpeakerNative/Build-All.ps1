$ErrorActionPreference='Stop'
$taskWorkspace=Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
Push-Location $taskWorkspace
try {
 & work/engine-speaker/Build.cmd
 if($LASTEXITCODE){throw 'Native build failed'}
 foreach($taskProject in @('work/InGameV314/OnimushaDualSense.csproj','work/EngineSpeakerTester/EngineSpeakerTester.csproj')){
  dotnet publish $taskProject -c Release -p:UseSharedCompilation=false -o outputs/Onimusha-InGame-Test-v3.14/bin
  if($LASTEXITCODE){throw 'Publish failed'}
 }
 dotnet outputs/Onimusha-InGame-Test-v3.14/bin/OnimushaDualSense.dll engine-speaker-check
 if($LASTEXITCODE){throw 'Lease check failed'}
} finally {Pop-Location}
