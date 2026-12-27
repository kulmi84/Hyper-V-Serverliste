; Setup für "Hyper-V Serverliste" 3.0.2
; Ab 3.0 ohne Hintergrund-Wächter: Der Autostart-Eintrag früherer Versionen wird entfernt.
; Optional wird die Testversion "Hyper-V Serverliste Beta" deinstalliert (ihre Einstellungen
; übernimmt das Programm beim ersten Start je Benutzer).
; Installiert für alle Benutzer nach "C:\Program Files" (Administratorrechte nötig).
; Das Programm selbst läuft danach als normaler Benutzer, denn die Serverliste
; des Hyper-V-Managers gehört zum jeweils angemeldeten Benutzer.

Unicode true
!include "MUI2.nsh"
!include "x64.nsh"
!include "LogicLib.nsh"

!define APPNAME   "Hyper-V Serverliste"
!define APPEXE    "Hyper-V Serverliste.exe"
!define VERSION   "3.0.2.0"
!define VERSHORT  "3.0.2"    ; steht im Dateinamen des Setups
!define PUBLISHER "kulmi84"
!define UNINSTKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\HyperVServerliste"
!define RUNKEY    "Software\Microsoft\Windows\CurrentVersion\Run"
!define BETAKEY   "Software\Microsoft\Windows\CurrentVersion\Uninstall\HyperVServerlisteBeta"

Name "${APPNAME}"
OutFile "Hyper-V Serverliste Setup ${VERSHORT}.exe"
InstallDir "$PROGRAMFILES\${APPNAME}"
RequestExecutionLevel admin
SetCompressor /SOLID lzma
BrandingText "${APPNAME} ${VERSION}"

VIProductVersion "${VERSION}"
VIAddVersionKey /LANG=1031 "ProductName"     "${APPNAME}"
VIAddVersionKey /LANG=1031 "FileDescription" "${APPNAME} Setup"
VIAddVersionKey /LANG=1031 "FileVersion"     "${VERSION}"
VIAddVersionKey /LANG=1031 "ProductVersion"  "${VERSION}"
VIAddVersionKey /LANG=1031 "CompanyName"     "${PUBLISHER}"
VIAddVersionKey /LANG=1031 "LegalCopyright"  "${PUBLISHER}"

!define MUI_ICON   "app.ico"
!define MUI_UNICON "app.ico"
!define MUI_ABORTWARNING
!define MUI_COMPONENTSPAGE_NODESC
!define MUI_WELCOMEPAGE_TEXT "Dieses Setup installiert ${APPNAME} ${VERSHORT} für alle Benutzer.$\r$\n$\r$\nNeu in 3.0.2: Spaltenbreiten im Spaltenkopf mit der Maus anpassen.$\r$\n$\r$\nSeit 3.0: kein Hintergrund-Wächter mehr. Der Hyper-V-Manager bekommt die Serverliste, wenn du ihn über den Button $\"Hyper-V-Manager$\" startest. Standby-Erkennung je Server, gemerkte VMs, Gruppe $\"Laufende VMs$\".$\r$\n$\r$\nEinstellungen einer installierten Testversion (Beta) werden beim ersten Start übernommen."

; Kein "Jetzt starten": Das Setup läuft mit Administratorrechten, das Programm
; muss aber als normaler Benutzer laufen.
!define MUI_FINISHPAGE_SHOWREADME "$INSTDIR\README.txt"
!define MUI_FINISHPAGE_SHOWREADME_TEXT "Anleitung anzeigen"
!define MUI_FINISHPAGE_SHOWREADME_NOTCHECKED
!define MUI_FINISHPAGE_TEXT "${APPNAME} wurde für alle Benutzer installiert.$\r$\n$\r$\nStarte das Programm über das Startmenü als normaler Benutzer (nicht als Administrator), denn die Serverliste gehört zum angemeldeten Benutzer."

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH

!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES

