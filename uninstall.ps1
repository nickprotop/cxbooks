# cxbooks Uninstaller for Windows
# Copyright (c) Nikolaos Protopapas. All rights reserved.
# Licensed under the MIT License.

$installDir = "$env:LOCALAPPDATA\cxbooks"

Write-Host "cxbooks Uninstaller" -ForegroundColor Cyan
Write-Host ""

# Remove binary
if (Test-Path "$installDir\cxbooks.exe") {
    Remove-Item "$installDir\cxbooks.exe" -Force
    Write-Host "Removed $installDir\cxbooks.exe" -ForegroundColor Green
} else {
    Write-Host "Binary not found at $installDir\cxbooks.exe"
}

# Remove uninstaller
if (Test-Path "$installDir\cxbooks-uninstall.ps1") {
    Remove-Item "$installDir\cxbooks-uninstall.ps1" -Force
}

# Remove install dir if empty. The library in the same folder stays.
if ((Test-Path $installDir) -and (Get-ChildItem $installDir | Measure-Object).Count -eq 0) {
    Remove-Item $installDir -Force
}

# Remove from PATH
$userPath = [Environment]::GetEnvironmentVariable("Path", "User")
if (($userPath -split ';') -contains $installDir) {
    $newPath = ($userPath -split ';' | Where-Object { $_ -ne $installDir }) -join ';'
    [Environment]::SetEnvironmentVariable("Path", $newPath, "User")
    Write-Host ""
    Write-Host "Removed $installDir from PATH" -ForegroundColor Green
}

Write-Host ""
Write-Host "The library stays in $installDir. Delete that folder too if you do not want it."
Write-Host "cxbooks uninstalled." -ForegroundColor Green
