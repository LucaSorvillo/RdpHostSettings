<#
.SYNOPSIS
Crea in dist\ la versione portable e l'installer.

.DESCRIPTION
Servono .NET SDK 10 e Inno Setup 6.6 o successivo. Se ne manca uno lo script si ferma e indica il comando per installarlo.
Dalla cartella del repository:

    powershell -ExecutionPolicy Bypass -File build.ps1
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'

$dist = Join-Path $PSScriptRoot 'dist'
$publish = Join-Path $PSScriptRoot 'publish'
$app = Join-Path $PSScriptRoot 'src\RdpHostSettings\RdpHostSettings.csproj'
$tests = Join-Path $PSScriptRoot 'tests\RdpHostSettings.Tests\RdpHostSettings.Tests.csproj'
$installer = Join-Path $PSScriptRoot 'installer\RdpHostSettings.iss'

function Invoke-Step([string] $Title, [scriptblock] $Command) {
    Write-Host "`n$Title" -ForegroundColor Cyan
    & $Command
    if ($LASTEXITCODE -ne 0) {
        throw "$Title`: operazione non riuscita (codice $LASTEXITCODE)."
    }
}

function Test-DotNet {
    if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
        return $false
    }

    [bool](dotnet --list-sdks | Where-Object { [int]($_ -split '\.')[0] -ge 10 })
}

function Find-InnoSetup {
    $candidates = @((Get-Command ISCC.exe -ErrorAction SilentlyContinue).Source)
    $candidates += "$env:LOCALAPPDATA\Programs", ${env:ProgramFiles(x86)}, $env:ProgramFiles |
        Where-Object { $_ } | ForEach-Object { Join-Path $_ 'Inno Setup 6\ISCC.exe' }
    $candidates | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
}

function Remove-Publish {
    if (Test-Path $publish) {
        Remove-Item $publish -Recurse -Force
    }
}

if (-not (Test-DotNet)) {
    throw 'Manca .NET SDK 10. Installalo con: winget install Microsoft.DotNet.SDK.10'
}

$iscc = Find-InnoSetup
if (-not $iscc) {
    throw 'Manca Inno Setup 6. Installalo con: winget install JRSoftware.InnoSetup'
}

Remove-Publish
New-Item $dist -ItemType Directory -Force | Out-Null

Invoke-Step 'Test' { dotnet test $tests -c Release --nologo -v q }
Invoke-Step 'Versione portable' { dotnet publish $app -c Release -p:PublishSingleFile=true -o "$publish\portable" --nologo -v q }
Invoke-Step 'Versione da installare' { dotnet publish $app -c Release -p:PublishSingleFile=false -o "$publish\installer" --nologo -v q }
Invoke-Step 'Installer' { & $iscc /Qp "/DSource=$publish\installer" "/O$dist" $installer }

# La cartella dist non si svuota mai: accanto al portable possono esserci i suoi backup.
Copy-Item "$publish\portable\RdpHostSettings.exe" "$dist\RdpHostSettings-portable-x64.exe" -Force
Remove-Publish

Write-Host "`nPronti in $dist" -ForegroundColor Green
Get-Item "$dist\RdpHostSettings-*-x64.exe" | ForEach-Object {
    [pscustomobject]@{
        File    = $_.Name
        MB      = [math]::Round($_.Length / 1MB)
        SHA256  = (Get-FileHash $_.FullName -Algorithm SHA256).Hash
    }
} | Format-Table -AutoSize -Wrap