!insertmacro MUI_LANGUAGE "German"

Function .onInit
  ${If} ${RunningX64}
    SetRegView 64
    StrCpy $INSTDIR "$PROGRAMFILES64\${APPNAME}"
  ${EndIf}
  ReadRegStr $0 HKLM "${UNINSTKEY}" "InstallLocation"
  ${If} $0 != ""
    StrCpy $INSTDIR $0
  ${EndIf}
  UserInfo::GetAccountType
  Pop $0
  ${If} $0 != "admin"
    MessageBox MB_ICONSTOP "Für die Installation für alle Benutzer werden Administratorrechte benötigt."
    SetErrorLevel 740
    Quit
  ${EndIf}
FunctionEnd

Function un.onInit
  ${If} ${RunningX64}
    SetRegView 64
  ${EndIf}
FunctionEnd

; Entfernt eine frühere Einzelbenutzer-Installation des aktuellen Kontos
; (%LOCALAPPDATA%\Programs\Hyper-V Serverliste), damit es nur einen Eintrag gibt.
Function RemoveOldPerUserInstall
  ReadRegStr $1 HKCU "${UNINSTKEY}" "InstallLocation"
  ${If} $1 == ""
    Return
  ${EndIf}
  SetShellVarContext current
  Delete "$1\${APPEXE}"
  Delete "$1\README.txt"
  Delete "$1\app.ico"
  Delete "$1\Deinstallieren.exe"
  RMDir  "$1"
  Delete "$SMPROGRAMS\${APPNAME}\${APPNAME}.lnk"
  Delete "$SMPROGRAMS\${APPNAME}\Anleitung.lnk"
  Delete "$SMPROGRAMS\${APPNAME}\${APPNAME} deinstallieren.lnk"
  RMDir  "$SMPROGRAMS\${APPNAME}"
  Delete "$DESKTOP\${APPNAME}.lnk"
  DeleteRegKey HKCU "${UNINSTKEY}"
  DetailPrint "Frühere Einzelbenutzer-Installation entfernt: $1"
FunctionEnd

Section "${APPNAME} (Programm)" SecMain
  SectionIn RO
  Call RemoveOldPerUserInstall

  ; Laufendes Programm (auch den Hintergrund-Wächter von 2.10–2.14) beenden, damit die Datei ersetzt werden kann
  nsExec::Exec 'taskkill /F /IM "${APPEXE}"'
  Sleep 500

  SetShellVarContext all
  SetOutPath "$INSTDIR"
  File "${APPEXE}"
  File "README.txt"
  File "README-en.txt"
  File "app.ico"
  WriteUninstaller "$INSTDIR\Deinstallieren.exe"

  ; Startmenü für alle Benutzer
  ; Verknüpfungen aus früheren Versionen entfernen
  Delete "$DESKTOP\${APPNAME}.lnk"
  Delete "$DESKTOP\Hyper-V-Manager (Serverliste).lnk"
  Delete "$SMPROGRAMS\${APPNAME}\Hyper-V-Manager (Serverliste).lnk"

  CreateDirectory "$SMPROGRAMS\${APPNAME}"
  CreateShortCut "$SMPROGRAMS\${APPNAME}\${APPNAME}.lnk" "$INSTDIR\${APPEXE}" "" "$INSTDIR\${APPEXE}" 0 \
    SW_SHOWNORMAL "" "Serverliste des Hyper-V-Managers pflegen"
  CreateShortCut "$SMPROGRAMS\${APPNAME}\Anleitung.lnk" "$INSTDIR\README.txt"
  CreateShortCut "$SMPROGRAMS\${APPNAME}\Manual (English).lnk" "$INSTDIR\README-en.txt"
  CreateShortCut "$SMPROGRAMS\${APPNAME}\Protokoll.lnk" "$INSTDIR\${APPEXE}" "/log" "$INSTDIR\${APPEXE}" 0

  ; 3.0: kein Hintergrund-Wächter mehr – Autostart früherer Versionen entfernen
  DeleteRegValue HKLM "${RUNKEY}" "HyperVServerliste"

  ; Eintrag unter "Apps & Features"
  WriteRegStr   HKLM "${UNINSTKEY}" "DisplayName"     "${APPNAME}"
  WriteRegStr   HKLM "${UNINSTKEY}" "DisplayVersion"  "${VERSION}"
  WriteRegStr   HKLM "${UNINSTKEY}" "Publisher"       "${PUBLISHER}"
  WriteRegStr   HKLM "${UNINSTKEY}" "DisplayIcon"     "$INSTDIR\${APPEXE}"
  WriteRegStr   HKLM "${UNINSTKEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr   HKLM "${UNINSTKEY}" "UninstallString" '"$INSTDIR\Deinstallieren.exe"'
  WriteRegStr   HKLM "${UNINSTKEY}" "QuietUninstallString" '"$INSTDIR\Deinstallieren.exe" /S'
  WriteRegDWORD HKLM "${UNINSTKEY}" "NoModify" 1
  WriteRegDWORD HKLM "${UNINSTKEY}" "NoRepair" 1
  WriteRegDWORD HKLM "${UNINSTKEY}" "EstimatedSize" 60
