$ErrorActionPreference = 'Stop'
Set-Location (Split-Path -Parent $PSScriptRoot)
$folder = 'artifacts\network-diagnostics'
New-Item -ItemType Directory -Force -Path $folder | Out-Null
$core = [IO.File]::ReadAllText((Join-Path (Get-Location) 'src\Core.cs'))
$replacements = [ordered]@{
    'using (var r=await client.GetAsync("http://www.msftconnecttest.com/connecttest.txt?campusnet="+DateTime.UtcNow.Ticks)) {' = 'ProbeDiagnostics.Request("Microsoft Connect Test"); using (var r=await client.GetAsync("http://www.msftconnecttest.com/connecttest.txt?campusnet="+DateTime.UtcNow.Ticks)) {'
    'return ClassifyProbe((int)r.StatusCode,r.Headers.Location,await r.Content.ReadAsStringAsync());' = 'string body=await r.Content.ReadAsStringAsync(); ProbeDiagnostics.Response((int)r.StatusCode,r.Headers.Location,body); return ClassifyProbe((int)r.StatusCode,r.Headers.Location,body);'
    '} catch { return new ProbeResult(NetState.Unknown,' = '} catch (Exception error) { ProbeDiagnostics.Exception(error); return new ProbeResult(NetState.Unknown,'
}
foreach ($entry in $replacements.GetEnumerator()) {
    if ([regex]::Matches($core, [regex]::Escape($entry.Key)).Count -ne 1) { throw 'Probe source changed; review diagnostic instrumentation before building.' }
    $core = $core.Replace($entry.Key, $entry.Value)
}
$generated = Join-Path $folder 'Core.instrumented.cs'
[IO.File]::WriteAllText((Join-Path (Get-Location) $generated), $core, [Text.UTF8Encoding]::new($true))
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$exe = Join-Path $folder 'CampusNetNetworkDiagnostics.exe'
& $compiler /nologo /codepage:65001 /target:exe "/out:$exe" /r:System.Net.Http.dll /r:System.Web.Extensions.dll /r:System.Security.dll $generated tools\NetworkDiagnostics.cs
if ($LASTEXITCODE -ne 0) { throw 'Diagnostic compilation failed' }
& $exe --self-test --no-pause
if ($LASTEXITCODE -ne 0) { throw 'Diagnostic self-test failed' }
Copy-Item -LiteralPath 'tools\network-diagnostics-README.txt' -Destination (Join-Path $folder 'README.txt')
$zip = 'dist\GYI-CampusNet-network-diagnostics-v1.zip'
Compress-Archive -LiteralPath $exe,(Join-Path $folder 'README.txt') -DestinationPath $zip -Force
Write-Output (Join-Path (Get-Location) $zip)
