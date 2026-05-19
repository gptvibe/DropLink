# DropLink

DropLink is a native WinUI 3 Windows app for sharing one local file with another device on the same Wi-Fi network. It starts a temporary ASP.NET Core/Kestrel server on the PC LAN address, creates a secure random token, and shows a QR code plus copyable download link.

## Features

- Drag and drop a file, or choose one with the browse button.
- Shows file name, size, content type, transfer status, LAN address, and expiry.
- Generates a QR code for the local download URL.
- Uses a secure random token and only serves the selected file.
- Expires shares after 10 minutes.
- Optional one-time download mode.
- Handles missing LAN IPs, moved/deleted files, port conflicts, expiry, firewall/private-network guidance, and same-Wi-Fi guidance.
- No cloud upload. The link only works on the local network.

## Build

```powershell
$Platform = if ($env:PROCESSOR_ARCHITECTURE -eq 'AMD64') { 'x64' } elseif ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64') { 'ARM64' } else { 'x86' }
dotnet build .\DropLink.csproj -c Debug -p:Platform=$Platform
dotnet test .\DropLink.Tests\DropLink.Tests.csproj -c Debug -p:Platform=$Platform
```

## Portable Publish

```powershell
dotnet publish .\DropLink.csproj -c Release -p:Platform=x64 -r win-x64 -p:WindowsPackageType=None -p:WindowsAppSDKSelfContained=true -p:SelfContained=true -p:PublishSingleFile=false -p:PublishTrimmed=false -p:EnableMsixTooling=false -p:PublishProfile= -o .\artifacts\publish\DropLink-win-x64
Compress-Archive -Path .\artifacts\publish\DropLink-win-x64\* -DestinationPath .\artifacts\DropLink-0.1.0-win-x64-portable.zip -Force
```

## Installer

Install Inno Setup 6, publish the portable output, then compile:

```powershell
ISCC.exe .\Installer\DropLink.iss /DAppVersion=0.1.0 /DSourceDir=..\artifacts\publish\DropLink-win-x64 /DOutputDir=..\artifacts\installer
```

Unsigned Windows apps and installers can still trigger Microsoft SmartScreen until the publisher has code-signing reputation. The installer is per-user and does not request admin elevation, but code signing is required to meaningfully reduce SmartScreen prompts.
