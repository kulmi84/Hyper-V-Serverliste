HYPER-V SERVERLISTE 2.14
=======================

Mit "Hyper-V Serverliste" verwaltest du die Serverliste des Hyper-V-Managers
für den angemeldeten Windows-Benutzer.
Quelle: https://github.com/kulmi84/Hyper-V-Serverliste (Ordner "Serverliste").

- Installation für alle Benutzer nach C:\Program Files\Hyper-V Serverliste
  (Setup mit Administratorrechten).
- Voraussetzung ist .NET Framework 4.5 oder neuer, das in Windows 10/11 enthalten ist.


WOZU?
-----

Der Hyper-V-Manager speichert seine Serverliste pro Benutzer in dieser Datei:

  %APPDATA%\Microsoft\Windows\Hyper-V\Client\1.0\virtmgmt.VMBrowser.config

Ist ein Server beim Start des Hyper-V-Managers nicht erreichbar, blendet der Manager
ihn aus und löscht ihn beim Schließen aus der Liste. Er käme nie von selbst zurück.

So löst das Programm das (ab Version 2.10):

- Deine vollständige Liste steht in der Hauptliste:
    %LOCALAPPDATA%\Hyper-V Serverliste\Server.txt
  Ausgeschaltete Server (z. B. HV-SERVER02) bleiben dort immer erhalten.
- Der Hyper-V-Manager bekommt nur die Server, die gerade erreichbar sind. So muss er
  beim Start und beim Schließen nicht auf ausgeschaltete Server warten (früher kam
  dabei "Auf Fertigstellen der Snap-Ins wird gewartet ...").
- Ab der Windows-Anmeldung prüft das Programm unsichtbar alle 20 Sekunden, welche
  Server erreichbar sind. Kommt ein Server hoch, trägt es ihn ein, sobald der
  Hyper-V-Manager geschlossen ist. Geht ein Server aus, nimmt es ihn dort heraus.
- Server, die du direkt im Hyper-V-Manager hinzufügst, werden in die Hauptliste
  übernommen. Entfernen geht über die Einstellungen des Programms.
- Es gibt keinen Schreibschutz mehr. Ein alter Schreibschutz wird entfernt.

Was das Programm NICHT ändern kann: Der Hyper-V-Manager verbindet sich nur beim Start.
Fährt ein Server hoch, während der Manager offen ist, erscheint er erst nach einem
Neustart des Managers (oder über "Aktion > Verbindung mit Server herstellen").


STARTMENÜ
---------

Ordner "Hyper-V Serverliste":

- Hyper-V Serverliste   Server und ihre VMs mit Status ansehen, VMs verbinden,
                        starten, herunterfahren, neu starten.
- Protokoll             Wann die Liste repariert wurde und welche Server nicht
                        erreichbar waren.
- Anleitung             Diese Datei.

Dazu legt das Setup eine Desktop-Verknüpfung "Hyper-V Serverliste" für alle
Benutzer an. Wer sie nicht möchte, entfernt beim Setup den Haken bei
"Desktop-Verknüpfung".

Den Hyper-V-Manager startest du wie gewohnt über seinen normalen Eintrag.


BEDIENUNG
---------

Hauptfenster:
- Unter jedem erreichbaren Server stehen seine VMs mit Status, CPU-Auslastung,
  Arbeitsspeicher und Betriebszeit. Server per Klick auf den Pfeil auf- und zuklappen.
- Standard ist die schmale Ansicht (Betriebszeit klein unter dem VM-Namen).
  Ziehst du das Fenster breiter, bekommt die Namensspalte den zusätzlichen Platz.
  Größe und Position des Fensters werden gemerkt (getrennt für schmal und breit).
  In den Einstellungen schaltest du die breite Ansicht mit allen Spalten ein.
- Doppelklick auf eine VM: Verbindung öffnen (wie "Verbinden" im Hyper-V-Manager).
- Rechtsklick auf eine VM: Verbinden, Starten, Herunterfahren, Neu starten.
  Herunterfahren und Neu starten fragen vorher nach.
- Anzeigename: Rechtsklick auf einen Server > "Anzeigename ändern ..." oder in den
  Einstellungen (Doppelklick auf den Server bzw. Namens-Button). Praktisch, wenn ein
  Server als IP-Adresse eingetragen ist. Der echte Name/die IP steht klein dahinter.
