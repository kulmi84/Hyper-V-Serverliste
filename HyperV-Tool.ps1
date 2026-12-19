#Requires -Version 5.1
<#
.SYNOPSIS
    Hyper-V Tool - Server dauerhaft im Hyper-V-Manager halten (auch Server ohne Domäne).

.DESCRIPTION
    Startfenster mit zwei Schaltflächen:
      * Client einrichten  - auf jedem Verwaltungs-PC: Serverliste des Hyper-V-Managers pflegen,
                             TrustedHosts eintragen, Verbindung testen. Läuft als normaler Benutzer.
      * Server einrichten  - auf jedem Hyper-V-Server OHNE Domäne: WinRM, Netzwerk-Adminzugriff und
                             gespiegeltes Konto (gleicher Name + gleiches Passwort wie das Domänenkonto).
                             Fordert Administratorrechte an.
#>
param(
    [ValidateSet('Start', 'Client', 'Server')]
    [string]$Mode = 'Start'
)

Add-Type -AssemblyName System.Windows.Forms, System.Drawing, Microsoft.VisualBasic
[System.Windows.Forms.Application]::EnableVisualStyles()

$script:ConfigPath = Join-Path $env:APPDATA 'Microsoft\Windows\Hyper-V\Client\1.0\virtmgmt.VMBrowser.config'
$script:Section    = 'Microsoft.Virtualization.Client.VMBrowser.BrowserConfigurationOptions'
$script:Resolved   = @{}
$script:form       = $null
$script:UiFont     = New-Object System.Drawing.Font('Segoe UI', 9)

function Start-Self([string]$TargetMode, [switch]$Elevated) {
    $sp = @{
        FilePath     = 'powershell.exe'
        ArgumentList = "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$PSCommandPath`" -Mode $TargetMode"
        WindowStyle  = 'Hidden'
    }
    if ($Elevated) { $sp.Verb = 'RunAs' }
    try { Start-Process @sp; return $true } catch { return $false }
}

#region Hilfsfunktionen ---------------------------------------------------------------

function Show-Msg {
    param([string]$Text, [string]$Buttons = 'OK', [string]$Icon = 'Information')
    [System.Windows.Forms.MessageBox]::Show($script:form, $Text, 'Hyper-V Tool',
        [System.Windows.Forms.MessageBoxButtons]$Buttons,
        [System.Windows.Forms.MessageBoxIcon]$Icon)
}

function Test-IsLocal([string]$Name) {
    $Name -eq $env:COMPUTERNAME -or $Name -eq 'localhost' -or $Name -eq '.'
}

