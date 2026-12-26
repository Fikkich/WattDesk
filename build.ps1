$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$driver = 'bundle\PawnIO_setup.exe'
if (!(Test-Path $driver)) {
    Invoke-WebRequest 'https://github.com/namazso/PawnIO.Setup/releases/download/2.2.0/PawnIO_setup.exe' -OutFile $driver
}
if ((Get-FileHash $driver).Hash -ne '1F519A22E47187F70A1379A48CA604981C4FCF694F4E65B734AAA74A9FBA3032' -or (Get-AuthenticodeSignature $driver).Status -ne 'Valid') { throw 'Invalid PawnIO installer' }
dotnet publish probe -c Release -r win-x64 --self-contained true -o out\Release\Sensor
if ($LASTEXITCODE) { throw 'Sensor build failed' }
dotnet publish app -c Release -r win-x64 --self-contained true -p:WindowsAppSDKSelfContained=true -o out\Release
if ($LASTEXITCODE) { throw 'Build failed' }
Copy-Item app\bin\Release\*\win-x64\App.xbf,app\bin\Release\*\win-x64\WattDesk.pri out\Release -Force
& "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe" bundle\WattDesk.iss
if ($LASTEXITCODE) { throw 'Packaging failed' }
