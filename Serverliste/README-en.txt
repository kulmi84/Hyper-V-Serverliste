HYPER-V SERVERLISTE 3.0.2
=========================

Shows all your Hyper-V hosts and their virtual machines with status, CPU,
memory and uptime, and starts Hyper-V Manager with the hosts that are
currently reachable.

Source and download: https://github.com/kulmi84/Hyper-V-Serverliste


NEW IN 3.0.2
------------

- Adjust column widths yourself: drag the divider in the column header (it
  appears when the mouse points at it). Double-click a divider to restore the
  default widths. Saved per view (narrow/wide).
- If you used the test version 3.0.1/3.0.2 Beta, its settings (e.g. column
  widths) are taken over once on the first start. Setup can remove the Beta.


NEW IN 3.0
----------

- No background watcher any more. Up to 2.14 the app ran invisibly from sign-in,
  checked the hosts every 20 seconds and kept rewriting Hyper-V Manager's list.
  The setup removes this autostart.
- Own server list. Hyper-V Manager gets it when you start it with the
  "Hyper-V Manager" button. If you open Hyper-V Manager directly from the Start
  menu, its own list is left alone.
- On the first start, Hyper-V Manager's list is reset once to the Windows
  default (per Windows user).
- Standby detection per host, so hosts can sleep (see below).
- Remember VMs: the last known VMs of each host stay visible (grey) after a
  restart while the host is unreachable.
- Optional group "Running VMs" at the top.
- Save a VM by right-click, like in Hyper-V Manager.
- Faster start, no white flash, neutral scrollbar.
- Settings of an installed test version (Beta 2.15-2.32) are taken over on the
  first start; the setup can remove the beta.


MAIN WINDOW
-----------

- All hosts with Online/Offline, below them their VMs with status, CPU, memory
  and uptime. Unreachable hosts are collapsed; click to see their last known VMs.
- "Offline/Standby" (only with standby detection): the host was online in this
  session and is now unreachable - it is probably asleep or off.
- Double-click a VM to connect (vmconnect).
- Right-click a VM: Connect, Start, Shut down, Restart (with confirmation), Save.
- Right-click a host: Wake up (Wake-on-LAN), Refresh, Restart, Shut down (with
  confirmation), Standby detection on/off, change MAC address and display name.
- "Hyper-V Manager" button: starts Hyper-V Manager with the reachable hosts of
  your list.
- Top right: Refresh (F5), light/dark, settings.
- Column widths: drag a divider in the column header. Saved per view
  (narrow/wide). Double-click a divider to restore the default widths.
  The divider only appears when the mouse points at it in the header.


SETTINGS
--------

- Hosts: add, remove, sort, MAC addresses (Wake-on-LAN), display names.
- Display: hide VMs, wide view, Remember VMs (default on), Running VMs on top
  (default off), language (Automatic, Deutsch, English).
- More: back up/restore settings (*.hvsl), set up hosts without a domain
  (PowerShell tool), reset Hyper-V Manager to the Windows default, log, GitHub.

Your account needs to be in "Hyper-V Administrators" on the host.


STANDBY DETECTION (PER HOST)
----------------------------

Right-click the host > "Standby detection".

- Off (default): like up to 2.14 - online check every 20 seconds on port 5985,
  VMs polled every second, unreachable = "Offline".
- On: online check by ping, which does not wake a sleeping Windows PC. If no VM
  is running, the host is left alone so it can sleep. It is polled again after
  a VM action, when connecting, with right-click > "Refresh" or F5.

The host must answer ping. Allow it on the host (PowerShell as administrator):
  Get-NetFirewallRule -Name "FPS-ICMP4-ERQ-In*" | Enable-NetFirewallRule
Connection attempts such as RDP or the port check wake a sleeping PC if its
network adapter has "Wake on pattern match" enabled. On program start the app
also checks the port like 2.14 (may wake), after that only ping.


WAKE-ON-LAN
-----------

The MAC addresses of all network adapters are learned automatically while a host
is online (%LOCALAPPDATA%\Hyper-V Serverliste\MAC-Adressen.txt). Wake-on-LAN must
be enabled in BIOS/UEFI and in the adapter driver; the host must be in the same
network segment.


SWITCHES
--------

  "Hyper-V Serverliste.exe" /start   Start Hyper-V Manager with the reachable hosts
  "Hyper-V Serverliste.exe" /log     Open the log
