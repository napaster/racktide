param([Parameter(Mandatory)][string]$GameRoot)
$ErrorActionPreference='Stop'
if(Get-Process -Name 'Data Center' -ErrorAction SilentlyContinue){throw 'Save and close Data Center before installing.'}
$rackTideRoot=[IO.Path]::GetFullPath($GameRoot).TrimEnd('\','/')
if(!(Test-Path -LiteralPath (Join-Path $rackTideRoot 'Data Center.exe'))){throw 'Data Center.exe was not found.'}
if(!(Test-Path -LiteralPath (Join-Path $rackTideRoot 'MelonLoader'))){throw 'Install MelonLoader first.'}
$rackTideManifest=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'manifest.json') -Raw|ConvertFrom-Json
foreach($rackTideFile in $rackTideManifest.files){
 $rackTideSource=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot $rackTideFile.path))
 if(!$rackTideSource.StartsWith([IO.Path]::GetFullPath($PSScriptRoot)+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)){throw 'Invalid package path.'}
 if((Get-FileHash -LiteralPath $rackTideSource).Hash -ne $rackTideFile.sha256){throw ('Package checksum mismatch: '+$rackTideFile.path)}
}
$rackTideBackup=Join-Path $rackTideRoot ('UserData/RackTide/backups/'+(Get-Date -Format 'yyyyMMdd-HHmmssfff'))
foreach($rackTideFile in $rackTideManifest.files | Where-Object {$_.path.StartsWith('Mods/') -or $_.path.StartsWith('Web/')}){
 $rackTideRelative=$rackTideFile.path
 if($rackTideRelative.StartsWith('Web/')){$rackTideRelative='UserData/RackPilot/web/'+$rackTideRelative.Substring(4)}
 $rackTideTarget=[IO.Path]::GetFullPath((Join-Path $rackTideRoot $rackTideRelative))
 if(!$rackTideTarget.StartsWith($rackTideRoot+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)){throw 'Target escaped the game folder.'}
 if(Test-Path -LiteralPath $rackTideTarget){$rackTideOld=Join-Path $rackTideBackup $rackTideRelative;New-Item -ItemType Directory -Force (Split-Path $rackTideOld -Parent)|Out-Null;Copy-Item -LiteralPath $rackTideTarget -Destination $rackTideOld}
 New-Item -ItemType Directory -Force (Split-Path $rackTideTarget -Parent)|Out-Null
 Copy-Item -LiteralPath (Join-Path $PSScriptRoot $rackTideFile.path) -Destination $rackTideTarget -Force
}
Write-Output ($rackTideManifest.name+' '+$rackTideManifest.version+' installed. Start Data Center through Steam.')
