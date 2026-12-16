# Nuadha

Manage your Windows companions in one place. Start or restart an app, bring its window forward, or switch the Airgetlam server your companions use.

## Get started

1. Open **Nuadha.exe**. Choose **Add application** and select a companion's executable.
2. Choose **Source**. Select **WSL 2** for the local viewer or **App defaults** to keep each app's own connection settings. Switching sources restarts running companions.
3. Choose **Launch** on an app's card. Minimize Nuadha to keep it in the tray.

**Airgetlam (WSL 2)** manages an existing installation in Debian. Choose your extracted game data folder for item icons. Live capture also needs a separate packet feed. Keep database exports and API credentials private. Restrict remote access to trusted devices.

**Airgetlam updates** checks GitHub on startup and every five minutes. With private repository access, Nuadha deploys new builds to running viewers. WSL needs Debian, Go and a signed-in Windows GitHub CLI. For Hyper-V, run the Airgetlam Bootstrap-Guest.ps1 script once inside the VM with Git and Go installed. Hover over the button for the last results.

## Requirements

Use Windows x64 with the .NET 11 Desktop and ASP.NET Core runtimes. To build from source, install the .NET 11 SDK and run `dotnet build Nuadha.csproj -c Release`.
