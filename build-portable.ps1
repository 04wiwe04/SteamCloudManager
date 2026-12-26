$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    $payload = Join-Path $PSScriptRoot 'obj\portable-payload'
    $release = Join-Path $PSScriptRoot 'release'
    New-Item -ItemType Directory -Path $release -Force | Out-Null
    dotnet restore --locked-mode
    if ($LASTEXITCODE) { throw 'NuGet restore failed.' }
    dotnet publish -c Release --no-restore -o $payload
    if ($LASTEXITCODE) { throw 'Publish failed.' }
    $compiler = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $exe = Join-Path $release 'SteamCloudManager.exe'
    $resource = Join-Path $payload 'SteamCloudManager.exe'
    & $compiler /nologo /target:winexe /platform:x64 /optimize+ /r:System.Windows.Forms.dll /win32res:obj\Release\net10.0-windows\win-x64\App.res "/out:$exe" "/resource:$resource,Payload" PortableLauncher.cs
    if ($LASTEXITCODE) { throw 'Portable launcher build failed.' }
    Get-Item -LiteralPath $exe
}
finally { Pop-Location }
