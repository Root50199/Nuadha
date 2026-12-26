# Update Airgetlam from another PC

This optional setup lets Nuadha install the latest public Airgetlam release on a separate Windows or Linux x64 computer. Only enable it on a release installation. A private build with a different revision could be replaced. Capture briefly stops during installation.

## On the capture computer

1. Install Python 3.9 or newer and OpenSSH Server. Allow SSH only from your management network. Use a dedicated SSH account and key.
2. Run the existing installation as a service named **airgetlam**. Linux uses systemd. Windows needs a service wrapper that stops the parser when the service stops. Configure the service to restore the same capture settings on startup. Test a restart before enabling remote updates. A standalone terminal or sidekick launch needs conversion first.
3. Download **remote-update.py** from the Nuadha release. Store it in an administrator-controlled folder outside the installation. Check ROOT and PORT at the top. Defaults are /opt/airgetlam or C:\Program Files\Airgetlam and port 8317. The same port must serve the viewer on loopback and at the configured address. The service binary must directly match ROOT and NAME.
4. Grant the updater account write access to the installation folder and permission to stop, start and query only this service. Keep databases and settings separate. On Linux arrange permission for the systemctl operations through a scoped policy. The helper needs HTTPS access to GitHub.
5. Restrict the dedicated public key in authorized_keys to the helper. Replace the key text with your actual public key. Use absolute paths and adjust for your Python installation.

Linux

    restrict,command="/usr/bin/python3 -I /opt/nuadha/remote-update.py" ssh-ed25519 YOUR_PUBLIC_KEY

Windows with OpenSSH and paths without spaces

    restrict,command="C:/Python313/python.exe -I C:/NuadhaTools/remote-update.py" ssh-ed25519 YOUR_PUBLIC_KEY

The forced command must receive SSH_ORIGINAL_COMMAND. Disable password access for this account. Never copy your private key to the capture computer.

## On the Nuadha computer

1. Install Windows OpenSSH Client. Configure the dedicated identity for the viewer hostname in your SSH config and unlock it in the agent. Connect once as the Windows user running Nuadha. Compare the host fingerprint with the capture computer before accepting it. The restricted helper rejects interactive shells.
2. In **Setup → Separate machine**, save the viewer URL. Enter the SSH username and select **Save SSH update access for this address**. Changing the address requires fresh authorization. Clear the username and save to disable.
3. Check for updates and apply the offered release. The helper accepts only the configured port and the current GitHub release revision. It checks the asset digest before stopping capture, keeps a .previous copy and verifies the revision and capture state after restart. A failed replacement triggers a rollback attempt. If recovery fails, inspect the service log and restore the previous binary before restarting. Confirm no update is running before removing a stale .nuadha-update.lock directory.
