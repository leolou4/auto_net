$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
& .\build.ps1
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
$folder = Join-Path $PSScriptRoot 'dist\GYY-CampusNet-v0.1.9-beta-win'
New-Item -ItemType Directory -Force -Path $folder | Out-Null
Copy-Item -LiteralPath 'artifacts\CampusNetTray.exe' -Destination (Join-Path $folder '高研院校园网自动登录助手.exe')
Copy-Item -LiteralPath 'docs\RELEASE-README.txt' -Destination (Join-Path $folder '使用说明.txt')
foreach ($name in @('更新记录.txt', '日志说明.md')) {
    $obsoleteFile = Join-Path $folder $name
    if (Test-Path -LiteralPath $obsoleteFile) { Remove-Item -LiteralPath $obsoleteFile }
}
$files = @((Join-Path $folder '高研院校园网自动登录助手.exe'), (Join-Path $folder '使用说明.txt'))
$zip = Join-Path $PSScriptRoot 'dist\GYY-CampusNet-v0.1.9-beta-win.zip'
Compress-Archive -LiteralPath $files -DestinationPath $zip -Force
$hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
[IO.File]::WriteAllText($zip+'.sha256', $hash+'  '+[IO.Path]::GetFileName($zip)+[Environment]::NewLine)
Write-Output $zip
