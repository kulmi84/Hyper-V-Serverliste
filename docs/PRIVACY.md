# Datenschutzhinweise für Hyper-V Serverliste

[English](PRIVACY.en.md)

Stand: 19. Dezember 2026

Hyper-V Serverliste verarbeitet seine Einstellungen und Statusinformationen lokal auf Ihrem Windows-PC. Die Anwendung enthält keine Analyse-, Werbe- oder Telemetriedienste und überträgt keine Nutzungsdaten an den Entwickler. Ein eigenes Benutzerkonto ist nicht erforderlich.

## Verbindungen

Die App verbindet sich ausschließlich mit den Hyper-V-Servern, die Sie selbst eintragen, sowie mit dem eigenen PC:

- Erreichbarkeitsprüfung über TCP-Port 5985 (WinRM).
- Abfrage von Servern und virtuellen Maschinen (Name, Kennung, Status, CPU-Auslastung, Arbeitsspeicher, Betriebszeit) sowie der MAC-Adressen der Netzwerkkarten über WinRM/CIM mit Ihrem angemeldeten Windows-Konto.
- Auf Ihren Befehl: VMs starten, herunterfahren oder neu starten, Server neu starten oder herunterfahren, Wake-on-LAN-Pakete (Broadcast im lokalen Netz) an die eingetragenen MAC-Adressen senden.
- Start der Windows-Programme Hyper-V-Manager (virtmgmt.msc), vmconnect.exe und PowerShell auf diesem PC.

Kennwörter werden von der App weder abgefragt noch gespeichert.

## Gespeicherte Daten

Lokal im App-Datenordner (Setup-Version: `%LOCALAPPDATA%\Hyper-V Serverliste`, Store-Version: privater Datenordner des Windows-Pakets):

- Servernamen bzw. IP-Adressen (Server.txt), Anzeigenamen, MAC-Adressen, ausgeblendete VMs
- Einstellungen (Design, Ansicht, Sprache, Fensterposition)
- Ein Protokoll (Protokoll.txt) mit Zeitpunkt, Servernamen, VM-Namen und ausgeführten Aktionen

Außerdem schreibt die App die Liste der erreichbaren Server in die Serverliste des Hyper-V-Managers (`%APPDATA%\Microsoft\Windows\Hyper-V\Client\1.0\virtmgmt.VMBrowser.config`).

Eine Sicherungsdatei (`*.hvsl`) entsteht nur, wenn Sie sie selbst über „Einstellungen sichern“ anlegen; sie enthält zusätzlich den Rechner- und Benutzernamen des sichernden PCs.

## Löschung

Die Daten der Setup-Version können nach Beenden der App durch Löschen des Ordners `%LOCALAPPDATA%\Hyper-V Serverliste` entfernt werden. Die Daten der Store-Version werden beim Deinstallieren entfernt oder können über die Windows-App-Einstellungen zurückgesetzt werden.

Installation, Updates und Store-Nutzung unterliegen zusätzlich den Datenschutzbestimmungen von Microsoft.

## Kontakt

Fragen oder Hinweise zum Datenschutz können über das [GitHub-Projekt Hyper-V Serverliste](https://github.com/kulmi84/Hyper-V-Serverliste/issues) gemeldet werden. Bitte veröffentlichen Sie dort keine Servernamen, IP-Adressen oder Protokolle Ihres Netzwerks.
