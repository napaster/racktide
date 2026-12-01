# Dot-source this file. Credentials stay in memory and are never written to disk.
function Get-RackTideGitHubHeaders {
 $rackTideToken=$env:GH_TOKEN
 if(!$rackTideToken){
  $env:GCM_INTERACTIVE='Never'
  $rackTideLines="protocol=https`nhost=github.com`n`n" | git credential fill
  foreach($rackTideLine in $rackTideLines){if($rackTideLine.StartsWith('password=')){$rackTideToken=$rackTideLine.Substring(9)}}
 }
 if(!$rackTideToken){throw 'Sign in to GitHub using Git Credential Manager, or set GH_TOKEN locally. Never paste a token into an issue.'}
 return @{Authorization='Bearer '+$rackTideToken;Accept='application/vnd.github+json';'X-GitHub-Api-Version'='2022-11-28'}
}
function Invoke-RackTideGitHub([string]$Path,[string]$Method='Get',$Body=$null){
 $rackTideArgs=@{Uri='https://api.github.com/'+$Path.TrimStart('/');Method=$Method;Headers=(Get-RackTideGitHubHeaders);ErrorAction='Stop'}
 if($null -ne $Body){$rackTideArgs.ContentType='application/json';$rackTideArgs.Body=[Text.Encoding]::UTF8.GetBytes(($Body|ConvertTo-Json -Depth 20 -Compress))}
 Invoke-RestMethod @rackTideArgs
}
