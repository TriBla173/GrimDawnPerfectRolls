# Building Grim Dawn Perfect Rolls

This document describes how to reproduce the public Windows x64 executable from source.

## Requirements

- Windows 10 or Windows 11 x64
- .NET SDK 10.0.302
- PowerShell 5.1 or later
- Steam x64 version of Grim Dawn for the optional `--check` verification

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

## Offline self-test

The self-test creates a private mapped memory image, applies every supported patch, verifies the written bytes, and then releases the image. It does not start or modify the game.

```powershell
.\publish\GrimDawnPerfectRolls.exe --self-test
```

Expected result:

```text
Offline memory self-test passed: all 12 patches were written and verified.
No game process or file was modified.
```

## Installed-game verification

Place the published executable in the Grim Dawn installation directory and run:

```powershell
.\GrimDawnPerfectRolls.exe --check
```

This verifies the supported `Game.dll` SHA-256 without modifying the file or starting the game.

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
