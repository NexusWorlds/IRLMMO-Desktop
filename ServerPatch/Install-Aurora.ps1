#Requires -Version 5.1
param([string]$ServerRoot = 'D:\IRLMMO\IRLMMO.GameServer')
$ErrorActionPreference='Stop'
& (Join-Path $PSScriptRoot 'Install-ClientVersions.ps1') -ServerRoot $ServerRoot -Test
& (Join-Path $PSScriptRoot 'Set-PilotFeed.ps1') -ServerRoot $ServerRoot
Write-Host 'Tests and API build passed. Pilot staged. Rebuild the API during a maintenance window.'
