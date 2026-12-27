# Hyper-V Serverliste

Zeigt alle Hyper-V-Server und ihre VMs **mit Status auf einen Blick** und startet den Hyper-V-Manager mit den
Servern, die gerade erreichbar sind. Server dürfen dabei **schlafen**: Die Online-Prüfung per Ping weckt sie nicht.

*English: Shows all Hyper-V hosts and VMs with state, CPU, memory and uptime, starts Hyper-V Manager with the
reachable hosts, Wake-on-LAN, start/stop/save/connect VMs, standby detection per host (ping check that does not
wake sleeping hosts). Windows 10/11. The app is available in English and German (detected automatically from the
Windows display language, switchable in the settings). English manual: [`Serverliste/README-en.txt`](Serverliste/README-en.txt).*

Das Repository enthält zwei Programme:

| Programm | Wofür |
|---|---|
| **[Hyper-V Serverliste](#serverliste)** (Ordner `Serverliste`) | Das Programm für jeden Tag: Serverliste des Hyper-V-Managers pflegen, Server und VMs mit Status, CPU, RAM und Betriebszeit, VMs starten/stoppen/verbinden, Server aufwecken, neu starten, herunterfahren. |
| **[PowerShell-Tool](#powershell-tool-server-ohne-domäne)** (`Hyper-V Tool starten.cmd`, oder in der Serverliste unter Einstellungen → *Server ohne Domäne einrichten*) | Einmalige Einrichtung für Server **ohne Domäne** (TrustedHosts, WinRM, gespiegeltes Konto). |

---

## Serverliste

Aktuelle Version: **3.0.2** · Deutsch und Englisch / German and English

<p align="center">
  <img src="docs/10-serverliste-dunkel.png" alt="Serverliste, dunkles Design" width="340">
  <img src="docs/11-serverliste-hell.png" alt="Serverliste, helles Design" width="340">
</p>

### Installation

1. [`Serverliste/Hyper-V Serverliste Setup.exe`](Serverliste/Hyper-V%20Serverliste%20Setup.exe) herunterladen.
2. Setup ausführen (fragt nach Administratorrechten, installiert für **alle Benutzer** nach
   `C:\Program Files\Hyper-V Serverliste`).
3. Startmenü → **Hyper-V Serverliste** → *Hyper-V Serverliste*, *Anleitung*, *Protokoll*.
   Dazu eine Desktop-Verknüpfung für alle Benutzer (im Setup abwählbar).

Bei der SmartScreen-Warnung: **Weitere Informationen → Trotzdem ausführen**.
Ohne Installation geht auch die einzelne Datei
[`Serverliste/Hyper-V Serverliste.exe`](Serverliste/Hyper-V%20Serverliste.exe) (.NET Framework 4.5+, in Windows 10/11 enthalten).

### Neu in 3.0.2

- **Spaltenbreiten selbst anpassen:** im Spaltenkopf die Trennlinie mit der Maus ziehen (sie erscheint, wenn die
  Maus darauf zeigt). Doppelklick auf eine Trennlinie stellt die Standardbreiten wieder her. Gespeichert je Ansicht.

### Neu in 3.0

- **Kein Hintergrund-Wächter mehr.** Bis 2.14 lief das Programm ab der Anmeldung unsichtbar mit und schrieb
  laufend in die Liste des Hyper-V-Managers. Das Setup entfernt diesen Autostart.
- **Eigene Serverliste.** Der Hyper-V-Manager bekommt die erreichbaren Server, wenn du ihn über den Button
  **Hyper-V-Manager** startest. Öffnest du ihn direkt über das Startmenü, bleibt seine eigene Liste unangetastet.
  Beim ersten Start wird sie einmal auf den Windows-Standard zurückgesetzt.
- **Standby-Erkennung je Server**, damit Server in den Energiesparmodus gehen können (siehe unten).
- **VMs merken:** Die zuletzt bekannten VMs bleiben auch nach einem Neustart sichtbar (grau), solange der Server
  nicht erreichbar ist. Offline-Server sind eingeklappt.
- Optional eine Gruppe **„Laufende VMs“** ganz oben, mit Servername und „läuft seit …“.
- **VM speichern** per Rechtsklick, wie im Hyper-V-Manager.
- Schnellerer Start, kein weißes Aufblitzen, schmaler neutraler Scrollbalken.

### Wie es mit dem Hyper-V-Manager zusammenarbeitet

Der Hyper-V-Manager speichert seine Server in
`%APPDATA%\Microsoft\Windows\Hyper-V\Client\1.0\virtmgmt.VMBrowser.config` (`BrowserComputerNames`).
Ist ein Server beim Start aus, wartet er („Auf Fertigstellen der Snap-Ins wird gewartet …“) und wirft ihn beim
Schließen aus der Liste.

- Die **vollständige Liste** steht in einer eigenen Hauptliste
  (`%LOCALAPPDATA%\Hyper-V Serverliste\Server.txt`). Ausgeschaltete Server bleiben dort immer erhalten.
- Startest du den Hyper-V-Manager über den Button **Hyper-V-Manager**, bekommt er **nur die Server, die gerade
  erreichbar sind**. So wartet er nicht auf ausgeschaltete Server.
- Öffnest du den Hyper-V-Manager **direkt**, arbeitet er mit seiner eigenen Liste im Windows-Standard
  (mit diesem PC) und merkt sich selbst, was du dort hinzufügst.

### Standby-Erkennung

Rechtsklick auf einen Server → **Standby-Erkennung** (an/aus, je Server):

- **Aus (Standard):** wie bis 2.14. Online-Prüfung alle 20 Sekunden über Port 5985, die VMs werden dauerhaft
  jede Sekunde abgefragt.
- **An:** Online-Prüfung per **Ping**. Ein Ping weckt einen schlafenden Windows-Rechner nicht, er antwortet dann
  einfach nicht. Läuft keine VM, wird der Server nicht weiter abgefragt und kann schlafen. Wieder abgefragt wird er
  bei einer VM-Aktion, beim Verbinden, mit Rechtsklick → *Aktualisieren* oder F5. Nicht erreichbar heißt dann
  **„Offline/Standby“**, wenn der Server in dieser Sitzung schon online war.
- Der Server muss auf Ping antworten:
  `Get-NetFirewallRule -Name "FPS-ICMP4-ERQ-In*" | Enable-NetFirewallRule` (auf dem Server, als Administrator).
- Verbindungsversuche wie **RDP** wecken einen schlafenden Rechner weiterhin, wenn bei seiner Netzwerkkarte
  „Wake on pattern match“ an ist. Beim Programmstart prüft das Programm wie bis 2.14 auch über den Port
  (darf wecken), danach nur noch per Ping.

### Funktionen

**Hauptfenster**

- Alle Server mit **Online/Offline**, darunter ihre **VMs** mit Status, **CPU**, **Arbeitsspeicher** und
  **Betriebszeit** – jede Sekunde aktualisiert, solange VMs laufen.
- Server auf- und zuklappen; laufende VMs zweizeilig, ausgeschaltete VMs flach, damit viel auf den Schirm passt.
- **Doppelklick auf eine VM** öffnet die Verbindung (wie „Verbinden“ im Hyper-V-Manager).
- **Windows-11-Design**, dunkel als Standard, hell per Klick. Fenstergröße und -position werden gemerkt.

**Rechtsklick auf einen Server**

- **Aufwecken** per Wake-on-LAN (an alle Netzwerkkarten des Servers; MAC-Adressen werden automatisch gelernt).
- **Aktualisieren**, **Neu starten** und **Herunterfahren** des ganzen Servers (mit Rückfrage).
- **Standby-Erkennung** an/aus.
- **MAC-Adresse** und **Anzeigename** ändern – z. B. ein Name für einen Server, der als IP-Adresse eingetragen ist.

**Rechtsklick auf eine VM**

- **Verbinden**, **Starten**, **Herunterfahren**, **Neu starten** (mit Rückfrage), **Speichern**.
  Alles Weitere (Einstellungen, Prüfpunkte …) bleibt im Hyper-V-Manager.

<p align="center">
  <img src="docs/12-rechtsklick-server.png" alt="Rechtsklick auf einen Server" width="340">
  <img src="docs/13-rechtsklick-vm.png" alt="Rechtsklick auf eine VM" width="340">
</p>

**Einstellungen** (Zahnrad oben rechts)

- Server hinzufügen, entfernen, sortieren, Anzeigenamen und MAC-Adressen pflegen.
- Einzelne **VMs ausblenden**, **breite Ansicht**, **VMs merken**, **Laufende VMs oben**.
- **Sprache**: Automatisch (nach der Windows-Anzeigesprache), Deutsch oder English.
- **Einstellungen sichern/wiederherstellen** (Datei `*.hvsl`), z. B. für einen anderen PC.
- **Server ohne Domäne einrichten**: startet das [PowerShell-Tool](#powershell-tool-server-ohne-domäne)
  direkt aus dem Programm.
- **Hyper-V-Manager auf Windows-Standard** zurücksetzen (Spalten und Fensteraufteilung bleiben erhalten).
- **Protokoll** und Link zu diesem Repository mit Versionsnummer.

<p align="center">
  <img src="docs/14-einstellungen.png" alt="Einstellungen" width="320">
</p>

### Server in einer anderen Domäne

Ist ein Server in einer **anderen Domäne** (ohne Vertrauensstellung), funktioniert die automatische Anmeldung
über ein **gespiegeltes lokales Konto** (Einstellungen → *Server ohne Domäne einrichten* → auf dem Server
„Server einrichten“). Meldet WinRM dann beim Namen den Fehler `0x80090350`, den Server **per IP-Adresse**
eintragen und ihm einen Anzeigenamen geben. Verlangt die Kennwortrichtlinie der anderen Domäne mehr als dein
Passwort erfüllt, die Richtlinie auf dem Server kurz lockern (`net accounts /minpwlen:0`, Komplexität per
`secedit`), das Konto anlegen und danach `gpupdate /force`.

### Voraussetzungen

- Windows 10/11, .NET Framework 4.5 oder neuer
- Hyper-V-Verwaltungstools auf dem PC
- WinRM (Port 5985) auf den Servern erreichbar, dein Konto in **Hyper-V-Administratoren** auf dem Server
  (für Server herunterfahren/neu starten: Administrator); für die Standby-Erkennung Ping freigegeben

### Dateien

| Datei | Inhalt |
|---|---|
| `Serverliste/Hyper-V Serverliste Setup.exe` | Setup (alle Benutzer, Startmenü, Desktop-Verknüpfung) |
| `Serverliste/Hyper-V Serverliste.exe` | Programm allein |
| `Serverliste/HyperVServerliste.cs` | Quellcode (C#, WinForms) |
| `Serverliste/setup.nsi` | Bauskript für das Setup (NSIS) |
| `Serverliste/README.txt` | Ausführliche Anleitung (auch im Startmenü) |
| `Serverliste/README-en.txt` | English manual |

Schalter: `/start` (Hyper-V-Manager mit den erreichbaren Servern öffnen), `/log` (Protokoll öffnen).

---

## PowerShell-Tool (Server ohne Domäne)

<p align="center"><img src="docs/00-funktionsweise.png" alt="Funktionsweise" width="720"></p>

> Hinweis: Das PowerShell-Tool arbeitet noch mit dem Schreibschutz der Serverliste. Für die tägliche Arbeit
> ist die **Hyper-V Serverliste** gedacht, die ohne Schreibschutz auskommt. Das PowerShell-Tool brauchst du
> vor allem für die Einrichtung von Servern ohne Domäne.

### Das Problem

Der Hyper-V-Manager merkt sich die verbundenen Server in
`%APPDATA%\Microsoft\Windows\Hyper-V\Client\1.0\virtmgmt.VMBrowser.config` (Eintrag `BrowserComputerNames`).

- Kann er einen Server beim Start **nicht erreichen**, blendet er ihn aus und **löscht ihn beim Schließen
  aus der Liste**. Der Server ist dann „einfach weg“.
- Bei Servern **ohne Domäne** scheitert die Verbindung oft still. Der Kurzname (z. B. `HV-SERVER01`)
  wird nämlich als `HV-SERVER01.local` aufgelöst, und dieser Name fehlt in den **TrustedHosts**.
  Außerdem kann sich das Domänenkonto am Server nicht ohne Passwort anmelden.

### Die Lösung

1. **Serverliste schreibschützen**, damit offline Server in der Liste bleiben und wieder erscheinen,
   sobald sie erreichbar sind.
2. **Alle Namen in TrustedHosts eintragen**: Kurzname, aufgelöster Name (`.local`) und IP-Adresse.
3. **Gespiegeltes Konto** auf dem Server: ein lokales Konto mit **gleichem Benutzernamen und gleichem
   Passwort** wie das Domänenkonto. Dann meldet Windows sich automatisch an, ohne Passwortabfrage.

Genau das erledigt das Tool per Mausklick.

---

### Start

1. Repository herunterladen (**Code → Download ZIP**) oder klonen und entpacken.
2. **`Hyper-V Tool starten.cmd`** per Doppelklick starten, als **normaler Benutzer**
   (nicht „Als Administrator ausführen“, denn die Serverliste gehört zum angemeldeten Benutzer).

<p align="center"><img src="docs/01-startfenster.png" alt="Startfenster" width="380"></p>

---

### Client einrichten (Verwaltungs-PC)

<p align="center"><img src="docs/02-client-einrichten.png" alt="Client einrichten" width="560"></p>

| Schaltfläche | Funktion |
|---|---|
| **Hinzufügen...** | Servernamen eingeben. Bei Servern **ohne Domäne** (Frage mit **Nein** beantworten) werden Kurzname, aufgelöster Name und IP automatisch in TrustedHosts eingetragen (UAC-Abfrage). Danach wird die Verbindung getestet. |
| **Entfernen** | Server aus der Liste nehmen, auf Wunsch auch aus TrustedHosts. |
| **TrustedHosts eintragen** | Fehlende TrustedHosts-Einträge für die markierten Server nachtragen. |
| **Auswahl testen / Alle testen** | Verbindung so prüfen, wie der Hyper-V-Manager sie aufbaut (ohne Passwortabfrage). |
| **Hyper-V-Manager öffnen** | Startet `virtmgmt.msc`. |
| **Neu laden** | Liste und Namensauflösung neu einlesen. |

**Spalten**

- **Aufgelöst als:** Wie Windows den Namen tatsächlich auflöst (z. B. `HV-SERVER01.local, 10.0.0.20`).
- **TrustedHosts:** `ja` = alle nötigen Namen eingetragen, `teilweise` / `nein` = es fehlen Einträge.
- **Status:**
  - `OK - x VM(s)`: Verbindung klappt.
  - `offline`: Server oder WinRM (Port 5985) nicht erreichbar.
  - `Fehler ...`: Ursache steht dabei (TrustedHosts, Zugriff verweigert, ...).

**Hinweise**

- Der **Hyper-V-Manager muss geschlossen sein**, wenn die Liste geändert wird. Das Tool weist darauf hin.
- Der Haken **„Liste schreibschützen“** sollte gesetzt bleiben. Nebenwirkung: Der Hyper-V-Manager merkt
  sich andere Einstellungen (z. B. Spaltenbreiten) nicht mehr.
- Beim ersten Ändern legt das Tool eine Sicherung an: `virtmgmt.VMBrowser.config.tool.bak`.

---

### Server einrichten (Hyper-V-Server ohne Domäne)

<p align="center"><img src="docs/03-server-einrichten.png" alt="Server einrichten" width="420"></p>

Fordert Administratorrechte an und erledigt drei Schritte, die einzeln abwählbar sind:

1. **WinRM aktivieren** (`Enable-PSRemoting`, inkl. Firewall-Regel).
2. **Admin-Zugriff übers Netzwerk für lokale Konten erlauben** (`LocalAccountTokenFilterPolicy = 1`).
3. **Gespiegeltes Konto einrichten:** Benutzername **ohne Domäne** und **dasselbe Passwort wie das
   Domänenkonto** eingeben. Das Konto wird angelegt bzw. das Passwort aktualisiert und das Konto zu
   *Administratoren* und *Hyper-V-Administratoren* hinzugefügt.

> ⚠️ **Nach jeder Änderung des Domänenpassworts** auf allen Servern ohne Domäne erneut
> „Server einrichten“ ausführen, sonst verschwinden die Server wieder aus dem Hyper-V-Manager.

Ist der Server Mitglied der Domäne, zeigt das Fenster das an. Die Einrichtung ist dann normalerweise nicht nötig.

---

### Typischer Ablauf für einen neuen Server

1. Auf dem **Server**: Tool starten → **Server einrichten** → Benutzername + Domänenpasswort → **Einrichten**.
2. Auf jedem **Verwaltungs-PC**: Tool starten → **Client einrichten** → **Hinzufügen...** →
   Servername → „Mitglied der Domäne?“ **Nein**.
3. Status zeigt **OK - x VM(s)** → Hyper-V-Manager öffnen, fertig.

### Fehlerbehebung

| Meldung | Ursache / Lösung |
|---|---|
| `Fehler: TrustedHosts fehlt oder Anmeldung ohne Passwort nicht möglich` | **TrustedHosts eintragen** klicken. Hilft das nicht: Benutzername/Passwort auf dem Server prüfen (Server einrichten erneut ausführen). |
| `Fehler: Zugriff verweigert` | Gespiegeltes Konto hat anderes Passwort oder ist kein Admin → **Server einrichten** erneut ausführen. |
| `offline / WinRM (Port 5985) nicht erreichbar` | Server aus, Firewall blockiert oder WinRM nicht aktiv → **Server einrichten** (WinRM). |
| „TrustedHosts konnte nicht geändert werden“ | UAC abgebrochen oder TrustedHosts wird per Domänen-Gruppenrichtlinie vorgegeben (dann in der GPO eintragen). |
| Programm startet nicht | Ausführungsrichtlinie per GPO gesperrt (z. B. `AllSigned`). |

### Voraussetzungen

- Windows 10/11 bzw. Windows Server 2016 oder neuer, Windows PowerShell 5.1
- Hyper-V-Verwaltungstools auf dem Verwaltungs-PC

---

<sub>Alle Abbildungen sind nachgebaute Darstellungen der Programmfenster. Das echte Fenster sieht je
nach Windows-Version und Skalierung leicht anders aus.</sub>

---

## Lizenz und Datenschutz

Proprietäre Freeware: Die unveränderte Anwendung darf kostenlos genutzt werden, Bearbeitung und Weitergabe von
Installationspaketen nur mit Zustimmung – Einzelheiten in [LICENSE.txt](LICENSE.txt). Rechteinhaber:
Marcin Kulmaczewski.

Datenschutz: [Datenschutzhinweise](docs/PRIVACY.md) · [Privacy notice (English)](docs/PRIVACY.en.md)
