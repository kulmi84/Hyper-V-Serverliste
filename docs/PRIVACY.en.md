# Privacy notice for Hyper-V Serverliste

[Deutsch](PRIVACY.md)

Last updated: December 19, 2026

Hyper-V Serverliste processes its settings and status information locally on your Windows PC. The app contains no analytics, advertising or telemetry services and does not transmit usage data to the developer. No user account is required.

## Connections

The app only connects to the Hyper-V hosts you enter yourself and to your own PC:

- Reachability check via TCP port 5985 (WinRM).
- Querying hosts and virtual machines (name, ID, state, CPU usage, memory, uptime) and the MAC addresses of the network adapters via WinRM/CIM with your signed-in Windows account.
- On your command: start, shut down or restart VMs, restart or shut down hosts, send Wake-on-LAN packets (broadcast in the local network) to the entered MAC addresses.
- Starting the Windows programs Hyper-V Manager (virtmgmt.msc), vmconnect.exe and PowerShell on this PC.

The app neither asks for nor stores passwords.

## Stored data

Locally in the app data folder (setup version: `%LOCALAPPDATA%\Hyper-V Serverliste`, Store version: the private data folder of the Windows package):

- Host names or IP addresses (Server.txt), display names, MAC addresses, hidden VMs
- Settings (theme, view, language, window position)
- A log (Protokoll.txt) with time, host names, VM names and actions performed

The app also writes the list of reachable hosts into the Hyper-V Manager server list (`%APPDATA%\Microsoft\Windows\Hyper-V\Client\1.0\virtmgmt.VMBrowser.config`).

A backup file (`*.hvsl`) is only created when you create it yourself using "Back up settings"; it additionally contains the computer and user name of the PC that created it.

## Deletion

Data of the setup version can be removed after closing the app by deleting the folder `%LOCALAPPDATA%\Hyper-V Serverliste`. Data of the Store version is removed when uninstalling or can be reset via the Windows app settings.

Installation, updates and use of the Store are additionally subject to Microsoft's privacy statement.

## Contact

Questions or notes about privacy can be reported via the [GitHub project Hyper-V Serverliste](https://github.com/kulmi84/Hyper-V-Serverliste/issues). Please do not publish host names, IP addresses or logs of your network there.
