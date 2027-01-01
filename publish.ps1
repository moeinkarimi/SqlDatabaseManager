param([string]$Output = (Join-Path $PSScriptRoot "publish"))
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot
dotnet --version
if ($LASTEXITCODE -ne 0) { throw "Install .NET 10 SDK." }
dotnet restore SqlDatabaseManager.csproj -r win-x64
if ($LASTEXITCODE -ne 0) { throw "NuGet restore failed." }
dotnet run --project Tests/SqlDatabaseManager.Tests.csproj -c Release
if ($LASTEXITCODE -ne 0) { throw "Tests failed." }
dotnet publish SqlDatabaseManager.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false --no-restore -o $Output
if ($LASTEXITCODE -ne 0) { throw "Publish failed." }
Write-Host "Executable: $Output\SqlDatabaseManager.exe"
