$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
& .\build.ps1
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
$folder = Join-Path $PSScriptRoot 'dist\GYY-CampusNet-v0.1.9-beta-win'
New-Item -ItemType Directory -Force -Path $folder | Out-Null
Copy-Item -LiteralPath 'artifacts\CampusNetTray.exe' -Destination (Join-Path $folder '高研院校园网自动登录助手.exe')
Copy-Item -LiteralPath 'docs\RELEASE-README.txt' -Destination (Join-Path $folder '使用说明.txt')
Copy-Item -LiteralPath 'docs\CHANGELOG.txt' -Destination (Join-Path $folder '更新记录.txt')
Copy-Item -LiteralPath 'docs\LOGGING.md' -Destination (Join-Path $folder '日志说明.md')
$files = @((Join-Path $folder '高研院校园网自动登录助手.exe'), (Join-Path $folder '使用说明.txt'), (Join-Path $folder '更新记录.txt'), (Join-Path $folder '日志说明.md'))
$zip = Join-Path $PSScriptRoot 'dist\GYY-CampusNet-v0.1.9-beta-win.zip'
Compress-Archive -LiteralPath $files -DestinationPath $zip -Force
$hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
[IO.File]::WriteAllText($zip+'.sha256', $hash+'  '+[IO.Path]::GetFileName($zip)+[Environment]::NewLine)
Write-Output $zip