function Test-IsAdmin {
    $p = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
    $p.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

#endregion

#region Serverliste des Hyper-V-Managers ---------------------------------------------

function Get-ConfigXml {
    $xml = New-Object System.Xml.XmlDocument
    if (Test-Path -LiteralPath $script:ConfigPath) {
        $xml.Load($script:ConfigPath)
    } else {
        $xml.LoadXml('<?xml version="1.0" encoding="utf-8"?><configuration/>')
    }
    $section = $xml.DocumentElement.SelectSingleNode($script:Section)
    if (-not $section) {
        $section = $xml.CreateElement($script:Section)
        [void]$xml.DocumentElement.AppendChild($section)
    }
    $node = $section.SelectSingleNode("setting[@name='BrowserComputerNames']")
    if (-not $node) {
        $node = $xml.CreateElement('setting')
        $node.SetAttribute('name', 'BrowserComputerNames')
        $node.SetAttribute('type', 'System.String')
        [void]$section.AppendChild($node)
    }
    $value = $node.SelectSingleNode('value')
    if (-not $value) {
        $value = $xml.CreateElement('value')
        [void]$node.AppendChild($value)
    }
    [pscustomobject]@{ Xml = $xml; ValueNode = $value }
}

function Get-ServerList {
    $cfg = Get-ConfigXml
    @($cfg.ValueNode.InnerText -split ';' | ForEach-Object { $_.Trim() } | Where-Object { $_ })
}

function Test-ManagerRunning {
    $procs = Get-CimInstance Win32_Process -Filter "Name='mmc.exe'" -ErrorAction SilentlyContinue
    [bool]($procs | Where-Object { $_.CommandLine -match 'virtmgmt' })
}

function Save-ServerList([string[]]$Servers) {
    while (Test-ManagerRunning) {
        $r = Show-Msg ("Der Hyper-V-Manager ist geöffnet und würde die Liste beim Schließen überschreiben.`n`n" +
                       "Bitte den Hyper-V-Manager schließen und dann 'Wiederholen' klicken.") 'RetryCancel' 'Warning'
        if ($r -ne 'Retry') { return $false }
    }

    $unique = @()
    foreach ($s in $Servers) { if ($s -and $unique -notcontains $s) { $unique += $s } }

    $cfg = Get-ConfigXml
    $cfg.ValueNode.InnerText = ($unique -join ';')

    $dir = Split-Path $script:ConfigPath
    if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }

    if (Test-Path -LiteralPath $script:ConfigPath) {
        $bak = "$($script:ConfigPath).tool.bak"
        if (-not (Test-Path -LiteralPath $bak)) { Copy-Item -LiteralPath $script:ConfigPath -Destination $bak }
        Set-ItemProperty -LiteralPath $script:ConfigPath -Name IsReadOnly -Value $false
    }

    $ws = New-Object System.Xml.XmlWriterSettings
    $ws.Indent = $true
    $ws.Encoding = New-Object System.Text.UTF8Encoding($false)
    $w = [System.Xml.XmlWriter]::Create($script:ConfigPath, $ws)
    try { $cfg.Xml.Save($w) } finally { $w.Close() }

    if ($script:chkReadOnly.Checked) {
        Set-ItemProperty -LiteralPath $script:ConfigPath -Name IsReadOnly -Value $true
    }
    return $true
}

#endregion

#region TrustedHosts -----------------------------------------------------------------

