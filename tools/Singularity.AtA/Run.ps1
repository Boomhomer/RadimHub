param([ValidateSet("setup","build","audit","matrix","zip64","security","bench","portable")][string]$Mode="build", [switch]$Separate)
$ErrorActionPreference='Stop'
Set-Location "$PSScriptRoot/../.."
if ((git rev-parse --show-toplevel) -ne (Get-Location).Path.Replace('\','/') -or (git branch --show-current) -ne 'feature/archive-tool-lite'){throw 'worktree'}
$dir=New-Item -ItemType Directory -Force artifacts/archive-tool/at-a
for($p=$dir;$p;$p=$p.Parent){if($p.Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'redirect'}}
$a=(Resolve-Path artifacts/archive-tool/at-a).Path
$env:DOTNET_CLI_HOME=$a
$env:NUGET_PACKAGES="$a/packages"
$env:NUGET_HTTP_CACHE_PATH="$a/http"
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE='1'
$env:TEMP=$env:TMP=$a
$env:DOTNET_NOLOGO='1'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE='false'

$dotnet="$env:ProgramFiles/dotnet/dotnet.exe"
function Confirm-Artifact($File,$Hash,[switch]$Microsoft){
    if((Get-FileHash -LiteralPath $File).Hash -ne $Hash){throw "hash $File"}
    if($Microsoft){
        $sig=Get-AuthenticodeSignature $File
        if($sig.Status -ne 'Valid' -or $sig.SignerCertificate.Subject -notmatch 'Microsoft'){throw "signature $File"}
    }
}
Confirm-Artifact $dotnet 64A0B49BE5CCE1C90C1D980FC195EB851BE503FC6C66A314DF5CCFD06308B0CD -Microsoft
$rt="$env:ProgramFiles/dotnet/shared/Microsoft.NETCore.App/10.0.16"
Confirm-Artifact "$rt/System.IO.Compression.dll" E13B6BE96376A948A3FD05318353C242169B51763C8CC5069361097A9614C721 -Microsoft
Confirm-Artifact "$rt/System.IO.Compression.Native.dll" 3C17F42613BD621EA4B32987154296D86924C275EE2BC2A762C4D465F34AAFA9 -Microsoft
Confirm-Artifact "$rt/System.Formats.Tar.dll" 5D26E8A4E5E3A2845D89E387ED20A0589EFE8DAA9E3485727339522DA2C8442E -Microsoft
if((& $dotnet --version) -ne '10.0.405'){throw 'SDK'}
function Get-PinnedFile($Name,$Url,$Hash){
    $path=Join-Path $a $Name
    if($Mode -eq 'setup' -and !(Test-Path $path)){Invoke-WebRequest -UseBasicParsing $Url -OutFile $path}
    Confirm-Artifact $path $Hash
}
# NuGet.org Repository, Adam Hathcock MIT
$pkg='sharpcompress.0.50.12.nupkg'
Get-PinnedFile $pkg "https://api.nuget.org/v3-flatcontainer/sharpcompress/0.50.12/$pkg" D3C73C876900F960B297F6BFD244E5239C5F8769465D3F6FBDE91C7739839F43
if($Mode -in 'setup','matrix','security','zip64'){
    # Microsoft bsdtar (BSD), Igor Pavlov 7zr public domain, GitHub release digest
    Confirm-Artifact "$env:SystemRoot/system32/tar.exe" A3AC62FD4CDF619A7C53F71CA3FE5FB42F72020975670FF29AFE3603F6416A8E -Microsoft
    Confirm-Artifact "$env:SystemRoot/system32/archiveint.dll" 7FD0E1DA5579BF55C8395373459C4435928985BBF3423D34C7B1BCD7946C8AB1 -Microsoft
    Get-PinnedFile 7zr.exe https://github.com/ip7z/7zip/releases/download/26.06/7zr.exe E80DB2DAD715A6C5ADABE292D31ED54E11F4E9B99CA349827B50573B175891BC
    if($Mode -ne 'zip64'){
        Get-PinnedFile release.exe https://github.com/ip7z/7zip/releases/download/26.06/7z2606-x64.exe 9b697f65ecc2d9b0152f5ee96d72dde522a7827690349d9307935dacf40f42ec
        if($Mode -eq 'setup'){
            & "$a/7zr.exe" x "$a/release.exe" "-o$a/full" 7z.exe 7z.dll License.txt -aos
            if($LASTEXITCODE){throw '7zr'}
        }
        Confirm-Artifact "$a/full/7z.exe" DC0493429FE28136FCB177A0E77C9875CBB3B0BFF5F2F8EEBA4DF302E98CEF76
        Confirm-Artifact "$a/full/7z.dll" 500DB9EB17F3C21B729BA41DD02ECFE1823DA05028C7E4BA129084CC74CC364E
        Confirm-Artifact "$a/full/License.txt" 519AC0A4BDED9C18EA02E0AFB71F663D8C47373BD9FACD3AC96A79F51D77765D
    }
    # libarchive v3.8.11 COPYING, test data only
    $fixtures=@{
        'rar'='D1E75B4120995BCE82FC4E72EBF8B80D18EA69FA34AC62DE383B8393F92AFA09'
        'rar4_solid_encrypted'='ED7EF1E86E07B08993121AE303EC7E6EE104CD2FFF9F35B6A074D7BC54F63BF6'
        'rar5_multiarchive_solid.part01'='198AB406491EF87855E5B48C62C5E86746C73627E5BCECC7A9B4850088AA670C'
        'rar5_multiple_files_solid'='0184822D0B061AE1A705A46CF1CA4ADB4981B9E37BDB6500A48530A19C56FD88'
        'rar5_stored'='EC73BA623A8E8EEE4909DCDF45F0526FF9ADC1D856D054CE742E6C1BA1FB5FA8'
    }
    foreach($k in $fixtures.Keys){
        $n="test_read_format_$k.rar.uu"
        Get-PinnedFile $n "https://raw.githubusercontent.com/libarchive/libarchive/03036ffa409a2aa1c5bbad35be2202641a040fda/libarchive/test/$n" $fixtures[$k]
    }
}
$out=if($Separate){"$a/security-out"}else{"$a/out"}
$proj="$PSScriptRoot/Probe.csproj"
if($Mode -eq 'setup'){
    & $dotnet nuget verify --all "$a/$pkg" --certificate-fingerprint 1F4B311D9ACC115C8DC8018B5A49E00FCE6DA8E2855F9F014CA6F34570BC482D
    if($LASTEXITCODE){throw 'signature'}
}
if($Mode -in 'setup','build','audit'){
    $source=if($Mode -eq 'audit'){'https://api.nuget.org/v3/index.json'}else{$a}
    & $dotnet restore $proj --source $source --artifacts-path "$out" --locked-mode
    if($LASTEXITCODE){throw 'restore'}
    if($Mode -eq 'audit'){$env:ArtifactsPath=$out; & $dotnet package list --project $proj --no-restore --vulnerable --include-transitive --source $source}
    else{& $dotnet build $proj -c Release --artifacts-path "$out" --no-restore --disable-build-servers}
}else{
    Set-Location $a
    & $dotnet "$out/bin/Probe/release/Probe.dll" $Mode | Tee-Object "$a/$Mode.log"
}
if($LASTEXITCODE){throw $Mode}
