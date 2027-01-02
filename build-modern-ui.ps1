#!/usr/bin/env pwsh
<#
.SYNOPSIS
    Builds the application with the new interface. The original application is built with build.ps1.
.PARAMETER Publish
    Create a portable application that needs no installation of .NET, as a folder and a zip file.
.PARAMETER SkipTests
    Skip the tests.
.PARAMETER OutputPath
    Folder for all created files. Choose a folder outside of OneDrive if files are locked while building.
.EXAMPLE
    .\build-modern-ui.ps1
    .\build-modern-ui.ps1 -Publish -OutputPath C:\Temp\asb
#>

param(
    [switch]$Publish,
    [switch]$SkipTests,
    [string]$OutputPath = (Join-Path $PSScriptRoot '.work\modern-ui')
)

$ErrorActionPreference = 'Stop'
$artifacts = Join-Path $OutputPath 'artifacts'

function Invoke-DotNet {
    dotnet @args --artifacts-path $artifacts
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

Invoke-DotNet build (Join-Path $PSScriptRoot 'ASB.ModernUI.slnx') --configuration Release

if (-not $SkipTests) {
    Invoke-DotNet test (Join-Path $PSScriptRoot 'ASB.Core.Tests\ASB.Core.Tests.csproj') --configuration Release --no-build
}

if ($Publish) {
    $project = Join-Path $PSScriptRoot 'ASB.Desktop\ASB.Desktop.csproj'
    $name = 'ARK Smart Breeding Modern UI'
    $folder = Join-Path $OutputPath $name
    if (Test-Path $folder) { Remove-Item $folder -Recurse -Force }

    Invoke-DotNet publish $project --configuration Release --runtime win-x64 --self-contained --output $folder
    Get-ChildItem $folder -Filter *.pdb -Recurse | Remove-Item -Force
    Copy-Item (Join-Path $PSScriptRoot 'LICENSE') $folder

    $version = (dotnet msbuild $project -getProperty:Version).Trim()
    $zip = Join-Path $OutputPath "ARK.Smart.Breeding.Modern.UI_$version.zip"
    Compress-Archive -Path $folder -DestinationPath $zip -Force
    Write-Host "Created: $folder" -ForegroundColor Green
    Write-Host "Created: $zip" -ForegroundColor Green
}
