# Builds and packages the Android diagnostic DLL using a local Android reference set.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$AndroidRefs,
    [Parameter(Mandatory)][string]$OutputDirectory
)

$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot '../TownOfHost.csproj'
$refs = (Resolve-Path -LiteralPath $AndroidRefs).Path
$output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
$zip = Join-Path $output 'TownOfHost-Shell-Android-Diagnostic.zip'
if (Test-Path -LiteralPath $zip) {
    throw 'Use a new output directory. An existing diagnostic ZIP will not be replaced.'
}

$build = Join-Path $output 'build'
$staging = Join-Path $output 'package'
New-Item -ItemType Directory -Path $output -Force | Out-Null
$buildArgs = @(
    'build', $project, '-c', 'Release', '--artifacts-path', $build, '--disable-build-servers', '-m:1'
    '-p:ShellPlatform=Android', "-p:ShellAndroidRefs=$refs", '-p:CopyToAmongUs=false', '-p:NuGetAudit=false'
)
& dotnet @buildArgs
if ($LASTEXITCODE -ne 0) {
    throw "Android build failed ($LASTEXITCODE)."
}

$dllName = 'TownOfHost-Shell.dll'
$dll = Join-Path $build "bin/TownOfHost/release/$dllName"
$version = [Diagnostics.FileVersionInfo]::GetVersionInfo($dll)
if ($version.FileVersion -notmatch '^\d+(\.\d+){2,3}$') {
    throw 'The built DLL is missing a numeric file version.'
}
$hash = (Get-FileHash -LiteralPath $dll -Algorithm SHA256).Hash.ToLowerInvariant()
$versionNumber = [version]$version.FileVersion
New-Item -ItemType Directory -Path $staging -Force | Out-Null
$manifest = Join-Path $staging "$dllName.properties"
$properties = @("version=$versionNumber", "sha256=$hash", '') -join [Environment]::NewLine
[IO.File]::WriteAllText($manifest, $properties, [Text.UTF8Encoding]::new($false))
Compress-Archive -LiteralPath $dll, $manifest -DestinationPath $zip -ErrorAction Stop
Write-Output "Android diagnostic ZIP: $zip"
Write-Output "Version $versionNumber, SHA-256 $hash"
