HYPER-V SERVERLISTE 3.0.2
=========================

"Hyper-V Serverliste" zeigt alle deine Hyper-V-Server und ihre VMs mit Status,
CPU, Arbeitsspeicher und Betriebszeit und startet den Hyper-V-Manager mit den
Servern, die gerade erreichbar sind.
Quelle: https://github.com/kulmi84/Hyper-V-Serverliste (Ordner "Serverliste").

- Installation für alle Benutzer nach C:\Program Files\Hyper-V Serverliste
  (Setup mit Administratorrechten).
- Voraussetzung ist .NET Framework 4.5 oder neuer, das in Windows 10/11 enthalten ist.


NEU IN 3.0.2
------------

- Spaltenbreiten selbst anpassen: im Spaltenkopf die Trennlinie mit der Maus
  ziehen (sie erscheint, wenn die Maus darauf zeigt). Doppelklick auf eine
  Trennlinie = Standardbreiten. Gespeichert je Ansicht (schmal/breit).
- Wer die Testversion 3.0.1/3.0.2 Beta benutzt hat, bekommt deren Einstellungen
  (z. B. Spaltenbreiten) beim ersten Start einmal übernommen. Das Setup kann die
  Beta dabei entfernen.


NEU IN 3.0
----------

- Kein Hintergrund-Wächter mehr. Bis 2.14 lief das Programm ab der Anmeldung
  unsichtbar mit, prüfte alle 20 Sekunden die Server und schrieb ständig in die
  Liste des Hyper-V-Managers. Das Setup entfernt diesen Autostart.
- Eigene Serverliste. Der Hyper-V-Manager bekommt sie, wenn du ihn über den
  Button "Hyper-V-Manager" startest. Öffnest du den Manager direkt über das
  Startmenü, bleibt seine eigene Liste unangetastet.
- Beim ersten Start wird die Liste des Hyper-V-Managers einmal auf den
  Windows-Standard zurückgesetzt (je Windows-Benutzer). Danach öffnet er sich
  beim direkten Aufruf wie unter Windows üblich, mit diesem PC.
- Standby-Erkennung je Server, damit Server schlafen können (siehe unten).
- VMs merken: Die zuletzt bekannten VMs jedes Servers bleiben auch nach einem
  Neustart sichtbar (grau), solange der Server nicht erreichbar ist.
- Optional eine Gruppe "Laufende VMs" ganz oben.
- VM speichern per Rechtsklick, wie im Hyper-V-Manager.
- Schnellerer Start, kein weißes Aufblitzen, neutraler Scrollbalken.
- Die Einstellungen einer installierten Testversion (Beta 2.15-2.32) übernimmt
  das Programm beim ersten Start. Das Setup kann die Beta dabei entfernen.


STARTMENÜ
---------

Ordner "Hyper-V Serverliste":

- Hyper-V Serverliste   Server und ihre VMs ansehen, VMs verbinden, starten,
                        speichern, herunterfahren, neu starten.
- Protokoll             Was das Programm gemacht hat.
- Anleitung             Diese Datei.

Dazu legt das Setup eine Desktop-Verknüpfung "Hyper-V Serverliste" für alle
Benutzer an (im Setup abwählbar).


BEDIENUNG
---------

Hauptfenster:
- Unter jedem Server stehen seine VMs mit Status, CPU-Auslastung, Arbeitsspeicher
  und Betriebszeit. Server per Klick auf den Pfeil auf- und zuklappen.
- Nicht erreichbare Server sind eingeklappt. Per Klick klappst du sie auf und
  siehst ihre zuletzt bekannten VMs (grau).
- Status eines Servers: "Online", "Offline" oder "Offline/Standby" (nur mit
  Standby-Erkennung, wenn der Server in dieser Sitzung schon online war: er
  schläft vermutlich oder ist aus).
- Doppelklick auf eine VM: Verbindung öffnen (wie "Verbinden" im Hyper-V-Manager).
- Rechtsklick auf eine VM: Verbinden, Starten, Herunterfahren, Neu starten,
  Speichern. Herunterfahren und Neu starten fragen vorher nach, Speichern nicht
  (wie im Hyper-V-Manager). Während des Speicherns steht dort "Wird gespeichert".
- Rechtsklick auf einen Server: Aufwecken (Wake-on-LAN, wenn offline),
  Aktualisieren, Neu starten, Herunterfahren (mit Rückfrage), Standby-Erkennung
  an/aus, MAC-Adresse und Anzeigename ändern.
- Button "Hyper-V-Manager": startet den Hyper-V-Manager mit den erreichbaren
  Servern aus deiner Liste. Ist er schon offen, kommt ein Hinweis, ihn erst zu
  schließen (er liest die Liste nur beim Start).
- Oben rechts (Symbole): Aktualisieren (F5), Hell/Dunkel, Einstellungen.
- Standard ist die schmale Ansicht (Betriebszeit klein unter dem VM-Namen).
  In den Einstellungen schaltest du die breite Ansicht mit allen Spalten ein.
- Spaltenbreiten: Im Spaltenkopf die Trennlinie mit der Maus ziehen. Gespeichert
  wird je Ansicht (schmal/breit). Doppelklick auf eine Trennlinie = Standardbreiten. Die Trennlinie
  erscheint erst, wenn die Maus im Spaltenkopf darauf zeigt.
  Größe und Position des Fensters werden gemerkt.

