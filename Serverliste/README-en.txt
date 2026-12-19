HYPER-V SERVERLISTE 2.14
========================

Keeps Hyper-V hosts permanently in the Hyper-V Manager server list and shows
all hosts and their virtual machines with status, CPU, memory and uptime.

Source and download: https://github.com/kulmi84/Hyper-V-Serverliste


WHY?
----

Hyper-V Manager stores its server list per Windows user in
  %APPDATA%\Microsoft\Windows\Hyper-V\Client\1.0\virtmgmt.VMBrowser.config
If a host is offline when Hyper-V Manager starts, the manager removes it from
the list when it is closed. It never comes back on its own.

How the app solves this:

- Your complete list is kept in a master list
    %LOCALAPPDATA%\Hyper-V Serverliste\Server.txt
  Hosts that are switched off always stay there.
- Hyper-V Manager only gets the hosts that are currently reachable (WinRM,
  port 5985). It no longer waits for switched-off hosts when it starts or
  closes ("Waiting for snap-ins to complete ...").
- From Windows sign-in, the app checks in the background every 20 seconds
  which hosts are reachable and updates the list as soon as Hyper-V Manager
  is closed.
- Hosts you add directly in Hyper-V Manager are taken over into the master
  list. Removing is done in the app's settings.


MAIN WINDOW
-----------

- All hosts with Online/Offline, below them their VMs with status, CPU,
  memory and uptime - refreshed every second, like in Hyper-V Manager.
- Double-click a VM to connect (vmconnect).
- Right-click a VM: Connect, Start, Shut down, Restart (with confirmation).
  Everything else stays in Hyper-V Manager.
- Right-click a host: Wake up (Wake-on-LAN to all network adapters of the
  host; MAC addresses are learned automatically), Restart, Shut down (with
  confirmation), change MAC address, change display name.
- Display name: e.g. a name for a host that is entered as an IP address.
  The real name or IP is shown in small print behind it.
- Button "Hyper-V Manager" opens Hyper-V Manager with the synced list.
- Dark theme by default, light theme with one click. Window size and
  position are remembered.


SETTINGS (gear icon)
--------------------

- Add, remove and sort hosts, maintain display names and MAC addresses.
- Hide individual VMs, wide view with all columns.
- Language: Automatic (follows the Windows display language: German for
  German Windows, English otherwise), Deutsch or English. The app restarts
  after a change.
- Back up / restore settings (*.hvsl: host list, MAC addresses, display
  names, hidden VMs, theme, view, language), e.g. for another PC.
- "Set up servers outside the domain": starts the PowerShell tool
  (TrustedHosts, WinRM, mirrored local account). The tool is in German.
- Log and link to the GitHub repository.


HOSTS IN ANOTHER DOMAIN OR WITHOUT DOMAIN
-----------------------------------------

Automatic sign-in works with a mirrored local account on the host (same user
name and password as the account you are signed in with). Use "Set up
servers outside the domain" and run "Server einrichten" on the host.
If WinRM reports error 0x80090350 for the host name, enter the host by its
IP address and give it a display name.


REQUIREMENTS
------------

- Windows 10 (1903 or later) or Windows 11, .NET Framework 4.5 or later
- Hyper-V management tools on the PC
- WinRM (port 5985) reachable on the hosts, your account in
  "Hyper-V Administrators" on the host (Administrator for host shutdown and
  restart)


FILES (%LOCALAPPDATA%\Hyper-V Serverliste)
------------------------------------------

Server.txt               master list
Einstellungen.txt        theme, view, language, window position
MAC-Adressen.txt         MAC addresses for Wake-on-LAN
Anzeigenamen.txt         display names
Ausgeblendete VMs.txt    hidden VMs
Protokoll.txt            log

The app collects no data and sends nothing to third parties. It only
connects to the hosts you enter yourself.