function Get-TrustedHosts {
    $v = $null
    try { $v = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\WSMAN\Client' -ErrorAction Stop).trusted_hosts } catch { }
    if ($null -eq $v) {
        try { $v = (Get-Item WSMan:\localhost\Client\TrustedHosts -ErrorAction Stop).Value } catch { }
    }
    @("$v" -split ',' | ForEach-Object { $_.Trim() } | Where-Object { $_ })
}

function Test-Trusted([string]$Name, [string[]]$Trusted) {
    foreach ($t in $Trusted) { if ($Name -like $t) { return $true } }
    return $false
}

function ConvertTo-PsArray([string[]]$Items) {
    $quoted = @($Items | Where-Object { $_ } | ForEach-Object { "'" + ($_ -replace "'", "''") + "'" })
    '@(' + ($quoted -join ',') + ')'
}

# Ändert TrustedHosts in einem eigenen (ggf. erhöhten) Prozess.
# Die aktuelle Liste wird dort gelesen und nur ergänzt/gekürzt - es wird nie etwas überschrieben.
function Update-TrustedHosts {
    param([string[]]$Add = @(), [string[]]$Remove = @())

    $code = @"
`$ErrorActionPreference = 'Stop'
try {
    if ((Get-Service WinRM).Status -ne 'Running') { Start-Service WinRM }
    `$cur = @(((Get-Item WSMan:\localhost\Client\TrustedHosts).Value -split ',') | ForEach-Object { `$_.Trim() } | Where-Object { `$_ })
    `$add = $(ConvertTo-PsArray $Add)
    `$rem = $(ConvertTo-PsArray $Remove)
    `$new = @(`$cur | Where-Object { `$rem -notcontains `$_ })
    foreach (`$a in `$add) { if (`$new -notcontains `$a) { `$new += `$a } }
    Set-Item WSMan:\localhost\Client\TrustedHosts -Value (`$new -join ',') -Force
    exit 0
} catch { exit 1 }
"@
    $enc = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($code))
    $sp = @{
        FilePath     = 'powershell.exe'
        ArgumentList = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand $enc"
        WindowStyle  = 'Hidden'
        Wait         = $true
        PassThru     = $true
    }
    if (-not (Test-IsAdmin)) { $sp.Verb = 'RunAs' }
    try {
        $p = Start-Process @sp
        return ($p.ExitCode -eq 0)
    } catch {
        return $false   # z. B. UAC-Abfrage abgebrochen
    }
}

#endregion

#region Namensauflösung und Verbindungstest -------------------------------------------

function Resolve-Server([string]$Name) {
    $aliases = @(); $ips = @()
    if (-not (Test-IsLocal $Name)) {
        try {
            foreach ($rec in @(Resolve-DnsName -Name $Name -ErrorAction Stop)) {
                switch ($rec.Type.ToString()) {
                    'A' {
                        if ($rec.Name -and $rec.Name -ne $Name -and $aliases -notcontains $rec.Name) { $aliases += $rec.Name }
                        if ($rec.IPAddress -and $ips -notcontains $rec.IPAddress) { $ips += $rec.IPAddress }
                    }
                    'AAAA' {
                        if ($rec.Name -and $rec.Name -ne $Name -and $aliases -notcontains $rec.Name) { $aliases += $rec.Name }
                    }
                    'CNAME' {
                        if ($rec.NameHost -and $rec.NameHost -ne $Name -and $aliases -notcontains $rec.NameHost) { $aliases += $rec.NameHost }
                    }
                }
            }
        } catch { }
    }
    [pscustomobject]@{ Name = $Name; Aliases = $aliases; IPv4 = $ips }
}

function Get-NeededTrustEntries([string]$Name) {
    $res = $script:Resolved[$Name]
    if (-not $res) { $res = Resolve-Server $Name; $script:Resolved[$Name] = $res }
    @(@($Name) + @($res.Aliases) + @($res.IPv4) | Where-Object { $_ })
}

function Get-TrustState([string]$Name) {
    if (Test-IsLocal $Name) { return 'lokal' }
    $need = Get-NeededTrustEntries $Name
    $trusted = Get-TrustedHosts
    $missing = @($need | Where-Object { -not (Test-Trusted $_ $trusted) })
    if ($missing.Count -eq 0) { 'ja' }
    elseif ($missing.Count -lt $need.Count) { 'teilweise' }
    else { 'nein' }
}

function Test-Port([string]$Name, [int]$Port = 5985, [int]$TimeoutMs = 2500) {
    $c = New-Object System.Net.Sockets.TcpClient
    try {
        $ar = $c.BeginConnect($Name, $Port, $null, $null)
        if (-not $ar.AsyncWaitHandle.WaitOne($TimeoutMs)) { return $false }
        $c.EndConnect($ar)
        return $true
    } catch {
        return $false
    } finally {
        $c.Close()
    }
}

function Test-Server([string]$Name) {
    try {
        if (Test-IsLocal $Name) {
            $vms = @(Get-VM -ErrorAction Stop)
            return "OK - $($vms.Count) VM(s)"
        }
        if (-not (Test-Port $Name)) { return 'offline / WinRM (Port 5985) nicht erreichbar' }

        if (Get-Command Get-VM -ErrorAction SilentlyContinue) {
            # Get-VM baut die Verbindung wie der Hyper-V-Manager auf (inkl. Namensauflösung)
            $vms = @(Get-VM -ComputerName $Name -ErrorAction Stop)
        } else {
            $vms = @(Get-CimInstance -ComputerName $Name -Namespace 'root\virtualization\v2' -ClassName Msvm_ComputerSystem `
                        -OperationTimeoutSec 20 -ErrorAction Stop | Where-Object { $_.Name -match '^[0-9A-Fa-f]{8}-' })
        }
        return "OK - $($vms.Count) VM(s)"
    } catch {
        $m = $_.Exception.Message
        if ($m -match 'TrustedHosts')                                 { return 'Fehler: TrustedHosts fehlt oder Anmeldung ohne Passwort nicht möglich' }
        if ($m -match 'Zugriff verweigert|Access is denied|denied')   { return 'Fehler: Zugriff verweigert (Konto/Passwort auf dem Server prüfen)' }
        return 'Fehler: ' + (($m -split "`r?`n")[0])
    }
}

#endregion
#region Client einrichten -----------------------------------------------------------