Einstellungen:
1. Server: Namen eingeben, z. B. HV-SERVER01, und "Hinzufügen" klicken.
   Mehrere Server trennst du mit ";". Rechts neben der Liste: Nach oben,
   Nach unten, MAC-Adresse (Wake-on-LAN), Anzeigename, Entfernen.
2. Anzeige:
   - VMs ausblenden (Häkchen entfernen = nicht anzeigen).
   - Breite Ansicht.
   - VMs merken (Standard an): zuletzt bekannte VMs auch nach einem Neustart.
   - Laufende VMs oben (Standard aus): Gruppe mit allen laufenden VMs aller
     Server über den Servern, zweite Zeile mit Servername und "läuft seit ...".
   - Sprache: Automatisch (nach der Windows-Anzeigesprache), Deutsch oder English.
3. Weitere:
   - Einstellungen sichern/wiederherstellen (*.hvsl), z. B. für einen anderen PC.
   - "Server ohne Domäne einrichten": startet das PowerShell-Tool (TrustedHosts,
     WinRM, gespiegeltes Konto) für Server außerhalb der Domäne.
   - "Hyper-V-Manager auf Windows-Standard": setzt seine Serverliste zurück.
     Spalten und Fensteraufteilung des Managers bleiben erhalten, vorher wird
     virtmgmt.VMBrowser.config.vor-standard.bak angelegt.
   - Protokoll öffnen, GitHub (kulmi84/Hyper-V-Serverliste) mit Versionsnummer.
4. "Speichern" schreibt deine Serverliste. "Abbrechen" verwirft die Änderungen.

Voraussetzung für die VMs: Dein Konto ist auf dem Server in der Gruppe
"Hyper-V-Administratoren" (für diesen PC selbst auch lokal).


STANDBY-ERKENNUNG (JE SERVER)
-----------------------------

Rechtsklick auf den Server > "Standby-Erkennung". Ein Häkchen zeigt, dass sie an ist.

- Aus (Standard): wie bis 2.14. Online-Prüfung alle 20 Sekunden über Port 5985,
  die VMs werden dauerhaft jede Sekunde abgefragt, nicht erreichbar = "Offline".
- An: Online-Prüfung per Ping. Ein Ping weckt einen schlafenden Windows-Rechner
  nicht, er antwortet dann einfach nicht. Läuft auf dem Server keine VM, fragt
  das Programm seine VMs nicht weiter ab und lässt ihn in Ruhe, damit er schlafen
  kann. Wieder abgefragt wird er bei einer VM-Aktion, beim Verbinden, mit
  Rechtsklick > "Aktualisieren" oder F5.

Wichtig für die Standby-Erkennung:
- Der Server muss auf Ping antworten. Ping freigeben auf dem Server
  (PowerShell als Administrator):
    Get-NetFirewallRule -Name "FPS-ICMP4-ERQ-In*" | Enable-NetFirewallRule
  Antwortet ein Server nicht auf Ping, prüft das Programm ihn über Port 5985,
  das kann ihn wecken (Hinweis im Protokoll).
- Ein Verbindungsversuch wie RDP oder die Port-Prüfung weckt einen schlafenden
  Rechner, wenn bei seiner Netzwerkkarte "Wake on pattern match" an ist. Das ist
  gewollt, wenn RDP ihn wecken soll. Beim Programmstart prüft das Programm wie
  bis 2.14 auch über den Port (darf wecken), danach nur noch per Ping.
- Gemerkt wird das in %LOCALAPPDATA%\Hyper-V Serverliste\Standby-Erkennung.txt
  und Ping.txt.


FEHLT EIN SERVER, OBWOHL ER LÄUFT?
----------------------------------

Prüfen in PowerShell auf diesem PC:

  Test-NetConnection HV-SERVER01 -Port 5985

Steht dort "TcpTestSucceeded : False", obwohl der Server läuft, liegt es an WinRM
oder der Firewall auf dem Server.


WAKE-ON-LAN
-----------

Die MAC-Adressen ALLER Netzwerkkarten eines Servers merkt sich das Programm
automatisch, solange er online ist (%LOCALAPPDATA%\Hyper-V Serverliste\MAC-Adressen.txt).
Der Weckruf geht an alle Karten. Von Hand: mehrere MAC-Adressen mit Komma trennen.
Voraussetzungen: Wake-on-LAN ist im BIOS/UEFI und in den Treibereinstellungen der
Netzwerkkarte eingeschaltet, und der Server steht im selben Netzwerksegment wie
dieser PC (das Wecksignal geht nicht über Router).


DATEIEN
-------

%LOCALAPPDATA%\Hyper-V Serverliste\
  Server.txt                Deine Serverliste
  MAC-Adressen.txt          MAC-Adressen für Wake-on-LAN
  Anzeigenamen.txt          Anzeigenamen der Server
  Ausgeblendete VMs.txt     Ausgeblendete VMs
  Standby-Erkennung.txt     Server mit Standby-Erkennung
  Ping.txt                  Welche Server auf Ping antworten
  VM-Listen.txt             Zuletzt bekannte VMs
  Einstellungen.txt         Design, Ansicht, Sprache, Fenstergröße
  Protokoll.txt             Protokoll


SCHALTER
--------

  "Hyper-V Serverliste.exe" /start   Hyper-V-Manager mit den erreichbaren Servern starten
  "Hyper-V Serverliste.exe" /log     Protokoll öffnen


HINWEIS
-------

Die Liste gilt pro Windows-Benutzer. Für ein neues Profil (z. B. FIRMA\max) muss
sie einmal angelegt werden: HV-SERVER01 hinzufügen und speichern.
