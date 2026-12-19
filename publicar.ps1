# Genera dist\Tornillo-System.exe: un solo archivo, con .NET incluido.
$ErrorActionPreference = 'Stop'
dotnet publish "$PSScriptRoot\src\Tornillo.App" -c Release -r win-x64 --self-contained true -o "$PSScriptRoot\dist" `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none
if ($LASTEXITCODE -ne 0) { throw 'No se pudo generar el ejecutable.' }
Get-Item "$PSScriptRoot\dist\Tornillo-System.exe" | Select-Object FullName, @{ n = 'MB'; e = { [math]::Round($_.Length / 1MB) } }
