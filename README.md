# Nuadha

Nuadha launches your Mabinogi companion apps and connects them to Airgetlam, the game data parser.

![Nuadha with Looted and MabiStonks running](docs/nuadha.png)

1. Download the [Windows release](https://github.com/Root50199/Nuadha/releases/latest), run **Nuadha-Setup-win-x64.exe** and choose your installation folder. Setup downloads missing .NET 11 Desktop and ASP.NET Core runtimes from Microsoft. Approve the Windows prompts if asked. Future updates keep your preferences and reopen Nuadha automatically.
2. Follow the setup wizard. **Local WSL 2** is the easiest option for one PC.
3. Click a dimmed companion card to install it. Use **Add application** to register an existing executable. New installs default to `Companions\<app name>` inside your Nuadha folder. You can choose another folder before installing.

Minimize Nuadha to keep it running in the tray. Use **Source** to switch connections. Switching restarts running companions.

You can change automatic updates, administrator mode and error reporting in **Settings**. Update prompts wait until all active clients are outside dungeons and out of combat. If updates stay paused, check your connection.

Keep backups and exported credentials private. Setup preselects optional error reporting. Nuadha sends error types and code locations to Sentry, which receives your IP address. You can uncheck this during setup.

[![Buy me a coffee on Ko-fi](https://img.shields.io/badge/Buy_me_a_coffee-FF5E5B?style=for-the-badge&logo=kofi&logoColor=white)](https://ko-fi.com/root50199)

### Back up a VM or separate computer

Select the guest's direct LAN address in Source, then open Settings > Backup & Restore. Confirm the address before making changes. A forwarded localhost address cannot be used for remote maintenance.

1. On the guest, install the matching history helper from the Nuadha release on the recorder account's PATH. On Linux rename it to `nuadha-history` and make it executable. On Windows use `nuadha-history.exe`.
2. In that account's home folder create `nuadha-history.json`. Use the viewer port and actual absolute database paths. For example, `{"8318":{"private":"/data/me.sqlite","general":"/data/general.sqlite"}}`. Windows paths can use forward slashes.
3. Set up key-based OpenSSH access for that account. Verify the guest host key independently before trusting it. Enter the SSH username in Nuadha.
4. Export a backup first. Stop the guest viewer before Merge, Update or Purge and restart it afterward. Purge permanently clears the selected history.

[Set up remote Airgetlam updates](scripts/RemoteUpdates.md)