SectionEnd

Section "Testversion (Beta) entfernen, falls installiert" SecBeta
  ; Einstellungen der Beta bleiben im Benutzerprofil und werden beim ersten Start übernommen
  ReadRegStr $1 HKLM "${BETAKEY}" "InstallLocation"
  ${If} $1 != ""
    nsExec::Exec 'taskkill /F /IM "Hyper-V Serverliste Beta.exe"'
    Sleep 500
    ${If} ${FileExists} "$1\Deinstallieren.exe"
      ExecWait '"$1\Deinstallieren.exe" /S _?=$1'
      Delete "$1\Deinstallieren.exe"
      RMDir "$1"
    ${EndIf}
    DeleteRegKey HKLM "${BETAKEY}"
    DetailPrint "Testversion (Beta) entfernt: $1"
  ${EndIf}
SectionEnd

Section "Desktop-Verknüpfung (alle Benutzer)" SecDesktop
  SetShellVarContext all
  CreateShortCut "$DESKTOP\${APPNAME}.lnk" "$INSTDIR\${APPEXE}" "" "$INSTDIR\${APPEXE}" 0
SectionEnd

Section "Uninstall"
  nsExec::Exec 'taskkill /F /IM "${APPEXE}"'
  Sleep 500
  SetShellVarContext all
  Delete "$INSTDIR\${APPEXE}"
  Delete "$INSTDIR\README.txt"
  Delete "$INSTDIR\README-en.txt"
  Delete "$INSTDIR\app.ico"
  Delete "$INSTDIR\Deinstallieren.exe"
  RMDir  "$INSTDIR"

  Delete "$SMPROGRAMS\${APPNAME}\${APPNAME}.lnk"
  Delete "$SMPROGRAMS\${APPNAME}\Anleitung.lnk"
  Delete "$SMPROGRAMS\${APPNAME}\Manual (English).lnk"
  Delete "$SMPROGRAMS\${APPNAME}\Hyper-V-Manager (Serverliste).lnk"
  Delete "$SMPROGRAMS\${APPNAME}\Protokoll.lnk"
  RMDir  "$SMPROGRAMS\${APPNAME}"
  Delete "$DESKTOP\${APPNAME}.lnk"
  Delete "$DESKTOP\Hyper-V-Manager (Serverliste).lnk"

  DeleteRegValue HKLM "${RUNKEY}" "HyperVServerliste"
  DeleteRegKey HKLM "${UNINSTKEY}"
  ; Die Serverlisten der Benutzer (virtmgmt.VMBrowser.config) bleiben unverändert.
SectionEnd
