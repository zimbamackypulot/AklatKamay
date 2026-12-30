# Runs the app (-Fast for the optimized build, -Test for the tests) using whichever dotnet install has the .NET 10 SDK.
param([switch]$Test, [switch]$Fast)

$local = Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet\dotnet.exe'
if (Test-Path $local) {
    $env:DOTNET_ROOT = Split-Path $local
    $env:PATH = "$env:DOTNET_ROOT;$env:PATH"
}

if ($Test) {
    dotnet test (Join-Path $PSScriptRoot 'AklatKamay.sln')
} elseif ($Fast) {
    # Smaller, compressed files. Still local: same settings, database and test-mode codes as a normal run.
    $api = Join-Path $PSScriptRoot 'src\AklatKamay.Api'
    $out = Join-Path $PSScriptRoot '.publish'
    if (Test-Path $out) { Remove-Item $out -Recurse -Force }
    dotnet publish $api -c Release -o $out --nologo
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    $env:ASPNETCORE_ENVIRONMENT = 'Development'
    dotnet (Join-Path $out 'AklatKamay.Api.dll') --urls http://localhost:5120 --contentRoot $api --webroot (Join-Path $out 'wwwroot')
} else {
    dotnet run --project (Join-Path $PSScriptRoot 'src\AklatKamay.Api') --launch-profile http
}
exit $LASTEXITCODE