function Show-ClientForm {
    $form = New-Object System.Windows.Forms.Form
    $script:form = $form
    $form.Text = "Client einrichten - $env:COMPUTERNAME ($env:USERNAME)"
    $form.Size = New-Object System.Drawing.Size(940, 500)
    $form.MinimumSize = New-Object System.Drawing.Size(800, 380)
    $form.StartPosition = 'CenterScreen'
    $form.Font = New-Object System.Drawing.Font('Segoe UI', 9)

    $list = New-Object System.Windows.Forms.ListView
    $list.View = 'Details'
    $list.FullRowSelect = $true
    $list.GridLines = $true
    $list.MultiSelect = $true
    $list.HideSelection = $false
    $list.Location = New-Object System.Drawing.Point(12, 12)
    $list.Size = New-Object System.Drawing.Size(735, 365)
    $list.Anchor = 'Top, Bottom, Left, Right'
    [void]$list.Columns.Add('Server', 150)
    [void]$list.Columns.Add('Aufgelöst als', 230)
    [void]$list.Columns.Add('TrustedHosts', 90)
    [void]$list.Columns.Add('Status', 260)
    $form.Controls.Add($list)

    $script:btnY = 12
    function New-Button([string]$Text, [int]$Gap = 0) {
        $script:btnY += $Gap
        $b = New-Object System.Windows.Forms.Button
        $b.Text = $Text
        $b.Size = New-Object System.Drawing.Size(155, 30)
        $b.Location = New-Object System.Drawing.Point(758, $script:btnY)
        $b.Anchor = 'Top, Right'
        $script:btnY += 36
        $script:form.Controls.Add($b)
        $b
    }

    $btnAdd     = New-Button 'Hinzufügen...'
    $btnRemove  = New-Button 'Entfernen'
    $btnTrust   = New-Button 'TrustedHosts eintragen' 10
    $btnTest    = New-Button 'Auswahl testen'
    $btnTestAll = New-Button 'Alle testen'
    $btnManager = New-Button 'Hyper-V-Manager öffnen' 10
    $btnReload  = New-Button 'Neu laden'

    $script:chkReadOnly = New-Object System.Windows.Forms.CheckBox
    $script:chkReadOnly.Text = 'Liste schreibschützen (empfohlen - offline Server bleiben in der Liste)'
    $script:chkReadOnly.AutoSize = $true
    $script:chkReadOnly.Location = New-Object System.Drawing.Point(12, 388)
    $script:chkReadOnly.Anchor = 'Bottom, Left'
    if (Test-Path -LiteralPath $script:ConfigPath) {
        $script:chkReadOnly.Checked = (Get-Item -LiteralPath $script:ConfigPath).IsReadOnly
    } else {
        $script:chkReadOnly.Checked = $true
    }
    $form.Controls.Add($script:chkReadOnly)

    $lblInfo = New-Object System.Windows.Forms.Label
    $lblInfo.Location = New-Object System.Drawing.Point(12, 414)
    $lblInfo.Size = New-Object System.Drawing.Size(900, 36)
    $lblInfo.Anchor = 'Bottom, Left, Right'
    $lblInfo.ForeColor = [System.Drawing.Color]::DimGray
    $form.Controls.Add($lblInfo)

    function Update-Info {
        $th = (Get-TrustedHosts) -join ', '
        if (-not $th) { $th = '(leer oder nicht lesbar)' }
        $lblInfo.Text = "Liste: $($script:ConfigPath)`nTrustedHosts dieses Rechners: $th"
    }

    function Reload-List {
        $form.Cursor = [System.Windows.Forms.Cursors]::WaitCursor
        $list.BeginUpdate()
        $list.Items.Clear()
        $script:Resolved = @{}
        foreach ($s in Get-ServerList) {
            $res = Resolve-Server $s
            $script:Resolved[$s] = $res
            $txt = (@($res.Aliases) + @($res.IPv4)) -join ', '
            if (-not $txt) {
                if (Test-IsLocal $s) { $txt = '(dieser Rechner)' } else { $txt = '(nicht auflösbar)' }
            }
            $it = New-Object System.Windows.Forms.ListViewItem($s)
            [void]$it.SubItems.Add($txt)
            [void]$it.SubItems.Add((Get-TrustState $s))
            [void]$it.SubItems.Add('-')
            [void]$list.Items.Add($it)
        }
        $list.EndUpdate()
        Update-Info
        $form.Cursor = [System.Windows.Forms.Cursors]::Default
    }

    function Invoke-Tests($Items) {
        $form.Cursor = [System.Windows.Forms.Cursors]::WaitCursor
        foreach ($it in $Items) {
            $it.SubItems[3].Text = 'teste...'
            [System.Windows.Forms.Application]::DoEvents()
            $r = Test-Server $it.Text
            $it.SubItems[3].Text = $r
            if ($r -like 'OK*') { $it.ForeColor = [System.Drawing.Color]::DarkGreen }
            elseif ($r -like 'offline*') { $it.ForeColor = [System.Drawing.Color]::Gray }
            else { $it.ForeColor = [System.Drawing.Color]::Firebrick }
            [System.Windows.Forms.Application]::DoEvents()
        }
        $form.Cursor = [System.Windows.Forms.Cursors]::Default
    }

    # --- Ereignisse ---

    $btnAdd.Add_Click({
        $name = [Microsoft.VisualBasic.Interaction]::InputBox('Name des Hyper-V-Servers (z. B. HV-SERVER01):', 'Server hinzufügen', '')
        if (-not $name) { return }
        $name = $name.Trim()
        if (-not $name) { return }

        $servers = @(Get-ServerList)
        if ($servers -contains $name) { [void](Show-Msg "$name steht schon in der Liste."); return }

        $addTrust = $false
        if (-not (Test-IsLocal $name)) {
            $inDomain = $false
            try { $inDomain = (Get-CimInstance Win32_ComputerSystem).PartOfDomain } catch { }
            if ($inDomain) {
                $q = Show-Msg ("Ist $name Mitglied der Domäne?`n`n" +
                               "Ja = nur in die Liste aufnehmen.`n" +
                               "Nein = zusätzlich Kurzname, aufgelöste Namen und IP in TrustedHosts eintragen (UAC-Abfrage).") 'YesNoCancel' 'Question'
                if ($q -eq 'Cancel') { return }
                $addTrust = ($q -eq 'No')
            } else {
                $addTrust = $true
            }
        }

        $form.Cursor = [System.Windows.Forms.Cursors]::WaitCursor
        $script:Resolved[$name] = Resolve-Server $name
        $form.Cursor = [System.Windows.Forms.Cursors]::Default

        if (-not (Save-ServerList ($servers + $name))) { return }

        if ($addTrust) {
            if (-not (Update-TrustedHosts -Add (Get-NeededTrustEntries $name))) {
                [void](Show-Msg 'TrustedHosts konnte nicht geändert werden (UAC abgebrochen oder durch Gruppenrichtlinie gesperrt).' 'OK' 'Warning')
            }
        }

        Reload-List
        $it = $list.Items | Where-Object { $_.Text -eq $name } | Select-Object -First 1
        if ($it) { $it.Selected = $true; Invoke-Tests @($it) }
    })

    $btnRemove.Add_Click({
        $sel = @($list.SelectedItems | ForEach-Object { $_.Text })
        if ($sel.Count -eq 0) { [void](Show-Msg 'Bitte zuerst einen oder mehrere Server markieren.'); return }

        $q = Show-Msg ("Aus der Hyper-V-Manager-Liste entfernen?`n`n" + ($sel -join "`n")) 'YesNo' 'Question'
        if ($q -ne 'Yes') { return }

        $rest = @(Get-ServerList | Where-Object { $sel -notcontains $_ })
        if (-not (Save-ServerList $rest)) { return }

        $remote = @($sel | Where-Object { -not (Test-IsLocal $_) })
        if ($remote.Count -gt 0) {
            $q2 = Show-Msg 'Auch die zugehörigen Einträge aus TrustedHosts entfernen?' 'YesNo' 'Question'
            if ($q2 -eq 'Yes') {
                $entries = @($remote | ForEach-Object { Get-NeededTrustEntries $_ })
                if (-not (Update-TrustedHosts -Remove $entries)) {
                    [void](Show-Msg 'TrustedHosts konnte nicht geändert werden.' 'OK' 'Warning')
                }
            }
        }
        Reload-List
    })

    $btnTrust.Add_Click({
        $sel = @($list.SelectedItems | ForEach-Object { $_.Text } | Where-Object { -not (Test-IsLocal $_) })
        if ($sel.Count -eq 0) { [void](Show-Msg 'Bitte zuerst einen oder mehrere (entfernte) Server markieren.'); return }
        $entries = @($sel | ForEach-Object { Get-NeededTrustEntries $_ })
        if (Update-TrustedHosts -Add $entries) {
            Reload-List
        } else {
            [void](Show-Msg 'TrustedHosts konnte nicht geändert werden (UAC abgebrochen oder durch Gruppenrichtlinie gesperrt).' 'OK' 'Warning')
        }
    })

    $btnTest.Add_Click({
        $sel = @($list.SelectedItems)
        if ($sel.Count -eq 0) { [void](Show-Msg 'Bitte zuerst einen oder mehrere Server markieren.'); return }
        Invoke-Tests $sel
    })

    $btnTestAll.Add_Click({ Invoke-Tests @($list.Items) })

    $btnManager.Add_Click({ Start-Process 'virtmgmt.msc' })

    $btnReload.Add_Click({ Reload-List })

    $script:chkReadOnly.Add_CheckedChanged({
        if (Test-Path -LiteralPath $script:ConfigPath) {
            Set-ItemProperty -LiteralPath $script:ConfigPath -Name IsReadOnly -Value $script:chkReadOnly.Checked
        }
    })

    $form.Add_Shown({ Reload-List })

    [void]$form.ShowDialog()
}

