param([string]$Output = 'dist')
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
if (Test-Path -LiteralPath $Output) { throw 'Output exists. Choose another -Output directory.' }
$dir = (New-Item -ItemType Directory -Path $Output).FullName
$skill = (New-Item -ItemType Directory -Path (Join-Path $dir 'meeting-recorder')).FullName
$refs = (New-Item -ItemType Directory -Path (Join-Path $skill 'references')).FullName
& .\desktop.ps1 -Output (Join-Path $skill 'scripts')
Copy-Item -LiteralPath 'skill\meeting-recorder\SKILL.md' -Destination $skill
Copy-Item -LiteralPath 'docs\agent-jobs.md' -Destination $refs
foreach ($file in @('LICENSE','THIRD_PARTY.md')) {
    Copy-Item -LiteralPath $file -Destination $skill
}
Copy-Item -LiteralPath 'tools\get_models.py' -Destination (Join-Path $skill 'scripts')
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = Join-Path $dir 'meeting-recorder.zip'
[System.IO.Compression.ZipFile]::CreateFromDirectory($skill, $zip, [System.IO.Compression.CompressionLevel]::Optimal, $true)
Get-FileHash -Algorithm SHA256 -LiteralPath $zip
