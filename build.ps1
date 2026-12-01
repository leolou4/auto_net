$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
New-Item -ItemType Directory -Force -Path 'artifacts' | Out-Null
$refs = @('/r:System.Net.Http.dll','/r:System.Web.Extensions.dll','/r:System.Security.dll','/r:System.Windows.Forms.dll','/r:System.Drawing.dll')
& $compiler /nologo /codepage:65001 /target:winexe /win32icon:assets\app.ico /resource:assets\app.ico,CampusNet.AppIcon /out:artifacts\CampusNetTray.exe @refs src\Core.cs src\App.cs src\Ui.cs src\HelpUi.cs src\Product.cs
if ($LASTEXITCODE -ne 0) { throw 'Application compilation failed' }
& $compiler /nologo /codepage:65001 /target:exe /out:artifacts\CampusNetTests.exe @refs src\Core.cs tests\Tests.cs
if ($LASTEXITCODE -ne 0) { throw 'Tests compilation failed' }
& .\artifacts\CampusNetTests.exe
if ($LASTEXITCODE -ne 0) { throw 'Tests failed' }
