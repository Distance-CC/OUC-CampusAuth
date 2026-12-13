$ErrorActionPreference = 'Stop'

$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) {
    throw 'This build requires the Windows .NET Framework 4.8 compiler.'
}

$sourceFolders = 'IscsCampus', 'IscsNas', 'OucCampusGuard', 'Properties'
$sources = @(
    foreach ($folder in $sourceFolders) {
        Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot $folder) -File -Filter '*.cs' |
            ForEach-Object FullName
    }
)
$resources = @(
    Get-ChildItem -LiteralPath $PSScriptRoot -File |
        Where-Object { $_.Name -like 'IscsNas.*' -or $_.Name -eq 'Campus.Guide' } |
        ForEach-Object { "/resource:$($_.FullName),$($_.Name)" }
)

$dist = Join-Path $PSScriptRoot 'dist'
New-Item -ItemType Directory -Path $dist -Force | Out-Null
$output = Join-Path $dist 'OUC-CampusAuth-1.0.1.exe'
$icon = Join-Path $PSScriptRoot 'app.ico'
$manifest = Join-Path $PSScriptRoot 'app.manifest'
$options = @(
    '/nologo', '/utf8output', '/target:winexe', '/platform:anycpu', '/optimize+', '/unsafe+', '/langversion:5',
    "/win32icon:$icon", "/win32manifest:$manifest", "/out:$output",
    '/reference:System.Windows.Forms.dll', '/reference:System.Drawing.dll',
    '/reference:System.Web.Extensions.dll', '/reference:System.Security.dll',
    '/reference:System.Runtime.Serialization.dll'
)

& $compiler @options @resources @sources
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
Write-Output "Built: $output"
