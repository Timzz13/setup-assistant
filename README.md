# NCORP Setup Assistant — Version 2 starter

## Features in this build
- App installation using winget: Chrome, Adobe Acrobat Reader, WinRAR, VLC, Notepad++, AnyDesk.
- Office and Full software profiles.
- Active Directory DNS locator-record check.
- Domain join launcher using elevated PowerShell and Windows `Get-Credential`.
- Read-only network adapter/IP/gateway/DNS overview.
- Add a network printer by IPv4 address and exact installed driver name.
- List installed printers.
- No domain password is stored by the application.

## Requirements
- Windows 10/11 (x64)
- .NET 8 SDK to build
- Windows Package Manager (`winget`) for online application installs
- Active Directory domain DNS/network connectivity for domain joining
- Administrator approval for domain join and printer changes

## Build
Open PowerShell in `NCORP.SetupAssistant`:

```powershell
dotnet restore
dotnet run
```

Publish self-contained for USB use:

```powershell
dotnet publish -c Release -r win-x64 --self-contained true
```

Copy the contents of `bin\Release\net8.0-windows\win-x64\publish\` to the USB drive.

## USB layout recommendation

```text
NCORP_SETUP/
  NCORP.SetupAssistant.exe
  Applications/
  Drivers/
  Profiles/
  Logs/
```

This version's app installer uses winget and therefore needs internet. The folders above are a recommended layout only; local/offline installer execution is a future feature.

## Important operational notes
- Test in a lab or on a non-production PC before using in a customer's domain.
- Confirm domain name, DNS settings, computer naming policy, printer IP and driver with the organization's IT administrator.
- Domain joining is a privileged change. The app opens an elevated PowerShell process and requests credentials using Windows' credential prompt; it does not save them.
- The domain join operation does not automatically restart the PC. Follow the organization's change procedure and restart when appropriate.
- Printer setup requires the manufacturer's compatible driver to already be installed. Install signed drivers obtained from the printer manufacturer or organization's approved repository.
- Static IP/DNS modification, driver package staging, offline installer mode, and deployment reports are not implemented yet.
