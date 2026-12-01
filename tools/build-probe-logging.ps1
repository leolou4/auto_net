$ErrorActionPreference = 'Stop'
Set-Location (Split-Path -Parent $PSScriptRoot)
$folder = 'artifacts\probe-logging'
New-Item -ItemType Directory -Force -Path $folder | Out-Null
$core = [IO.File]::ReadAllText((Join-Path (Get-Location) 'src\Core.cs'))
$replacements = [ordered]@{
    'using (var r=await client.GetAsync("http://www.msftconnecttest.com/connecttest.txt?campusnet="+DateTime.UtcNow.Ticks)) {' = 'ProbeDiagnostics.Request("Microsoft Connect Test"); using (var r=await client.GetAsync("http://www.msftconnecttest.com/connecttest.txt?campusnet="+DateTime.UtcNow.Ticks)) {'
    'return ClassifyProbe((int)r.StatusCode,r.Headers.Location,await r.Content.ReadAsStringAsync());' = 'string body=await r.Content.ReadAsStringAsync(); ProbeDiagnostics.Response((int)r.StatusCode,r.Headers.Location,body); return ClassifyProbe((int)r.StatusCode,r.Headers.Location,body);'
    '} catch { return new ProbeResult(NetState.Unknown,' = '} catch (Exception error) { ProbeDiagnostics.Exception(error); return new ProbeResult(NetState.Unknown,'
}
foreach ($entry in $replacements.GetEnumerator()) {
    if ([regex]::Matches($core, [regex]::Escape($entry.Key)).Count -ne 1) { throw 'Probe source changed; review instrumentation.' }
    $core = $core.Replace($entry.Key, $entry.Value)
}
$generated = Join-Path $folder 'Core.instrumented.cs'
[IO.File]::WriteAllText((Join-Path (Get-Location) $generated), $core, [Text.UTF8Encoding]::new($true))
$product = [IO.File]::ReadAllText((Join-Path (Get-Location) 'src\Product.cs')).Replace('v0.1.7 Beta','v0.1.7 Beta - Probe Log').Replace('0.1.7-beta','0.1.7-beta-probe-log')
$productPath = Join-Path $folder 'Product.logging.cs'
[IO.File]::WriteAllText((Join-Path (Get-Location) $productPath), $product, [Text.UTF8Encoding]::new($true))
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$refs = @('/r:System.Net.Http.dll','/r:System.Web.Extensions.dll','/r:System.Security.dll','/r:System.Windows.Forms.dll','/r:System.Drawing.dll')
$exe = Join-Path $folder 'CampusNetTray-ProbeLog.exe'
& $compiler /nologo /codepage:65001 /target:winexe /win32icon:assets\app.ico /resource:assets\app.ico,CampusNet.AppIcon "/out:$exe" @refs $generated src\App.cs src\Ui.cs src\HelpUi.cs $productPath tools\ProbeLogging.cs
if ($LASTEXITCODE -ne 0) { throw 'Logging application compilation failed' }
$tests = Join-Path $folder 'CampusNetTests.exe'
& $compiler /nologo /codepage:65001 /target:exe "/out:$tests" @refs $generated tools\ProbeLogging.cs tests\Tests.cs
if ($LASTEXITCODE -ne 0) { throw 'Offline test compilation failed' }
& $tests
if ($LASTEXITCODE -ne 0) { throw 'Offline tests failed' }
Copy-Item -LiteralPath 'tools\probe-logging-README.txt' -Destination (Join-Path $folder 'README.txt')
$zip = 'dist\GYI-CampusNet-v0.1.7-probe-log.zip'
Compress-Archive -LiteralPath $exe,(Join-Path $folder 'README.txt') -DestinationPath $zip -Force
Write-Output (Join-Path (Get-Location) $zip)
