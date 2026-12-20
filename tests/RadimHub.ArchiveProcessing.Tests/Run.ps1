param([string[]]$Cases=@())
$ErrorActionPreference='Stop'
Set-Location "$PSScriptRoot/../.."
if ((git rev-parse --show-toplevel) -ne (Get-Location).Path.Replace('\','/') -or (git branch --show-current) -ne 'feature/archive-tool-lite'){throw 'worktree'}
$dir=New-Item -ItemType Directory -Force artifacts/archive-tool/at-b
for($p=$dir;$p;$p=$p.Parent){if($p.Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'redirect'}}
$a=(Resolve-Path artifacts/archive-tool/at-b).Path
$env:DOTNET_CLI_HOME=$a
$env:NUGET_PACKAGES="$a/packages"
$env:NUGET_HTTP_CACHE_PATH="$a/http"
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE='1'
$env:TEMP=$env:TMP=$a
$env:DOTNET_NOLOGO='1'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE='false'
$proj="tests/RadimHub.ArchiveProcessing.Tests/RadimHub.ArchiveProcessing.Tests.csproj"
$dll="$a/out/bin/RadimHub.ArchiveProcessing.Tests/release/RadimHub.ArchiveProcessing.Tests.dll"

if(!(Test-Path "$a/links")){
    New-Item -ItemType Directory "$a/links","$a/outside" | Out-Null
    New-Item -ItemType File "$a/outside/sentinel" -Value 'unchanged' | Out-Null
    New-Item -ItemType Junction "$a/links/junction" -Target "$a/outside" | Out-Null
    New-Item -ItemType HardLink "$a/hard" -Target "$a/outside/sentinel" | Out-Null
}
dotnet build $proj -c Release --artifacts-path "$a/out" --source $a --disable-build-servers
if($LASTEXITCODE){throw 'build'}
dotnet $dll @Cases | Tee-Object "$a/latest.log"
if($LASTEXITCODE){throw 'tests'}
