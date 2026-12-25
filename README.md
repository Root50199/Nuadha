# Nuadha

Manage your Windows companions in one place. Start or restart an app, bring its window forward, or switch the Airgetlam server your companions use.

## Get started

1. Open **Nuadha.exe**. Choose **Add application** and select a companion's executable.
2. Choose **Source**. Select **WSL 2** for the local viewer or **App defaults** to keep each app's own connection settings. Switching sources restarts running companions.
3. Choose **Launch** on an app's card. Minimize Nuadha to keep it in the tray.

In **Settings**, use **General** to start capture automatically in Debian WSL 2. Live capture needs a packet feed. **Backup & Restore** exports snapshots or merges newer observations into private or general history. Private snapshots require the matching installation key. Purge permanently clears the selected history. Export first. Merge and purge require the Linux helper at `/opt/airgetlam/nuadha-history` and briefly stop a running viewer.

Use **Advanced** to export API credentials for trusted tools. Keep credentials and private backups secure.

## Updates and privacy

Nuadha checks GitHub for releases. Running companions ask before restarting. The public build lets you review Airgetlam releases before changing your parser.

Nuadha stores settings and diagnostic logs locally. Keep exported credentials and database backups private. Optional error reporting to Sentry is off unless you configure NUADHA_SENTRY_DSN. Reports include exception types and Nuadha code locations. The WSL parser uses its own optional AIRGETLAM_SENTRY_DSN.

## Requirements

Extract the Windows x64 release into a writable folder and keep its scripts beside Nuadha.exe. To build from source use the .NET 11 SDK and run `dotnet build Nuadha.csproj -c Release`. Database maintenance requires the separately built Linux history helper.