#endregion

#region Server einrichten -----------------------------------------------------------

function Show-ServerForm {
    $f = New-Object System.Windows.Forms.Form
    $script:form = $f
    $f.Text = "Server einrichten - $env:COMPUTERNAME"
    $f.Size = New-Object System.Drawing.Size(620, 560)
    $f.MinimumSize = $f.Size
    $f.StartPosition = 'CenterScreen'
    $f.Font = $script:UiFont

    $inDomain = $false
    try { $inDomain = (Get-CimInstance Win32_ComputerSystem).PartOfDomain } catch { }
    $ips = @()
    try {
        $ips = @(Get-NetIPAddress -AddressFamily IPv4 -ErrorAction Stop |
                 Where-Object { $_.IPAddress -notlike '127.*' -and $_.IPAddress -notlike '169.254.*' } |
                 ForEach-Object { $_.IPAddress })
    } catch { }

    $lblHead = New-Object System.Windows.Forms.Label
    $lblHead.Location = New-Object System.Drawing.Point(16, 12)
    $lblHead.Size = New-Object System.Drawing.Size(570, 58)
    $domText = if ($inDomain) { 'JA - Server ist in der Domäne. Die Einrichtung ist normalerweise nicht nötig.' } else { 'nein (Arbeitsgruppe) - Einrichtung erforderlich.' }
    $lblHead.Text = "Server: $env:COMPUTERNAME`nIP: $($ips -join ', ')`nDomäne: $domText"
    $f.Controls.Add($lblHead)

    $chkWinRM = New-Object System.Windows.Forms.CheckBox
    $chkWinRM.Text = 'WinRM (PowerShell-Remoting) aktivieren, inkl. Firewall-Regel'
    $chkWinRM.Location = New-Object System.Drawing.Point(16, 78); $chkWinRM.AutoSize = $true; $chkWinRM.Checked = $true
    $f.Controls.Add($chkWinRM)

    $chkUac = New-Object System.Windows.Forms.CheckBox
    $chkUac.Text = 'Admin-Zugriff übers Netzwerk für lokale Konten erlauben'
    $chkUac.Location = New-Object System.Drawing.Point(16, 102); $chkUac.AutoSize = $true; $chkUac.Checked = $true
    $f.Controls.Add($chkUac)

    $chkUser = New-Object System.Windows.Forms.CheckBox
    $chkUser.Text = 'Gespiegeltes Konto einrichten (gleicher Name + Passwort wie das Domänenkonto)'
    $chkUser.Location = New-Object System.Drawing.Point(16, 126); $chkUser.AutoSize = $true; $chkUser.Checked = $true
    $f.Controls.Add($chkUser)

    $y = 160
    $fields = @{}
    foreach ($def in @(
            @{ Key = 'User'; Label = 'Benutzername (ohne Domäne):'; Pw = $false },
            @{ Key = 'Pw1';  Label = 'Passwort (= Domänen-Passwort):'; Pw = $true },
            @{ Key = 'Pw2';  Label = 'Passwort wiederholen:'; Pw = $true })) {
        $l = New-Object System.Windows.Forms.Label
        $l.Text = $def.Label
        $l.Location = New-Object System.Drawing.Point(34, ($y + 3)); $l.Size = New-Object System.Drawing.Size(200, 20)
        $f.Controls.Add($l)
        $t = New-Object System.Windows.Forms.TextBox
        $t.Location = New-Object System.Drawing.Point(240, $y); $t.Size = New-Object System.Drawing.Size(220, 24)
        $t.UseSystemPasswordChar = $def.Pw
        $f.Controls.Add($t)
        $fields[$def.Key] = $t
        $y += 32
    }
    $chkUser.Add_CheckedChanged({ foreach ($t in $fields.Values) { $t.Enabled = $chkUser.Checked } }.GetNewClosure())

    $btnRun = New-Object System.Windows.Forms.Button
    $btnRun.Text = 'Einrichten'
    $btnRun.Location = New-Object System.Drawing.Point(240, ($y + 4)); $btnRun.Size = New-Object System.Drawing.Size(140, 32)
    $f.Controls.Add($btnRun)
    $f.AcceptButton = $btnRun

    $log = New-Object System.Windows.Forms.TextBox
    $log.Multiline = $true; $log.ReadOnly = $true; $log.ScrollBars = 'Vertical'
    $log.Location = New-Object System.Drawing.Point(16, ($y + 48))
    $log.Size = New-Object System.Drawing.Size(570, (500 - $y - 48))
    $log.Anchor = 'Top, Bottom, Left, Right'
    $log.Font = New-Object System.Drawing.Font('Consolas', 9)
    $f.Controls.Add($log)

    $btnRun.Add_Click({
        $write = { param($t) $log.AppendText("$t`r`n"); [System.Windows.Forms.Application]::DoEvents() }
        $log.Clear()
        $user = $fields['User'].Text.Trim()
        if ($chkUser.Checked) {
            if (-not $user) { [void](Show-Msg 'Bitte einen Benutzernamen eingeben.' 'OK' 'Warning'); return }
            if (-not $fields['Pw1'].Text) { [void](Show-Msg 'Bitte ein Passwort eingeben.' 'OK' 'Warning'); return }
            if ($fields['Pw1'].Text -cne $fields['Pw2'].Text) { [void](Show-Msg 'Die Passwörter stimmen nicht überein.' 'OK' 'Warning'); return }
        }
        $f.Cursor = [System.Windows.Forms.Cursors]::WaitCursor
        $btnRun.Enabled = $false
        $ok = $true
        try {
            if ($chkWinRM.Checked) {
                & $write 'WinRM aktivieren ...'
                Enable-PSRemoting -Force -SkipNetworkProfileCheck -ErrorAction Stop | Out-Null
                & $write '  OK'
            }
            if ($chkUac.Checked) {
                & $write 'Admin-Zugriff übers Netzwerk für lokale Konten erlauben ...'
                New-ItemProperty -Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System' `
                    -Name LocalAccountTokenFilterPolicy -Value 1 -PropertyType DWord -Force -ErrorAction Stop | Out-Null
                & $write '  OK'
            }
            if ($chkUser.Checked) {
                $pw = ConvertTo-SecureString $fields['Pw1'].Text -AsPlainText -Force
                if (Get-LocalUser -Name $user -ErrorAction SilentlyContinue) {
                    & $write "Konto '$user' vorhanden - Passwort wird aktualisiert ..."
                    Set-LocalUser -Name $user -Password $pw -PasswordNeverExpires $true -ErrorAction Stop
                    Enable-LocalUser -Name $user -ErrorAction Stop
                } else {
                    & $write "Konto '$user' wird angelegt ..."
                    New-LocalUser -Name $user -Password $pw -PasswordNeverExpires `
                        -Description 'Gespiegeltes Konto für Hyper-V-Verwaltung' -ErrorAction Stop | Out-Null
                }
                & $write '  OK'
                # Administratoren / Hyper-V-Administratoren (sprachunabhängig über SID)
                foreach ($sid in 'S-1-5-32-544', 'S-1-5-32-578') {
                    $group = Get-LocalGroup -SID $sid -ErrorAction SilentlyContinue
                    if (-not $group) { continue }
                    $isMember = Get-LocalGroupMember -SID $sid -ErrorAction SilentlyContinue | Where-Object { $_.Name -like "*\$user" }
                    if ($isMember) {
                        & $write "  bereits in Gruppe '$($group.Name)'"
                    } else {
                        try {
                            Add-LocalGroupMember -SID $sid -Member $user -ErrorAction Stop
                            & $write "  zur Gruppe '$($group.Name)' hinzugefügt"
                        } catch {
                            if ($_.FullyQualifiedErrorId -notlike 'MemberExists*') { throw }
                        }
                    }
                }
            }
        } catch {
            $ok = $false
            & $write ''
            & $write "FEHLER: $($_.Exception.Message)"
        } finally {
            $fields['Pw1'].Text = ''; $fields['Pw2'].Text = ''
            $btnRun.Enabled = $true
            $f.Cursor = [System.Windows.Forms.Cursors]::Default
        }
        if ($ok) {
            & $write ''
            & $write 'Fertig. Auf dem Verwaltungs-PC jetzt "Client einrichten" öffnen,'
            & $write "den Server $env:COMPUTERNAME hinzufügen (Domäne: Nein) und testen."
            & $write ''
            & $write 'Hinweis: Bei Änderung des Domänen-Passworts hier erneut einrichten.'
        }
    })

    [void]$f.ShowDialog()
}

#endregion

#region Startfenster ----------------------------------------------------------------

function Show-StartForm {
    $f = New-Object System.Windows.Forms.Form
    $script:form = $f
    $f.Text = 'Hyper-V Tool'
    $f.ClientSize = New-Object System.Drawing.Size(520, 250)
    $f.FormBorderStyle = 'FixedDialog'
    $f.MaximizeBox = $false
    $f.StartPosition = 'CenterScreen'
    $f.Font = $script:UiFont

    $lbl = New-Object System.Windows.Forms.Label
    $lbl.Text = "Rechner: $env:COMPUTERNAME   Benutzer: $env:USERNAME`n`nWas möchtest du auf diesem Rechner einrichten?"
    $lbl.Location = New-Object System.Drawing.Point(20, 16)
    $lbl.Size = New-Object System.Drawing.Size(480, 56)
    $f.Controls.Add($lbl)

    $mk = {
        param($x, $title, $desc)
        $b = New-Object System.Windows.Forms.Button
        $b.Location = New-Object System.Drawing.Point($x, 80)
        $b.Size = New-Object System.Drawing.Size(230, 150)
        $b.Text = "$title`n`n$desc"
        $b.Font = $script:UiFont
        $f.Controls.Add($b)
        $b
    }
    $btnClient = & $mk 20  'Client einrichten' "Verwaltungs-PC`nServerliste im Hyper-V-Manager pflegen, TrustedHosts, Verbindung testen"
    $btnServer = & $mk 270 'Server einrichten' "Hyper-V-Server ohne Domäne`nWinRM, Netzwerkzugriff, gespiegeltes Konto`n(Adminrechte)"

    $btnClient.Add_Click({
        if (Start-Self 'Client') { $f.Close() }
    })
    $btnServer.Add_Click({
        if (Start-Self 'Server' -Elevated) { $f.Close() }
        else { [void](Show-Msg 'Für die Server-Einrichtung werden Administratorrechte benötigt (UAC abgebrochen).' 'OK' 'Warning') }
    })

    [void]$f.ShowDialog()
}

#endregion

#region Start -----------------------------------------------------------------------

switch ($Mode) {
    'Start'  { Show-StartForm }
    'Server' {
        if (-not (Test-IsAdmin)) {
            if (-not (Start-Self 'Server' -Elevated)) {
                [void](Show-Msg 'Für die Server-Einrichtung werden Administratorrechte benötigt.' 'OK' 'Warning')
            }
            return
        }
        Show-ServerForm
    }
    'Client' { Show-ClientForm }
}

#endregion
