# Building Grim Dawn Perfect Rolls

This document describes how to reproduce the public Windows x64 executable from source.

## Requirements

- Windows 10 or Windows 11 x64
- .NET SDK 10.0.302
- PowerShell 5.1 or later

The project has no third-party NuGet package dependencies.

## Clone

```powershell
git clone https://github.com/TriBla173/GrimDawnPerfectRolls.git
Set-Location .\GrimDawnPerfectRolls
```

## Restore and publish

```powershell
dotnet restore .\RuntimePerfectRolls.csproj

dotnet publish .\RuntimePerfectRolls.csproj `
  --configuration Release `
  --runtime win-x64 `
  --self-contained true `
  -p:PublishSingleFile=true `
  -p:EnableCompressionInSingleFile=true `
  -p:DebugType=None `
  -p:DebugSymbols=false `
  --output .\publish
```

The resulting application is:

```text
publish\GrimDawnPerfectRolls.exe
```

The self-contained publish includes the required .NET runtime, so end users do not need to install .NET separately.

## Manual monitor verification

Run the published executable without arguments:

```powershell
.\publish\GrimDawnPerfectRolls.exe
```

Expected behavior:

1. The application remains open and waits when Grim Dawn is not running.
2. Start the x64 game normally. The application detects the process and reports that Perfect Rolls was applied.
3. Exit the game. The application reports that monitoring continues.
4. Start the game again. The new process is detected and patched automatically.

The application does not locate or start the game itself.

## Create the release archive

Copy the bilingual release README next to the published executable, then create a normal ZIP archive:

```powershell
Copy-Item .\README.md .\publish\README-PerfectRolls.md

Compress-Archive `
  -LiteralPath .\publish\GrimDawnPerfectRolls.exe,.\publish\README-PerfectRolls.md `
  -DestinationPath .\GrimDawn-PerfectRolls.zip
```

Do not use a password-protected archive, a self-extracting archive, or nested archives.

## Clean rebuild

```powershell
dotnet clean .\RuntimePerfectRolls.csproj --configuration Release
Remove-Item -LiteralPath .\publish -Recurse -Force -ErrorAction SilentlyContinue
```

Then repeat the restore and publish commands above.