- Rechtsklick auf einen Server: Aufwecken (Wake-on-LAN, wenn offline),
  Neu starten, Herunterfahren (mit Rückfrage) und MAC-Adresse eintragen bzw.
  ändern. Mit der Maus über der MAC-Zeile siehst du alle MAC-Adressen.
- Alles andere (Einstellungen der VMs, Prüfpunkte usw.) im Hyper-V-Manager.
- CPU, Arbeitsspeicher, Status und Betriebszeit der VMs werden jede Sekunde
  aktualisiert, wie im Hyper-V-Manager. Die Erreichbarkeit der Server wird alle
  10 Sekunden geprüft, sofort mit "Aktualisieren" oder F5.
- Oben rechts (Symbole): Aktualisieren, Hell/Dunkel, Einstellungen.

Einstellungen:
1. Server: Namen eingeben, z. B. HV-SERVER01, und "Hinzufügen" klicken.
   Mehrere Server trennst du mit ";". Rechts neben der Liste: Nach oben,
   Nach unten, MAC-Adresse (Wake-on-LAN), Entfernen.
   Hinter jedem Server steht seine MAC-Adresse.
2. Anzeige: VMs ausblenden (Häkchen entfernen = nicht anzeigen), Breite Ansicht.
3. Sicherung und Info:
   - Einstellungen sichern: "Sichern ..." schreibt Serverliste, MAC-Adressen,
     ausgeblendete VMs, Design und Ansicht in eine Datei (*.hvsl).
     "Wiederherstellen ..." liest sie auf einem anderen PC ein (Liste ersetzen
     oder hinzufügen); übernommen wird erst mit "Speichern".
   - Sprache: Automatisch (nach der Windows-Anzeigesprache: Deutsch bei deutschem
     Windows, sonst Englisch), Deutsch oder English. Nach dem Umstellen startet
     das Programm neu.
   - "Server ohne Domäne einrichten": startet das PowerShell-Tool (TrustedHosts,
     WinRM, gespiegeltes Konto) für Server außerhalb der Domäne.
   - Protokoll öffnen, GitHub (kulmi84/Hyper-V-Serverliste) mit Versionsnummer.
4. "Speichern": schreibt die Hauptliste und gibt dem Hyper-V-Manager die erreichbaren
   Server. "Abbrechen" verwirft die Änderungen.

Voraussetzung für die VMs: Dein Konto ist auf dem Server in der Gruppe
"Hyper-V-Administratoren" (für diesen PC selbst auch lokal).

Beim ersten Speichern legt das Programm eine Sicherung an:
  virtmgmt.VMBrowser.config.serverliste.bak


FEHLT EIN SERVER, OBWOHL ER LÄUFT?
----------------------------------

Dann erreicht der Hyper-V-Manager ihn beim Start nicht. Im Programm steht er dann
als "Offline". Prüfen in PowerShell auf diesem PC:

  Test-NetConnection HV-SERVER01 -Port 5985

Steht dort "TcpTestSucceeded : False", obwohl der Server läuft, liegt es an WinRM
oder der Firewall auf dem Server.


WAKE-ON-LAN
-----------

Die MAC-Adressen ALLER Netzwerkkarten eines Servers merkt sich das Programm
automatisch, solange er online ist (gespeichert in
%LOCALAPPDATA%\Hyper-V Serverliste\MAC-Adressen.txt). Der Weckruf geht an alle Karten.
Von Hand: mehrere MAC-Adressen mit Komma trennen.
Voraussetzungen: Wake-on-LAN ist im BIOS/UEFI und in den Treibereinstellungen der
Netzwerkkarte des Servers eingeschaltet, und der Server steht im selben Netzwerk-
Segment wie dieser PC (das Wecksignal geht nicht über Router).


MELDUNG "AUF FERTIGSTELLEN DER SNAP-INS WIRD GEWARTET"
------------------------------------------------------

Sie erscheint beim Schließen des Hyper-V-Managers, solange er noch versucht, einen
nicht erreichbaren Server zu verbinden. Server, die es nicht mehr gibt, im Programm
entfernen.


SCHALTER
--------

  "Hyper-V Serverliste.exe" /repair   Liste abgleichen und im Hintergrund beobachten (still)
  "Hyper-V Serverliste.exe" /log      Protokoll öffnen


HINWEIS
-------

Die Liste gilt pro Windows-Benutzer.
Für das Domänenprofil FIRMA\max (Domäne firma.lan) muss sie einmal angelegt werden:
HV-SERVER01 hinzufügen und speichern.
Die Anmeldung am Server läuft per Kerberos als FIRMA\max.
