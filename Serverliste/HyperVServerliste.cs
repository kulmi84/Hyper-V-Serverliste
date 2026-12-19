// Hyper-V Serverliste
// Pflegt die Serverliste des Hyper-V-Managers (BrowserComputerNames in virtmgmt.VMBrowser.config)
//
// Ab 2.10 ohne Schreibschutz: Die vollständige Liste steht als Hauptliste in
// %LOCALAPPDATA%\Hyper-V Serverliste\Server.txt. Der Hyper-V-Manager bekommt nur die Server,
// die gerade erreichbar sind (ausgeschaltete Server lassen ihn sonst beim Start und Schließen warten).
// Server, die im Hyper-V-Manager hinzugefügt wurden, werden in die Hauptliste übernommen.
//   Hyper-V Serverliste.exe /start    Liste abgleichen, Hyper-V-Manager starten
//   Hyper-V Serverliste.exe /repair   Liste abgleichen und im Hintergrund weiter beobachten (Anmeldung)
// Protokoll: %LOCALAPPDATA%\Hyper-V Serverliste\Protokoll.txt

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using System.Xml;

[assembly: AssemblyTitle("Hyper-V Serverliste")]
[assembly: AssemblyProduct("Hyper-V Serverliste")]
[assembly: AssemblyDescription("Serverliste des Hyper-V-Managers pflegen und schreibschützen")]
[assembly: AssemblyVersion("2.14.0.0")]
[assembly: AssemblyFileVersion("2.14.0.0")]

namespace HyperVServerliste
{
    static class Program
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();

        [STAThread]
        static void Main(string[] args)
        {
            string mode = args.Length > 0 ? args[0].Trim().TrimStart('/', '-').ToLowerInvariant() : "";
            try { Lang.Init(); } catch { }

            // Store-Version (MSIX): Die Startaufgabe startet "HyperVServerlisteRepair.exe" ohne Schalter
            if (mode == "")
            {
                try
                {
                    string self = Path.GetFileNameWithoutExtension(Application.ExecutablePath);
                    if (self.EndsWith("Repair", StringComparison.OrdinalIgnoreCase)) mode = "repair";
                }
                catch { }
            }

            if (mode == "repair")
            {
                Repair.Watch();
                return;
            }

            if (mode == "log")
            {
                try
                {
                    if (!File.Exists(Repair.LogPath)) Repair.Log(Lang.T("Protokoll angelegt", "Log created"));
                    Process.Start("notepad.exe", "\"" + Repair.LogPath + "\"");
                }
                catch { }
                return;
            }

            try { if (Environment.OSVersion.Version.Major >= 6) SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (mode == "start")
            {
                Starter.StartManager();
                return;
            }

            Application.Run(new MainForm());
        }
    }

    // Hauptliste, Protokoll und Reparatur der Liste des Hyper-V-Managers
    public static class Repair
    {
        public static string Dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Hyper-V Serverliste");
        public static string MasterPath = Path.Combine(Dir, "Server.txt");
        public static string LogPath = Path.Combine(Dir, "Protokoll.txt");

        public static void Log(string text)
        {
            try
            {
                Directory.CreateDirectory(Dir);
                if (File.Exists(LogPath) && new FileInfo(LogPath).Length > 256 * 1024)
                {
                    string old = LogPath + ".alt";
                    if (File.Exists(old)) File.Delete(old);
                    File.Move(LogPath, old);
                }
                File.AppendAllText(LogPath,
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + text + "\r\n", Encoding.UTF8);
            }
            catch { }
        }

        // null = noch keine Hauptliste vorhanden
        public static List<string> ReadMaster()
        {
            if (!File.Exists(MasterPath)) return null;
            return File.ReadAllLines(MasterPath, Encoding.UTF8)
                .Select(s => s.Trim())
                .Where(s => s.Length > 0 && !s.StartsWith("#"))
                .ToList();
        }

        public static void WriteMaster(IEnumerable<string> servers)
        {
            Directory.CreateDirectory(Dir);
            List<string> lines = new List<string>();
            lines.Add("# Hauptliste für \"Hyper-V Serverliste\": ein Server pro Zeile.");
            lines.Add("# Daraus wird die Serverliste des Hyper-V-Managers bei jedem Start wiederhergestellt.");
            lines.AddRange(servers);
            File.WriteAllLines(MasterPath, lines.ToArray(), Encoding.UTF8);
        }

        static bool Has(List<string> l, string s)
        {
            return l.Any(x => string.Equals(x, s, StringComparison.OrdinalIgnoreCase));
        }

        // Hauptliste zuerst (in ihrer Reihenfolge), danach zusätzliche Einträge
        public static List<string> Merge(List<string> master, List<string> current)
        {
            List<string> result = new List<string>(master);
            foreach (string s in current) if (!Has(result, s)) result.Add(s);
            return result;
        }

        public static List<string> Missing(List<string> master, List<string> current)
        {
            return master.Where(s => !Has(current, s)).ToList();
        }

        // Hyper-V-Manager geöffnet? Dann nicht in seine Datei schreiben (er überschreibt sie beim Schließen).
        public static bool ManagerRunning()
        {
            foreach (Process p in Process.GetProcessesByName("mmc"))
            {
                try
                {
                    string t = p.MainWindowTitle ?? "";
                    if (t.IndexOf("Hyper-V", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                }
                catch { }
            }
            return false;
        }

        // Welche Server sind gerade erreichbar? (parallel, höchstens ca. 1,5 Sekunden)
        public static HashSet<string> Probe(List<string> servers)
        {
            HashSet<string> on = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<Thread> threads = new List<Thread>();
            foreach (string s in servers)
            {
                string name = s;
                if (Hv.IsLocal(name)) { on.Add(name); continue; }
                Thread t = new Thread(delegate () { if (Starter.IsReachable(name, 1500)) lock (on) on.Add(name); });
                t.IsBackground = true;
                t.Start();
                threads.Add(t);
            }
            foreach (Thread t in threads) t.Join(2500);
            lock (on) return new HashSet<string>(on, StringComparer.OrdinalIgnoreCase);
        }

        static readonly object runLock = new object();

        // Abgleich: Server aus dem Hyper-V-Manager übernehmen (adopt), dann dem Manager genau die
        // erreichbaren Server der Hauptliste geben. online = null: selbst prüfen.
        // Rückgabe: die Server, die jetzt im Hyper-V-Manager stehen (null = nicht geschrieben)
        public static List<string> Run(string reason, HashSet<string> online = null, bool adopt = true)
        {
            lock (runLock)
            {
                List<string> current;
                bool unreadable = false;
                try { current = Config.ReadServers(); }
                catch (Exception ex)
                {
                    current = new List<string>();
                    unreadable = true;
                    Log(reason + Lang.T(": Liste des Hyper-V-Managers nicht lesbar (", ": Hyper-V Manager list not readable (") + ex.Message + ")");
                }

                List<string> master = ReadMaster();
                if (master == null)
                {
                    if (current.Count == 0) { Log(reason + Lang.T(": keine Hauptliste und keine Server, nichts zu tun", ": no master list and no servers, nothing to do")); return null; }
                    WriteMaster(current);
                    master = current;
                    Log(reason + Lang.T(": Hauptliste aus der aktuellen Liste angelegt: ", ": master list created from current list: ") + string.Join(", ", master.ToArray()));
                }
                else if (adopt)
                {
                    List<string> added = current.Where(c => !Has(master, c)).ToList();
                    if (added.Count > 0)
                    {
                        master = Merge(master, added);
                        WriteMaster(master);
                        if (online != null)
                        {
                            online = new HashSet<string>(online, StringComparer.OrdinalIgnoreCase);
                            online.UnionWith(Probe(added));
                        }
                        Log(reason + Lang.T(": aus dem Hyper-V-Manager übernommen: ", ": taken over from Hyper-V Manager: ") + string.Join(", ", added.ToArray()));
                    }
                }

                if (online == null) online = Probe(master);
                List<string> desired = master.Where(m => online.Contains(m)).ToList();
                List<string> offline = master.Where(m => !online.Contains(m)).ToList();
                string offText = offline.Count > 0 ? Lang.T("; aus: ", "; off: ") + string.Join(", ", offline.ToArray()) : "";

                bool readOnly = false;
                try { readOnly = Config.IsReadOnly; } catch { }
                bool same = !unreadable && current.Count == desired.Count &&
                            current.Select(x => x.ToLowerInvariant()).SequenceEqual(desired.Select(x => x.ToLowerInvariant()));
                if (same && !readOnly) return desired;

                if (ManagerRunning())
                {
                    Log(reason + Lang.T(": Hyper-V-Manager ist offen, Liste wird später angepasst", ": Hyper-V Manager is open, list will be updated later"));
                    return null;
                }

                if (unreadable && Config.Exists)
                {
                    Config.SetReadOnly(false);
                    File.Copy(Config.FilePath, Config.FilePath + ".defekt", true);
                    File.Delete(Config.FilePath);
                }
                Config.WriteServers(desired, false);
                Log(reason + Lang.T(": Hyper-V-Manager-Liste = ", ": Hyper-V Manager list = ") + (desired.Count == 0 ? Lang.T("(leer)", "(empty)") : string.Join(", ", desired.ToArray())) + offText +
                    (readOnly ? Lang.T("; Schreibschutz entfernt", "; read-only removed") : ""));
                return desired;
            }
        }

        // Bei der Anmeldung: einmal abgleichen und danach im Hintergrund beobachten.
        // Kommt ein Server online oder geht er aus, wird die Liste angepasst, sobald der Manager zu ist.
        public static void Watch()
        {
            bool first;
            using (Mutex m = new Mutex(true, "Local\\HyperVServerliste.Watch", out first))
            {
                if (!first) return;
                string reason = Lang.T("Anmeldung", "Sign-in");
                while (true)
                {
                    try
                    {
                        // Solange der Hyper-V-Manager offen ist, nichts anfassen
                        if (!ManagerRunning())
                        {
                            List<string> master = ReadMaster() ?? Config.ReadServers();
                            Run(reason, Probe(master));
                            reason = Lang.T("Hintergrund", "Background");
                        }
                    }
                    catch (Exception ex) { Log(Lang.T("Fehler: ", "Error: ") + ex.Message); }
                    Thread.Sleep(20000);
                }
            }
        }
    }

    // Das PowerShell-Tool (HyperV-Tool.ps1) steckt als Ressource in der Programmdatei.
    // Beim Start wird es nach %LOCALAPPDATA%\Hyper-V Serverliste entpackt und ausgeführt.
    public static class PsTool
    {
        public static string Start()
        {
            try
            {
                string target = Path.Combine(Repair.Dir, "HyperV-Tool.ps1");
                using (Stream src = Assembly.GetExecutingAssembly().GetManifestResourceStream("HyperV-Tool.ps1"))
                {
                    if (src == null) return Lang.T("Das Tool fehlt in dieser Programmdatei.", "The tool is missing from this program file.");
                    Directory.CreateDirectory(Repair.Dir);
                    using (MemoryStream ms = new MemoryStream())
                    {
                        src.CopyTo(ms);
                        byte[] data = ms.ToArray();
                        if (!File.Exists(target) || !File.ReadAllBytes(target).SequenceEqual(data))
                            File.WriteAllBytes(target, data);
                    }
                }
                ProcessStartInfo psi = new ProcessStartInfo("powershell.exe",
                    "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + target + "\"");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                Process.Start(psi);
                Repair.Log(Lang.T("PowerShell-Tool gestartet", "PowerShell tool started"));
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }
    }

    // Startet den Hyper-V-Manager und protokolliert, ob die Server per WinRM (Port 5985) erreichbar sind.
    public static class Starter
    {
        public const int Port = 5985;

        public static bool IsReachable(string host, int timeoutMs)
        {
            try
            {
                using (TcpClient c = new TcpClient())
                {
                    IAsyncResult r = c.BeginConnect(host, Port, null, null);
                    if (!r.AsyncWaitHandle.WaitOne(timeoutMs)) return false;
                    c.EndConnect(r);
                    return c.Connected;
                }
            }
            catch { return false; }
        }

        public static List<string> Servers()
        {
            List<string> master = null;
            try { master = Repair.ReadMaster(); } catch { }
            if (master != null && master.Count > 0) return master;
            try { return Config.ReadServers(); } catch { return new List<string>(); }
        }

        // Startet den Hyper-V-Manager sofort, ohne zu warten. Danach wird nur noch kurz
        // (parallel, höchstens 1,5 Sekunden) protokolliert, welche Server erreichbar waren.
        public static void StartManager()
        {
            try { Repair.Run("Start"); } catch (Exception ex) { Repair.Log(Lang.T("Fehler: ", "Error: ") + ex.Message); }
            try { Process.Start("virtmgmt.msc"); }
            catch (Exception ex)
            {
                MessageBox.Show(Lang.T("Hyper-V-Manager konnte nicht gestartet werden:\r\n", "Hyper-V Manager could not be started:\r\n") + ex.Message,
                    "Hyper-V Serverliste", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }

    public static class Config
    {
        const string Section = "Microsoft.Virtualization.Client.VMBrowser.BrowserConfigurationOptions";
        const string Setting = "BrowserComputerNames";

        public static string FilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Microsoft", "Windows", "Hyper-V", "Client", "1.0", "virtmgmt.VMBrowser.config");

        public static bool Exists { get { return File.Exists(FilePath); } }

        public static bool IsReadOnly
        {
            get { return Exists && (File.GetAttributes(FilePath) & FileAttributes.ReadOnly) != 0; }
        }

        public static void SetReadOnly(bool value)
        {
            if (!Exists) return;
            FileAttributes a = File.GetAttributes(FilePath);
            a = value ? (a | FileAttributes.ReadOnly) : (a & ~FileAttributes.ReadOnly);
            File.SetAttributes(FilePath, a);
        }

        static XmlDocument Load(out XmlElement valueNode)
        {
            XmlDocument xml = new XmlDocument();
            if (Exists) xml.Load(FilePath);
            else xml.LoadXml("<?xml version=\"1.0\" encoding=\"utf-8\"?><configuration/>");

            XmlElement section = xml.DocumentElement.SelectSingleNode(Section) as XmlElement;
            if (section == null)
            {
                section = xml.CreateElement(Section);
                xml.DocumentElement.AppendChild(section);
            }
            XmlElement setting = section.SelectSingleNode("setting[@name='" + Setting + "']") as XmlElement;
            if (setting == null)
            {
                setting = xml.CreateElement("setting");
                setting.SetAttribute("name", Setting);
                setting.SetAttribute("type", "System.String");
                section.AppendChild(setting);
            }
            valueNode = setting.SelectSingleNode("value") as XmlElement;
            if (valueNode == null)
            {
                valueNode = xml.CreateElement("value");
                setting.AppendChild(valueNode);
            }
            return xml;
        }

        public static List<string> ReadServers()
        {
            XmlElement v;
            Load(out v);
            return v.InnerText.Split(';')
                .Select(s => s.Trim())
                .Where(s => s.Length > 0)
                .ToList();
        }

        public static void WriteServers(IEnumerable<string> servers, bool readOnlyAfter)
        {
            XmlElement v;
            XmlDocument xml = Load(out v);
            v.InnerText = string.Join(";", servers.ToArray());

            string dir = Path.GetDirectoryName(FilePath);
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);

            if (Exists)
            {
                string bak = FilePath + ".serverliste.bak";
                if (!File.Exists(bak)) File.Copy(FilePath, bak);
                SetReadOnly(false);
            }

            XmlWriterSettings ws = new XmlWriterSettings();
            ws.Indent = true;
            ws.Encoding = new UTF8Encoding(false);
            using (XmlWriter w = XmlWriter.Create(FilePath, ws)) { xml.Save(w); }

            SetReadOnly(readOnlyAfter);
        }
    }

    // ======================================================================
    // Design im Stil von Windows 11 (dunkel als Standard, hell umschaltbar)
    // ======================================================================
    // Sprache: Deutsch oder Englisch. "Auto" = Windows-Anzeigesprache (Deutsch bei de-*, sonst Englisch).
    // Einstellung "Sprache" in Einstellungen.txt: Auto | Deutsch | English
    public static class Lang
    {
        public static bool En;
        public static string Setting { get { return Theme.Get("Sprache", "Auto"); } }

        public static void Init()
        {
            string s = Setting;
            if (s.Equals("Deutsch", StringComparison.OrdinalIgnoreCase)) En = false;
            else if (s.Equals("English", StringComparison.OrdinalIgnoreCase)) En = true;
            else En = !System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("de", StringComparison.OrdinalIgnoreCase);
        }

        public static string T(string de, string en) { return En ? en : de; }

        public static System.Globalization.CultureInfo Culture
        {
            get { return System.Globalization.CultureInfo.GetCultureInfo(En ? "en-US" : "de-DE"); }
        }

        // Anzeige der Einstellung in der gerade aktiven Sprache
        public static string Label(string setting)
        {
            if (setting.Equals("Deutsch", StringComparison.OrdinalIgnoreCase)) return "Deutsch";
            if (setting.Equals("English", StringComparison.OrdinalIgnoreCase)) return "English";
            return T("Automatisch", "Automatic");
        }
    }

    public class Theme
    {
        public bool Dark;
        public Color Bg, Card, CardBorder, Text, Muted, Control, ControlHover, ControlPressed, ControlBorder;
        public Color Selected, Hover, Input, InputBorder, Accent, OnAccent, Online, Offline, Pending;
        public Color Menu, MenuBorder, Warning;

        public static Theme Current = Make(true);
        public static float Scale = 1f;
        public static Font UiFont, TitleFont, SmallFont, IconFont;
        public static Font ListFont, ListBold, MetaFont, HeadFont;   // kompakte Liste im Hauptfenster

        static Color C(int r, int g, int b) { return Color.FromArgb(r, g, b); }

        public static Color Blend(Color a, Color b, double amountA)
        {
            return Color.FromArgb(
                (int)(a.R * amountA + b.R * (1 - amountA)),
                (int)(a.G * amountA + b.G * (1 - amountA)),
                (int)(a.B * amountA + b.B * (1 - amountA)));
        }

        // Akzentfarben aus Windows (Einstellungen > Personalisierung > Farben)
        static Color[] AccentPalette()
        {
            try
            {
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent"))
                {
                    byte[] b = k == null ? null : k.GetValue("AccentPalette") as byte[];
                    if (b == null || b.Length < 32) return null;
                    Color[] p = new Color[8];
                    for (int i = 0; i < 8; i++) p[i] = Color.FromArgb(b[i * 4], b[i * 4 + 1], b[i * 4 + 2]);
                    return p;
                }
            }
            catch { return null; }
        }

        public static Theme Make(bool dark)
        {
            Theme t = new Theme();
            t.Dark = dark;
            Color[] pal = AccentPalette();
            if (dark)
            {
                t.Bg = C(0x20, 0x20, 0x20); t.Card = C(0x2B, 0x2B, 0x2B); t.CardBorder = C(0x3A, 0x3A, 0x3A);
                t.Text = Color.White; t.Muted = C(0xA8, 0xA8, 0xA8);
                t.Control = C(0x2D, 0x2D, 0x2D); t.ControlHover = C(0x34, 0x34, 0x34); t.ControlPressed = C(0x28, 0x28, 0x28);
                t.ControlBorder = C(0x46, 0x46, 0x46);
                t.Selected = C(0x39, 0x39, 0x39); t.Hover = C(0x32, 0x32, 0x32);
                t.Input = C(0x2D, 0x2D, 0x2D); t.InputBorder = C(0x46, 0x46, 0x46);
                t.Accent = pal != null ? pal[1] : C(0x60, 0xCD, 0xFF); t.OnAccent = Color.Black;
                t.Online = C(0x6C, 0xCB, 0x5F); t.Offline = C(0xFF, 0x99, 0xA4); t.Pending = C(0x88, 0x88, 0x88);
                t.Menu = C(0x2C, 0x2C, 0x2C); t.MenuBorder = C(0x4A, 0x4A, 0x4A); t.Warning = C(0xFC, 0xE1, 0x00);
            }
            else
            {
                t.Bg = C(0xF3, 0xF3, 0xF3); t.Card = C(0xFB, 0xFB, 0xFB); t.CardBorder = C(0xE5, 0xE5, 0xE5);
                t.Text = C(0x1B, 0x1B, 0x1B); t.Muted = C(0x5F, 0x5F, 0x5F);
                t.Control = C(0xFF, 0xFF, 0xFF); t.ControlHover = C(0xF7, 0xF7, 0xF7); t.ControlPressed = C(0xF0, 0xF0, 0xF0);
                t.ControlBorder = C(0xE0, 0xE0, 0xE0);
                t.Selected = C(0xEA, 0xEA, 0xEA); t.Hover = C(0xF0, 0xF0, 0xF0);
                t.Input = C(0xFF, 0xFF, 0xFF); t.InputBorder = C(0xE0, 0xE0, 0xE0);
                t.Accent = pal != null ? pal[4] : C(0x00, 0x5F, 0xB8); t.OnAccent = Color.White;
                t.Online = C(0x0F, 0x7B, 0x0F); t.Offline = C(0xC4, 0x2B, 0x1C); t.Pending = C(0x8A, 0x8A, 0x8A);
                t.Menu = C(0xF9, 0xF9, 0xF9); t.MenuBorder = C(0xE0, 0xE0, 0xE0); t.Warning = C(0x9D, 0x5D, 0x00);
            }
            return t;
        }

        static bool HasFont(string name)
        {
            try { using (Font f = new Font(name, 10f)) return string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }

        public static void InitFonts()
        {
            string ui = HasFont("Segoe UI Variable Text") ? "Segoe UI Variable Text" : "Segoe UI";
            string title = HasFont("Segoe UI Variable Display Semib") ? "Segoe UI Variable Display Semib"
                         : (HasFont("Segoe UI Semibold") ? "Segoe UI Semibold" : ui);
            UiFont = new Font(ui, 9.75f);
            SmallFont = new Font(ui, 8.75f);
            TitleFont = new Font(title, 15f, title == ui ? FontStyle.Bold : FontStyle.Regular);
            HeadFont = new Font(title, 12f, title == ui ? FontStyle.Bold : FontStyle.Regular);
            ListFont = new Font(ui, 8.75f);                    // VM-Namen
            ListBold = new Font(ui, 9.25f, FontStyle.Bold);    // Server
            MetaFont = new Font(ui, 8.25f);                    // Status, Werte, Hinweise
            if (HasFont("Segoe Fluent Icons")) IconFont = new Font("Segoe Fluent Icons", 10.5f);
            else if (HasFont("Segoe MDL2 Assets")) IconFont = new Font("Segoe MDL2 Assets", 10.5f);
            else IconFont = null;   // ohne Symbolschrift: nur Text
        }

        // Einstellung "Design" pro Benutzer
        static string SettingsPath { get { return Path.Combine(Repair.Dir, "Einstellungen.txt"); } }

        // Einstellungen als Zeilen "Name=Wert" (Design, Ansicht)
        static Dictionary<string, string> LoadSettings()
        {
            Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (File.Exists(SettingsPath))
                    foreach (string l in File.ReadAllLines(SettingsPath, Encoding.UTF8))
                    {
                        int i = l.IndexOf('=');
                        if (i > 0) d[l.Substring(0, i).Trim()] = l.Substring(i + 1).Trim();
                    }
            }
            catch { }
            return d;
        }

        public static string Get(string key, string def)
        {
            string v;
            return LoadSettings().TryGetValue(key, out v) && v.Length > 0 ? v : def;
        }

        public static void Set(string key, string value)
        {
            try
            {
                Dictionary<string, string> d = LoadSettings();
                d[key] = value;
                Directory.CreateDirectory(Repair.Dir);
                File.WriteAllLines(SettingsPath, d.Select(kv => kv.Key + "=" + kv.Value).ToArray(), Encoding.UTF8);
            }
            catch { }
        }

        public static bool LoadDark() { return !Get("Design", "Dunkel").Equals("Hell", StringComparison.OrdinalIgnoreCase); }
        public static void SaveDark(bool dark) { Set("Design", dark ? "Dunkel" : "Hell"); }
        public static bool LoadWide() { return Get("Ansicht", "Schmal").Equals("Breit", StringComparison.OrdinalIgnoreCase); }
        public static void SaveWide(bool wide) { Set("Ansicht", wide ? "Breit" : "Schmal"); }

        public static GraphicsPath Round(RectangleF r, float radius)
        {
            GraphicsPath p = new GraphicsPath();
            float d = radius * 2;
            if (d > r.Height) d = r.Height;
            if (d > r.Width) d = r.Width;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static int S(float px) { return (int)Math.Round(px * Scale); }
    }

    // Button im Stil von Windows 11: Standard, Akzent (farbig) oder Subtil (ohne Rahmen)
    public class FluentButton : Control, IButtonControl
    {
        public enum Kinds { Standard, Accent, Subtle }
        public Kinds Kind = Kinds.Standard;
        public string Glyph;
        public bool Small;          // kompakt: niedriger, kleinere Schrift
        bool hover, pressed;

        public DialogResult DialogResult { get; set; }

        public FluentButton(string text, string glyph, Kinds kind)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                     ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.StandardClick, true);
            Text = text;
            Glyph = glyph;
            Kind = kind;
            Cursor = Cursors.Hand;
            TabStop = true;
            Height = 32;
        }

        public void NotifyDefault(bool value) { }
        public void PerformClick() { if (Enabled) OnClick(EventArgs.Empty); }

        protected override bool IsInputKey(Keys k) { return k == Keys.Enter || k == Keys.Space || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { PerformClick(); e.Handled = true; }
            base.OnKeyDown(e);
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) { pressed = true; Invalidate(); }
            base.OnMouseDown(e);
        }
        protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        Font TextFont { get { return (Small ? Theme.SmallFont : Theme.UiFont) ?? Font; } }

        public override Size GetPreferredSize(Size proposedSize)
        {
            int tw = TextRenderer.MeasureText(Text ?? "", TextFont, Size.Empty, TextFormatFlags.NoPadding).Width;
            int gw = (Glyph != null && Theme.IconFont != null) ? Theme.S(16) + (string.IsNullOrEmpty(Text) ? 0 : Theme.S(8)) : 0;
            if (Small && string.IsNullOrEmpty(Text) && gw > 0) return new Size(Theme.S(30), Theme.S(28));
            return new Size(tw + gw + Theme.S(Small ? 16 : 24), Theme.S(Small ? 26 : 32));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme t = Theme.Current;
            Graphics g = e.Graphics;
            Color parentBg = Parent != null ? Parent.BackColor : t.Bg;
            g.Clear(parentBg);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Color fill, border, fore = t.Text;
            if (Kind == Kinds.Accent)
            {
                fill = pressed ? Theme.Blend(t.Accent, t.Bg, 0.8) : hover ? Theme.Blend(t.Accent, t.Bg, 0.9) : t.Accent;
                border = fill;
                fore = t.OnAccent;
            }
            else if (Kind == Kinds.Subtle)
            {
                fill = pressed ? t.ControlPressed : hover ? t.ControlHover : parentBg;
                border = fill;
            }
            else
            {
                fill = pressed ? t.ControlPressed : hover ? t.ControlHover : t.Control;
                border = t.ControlBorder;
            }
            if (!Enabled) fore = t.Muted;

            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (GraphicsPath p = Theme.Round(r, Theme.S(4)))
            {
                using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, p);
                if (border != fill) using (Pen pen = new Pen(border)) g.DrawPath(pen, p);
            }
            if (Focused && ShowFocusCues)
                using (GraphicsPath p = Theme.Round(new RectangleF(1.5f, 1.5f, Width - 3.5f, Height - 3.5f), Theme.S(4)))
                using (Pen pen = new Pen(t.Text, 1.5f)) g.DrawPath(pen, p);

            g.SmoothingMode = SmoothingMode.None;
            bool glyph = Glyph != null && Theme.IconFont != null;
            int gw = glyph ? Theme.S(16) : 0;
            int gap = glyph && !string.IsNullOrEmpty(Text) ? Theme.S(8) : 0;
            int tw = TextRenderer.MeasureText(g, Text ?? "", TextFont, Size.Empty, TextFormatFlags.NoPadding).Width;
            int x = (Width - (gw + gap + tw)) / 2;
            if (glyph)
                TextRenderer.DrawText(g, Glyph, Theme.IconFont, new Rectangle(x, 0, gw, Height), fore, fill,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            if (!string.IsNullOrEmpty(Text))
                TextRenderer.DrawText(g, Text, TextFont, new Rectangle(x + gw + gap, 0, tw + 2, Height), fore, fill,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }

    // Eingabefeld mit abgerundetem Rahmen und Akzentlinie unten, wenn aktiv
    public class FluentInput : Control
    {
        public TextBox Box = new TextBox();
        bool active;

        public FluentInput()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                     ControlStyles.ResizeRedraw, true);
            Box.BorderStyle = BorderStyle.None;
            Controls.Add(Box);
            Box.GotFocus += delegate { active = true; Invalidate(); };
            Box.LostFocus += delegate { active = false; Invalidate(); };
            Height = 32;
            Cursor = Cursors.IBeam;
        }

        protected override void OnClick(EventArgs e) { Box.Focus(); base.OnClick(e); }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int h = Box.PreferredHeight;
            Box.SetBounds(Theme.S(10), (Height - h) / 2, Math.Max(10, Width - Theme.S(20)), h);
        }

        public void ApplyTheme()
        {
            Box.BackColor = Theme.Current.Input;
            Box.ForeColor = Theme.Current.Text;
            if (Theme.UiFont != null) Box.Font = Theme.UiFont;
            PerformLayout();
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme t = Theme.Current;
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : t.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (GraphicsPath p = Theme.Round(r, Theme.S(4)))
            {
                using (SolidBrush b = new SolidBrush(t.Input)) g.FillPath(b, p);
                using (Pen pen = new Pen(t.InputBorder)) g.DrawPath(pen, p);
                if (active)
                {
                    g.SetClip(p);
                    using (SolidBrush a = new SolidBrush(t.Accent))
                        g.FillRectangle(a, 0, Height - Theme.S(2) - 1, Width, Theme.S(2) + 1);
                    g.ResetClip();
                }
            }
        }
    }

    // Abgerundete Karte (Hintergrund der Liste)
    public class FluentCard : Panel
    {
        public FluentCard()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                     ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme t = Theme.Current;
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : t.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath p = Theme.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Theme.S(8)))
            {
                using (SolidBrush b = new SolidBrush(t.Card)) g.FillPath(b, p);
                using (Pen pen = new Pen(t.CardBorder)) g.DrawPath(pen, p);
            }
        }
    }

    // ======================================================================
    // Virtuelle Maschinen: Abfrage und Aktionen über CIM (WinRM), per PowerShell
    // ======================================================================
    public class VmInfo
    {
        public string Id, Name;
        public int State;
        public int Cpu = -1;          // Prozent
        public long MemoryMb = -1;    // zugewiesener Arbeitsspeicher
        public long UptimeMs = -1;
        public DateTime SampledAt = DateTime.Now;   // Zeitpunkt der Abfrage (Betriebszeit zählt ab hier weiter)

        public string CpuText { get { return Running && Cpu >= 0 ? Cpu + " %" : ""; } }
        public string MemoryText
        {
            get
            {
                if (!Running || MemoryMb <= 0) return "";
                if (MemoryMb < 1024) return MemoryMb + " MB";
                return (MemoryMb / 1024.0).ToString("0.0", Lang.Culture) + " GB";
            }
        }
        public string UptimeText
        {
            get
            {
                if (!Running || UptimeMs <= 0) return "";
                TimeSpan t = TimeSpan.FromMilliseconds(UptimeMs) + (DateTime.Now - SampledAt);
                string hms = t.Hours.ToString("00") + ":" + t.Minutes.ToString("00") + ":" + t.Seconds.ToString("00");
                return t.Days > 0 ? t.Days + "." + hms : hms;
            }
        }

        public bool Running { get { return State == 2; } }
        public bool CanStart { get { return State == 3 || State == 6 || State == 9 || State == 32768 || State == 32769; } }

        public string StateText
        {
            get
            {
                switch (State)
                {
                    case 2: return Lang.T("Läuft", "Running");
                    case 3: return Lang.T("Aus", "Off");
                    case 6: case 32769: return Lang.T("Gespeichert", "Saved");
                    case 9: case 32768: return Lang.T("Angehalten", "Paused");
                    case 4: case 32774: return Lang.T("Wird beendet", "Stopping");
                    case 10: return Lang.T("Startet neu", "Restarting");
                    case 32770: return Lang.T("Startet", "Starting");
                    case 32773: return Lang.T("Speichert", "Saving");
                    case 32776: return Lang.T("Hält an", "Pausing");
                    case 32777: return Lang.T("Wird fortgesetzt", "Resuming");
                    default: return Lang.T("Status ", "State ") + State;
                }
            }
        }
    }

    // Läuft im Hintergrund und meldet die VMs eines Servers regelmäßig
    public class VmMonitor
    {
        public readonly string Server;
        Process proc;
        List<VmInfo> pending;
        string lastError;
        volatile bool stopping;
        public Action<string, List<VmInfo>> OnData;
        public Action<string, string> OnError;

        public VmMonitor(string server) { Server = server; }

        public bool Running { get { try { return proc != null && !proc.HasExited; } catch { return false; } } }

        public void Start(int intervalMs)
        {
            ProcessStartInfo psi = new ProcessStartInfo("powershell.exe",
                "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " +
                Convert.ToBase64String(Encoding.Unicode.GetBytes(Hv.MonitorScript(Server, intervalMs))));
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.WindowStyle = ProcessWindowStyle.Hidden;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.StandardOutputEncoding = Encoding.UTF8;
            psi.StandardErrorEncoding = Encoding.UTF8;
            proc = new Process();
            proc.StartInfo = psi;
            proc.EnableRaisingEvents = true;
            proc.OutputDataReceived += (s, e) => Line(e.Data);
            proc.ErrorDataReceived += (s, e) => { if (!string.IsNullOrEmpty(e.Data) && lastError == null) lastError = e.Data.Trim(); };
            proc.Exited += delegate
            {
                if (!stopping && OnError != null) OnError(Server, lastError ?? Lang.T("Abfrage beendet", "Query stopped"));
            };
            proc.Start();
            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();
        }

        void Line(string l)
        {
            if (l == null) return;
            if (l == "###BEGIN") { pending = new List<VmInfo>(); return; }
            if (l == "###END")
            {
                List<VmInfo> done = pending;
                pending = null;
                if (done != null && OnData != null) OnData(Server, done);
                return;
            }
            if (l.StartsWith("###ERROR ")) { lastError = l.Substring(9).Trim(); return; }
            if (pending != null) { VmInfo v = Hv.ParseVm(l); if (v != null) pending.Add(v); }
        }

        public void Stop()
        {
            stopping = true;
            try { if (proc != null && !proc.HasExited) proc.Kill(); } catch { }
            try { if (proc != null) proc.Dispose(); } catch { }
            proc = null;
        }
    }

    public static class Hv
    {
        static readonly System.Text.RegularExpressions.Regex SafeName =
            new System.Text.RegularExpressions.Regex(@"^[A-Za-z0-9._-]+$");
        static readonly System.Text.RegularExpressions.Regex SafeId =
            new System.Text.RegularExpressions.Regex(@"^[0-9A-Fa-f-]{36}$");

        public static bool IsLocal(string server)
        {
            string s = server.Trim();
            if (s == "." || s.Equals("localhost", StringComparison.OrdinalIgnoreCase) || s == "127.0.0.1") return true;
            string first = s.Split('.')[0];
            return first.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase);
        }

        static string Target(string server)
        {
            if (IsLocal(server)) return "";
            if (!SafeName.IsMatch(server)) throw new ArgumentException(Lang.T("Ungültiger Servername: ", "Invalid server name: ") + server);
            return " -ComputerName '" + server + "'";
        }

        // Führt ein PowerShell-Skript unsichtbar aus und liefert die Ausgabe (null bei Fehler)
        static string Run(string script, int timeoutMs, out string error)
        {
            string full = "$ProgressPreference='SilentlyContinue';$ErrorActionPreference='Stop';" +
                          "[Console]::OutputEncoding=[Text.Encoding]::UTF8;" +
                          "try{" + script + "}catch{[Console]::Error.WriteLine($_.Exception.Message);exit 1}";
            ProcessStartInfo psi = new ProcessStartInfo("powershell.exe",
                "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " +
                Convert.ToBase64String(Encoding.Unicode.GetBytes(full)));
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.WindowStyle = ProcessWindowStyle.Hidden;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.StandardOutputEncoding = Encoding.UTF8;
            psi.StandardErrorEncoding = Encoding.UTF8;
            try
            {
                using (Process p = Process.Start(psi))
                {
                    System.Threading.Tasks.Task<string> o = p.StandardOutput.ReadToEndAsync();
                    System.Threading.Tasks.Task<string> e = p.StandardError.ReadToEndAsync();
                    if (!p.WaitForExit(timeoutMs))
                    {
                        try { p.Kill(); } catch { }
                        error = Lang.T("Zeitüberschreitung", "Timeout");
                        return null;
                    }
                    p.WaitForExit();
                    if (p.ExitCode != 0)
                    {
                        string msg = (e.Result ?? "").Trim();
                        int nl = msg.IndexOfAny(new[] { '\r', '\n' });
                        error = msg.Length == 0 ? Lang.T("Fehler ", "Error ") + p.ExitCode : (nl > 0 ? msg.Substring(0, nl) : msg);
                        return null;
                    }
                    error = null;
                    return o.Result;
                }
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return null;
            }
        }

        // Liefert alle VMs mit Status, CPU-Auslastung, Arbeitsspeicher und Betriebszeit
        // (Msvm_VirtualSystemManagementService.GetSummaryInformation, wie der Hyper-V-Manager).
        // Klappt das nicht, nur Name und Status über Msvm_ComputerSystem.
        public static List<VmInfo> GetVms(string server, out string error)
        {
            string t = Target(server);
            string script =
                "$ok=$false;" +
                "try{" +
                " $svc=Get-CimInstance" + t + " -Namespace root/virtualization/v2 -ClassName Msvm_VirtualSystemManagementService -OperationTimeoutSec 15;" +
                " $r=Invoke-CimMethod -InputObject $svc -MethodName GetSummaryInformation -Arguments @{RequestedInformation=[uint32[]]@(0,1,100,101,103,105)} -OperationTimeoutSec 15;" +
                " if($r.ReturnValue -eq 0 -and $r.SummaryInformation){" +
                "  $r.SummaryInformation | Where-Object { $_.Name -match '^[0-9A-Fa-f-]{36}$' } | Sort-Object ElementName | ForEach-Object {" +
                "   [Console]::Out.WriteLine($_.Name+'|'+$_.EnabledState+'|'+$_.ProcessorLoad+'|'+$_.MemoryUsage+'|'+$_.UpTime+'|'+$_.ElementName) };" +
                "  $ok=$true }" +
                "}catch{}" +
                "if(-not $ok){" +
                " Get-CimInstance" + t + " -Namespace root/virtualization/v2 -ClassName Msvm_ComputerSystem -OperationTimeoutSec 15 |" +
                " Where-Object { $_.Name -match '^[0-9A-Fa-f-]{36}$' } | Sort-Object ElementName | ForEach-Object {" +
                "  [Console]::Out.WriteLine($_.Name+'|'+$_.EnabledState+'||||'+$_.ElementName) } }";
            string output = Run(script, 25000, out error);
            if (output == null) return null;
            List<VmInfo> vms = new List<VmInfo>();
            foreach (string line in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                VmInfo v = ParseVm(line);
                if (v != null) vms.Add(v);
            }
            return vms;
        }

        // Zeile "ID|Status|CPU|RAM-MB|Betriebszeit-ms|Name"
        public static VmInfo ParseVm(string line)
        {
            string[] parts = line.Split(new[] { '|' }, 6);
            if (parts.Length < 6) return null;
            VmInfo v = new VmInfo();
            v.Id = parts[0].Trim();
            int st, cpu;
            long mem, up;
            int.TryParse(parts[1].Trim(), out st);
            v.State = st;
            if (int.TryParse(parts[2].Trim(), out cpu)) v.Cpu = cpu;
            if (long.TryParse(parts[3].Trim(), out mem)) v.MemoryMb = mem;
            if (long.TryParse(parts[4].Trim(), out up)) v.UptimeMs = up;
            v.Name = parts[5];
            v.SampledAt = DateTime.Now;
            return v;
        }

        // Dauerhafte Abfrage eines Servers: ein unsichtbarer PowerShell-Prozess liefert alle n Sekunden die VMs.
        // Er beendet sich selbst, wenn dieses Programm nicht mehr läuft.
        public static string MonitorScript(string server, int intervalMs)
        {
            bool local = IsLocal(server);
            if (!local && !SafeName.IsMatch(server)) throw new ArgumentException(Lang.T("Ungültiger Servername: ", "Invalid server name: ") + server);
            string name = local ? "localhost" : server;
            string proto = local ? "Dcom" : "Wsman";
            string line = "$_.Name+'|'+$_.EnabledState+'|'+$_.ProcessorLoad+'|'+$_.MemoryUsage+'|'+$_.UpTime+'|'+$_.ElementName";
            string line0 = "$_.Name+'|'+$_.EnabledState+'||||'+$_.ElementName";
            return
                "$ProgressPreference='SilentlyContinue';$ErrorActionPreference='Stop';[Console]::OutputEncoding=[Text.Encoding]::UTF8;" +
                "$parent=" + Process.GetCurrentProcess().Id + ";" +
                "try{$s=New-CimSession -ComputerName '" + name + "' -SessionOption (New-CimSessionOption -Protocol " + proto + ") -OperationTimeoutSec 15}" +
                "catch{[Console]::Out.WriteLine('###ERROR '+$_.Exception.Message);[Console]::Out.Flush();exit 1};" +
                "$svc=$null;" +
                "while($true){" +
                " $sw=[Diagnostics.Stopwatch]::StartNew();" +
                " if(-not (Get-Process -Id $parent -ErrorAction SilentlyContinue)){exit 0};" +
                " try{" +
                "  $lines=@();$ok=$false;" +
                "  try{" +
                "   if(-not $svc){$svc=Get-CimInstance -CimSession $s -Namespace root/virtualization/v2 -ClassName Msvm_VirtualSystemManagementService};" +
                "   $r=Invoke-CimMethod -InputObject $svc -MethodName GetSummaryInformation -Arguments @{RequestedInformation=[uint32[]]@(0,1,100,101,103,105)} -OperationTimeoutSec 15;" +
                "   if($r.ReturnValue -eq 0 -and $r.SummaryInformation){$lines=@($r.SummaryInformation | Where-Object {$_.Name -match '^[0-9A-Fa-f-]{36}$'} | Sort-Object ElementName | ForEach-Object {" + line + "});$ok=$true}" +
                "  }catch{$svc=$null};" +
                "  if(-not $ok){$lines=@(Get-CimInstance -CimSession $s -Namespace root/virtualization/v2 -ClassName Msvm_ComputerSystem -OperationTimeoutSec 15 | Where-Object {$_.Name -match '^[0-9A-Fa-f-]{36}$'} | Sort-Object ElementName | ForEach-Object {" + line0 + "})};" +
                "  [Console]::Out.WriteLine('###BEGIN');foreach($l in $lines){[Console]::Out.WriteLine($l)};[Console]::Out.WriteLine('###END');[Console]::Out.Flush()" +
                " }catch{[Console]::Out.WriteLine('###ERROR '+$_.Exception.Message);[Console]::Out.Flush();exit 1};" +
                " $rest=" + intervalMs + "-$sw.ElapsedMilliseconds; if($rest -gt 20){Start-Sleep -Milliseconds $rest}" +   // fester Takt
                "}";
        }

        static string CheckResult(string output, string error)
        {
            if (output == null) return error ?? Lang.T("Unbekannter Fehler", "Unknown error");
            string rv = output.Trim();
            if (rv == "0" || rv == "4096" || rv.Length == 0) return null;   // 4096 = Auftrag gestartet
            return Lang.T("Hyper-V meldet Fehlercode ", "Hyper-V reported error code ") + rv;
        }

        // null = OK, sonst Fehlermeldung
        public static string Start(string server, string id)
        {
            if (!SafeId.IsMatch(id)) return Lang.T("Ungültige VM-Kennung", "Invalid VM ID");
            string script =
                "$vm=Get-CimInstance" + Target(server) + " -Namespace root/virtualization/v2 -ClassName Msvm_ComputerSystem -Filter \"Name='" + id + "'\";" +
                "$r=Invoke-CimMethod -InputObject $vm -MethodName RequestStateChange -Arguments @{RequestedState=[uint16]2};" +
                "[Console]::Out.WriteLine($r.ReturnValue)";
            string error;
            return CheckResult(Run(script, 60000, out error), error);
        }

        public static string Shutdown(string server, string id, bool reboot)
        {
            if (!SafeId.IsMatch(id)) return Lang.T("Ungültige VM-Kennung", "Invalid VM ID");
            string script =
                "$sc=Get-CimInstance" + Target(server) + " -Namespace root/virtualization/v2 -ClassName Msvm_ShutdownComponent -Filter \"SystemName='" + id + "'\";" +
                "if(-not $sc){throw '" + Lang.T("Der Dienst zum Herunterfahren läuft in der VM nicht (Integrationsdienste). Bitte im Hyper-V-Manager erledigen.", "The shutdown service is not running in the VM (integration services). Please use Hyper-V Manager.") + "'};" +
                "$r=Invoke-CimMethod -InputObject $sc -MethodName " + (reboot ? "InitiateReboot" : "InitiateShutdown") +
                " -Arguments @{Force=$true;Reason='Hyper-V Serverliste'};" +
                "[Console]::Out.WriteLine($r.ReturnValue)";
            string error;
            return CheckResult(Run(script, 60000, out error), error);
        }

        // Ganzen Server herunterfahren oder neu starten (über WinRM, null = OK)
        public static string PowerServer(string server, bool reboot)
        {
            if (IsLocal(server)) return Lang.T("Das ist dieser PC.", "This is this PC.");
            if (!System.Text.RegularExpressions.Regex.IsMatch(server, @"^[A-Za-z0-9._-]+$")) return Lang.T("Ungültiger Servername", "Invalid server name");
            string flags = reboot ? "6" : "12";   // 6 = Neustart erzwungen, 12 = Ausschalten erzwungen
            string script =
                "$ok=$false;" +
                "try{$r=Invoke-CimMethod -ComputerName '" + server + "' -ClassName Win32_OperatingSystem -MethodName Win32ShutdownTracker " +
                "-Arguments @{Timeout=[uint32]0;Comment='Hyper-V Serverliste (' + $env:COMPUTERNAME + ')';ReasonCode=[uint32]0;Flags=[int32]" + flags + "} -OperationTimeoutSec 30;" +
                "if($r.ReturnValue -eq 0){$ok=$true}}catch{};" +
                "if(-not $ok){Invoke-Command -ComputerName '" + server + "' -ScriptBlock {" +
                (reboot ? "Restart-Computer -Force" : "Stop-Computer -Force") + "}};" +
                "[Console]::Out.WriteLine('0')";
            string error;
            return CheckResult(Run(script, 90000, out error), error);
        }

        // Feste MAC-Adressen aller echten Netzwerkkarten des Servers (für Wake-on-LAN)
        public static List<string> GetMacs(string server)
        {
            string script =
                "Get-CimInstance" + Target(server) + " -Namespace root/StandardCimv2 -ClassName MSFT_NetAdapter -OperationTimeoutSec 15 |" +
                " Where-Object { $_.HardwareInterface -and $_.PermanentAddress } |" +
                " ForEach-Object { [Console]::Out.WriteLine($_.PermanentAddress) }";
            string error;
            string output = Run(script, 25000, out error);
            if (output == null) return null;
            return Wol.Split(output);
        }

        public static string Connect(string server, string id)
        {
            try
            {
                string exe = Path.Combine(Environment.SystemDirectory, "vmconnect.exe");
                if (!File.Exists(exe)) return Lang.T("vmconnect.exe wurde nicht gefunden (Hyper-V-Verwaltungstools installiert?).", "vmconnect.exe was not found (are the Hyper-V management tools installed?).");
                Process.Start(exe, "\"" + (IsLocal(server) ? "localhost" : server) + "\" -G " + id);
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }
    }

    // ======================================================================
    // Gemeinsame Hilfen für beide Fenster
    // ======================================================================
    static class Ui
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        static extern int SetWindowTheme(IntPtr hwnd, string appName, string idList);

        static int ColorRef(Color c) { return c.R | (c.G << 8) | (c.B << 16); }

        public static void Caption(Form f)
        {
            if (!f.IsHandleCreated) return;
            try
            {
                Theme t = Theme.Current;
                int dark = t.Dark ? 1 : 0;
                if (DwmSetWindowAttribute(f.Handle, 20, ref dark, 4) != 0) DwmSetWindowAttribute(f.Handle, 19, ref dark, 4);
                int caption = ColorRef(t.Bg);
                DwmSetWindowAttribute(f.Handle, 35, ref caption, 4);
                int text = ColorRef(t.Text);
                DwmSetWindowAttribute(f.Handle, 36, ref text, 4);
            }
            catch { }
        }

        // Windows 11: abgerundete Ecken für Menüs (DWMWA_WINDOW_CORNER_PREFERENCE = 33, ROUND = 2)
        public static void RoundCorners(Control c)
        {
            try { if (c.IsHandleCreated) { int v = 2; DwmSetWindowAttribute(c.Handle, 33, ref v, 4); } } catch { }
        }

        public static ContextMenuStrip Menu()
        {
            ContextMenuStrip m = new ContextMenuStrip();
            m.Renderer = new FluentMenuRenderer();
            m.Font = Theme.UiFont;
            m.ShowImageMargin = Theme.IconFont != null;
            m.Padding = new Padding(Theme.S(2), Theme.S(4), Theme.S(2), Theme.S(4));
            m.Opening += delegate { RoundCorners(m); };
            m.Opened += delegate { RoundCorners(m); };
            m.Closed += delegate { m.BeginInvoke((MethodInvoker)delegate { m.Dispose(); }); };
            return m;
        }

        // Überschrift oder Hinweis im Menü (klein, grau, nicht anklickbar)
        public static ToolStripMenuItem MenuNote(string text, bool header)
        {
            ToolStripMenuItem i = new ToolStripMenuItem(text);
            i.Enabled = false;
            i.Font = Theme.MetaFont;
            i.Padding = header ? new Padding(0, Theme.S(2), Theme.S(12), Theme.S(4)) : new Padding(0, 0, Theme.S(12), Theme.S(4));
            return i;
        }

        // Kleines Hinweisfenster im Design (dunkel/hell), mehrzeilig
        public static ToolTip MakeTip()
        {
            ToolTip tip = new ToolTip();
            tip.OwnerDraw = true;
            tip.UseAnimation = false;
            tip.UseFading = false;
            tip.Popup += delegate (object s, PopupEventArgs e)
            {
                Size sz = TextRenderer.MeasureText(tip.GetToolTip(e.AssociatedControl) ?? "", Theme.MetaFont);
                e.ToolTipSize = new Size(sz.Width + Theme.S(20), sz.Height + Theme.S(12));
            };
            tip.Draw += delegate (object s, DrawToolTipEventArgs e)
            {
                Theme t = Theme.Current;
                using (SolidBrush b = new SolidBrush(t.Menu)) e.Graphics.FillRectangle(b, e.Bounds);
                using (Pen p = new Pen(t.MenuBorder)) e.Graphics.DrawRectangle(p, 0, 0, e.Bounds.Width - 1, e.Bounds.Height - 1);
                TextRenderer.DrawText(e.Graphics, e.ToolTipText, Theme.MetaFont,
                    new Rectangle(Theme.S(10), Theme.S(6), e.Bounds.Width - Theme.S(20), e.Bounds.Height - Theme.S(12)),
                    t.Text, t.Menu, TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPrefix);
            };
            return tip;
        }

        // Zeigt einen Hinweis, solange die Maus über einem Menüeintrag steht (auch bei grauen Einträgen)
        public static void HoverTip(ContextMenuStrip m, ToolStripItem item, string text, Control owner)
        {
            ToolTip tip = MakeTip();
            bool shown = false;
            MethodInvoker hide = delegate { if (shown) { try { tip.SetToolTip(owner, null); tip.Hide(owner); } catch { } shown = false; } };
            m.MouseMove += delegate (object s, MouseEventArgs e)
            {
                bool over = item.Bounds.Contains(e.Location);
                if (over && !shown)
                {
                    try
                    {
                        Point p = owner.PointToClient(m.PointToScreen(new Point(item.Bounds.Left + Theme.S(28), item.Bounds.Bottom + Theme.S(2))));
                        tip.SetToolTip(owner, text);
                        tip.Show(text, owner, p.X, p.Y);
                        shown = true;
                    }
                    catch { }
                }
                else if (!over) hide();
            };
            m.MouseLeave += delegate { hide(); };
            m.Closed += delegate { hide(); tip.Dispose(); };
        }

        // Alle MAC-Adressen untereinander
        public static string MacLines(string list)
        {
            List<string> all = Wol.Split(list);
            return all.Count + Lang.T(" Netzwerkkarten:\r\n", " network adapters:\r\n") + string.Join("\r\n", all.ToArray());
        }

        public static void Scrollbar(Control c)
        {
            try { if (c.IsHandleCreated) SetWindowTheme(c.Handle, Theme.Current.Dark ? "DarkMode_Explorer" : "Explorer", null); } catch { }
        }

        public static void Cue(TextBox box, string text)
        {
            box.HandleCreated += delegate { try { SendMessage(box.Handle, 0x1501, (IntPtr)1, text); } catch { } };
        }

        public static void Back(Control c, Color bg)
        {
            if (c is TableLayoutPanel || c is FlowLayoutPanel || c is Label) c.BackColor = bg;
            foreach (Control child in c.Controls) Back(child, bg);
        }

        public static TableLayoutPanel Grid(int columns)
        {
            TableLayoutPanel t = new TableLayoutPanel();
            t.ColumnCount = columns;
            t.RowCount = 1;
            t.AutoSize = true;
            t.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            t.Dock = DockStyle.Fill;
            t.Margin = new Padding(0);
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            return t;
        }

        public static Bitmap GlyphImage(string glyph, Color color)
        {
            if (Theme.IconFont == null || glyph == null) return null;
            int sz = Theme.S(16);
            Bitmap b = new Bitmap(sz, sz);
            using (Graphics g = Graphics.FromImage(b))
            using (SolidBrush br = new SolidBrush(color))
            using (StringFormat sf = new StringFormat())
            {
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                g.DrawString(glyph, Theme.IconFont, br, new RectangleF(0, 0, sz, sz), sf);
            }
            return b;
        }

        public static void DrawSelection(Graphics g, Rectangle r, bool sel, bool hov)
        {
            Theme t = Theme.Current;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (sel || hov)
                using (GraphicsPath p = Theme.Round(r, Theme.S(4)))
                using (SolidBrush b = new SolidBrush(sel ? t.Selected : t.Hover)) g.FillPath(b, p);
            if (sel)
            {
                int ph = Math.Min(Theme.S(16), r.Height - Theme.S(6));
                using (GraphicsPath p = Theme.Round(new RectangleF(r.X, r.Y + (r.Height - ph) / 2f, Theme.S(3), ph), Theme.S(1.5f)))
                using (SolidBrush b = new SolidBrush(t.Accent)) g.FillPath(b, p);
            }
            g.SmoothingMode = SmoothingMode.None;
        }

        public static void Text(Graphics g, string s, Font f, Rectangle r, Color c, Color bg, bool right)
        {
            TextRenderer.DrawText(g, s ?? "", f, r, c, bg,
                (right ? TextFormatFlags.Right : TextFormatFlags.Left) | TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
        }
    }

    // ======================================================================
    // Wake-on-LAN: MAC-Adressen merken und Weckruf senden
    // ======================================================================
    public static class Wol
    {
        [DllImport("iphlpapi.dll", ExactSpelling = true)]
        static extern int SendARP(uint destIp, uint srcIp, byte[] macAddr, ref int macLen);

        static string PathF { get { return Path.Combine(Repair.Dir, "MAC-Adressen.txt"); } }

        public static Dictionary<string, string> Load()
        {
            Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (File.Exists(PathF))
                    foreach (string l in File.ReadAllLines(PathF, Encoding.UTF8))
                    {
                        int i = l.IndexOf('=');
                        if (i > 0 && !l.TrimStart().StartsWith("#"))
                        {
                            string macs = Join(Split(l.Substring(i + 1)));
                            if (macs.Length > 0) d[l.Substring(0, i).Trim()] = macs;
                        }
                    }
            }
            catch { }
            return d;
        }

        public static void Save(Dictionary<string, string> macs)
        {
            try
            {
                Directory.CreateDirectory(Repair.Dir);
                List<string> lines = new List<string>();
                lines.Add("# MAC-Adressen für Wake-on-LAN: SERVER=AA-BB-CC-DD-EE-FF");
                foreach (KeyValuePair<string, string> kv in macs.OrderBy(k => k.Key)) lines.Add(kv.Key + "=" + kv.Value);
                File.WriteAllLines(PathF, lines.ToArray(), Encoding.UTF8);
            }
            catch { }
        }

        // "aa:bb:cc:dd:ee:ff", "AABBCCDDEEFF" ... -> "AA-BB-CC-DD-EE-FF" (null, wenn ungültig)
        public static string Normalize(string s)
        {
            if (s == null) return null;
            string hex = new string(s.Where(Uri.IsHexDigit).ToArray()).ToUpperInvariant();
            string rest = new string(s.Where(c => !Uri.IsHexDigit(c) && c != ':' && c != '-' && c != '.' && c != ' ').ToArray());
            if (hex.Length != 12 || rest.Length > 0 || hex == "000000000000" || hex == "FFFFFFFFFFFF") return null;
            return string.Join("-", Enumerable.Range(0, 6).Select(i => hex.Substring(i * 2, 2)).ToArray());
        }

        // MAC-Adresse eines erreichbaren Servers im selben Netz ermitteln (ARP)
        public static string Learn(string server)
        {
            try
            {
                System.Net.IPAddress ip = System.Net.Dns.GetHostAddresses(server)
                    .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !System.Net.IPAddress.IsLoopback(a));
                if (ip == null) return null;
                byte[] mac = new byte[6];
                int len = mac.Length;
                if (SendARP(BitConverter.ToUInt32(ip.GetAddressBytes(), 0), 0, mac, ref len) != 0 || len != 6) return null;
                return Normalize(BitConverter.ToString(mac));
            }
            catch { return null; }
        }

        // Mehrere MAC-Adressen je Server (eine pro Netzwerkkarte), getrennt durch Komma
        public static List<string> Split(string list)
        {
            List<string> r = new List<string>();
            if (list == null) return r;
            foreach (string part in list.Split(new[] { ',', ';', ' ', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string m = Normalize(part);
                if (m != null && !r.Contains(m)) r.Add(m);
            }
            return r;
        }

        public static string Join(IEnumerable<string> macs) { return string.Join(", ", macs.Distinct().ToArray()); }

        // Prüft eine Eingabe mit einer oder mehreren MAC-Adressen (null = in Ordnung)
        public static string Validate(string input)
        {
            foreach (string p in input.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
                if (Normalize(p) == null) return "\"" + p + Lang.T("\" ist keine gültige MAC-Adresse (12 Hex-Zeichen).", "\" is not a valid MAC address (12 hex digits).");
            return null;
        }

        // Text für die Anzeige: erste Adresse, dazu "+n"
        public static string Short(string list)
        {
            List<string> m = Split(list);
            if (m.Count == 0) return "";
            return m[0] + (m.Count > 1 ? "  +" + (m.Count - 1) : "");
        }

        // Weckruf an alle MAC-Adressen des Servers
        public static string Send(string macList)
        {
            List<string> all = Split(macList);
            if (all.Count == 0) return Lang.T("Keine gültige MAC-Adresse", "No valid MAC address");
            string err = null;
            int ok = 0;
            foreach (string m in all) { string e = SendOne(m); if (e == null) ok++; else err = e; }
            return ok > 0 ? null : err;
        }

        // Magic Packet: 6 x FF, dann 16 x MAC; an alle Netze dieses PCs, Port 9 und 7
        static string SendOne(string mac)
        {
            string m = Normalize(mac);
            if (m == null) return Lang.T("Ungültige MAC-Adresse", "Invalid MAC address");
            byte[] macBytes = m.Split('-').Select(x => Convert.ToByte(x, 16)).ToArray();
            byte[] packet = new byte[6 + 16 * 6];
            for (int i = 0; i < 6; i++) packet[i] = 0xFF;
            for (int i = 0; i < 16; i++) Array.Copy(macBytes, 0, packet, 6 + i * 6, 6);

            List<System.Net.IPAddress> targets = new List<System.Net.IPAddress>();
            targets.Add(System.Net.IPAddress.Broadcast);
            try
            {
                foreach (System.Net.NetworkInformation.NetworkInterface ni in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up) continue;
                    foreach (System.Net.NetworkInformation.UnicastIPAddressInformation ua in ni.GetIPProperties().UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily != AddressFamily.InterNetwork || ua.IPv4Mask == null) continue;
                        if (System.Net.IPAddress.IsLoopback(ua.Address)) continue;
                        byte[] a = ua.Address.GetAddressBytes(), k = ua.IPv4Mask.GetAddressBytes(), b = new byte[4];
                        for (int i = 0; i < 4; i++) b[i] = (byte)(a[i] | ~k[i]);
                        targets.Add(new System.Net.IPAddress(b));
                    }
                }
            }
            catch { }

            int sent = 0;
            string lastError = null;
            using (UdpClient udp = new UdpClient())
            {
                udp.EnableBroadcast = true;
                for (int round = 0; round < 3; round++)
                    foreach (System.Net.IPAddress t in targets.Distinct())
                        foreach (int port in new[] { 9, 7 })
                        {
                            try { udp.Send(packet, packet.Length, new System.Net.IPEndPoint(t, port)); sent++; }
                            catch (Exception ex) { lastError = ex.Message; }
                        }
            }
            return sent > 0 ? null : (lastError ?? Lang.T("Weckruf konnte nicht gesendet werden", "Wake-up packet could not be sent"));
        }
    }

    // ======================================================================
    // Ausgeblendete VMs (pro Benutzer)
    // ======================================================================
    public static class HiddenVms
    {
        static string PathF { get { return Path.Combine(Repair.Dir, "Ausgeblendete VMs.txt"); } }

        public static string Key(string server, string vmId) { return server.ToUpperInvariant() + "|" + vmId.ToUpperInvariant(); }

        // Schlüssel -> Name (Name nur zur Anzeige)
        public static Dictionary<string, string> Load()
        {
            Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (File.Exists(PathF))
                    foreach (string l in File.ReadAllLines(PathF, Encoding.UTF8))
                    {
                        if (l.TrimStart().StartsWith("#")) continue;
                        string[] p = l.Split(new[] { '|' }, 3);
                        if (p.Length >= 2) d[Key(p[0].Trim(), p[1].Trim())] = p.Length > 2 ? p[2] : "";
                    }
            }
            catch { }
            return d;
        }

        public static void Save(Dictionary<string, string> hidden)
        {
            try
            {
                Directory.CreateDirectory(Repair.Dir);
                List<string> lines = new List<string>();
                lines.Add("# Ausgeblendete VMs: SERVER|VM-ID|Name");
                foreach (KeyValuePair<string, string> kv in hidden.OrderBy(k => k.Key)) lines.Add(kv.Key + "|" + kv.Value);
                File.WriteAllLines(PathF, lines.ToArray(), Encoding.UTF8);
            }
            catch { }
        }
    }

    // Anzeigenamen je Server (z. B. "Büro-PC" für 10.0.0.20), Datei "Anzeigenamen.txt": SERVER=Name
    public static class Aliases
    {
        static string PathF { get { return Path.Combine(Repair.Dir, "Anzeigenamen.txt"); } }

        public static Dictionary<string, string> Load()
        {
            Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (File.Exists(PathF))
                    foreach (string l in File.ReadAllLines(PathF, Encoding.UTF8))
                    {
                        if (l.TrimStart().StartsWith("#")) continue;
                        int i = l.IndexOf('=');
                        if (i <= 0) continue;
                        string v = Clean(l.Substring(i + 1));
                        if (v.Length > 0) d[l.Substring(0, i).Trim()] = v;
                    }
            }
            catch { }
            return d;
        }

        public static void Save(Dictionary<string, string> aliases)
        {
            try
            {
                Directory.CreateDirectory(Repair.Dir);
                List<string> lines = new List<string>();
                lines.Add("# Anzeigenamen: SERVER=Name");
                foreach (KeyValuePair<string, string> kv in aliases.OrderBy(k => k.Key)) lines.Add(kv.Key + "=" + kv.Value);
                File.WriteAllLines(PathF, lines.ToArray(), Encoding.UTF8);
            }
            catch { }
        }

        public static string Clean(string v)
        {
            v = (v ?? "").Replace("\r", " ").Replace("\n", " ").Replace("=", "-").Trim();
            return v.Length > 60 ? v.Substring(0, 60) : v;
        }

        // Anzeige: Anzeigename, sonst Servername
        public static string Show(Dictionary<string, string> aliases, string server)
        {
            string a;
            return aliases != null && aliases.TryGetValue(server, out a) && a.Length > 0 ? a : server;
        }
    }

    // Kleines Eingabefenster (z. B. MAC-Adresse)
    class InputForm : Form
    {
        public FluentInput Input = new FluentInput();
        FluentButton ok = new FluentButton("OK", null, FluentButton.Kinds.Accent);
        FluentButton cancel = new FluentButton(Lang.T("Abbrechen", "Cancel"), null, FluentButton.Kinds.Standard);
        Func<string, string> validate;

        public InputForm(string title, string prompt, string value, string cue, Func<string, string> validate)
        {
            this.validate = validate;
            Text = title;
            Font = Theme.UiFont;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = MaximizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(Theme.S(380), Theme.S(150));
            Theme t = Theme.Current;
            BackColor = t.Bg;
            ForeColor = t.Text;

            Label l = new Label();
            l.Text = prompt;
            l.AutoSize = false;
            l.SetBounds(Theme.S(16), Theme.S(12), Theme.S(348), Theme.S(36));
            l.ForeColor = t.Text;
            l.BackColor = t.Bg;
            Controls.Add(l);

            Input.SetBounds(Theme.S(16), Theme.S(52), Theme.S(348), Theme.S(32));
            Input.Box.Text = value ?? "";
            Ui.Cue(Input.Box, cue);
            Input.ApplyTheme();
            Controls.Add(Input);

            cancel.SetBounds(Theme.S(150), Theme.S(102), Theme.S(104), Theme.S(32));
            ok.SetBounds(Theme.S(260), Theme.S(102), Theme.S(104), Theme.S(32));
            ok.Click += delegate
            {
                string err = this.validate == null ? null : this.validate(Input.Box.Text);
                if (err != null) { MessageBox.Show(this, err, Text, MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
                DialogResult = DialogResult.OK;
                Close();
            };
            cancel.Click += delegate { Close(); };
            Controls.Add(cancel);
            Controls.Add(ok);
            AcceptButton = ok;
            CancelButton = cancel;
            Shown += delegate { Input.Box.Focus(); Input.Box.SelectAll(); };
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Ui.Caption(this); }
    }

    // Auswahl der angezeigten VMs (Häkchen = sichtbar)
    class VmPickerForm : Form
    {
        class Item { public string Server; public VmInfo Vm; public string HiddenName; }

        FluentCard card = new FluentCard();
        FluentList list = new FluentList();
        FluentButton ok = new FluentButton("OK", null, FluentButton.Kinds.Accent);
        FluentButton cancel = new FluentButton(Lang.T("Abbrechen", "Cancel"), null, FluentButton.Kinds.Standard);
        public Dictionary<string, string> Hidden;

        public VmPickerForm(List<string> servers, Dictionary<string, List<VmInfo>> known, Dictionary<string, string> hidden)
        {
            Hidden = new Dictionary<string, string>(hidden, StringComparer.OrdinalIgnoreCase);
            Text = Lang.T("VMs ausblenden", "Hide VMs");
            Font = Theme.UiFont;
            AutoScaleMode = AutoScaleMode.None;
            ShowInTaskbar = false;
            MinimizeBox = MaximizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(Theme.S(400), Theme.S(460));
            MinimumSize = new Size(Theme.S(320), Theme.S(300));
            Theme t = Theme.Current;
            BackColor = t.Bg;
            ForeColor = t.Text;

            Label l = new Label();
            l.Text = Lang.T("Häkchen = wird angezeigt. Ohne Häkchen ist die VM in der Liste ausgeblendet.", "Checked = shown. Unchecked VMs are hidden in the list.");
            l.Dock = DockStyle.Top;
            l.Height = Theme.S(40);
            l.Padding = new Padding(Theme.S(14), Theme.S(10), Theme.S(14), 0);
            l.ForeColor = t.Muted;
            l.BackColor = t.Bg;
            l.Font = Theme.SmallFont;

            Panel bottom = new Panel();
            bottom.Dock = DockStyle.Bottom;
            bottom.Height = Theme.S(54);
            bottom.BackColor = t.Bg;
            ok.SetBounds(0, Theme.S(10), Theme.S(104), Theme.S(32));
            cancel.SetBounds(0, Theme.S(10), Theme.S(104), Theme.S(32));
            bottom.Resize += delegate
            {
                ok.Left = bottom.Width - Theme.S(14) - ok.Width;
                cancel.Left = ok.Left - Theme.S(8) - cancel.Width;
            };
            bottom.Controls.Add(ok);
            bottom.Controls.Add(cancel);
            ok.Click += delegate { DialogResult = DialogResult.OK; Close(); };
            cancel.Click += delegate { Close(); };

            Panel mid = new Panel();
            mid.Dock = DockStyle.Fill;
            mid.Padding = new Padding(Theme.S(14), Theme.S(4), Theme.S(14), 0);
            mid.BackColor = t.Bg;
            card.Dock = DockStyle.Fill;
            card.Padding = new Padding(Theme.S(3));
            card.BackColor = t.Bg;
            list.DrawMode = DrawMode.OwnerDrawVariable;
            list.MeasureItem += (s, e) => { e.ItemHeight = Theme.S(((Item)list.Items[e.Index]).Vm == null && ((Item)list.Items[e.Index]).HiddenName == null ? 30 : 26); };
            list.DrawItem += DrawItem;
            list.MouseClick += (s, e) => { int i = list.IndexFromPoint(e.Location); if (i >= 0) ToggleAt(i); };
            list.KeyDown += (s, e) => { if (e.KeyCode == Keys.Space && list.SelectedIndex >= 0) { ToggleAt(list.SelectedIndex); e.Handled = true; } };
            list.ApplyTheme();
            card.Controls.Add(list);
            mid.Controls.Add(card);

            Controls.Add(mid);
            Controls.Add(bottom);
            Controls.Add(l);

            // Einträge: je Server die bekannten VMs, dazu ausgeblendete VMs, die gerade nicht abrufbar sind
            foreach (string server in servers)
            {
                List<VmInfo> vms;
                known.TryGetValue(server, out vms);
                List<Item> items = new List<Item>();
                if (vms != null) foreach (VmInfo v in vms) { Item it = new Item(); it.Server = server; it.Vm = v; items.Add(it); }
                foreach (KeyValuePair<string, string> kv in Hidden)
                {
                    string[] p = kv.Key.Split('|');
                    if (!p[0].Equals(server, StringComparison.OrdinalIgnoreCase)) continue;
                    if (vms != null && vms.Any(v => v.Id.Equals(p[1], StringComparison.OrdinalIgnoreCase))) continue;
                    Item it = new Item(); it.Server = server; it.HiddenName = kv.Value.Length > 0 ? kv.Value : p[1]; it.Vm = new VmInfo(); it.Vm.Id = p[1]; it.Vm.Name = it.HiddenName;
                    items.Add(it);
                }
                if (items.Count == 0) continue;
                Item head = new Item(); head.Server = server;
                list.Items.Add(head);
                foreach (Item it in items) list.Items.Add(it);
            }
            if (list.Items.Count == 0)
            {
                Item none = new Item(); none.Server = ""; none.HiddenName = Lang.T("Noch keine VMs bekannt (Server müssen dafür einmal online gewesen sein).", "No VMs known yet (servers must have been online once).");
                list.Items.Add(none);
            }
            AcceptButton = ok;
            CancelButton = cancel;
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Ui.Caption(this); }

        void ToggleAt(int i)
        {
            Item it = (Item)list.Items[i];
            if (it.Vm == null || it.Vm.Id == null) return;
            string key = HiddenVms.Key(it.Server, it.Vm.Id);
            if (Hidden.ContainsKey(key)) Hidden.Remove(key); else Hidden[key] = it.Vm.Name ?? "";
            list.Invalidate();
        }

        void DrawItem(object sender, DrawItemEventArgs e)
        {
            Theme t = Theme.Current;
            Graphics g = e.Graphics;
            using (SolidBrush bg = new SolidBrush(t.Card)) g.FillRectangle(bg, e.Bounds);
            if (e.Index < 0) return;
            Item it = (Item)list.Items[e.Index];
            Rectangle r = new Rectangle(e.Bounds.X + 1, e.Bounds.Y + 1, e.Bounds.Width - 2, e.Bounds.Height - 2);
            if (it.Vm == null)
            {
                Ui.Text(g, it.HiddenName ?? it.Server, it.HiddenName != null ? Theme.SmallFont : (Theme.ListBold ?? Font),
                    new Rectangle(r.X + Theme.S(8), r.Y, r.Width - Theme.S(12), r.Height), it.HiddenName != null ? t.Muted : t.Text, t.Card, false);
                return;
            }
            bool hov = e.Index == list.HoverIndex;
            Ui.DrawSelection(g, r, false, hov);
            Color bgc = hov ? t.Hover : t.Card;
            bool visible = !Hidden.ContainsKey(HiddenVms.Key(it.Server, it.Vm.Id));

            // Kästchen
            int b = Theme.S(16);
            RectangleF box = new RectangleF(r.X + Theme.S(12), r.Y + (r.Height - b) / 2f, b, b);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath p = Theme.Round(box, Theme.S(3)))
            {
                if (visible) using (SolidBrush br = new SolidBrush(t.Accent)) g.FillPath(br, p);
                else using (Pen pen = new Pen(t.Muted)) g.DrawPath(pen, p);
            }
            if (visible)
                using (Pen pen = new Pen(t.OnAccent, Math.Max(1.5f, Theme.S(2))))
                    g.DrawLines(pen, new[] {
                        new PointF(box.X + b * 0.24f, box.Y + b * 0.52f),
                        new PointF(box.X + b * 0.42f, box.Y + b * 0.70f),
                        new PointF(box.X + b * 0.78f, box.Y + b * 0.32f) });
            g.SmoothingMode = SmoothingMode.None;
            Ui.Text(g, it.Vm.Name + (it.HiddenName != null ? Lang.T("  (zurzeit nicht abrufbar)", "  (currently not available)") : ""), Theme.ListFont ?? Font,
                new Rectangle((int)box.Right + Theme.S(10), r.Y, r.Right - (int)box.Right - Theme.S(14), r.Height),
                visible ? t.Text : t.Muted, bgc, false);
        }
    }

    // Ein/Aus-Schalter im Stil von Windows 11
    public class FluentToggle : Control
    {
        bool on, hover;
        public event EventHandler CheckedChanged;

        public bool Checked
        {
            get { return on; }
            set { if (on != value) { on = value; Invalidate(); if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty); } }
        }

        public FluentToggle(string text)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                     ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.StandardClick, true);
            Text = text;
            Cursor = Cursors.Hand;
            TabStop = true;
        }

        protected override void OnClick(EventArgs e) { Focus(); Checked = !Checked; base.OnClick(e); }
        protected override bool IsInputKey(Keys k) { return k == Keys.Space || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space) { Checked = !Checked; e.Handled = true; }
            base.OnKeyDown(e);
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        public override Size GetPreferredSize(Size proposedSize)
        {
            int tw = TextRenderer.MeasureText(Text ?? "", Theme.UiFont ?? Font, Size.Empty, TextFormatFlags.NoPadding).Width;
            return new Size(Theme.S(52) + tw + Theme.S(4), Theme.S(30));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme t = Theme.Current;
            Graphics g = e.Graphics;
            Color bg = Parent != null ? Parent.BackColor : t.Bg;
            g.Clear(bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int w = Theme.S(40), h = Theme.S(20);
            RectangleF pill = new RectangleF(0.5f, (Height - h) / 2f, w, h);
            using (GraphicsPath p = Theme.Round(pill, h / 2f))
            {
                if (on)
                {
                    Color fill = hover ? Theme.Blend(t.Accent, t.Bg, 0.9) : t.Accent;
                    using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, p);
                }
                else
                {
                    using (SolidBrush b = new SolidBrush(hover ? t.ControlHover : t.Control)) g.FillPath(b, p);
                    using (Pen pen = new Pen(t.Muted)) g.DrawPath(pen, p);
                }
            }
            int k = Theme.S(hover ? 14 : 12);
            float kx = on ? pill.Right - Theme.S(4) - k : pill.X + Theme.S(4);
            using (SolidBrush b = new SolidBrush(on ? t.OnAccent : t.Muted))
                g.FillEllipse(b, kx, pill.Y + (h - k) / 2f, k, k);
            if (Focused && ShowFocusCues)
                using (GraphicsPath p = Theme.Round(new RectangleF(-1.5f + 0.5f, pill.Y - 2, w + 3, h + 4), h / 2f + 2))
                using (Pen pen = new Pen(t.Text, 1.2f)) g.DrawPath(pen, p);
            g.SmoothingMode = SmoothingMode.None;
            TextRenderer.DrawText(g, Text ?? "", Theme.UiFont ?? Font, new Rectangle(w + Theme.S(12), 0, Width - w - Theme.S(12), Height),
                t.Text, bg, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        }
    }

    // Rechtsklick-Menü im Windows-11-Stil
    class FluentMenuRenderer : ToolStripRenderer
    {
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            e.Graphics.Clear(Theme.Current.Menu);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            // Windows 11 zeichnet bei abgerundeten Menüs selbst einen Rahmen; sonst dünne Linie
            if (Environment.OSVersion.Version.Build >= 22000) return;
            using (Pen p = new Pen(Theme.Current.MenuBorder))
                e.Graphics.DrawRectangle(p, 0, 0, e.AffectedBounds.Width - 1, e.AffectedBounds.Height - 1);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled) return;
            Rectangle r = new Rectangle(Theme.S(4), 1, e.Item.Width - Theme.S(8), e.Item.Height - 2);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath p = Theme.Round(r, Theme.S(4)))
            using (SolidBrush b = new SolidBrush(Theme.Current.Selected)) e.Graphics.FillPath(b, p);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? Theme.Current.Text : Theme.Current.Muted;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height / 2;
            using (Pen p = new Pen(Theme.Current.MenuBorder))
                e.Graphics.DrawLine(p, Theme.S(8), y, e.Item.Width - Theme.S(8), y);
        }

        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }
    }

    // Liste mit eigenem Zeichnen (für beide Fenster)
    class FluentList : ListBox
    {
        public int HoverIndex = -1;

        public FluentList()
        {
            BorderStyle = BorderStyle.None;
            DrawMode = DrawMode.OwnerDrawFixed;
            IntegralHeight = false;
            Dock = DockStyle.Fill;
            SelectionMode = SelectionMode.One;
            try
            {
                typeof(Control).GetProperty("DoubleBuffered", BindingFlags.NonPublic | BindingFlags.Instance)
                    .SetValue(this, true, null);
            }
            catch { }
            // Beim Darüberfahren nur die beiden betroffenen Zeilen neu zeichnen, nicht die ganze Liste
            MouseMove += (s, e) =>
            {
                int i = IndexFromPoint(e.Location);
                if (i != HoverIndex)
                {
                    int old = HoverIndex;
                    HoverIndex = i;
                    InvalidateItem(old);
                    InvalidateItem(i);
                }
            };
            MouseLeave += delegate { int old = HoverIndex; HoverIndex = -1; InvalidateItem(old); };
            HandleCreated += delegate { Ui.Scrollbar(this); };
            Resize += delegate { Invalidate(); };       // beim Ziehen am Fensterrand Spalten sofort mitziehen
        }

        public void InvalidateItem(int i)
        {
            if (i >= 0 && i < Items.Count) Invalidate(GetItemRectangle(i));
        }

        // Jede Zeile erst in ein Bild zeichnen und dann auf einmal anzeigen (kein Flackern)
        Bitmap rowBuffer;

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            Rectangle b = e.Bounds;
            if (b.Width <= 0 || b.Height <= 0) { base.OnDrawItem(e); return; }
            try
            {
                if (rowBuffer == null || rowBuffer.Width < b.Width || rowBuffer.Height < b.Height)
                {
                    if (rowBuffer != null) rowBuffer.Dispose();
                    rowBuffer = new Bitmap(Math.Max(b.Width, 64), Math.Max(b.Height, 16));
                }
                using (Graphics g = Graphics.FromImage(rowBuffer))
                {
                    // Zeile bei (0,0) im Bild zeichnen (keine Verschiebung: TextRenderer würde sie unter Windows ignorieren)
                    base.OnDrawItem(new DrawItemEventArgs(g, e.Font, new Rectangle(0, 0, b.Width, b.Height), e.Index, e.State, e.ForeColor, e.BackColor));
                }
                e.Graphics.DrawImage(rowBuffer, b, new Rectangle(0, 0, b.Width, b.Height), GraphicsUnit.Pixel);
            }
            catch
            {
                base.OnDrawItem(e);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && rowBuffer != null) { rowBuffer.Dispose(); rowBuffer = null; }
            base.Dispose(disposing);
        }

        // Hintergrund nicht vorab löschen (das erzeugt das Aufblitzen); die Zeilen malen ihn selbst,
        // nur die freie Fläche unter der letzten Zeile wird hier gefüllt
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0014 && IsHandleCreated && Items.Count > 0)          // WM_ERASEBKGND
            {
                try
                {
                    using (Graphics g = Graphics.FromHdc(m.WParam))
                    {
                        Rectangle last = GetItemRectangle(Items.Count - 1);
                        int top = Math.Max(0, last.Bottom);
                        if (top < ClientSize.Height)
                            using (SolidBrush b = new SolidBrush(BackColor))
                                g.FillRectangle(b, 0, top, ClientSize.Width, ClientSize.Height - top);
                    }
                    m.Result = (IntPtr)1;
                    return;
                }
                catch { }
            }
            base.WndProc(ref m);
        }

        public void ApplyTheme()
        {
            BackColor = Theme.Current.Card;
            ForeColor = Theme.Current.Text;
            Ui.Scrollbar(this);
            Invalidate();
        }
    }

    // ======================================================================
    // Hauptfenster: Server und ihre VMs
    // ======================================================================
    class MainForm : Form
    {
        const int RefreshSeconds = 10;

        class Row
        {
            public string Server;
            public VmInfo Vm;      // null = Server-Zeile
            public string Note;    // Hinweiszeile unter einem Server
            public string Key { get { return Server + "|" + (Vm != null ? Vm.Id : Note != null ? "#" : ""); } }
        }

        class ServerState
        {
            public bool Checked, Online;
            public List<VmInfo> Vms;
            public string Mac;           // per ARP ermittelt, solange online
            public List<string> Macs;    // alle Netzwerkkarten (per CIM), einmal je Programmstart
            public string Error;
        }

        TableLayoutPanel root = new TableLayoutPanel();
        Label lblTitle = new Label();
        Label lblSub = new Label();
        Label lblStatus = new Label();
        FluentCard card = new FluentCard();
        ColumnHeaderBar header;
        FluentList list = new FluentList();
        FluentButton btnRefresh = new FluentButton("", "\uE72C", FluentButton.Kinds.Subtle);
        FluentButton btnTheme = new FluentButton("", null, FluentButton.Kinds.Subtle);
        FluentButton btnSettings = new FluentButton(Lang.T("Einstellungen", "Settings"), "\uE713", FluentButton.Kinds.Subtle);
        FluentButton btnManager = new FluentButton(Lang.T("Hyper-V-Manager", "Hyper-V Manager"), "\uE8A7", FluentButton.Kinds.Standard);
        ToolTip tips = new ToolTip();

        System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        List<string> servers = new List<string>();
        Dictionary<string, ServerState> states = new Dictionary<string, ServerState>(StringComparer.OrdinalIgnoreCase);
        HashSet<string> collapsed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        DateTime lastCheck = DateTime.MinValue;
        bool checking, recheck;
        Dictionary<string, string> macs = Wol.Load();
        HashSet<string> macsLearned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer();
        Dictionary<string, string> hidden = HiddenVms.Load();
        Dictionary<string, string> aliases = Aliases.Load();

        List<VmInfo> VisibleVms(string server, List<VmInfo> vms)
        {
            if (vms == null) return null;
            return vms.Where(v => !hidden.ContainsKey(HiddenVms.Key(server, v.Id))).ToList();
        }
        string busyText;

        // Spaltenbreiten (rechts ausgerichtet, wie im Hyper-V-Manager)
        // Breite Ansicht: alle Spalten wie im Hyper-V-Manager; schmale Ansicht: Betriebszeit unter dem Namen
        static bool Wide;
        static int ColStatus { get { return Theme.S(Wide ? 110 : 80); } }
        static int ColCpu { get { return Theme.S(Wide ? 100 : 44); } }
        static int ColMem { get { return Theme.S(Wide ? 120 : 62); } }
        static int ColUp { get { return Wide ? Theme.S(100) : 0; } }
        static int PadRight { get { return Theme.S(Wide ? 12 : 8); } }
        static int Indent { get { return Theme.S(24); } }   // Namen beginnen hier

        // x-Positionen der Spalten für eine gegebene Breite
        static void Columns(int width, out int xStatus, out int xCpu, out int xMem, out int xUp)
        {
            xUp = width - PadRight - ColUp;
            xMem = xUp - ColMem;
            xCpu = xMem - ColCpu;
            xStatus = xCpu - ColStatus;
        }

        class ColumnHeaderBar : Control
        {
            public ColumnHeaderBar()
            {
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                         ControlStyles.ResizeRedraw, true);
                Height = Theme.S(24);
                Dock = DockStyle.Top;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Theme t = Theme.Current;
                Graphics g = e.Graphics;
                g.Clear(t.Card);
                Font f = Theme.MetaFont ?? Font;
                int xs, xc, xm, xu;
                Columns(Width, out xs, out xc, out xm, out xu);
                int h = Height;
                Ui.Text(g, "Name", f, new Rectangle(Indent, 0, xs - Indent, h), t.Muted, t.Card, false);
                Ui.Text(g, "Status", f, new Rectangle(xs + Theme.S(4), 0, ColStatus - Theme.S(4), h), t.Muted, t.Card, false);
                Ui.Text(g, Wide ? Lang.T("CPU-Auslastung", "CPU usage") : "CPU", f, new Rectangle(xc, 0, ColCpu - Theme.S(4), h), t.Muted, t.Card, true);
                Ui.Text(g, Wide ? Lang.T("Arbeitsspeicher", "Memory") : "RAM", f, new Rectangle(xm, 0, ColMem - Theme.S(4), h), t.Muted, t.Card, true);
                if (Wide) Ui.Text(g, Lang.T("Betriebszeit", "Uptime"), f, new Rectangle(xu, 0, ColUp, h), t.Muted, t.Card, true);
                using (Pen p = new Pen(t.CardBorder)) g.DrawLine(p, Theme.S(4), h - 1, Width - Theme.S(4), h - 1);
            }
        }

        public MainForm()
        {
            try { using (Graphics g = CreateGraphics()) Theme.Scale = g.DpiX / 96f; } catch { }
            Theme.InitFonts();
            Theme.Current = Theme.Make(Theme.LoadDark());
            header = new ColumnHeaderBar();

            Version v = Assembly.GetExecutingAssembly().GetName().Version;
            Text = "Hyper-V Serverliste " + v.Major + "." + v.Minor;
            Font = Theme.UiFont;
            AutoScaleMode = AutoScaleMode.None;
            Wide = Theme.LoadWide();
            ClientSize = new Size(Theme.S(Wide ? 780 : 440), Theme.S(520));
            MinimumSize = new Size(Theme.S(Wide ? 640 : 380), Theme.S(320));
            StartPosition = FormStartPosition.CenterScreen;
            LoadBounds(Wide);                       // zuletzt benutzte Größe und Position
            KeyPreview = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            root.Dock = DockStyle.Fill;
            root.Padding = new Padding(Theme.S(10), Theme.S(6), Theme.S(10), Theme.S(8));
            root.ColumnCount = 1;
            root.RowCount = 3;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(root);

            // Kopf: Titel links, Aktualisieren / Hell-Dunkel / Einstellungen rechts
            TableLayoutPanel head = Ui.Grid(2);
            head.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            head.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            // eine Zeile: "Serverliste · PC-NAME"
            FlowLayoutPanel titles = new FlowLayoutPanel();
            titles.FlowDirection = FlowDirection.LeftToRight;
            titles.AutoSize = true;
            titles.WrapContents = false;
            titles.Margin = new Padding(0);
            titles.Anchor = AnchorStyles.Left;
            lblTitle.Text = Lang.T("Serverliste", "Server list");
            lblTitle.Font = Theme.HeadFont;
            lblTitle.AutoSize = true;
            lblTitle.Margin = new Padding(0);
            lblSub.Text = "·  " + Environment.MachineName;
            lblSub.Font = Theme.MetaFont;
            lblSub.AutoSize = true;
            lblSub.Anchor = AnchorStyles.Left;
            lblSub.Margin = new Padding(Theme.S(4), Theme.S(6), 0, 0);
            tips.SetToolTip(lblSub, Environment.UserDomainName + "\\" + Environment.UserName);
            titles.Controls.Add(lblTitle);
            titles.Controls.Add(lblSub);
            head.Controls.Add(titles, 0, 0);

            FlowLayoutPanel tools = new FlowLayoutPanel();
            tools.AutoSize = true;
            tools.WrapContents = false;
            tools.Margin = new Padding(0);
            tools.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            // nur Symbole (ohne Symbolschrift: kurzer Text)
            if (Theme.IconFont == null) { btnRefresh.Text = Lang.T("Aktualisieren", "Refresh"); btnSettings.Text = Lang.T("Einstellungen", "Settings"); }
            else btnSettings.Text = "";
            foreach (FluentButton b in new[] { btnRefresh, btnTheme, btnSettings })
            {
                b.Small = true;
                b.AutoSize = true;
                b.Margin = new Padding(Theme.S(2), 0, 0, 0);
                tools.Controls.Add(b);
            }
            tips.SetToolTip(btnRefresh, Lang.T("Aktualisieren (F5)", "Refresh (F5)"));
            tips.SetToolTip(btnSettings, Lang.T("Einstellungen", "Settings"));
            btnRefresh.Click += delegate { CheckNow(); };
            btnTheme.Click += delegate { ToggleTheme(); };
            btnSettings.Click += delegate { OpenSettings(); };
            head.Controls.Add(tools, 1, 0);
            head.Margin = new Padding(0, 0, 0, Theme.S(6));
            root.Controls.Add(head, 0, 0);

            // Liste in Karte, mit Spaltenköpfen
            card.Dock = DockStyle.Fill;
            card.Padding = new Padding(Theme.S(3));
            card.Margin = new Padding(0);
            list.DrawMode = DrawMode.OwnerDrawVariable;      // Zeilen unterschiedlich hoch
            list.MeasureItem += (s, e) =>
            {
                if (e.Index >= 0 && e.Index < list.Items.Count) e.ItemHeight = RowHeight((Row)list.Items[e.Index]);
            };
            list.DrawItem += DrawRow;
            list.MouseDown += ListMouseDown;
            list.MouseDoubleClick += ListDoubleClick;
            list.KeyDown += ListKeyDown;
            card.Controls.Add(list);
            card.Controls.Add(header);
            root.Controls.Add(card, 0, 1);

            // Fuß: Status links, Hyper-V-Manager rechts
            TableLayoutPanel foot = Ui.Grid(2);
            foot.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            foot.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            lblStatus.AutoSize = false;                     // einzeilig, kürzt mit "..."
            lblStatus.Font = Theme.MetaFont;
            lblStatus.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            lblStatus.Height = Theme.S(20);
            lblStatus.TextAlign = ContentAlignment.MiddleLeft;
            lblStatus.Margin = new Padding(0);
            lblStatus.AutoEllipsis = true;
            foot.Controls.Add(lblStatus, 0, 0);
            btnManager.Small = true;
            btnManager.AutoSize = true;
            btnManager.Margin = new Padding(Theme.S(8), 0, 0, 0);
            btnManager.Click += delegate { ThreadPool.QueueUserWorkItem(delegate { Starter.StartManager(); }); };
            foot.Controls.Add(btnManager, 1, 0);
            foot.Margin = new Padding(0, Theme.S(6), 0, 0);
            root.Controls.Add(foot, 0, 2);

            KeyDown += (s, e) => { if (e.KeyCode == Keys.F5) { CheckNow(); e.Handled = true; } };
            timer.Interval = RefreshSeconds * 1000;
            timer.Tick += delegate { CheckNow(); };

            ApplyTheme();
            FormClosing += delegate { SaveBounds(Wide); };
            FormClosed += delegate { timer.Stop(); tick.Stop(); StopMonitors(); };
            // Betriebszeit jede Sekunde weiterzählen (nur wenn eine laufende VM angezeigt wird)
            tick.Interval = 1000;
            tick.Tick += delegate
            {
                if (list.Items.Cast<Row>().Any(r => r.Vm != null && r.Vm.Running)) list.Invalidate();
            };
            tick.Start();
            Shown += delegate { LoadServers(); list.Focus(); CheckNow(); timer.Start(); };
        }

        // ---------- Design ----------

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Ui.Caption(this);
        }

        void ApplyTheme()
        {
            Theme t = Theme.Current;
            BackColor = t.Bg;
            ForeColor = t.Text;
            Ui.Back(root, t.Bg);
            card.BackColor = t.Bg;
            list.ApplyTheme();
            lblTitle.ForeColor = t.Text;
            lblSub.ForeColor = t.Muted;
            btnTheme.Glyph = t.Dark ? "\uE706" : "\uE708";
            btnTheme.Text = Theme.IconFont == null ? (t.Dark ? Lang.T("Hell", "Light") : Lang.T("Dunkel", "Dark")) : "";
            tips.SetToolTip(btnTheme, t.Dark ? Lang.T("Helles Design", "Light theme") : Lang.T("Dunkles Design", "Dark theme"));
            UpdateStatus();
            Ui.Caption(this);
            Invalidate(true);
        }

        void ToggleTheme()
        {
            Theme.Current = Theme.Make(!Theme.Current.Dark);
            Theme.SaveDark(Theme.Current.Dark);
            ApplyTheme();
        }

        // ---------- Daten ----------

        void LoadServers()
        {
            try
            {
                List<string> master = Repair.ReadMaster();
                servers = master ?? Config.ReadServers();
            }
            catch (Exception ex)
            {
                servers = new List<string>();
                MessageBox.Show(this, Lang.T("Die Serverliste konnte nicht gelesen werden:\r\n\r\n", "The server list could not be read:\r\n\r\n") + ex.Message,
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            foreach (string s in servers) if (!states.ContainsKey(s)) states[s] = new ServerState();
            Rebuild();
        }

        // Liste des Hyper-V-Managers an die erreichbaren Server anpassen (nur wenn sich etwas geändert hat)
        string syncedKey;
        bool syncing;
        void SyncManagerList()
        {
            if (syncing) return;
            HashSet<string> on = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string sv in servers) if (StateOf(sv).Online) on.Add(sv);
            string key = string.Join(";", servers.Where(x => on.Contains(x)).Select(x => x.ToLowerInvariant()).ToArray());
            if (key == syncedKey) return;
            syncing = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                bool done = false;
                try { done = Repair.Run(Lang.T("Programm", "App"), on) != null; } catch (Exception ex) { Repair.Log(Lang.T("Fehler: ", "Error: ") + ex.Message); }
                List<string> master = null;
                try { master = Repair.ReadMaster(); } catch { }
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        syncing = false;
                        if (done) syncedKey = key;
                        // Server, die im Hyper-V-Manager hinzugefügt wurden, auch hier anzeigen
                        if (master != null && !master.SequenceEqual(servers, StringComparer.OrdinalIgnoreCase))
                        {
                            LoadServers();
                            CheckNow();
                        }
                    });
                }
                catch { }
            });
        }

        ServerState StateOf(string server)
        {
            ServerState st;
            if (!states.TryGetValue(server, out st)) { st = new ServerState(); states[server] = st; }
            return st;
        }

        Row Selected { get { return list.SelectedItem as Row; } }

        List<Row> BuildRows()
        {
            List<Row> rows = new List<Row>();
            foreach (string server in servers)
            {
                Row sr = new Row();
                sr.Server = server;
                rows.Add(sr);
                ServerState st = StateOf(server);
                if (collapsed.Contains(server) || !st.Online) continue;
                if (st.Vms != null)
                {
                    List<VmInfo> vis = VisibleVms(server, st.Vms);
                    if (vis.Count == 0) rows.Add(Note(server, st.Vms.Count == 0 ? Lang.T("Keine virtuellen Maschinen", "No virtual machines") : Lang.T("Alle VMs ausgeblendet", "All VMs hidden")));
                    foreach (VmInfo vm in vis)
                    {
                        Row r = new Row();
                        r.Server = server;
                        r.Vm = vm;
                        rows.Add(r);
                    }
                }
                else if (st.Error != null) rows.Add(Note(server, Lang.T("VMs nicht abrufbar: ", "VMs not available: ") + st.Error));
                else rows.Add(Note(server, Lang.T("VMs werden geladen ...", "Loading VMs ...")));
            }
            return rows;
        }

        void Rebuild()
        {
            List<Row> rows = BuildRows();

            // Gleiche Zeilen in gleicher Höhe wie bisher? Dann nur die Werte tauschen – kein Leeren der Liste
            bool same = rows.Count == list.Items.Count;
            for (int i = 0; same && i < rows.Count; i++)
            {
                Row o = (Row)list.Items[i];
                same = o.Key == rows[i].Key && RowHeight(o) == RowHeight(rows[i]);
            }
            if (same)
            {
                for (int i = 0; i < rows.Count; i++)
                {
                    Row o = (Row)list.Items[i];
                    o.Vm = rows[i].Vm;
                    o.Note = rows[i].Note;
                }
                list.Invalidate();
                UpdateStatus();
                return;
            }

            Row sel = Selected;
            string key = sel != null ? sel.Key : null;
            int top = list.TopIndex;

            list.BeginUpdate();
            list.Items.Clear();
            foreach (Row r in rows) list.Items.Add(r);
            if (key != null)
                for (int i = 0; i < list.Items.Count; i++)
                    if (((Row)list.Items[i]).Key == key) { list.SelectedIndex = i; break; }
            if (list.Items.Count > 0) list.TopIndex = Math.Min(top, list.Items.Count - 1);
            list.EndUpdate();
            UpdateStatus();
        }

        static Row Note(string server, string text)
        {
            Row r = new Row();
            r.Server = server;
            r.Note = text;
            return r;
        }

        void UpdateStatus()
        {
            if (busyText != null)
            {
                lblStatus.Text = busyText;
                lblStatus.ForeColor = Theme.Current.Text;
                return;
            }
            int on = 0, vms = 0, running = 0;
            foreach (string s in servers)
            {
                ServerState st = StateOf(s);
                if (st.Online) on++;
                List<VmInfo> vis = VisibleVms(s, st.Vms);
                if (vis != null) { vms += vis.Count; running += vis.Count(x => x.Running); }
            }
            string ro = "";
            lblStatus.Text = on + Lang.T(" von ", " of ") + servers.Count + Lang.T(" online  ·  ", " online  ·  ") + vms + " VMs, " + running + (running == 1 ? Lang.T(" läuft", " running") : Lang.T(" laufen", " running")) + ro +
                (lastCheck == DateTime.MinValue ? "" : "  ·  " + lastCheck.ToString("HH:mm"));
            lblStatus.ForeColor = ro.Length > 0 ? Theme.Current.Offline : Theme.Current.Muted;
        }

        // Prüft alle Server (WinRM, Port 5985) und holt die VMs der erreichbaren Server
        // ---------- Laufende Abfrage der VMs (jede Sekunde, wie im Hyper-V-Manager) ----------
        const int MonitorMs = 1000;
        Dictionary<string, VmMonitor> monitors = new Dictionary<string, VmMonitor>(StringComparer.OrdinalIgnoreCase);

        void SyncMonitors()
        {
            foreach (string srv in monitors.Keys.ToList())
                if (!servers.Any(x => x.Equals(srv, StringComparison.OrdinalIgnoreCase)) || !StateOf(srv).Online)
                {
                    monitors[srv].Stop();
                    monitors.Remove(srv);
                    if (!StateOf(srv).Online) { StateOf(srv).Vms = null; StateOf(srv).Error = null; }
                }
            foreach (string srv in servers)
            {
                if (!StateOf(srv).Online) continue;
                VmMonitor m;
                if (monitors.TryGetValue(srv, out m) && m.Running) continue;
                if (m != null) m.Stop();
                StartMonitor(srv);
            }
        }

        void StartMonitor(string server)
        {
            VmMonitor m = new VmMonitor(server);
            m.OnData = (srv, vms) =>
            {
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        VmMonitor cur;
                        if (!monitors.TryGetValue(srv, out cur) || cur != m) return;
                        ServerState st = StateOf(srv);
                        st.Vms = vms;
                        st.Error = null;
                        Rebuild();
                    });
                }
                catch { }
            };
            m.OnError = (srv, err) =>
            {
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        VmMonitor cur;
                        if (!monitors.TryGetValue(srv, out cur) || cur != m) return;
                        monitors.Remove(srv);
                        ServerState st = StateOf(srv);
                        st.Vms = null;
                        st.Error = err;
                        Rebuild();
                    });
                }
                catch { }
            };
            monitors[server] = m;
            try { m.Start(MonitorMs); }
            catch (Exception ex)
            {
                monitors.Remove(server);
                StateOf(server).Error = ex.Message;
            }
        }

        void StopMonitors()
        {
            foreach (VmMonitor m in monitors.Values) m.Stop();
            monitors.Clear();
        }

        void CheckNow()
        {
            if (IsDisposed) return;
            if (checking) { recheck = true; return; }
            List<string> list0 = new List<string>(servers);
            HashSet<string> learned = new HashSet<string>(macsLearned, StringComparer.OrdinalIgnoreCase);
            if (list0.Count == 0) { lastCheck = DateTime.Now; UpdateStatus(); return; }
            checking = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                Dictionary<string, ServerState> result = new Dictionary<string, ServerState>(StringComparer.OrdinalIgnoreCase);
                List<Thread> threads = new List<Thread>();
                foreach (string s in list0)
                {
                    string name = s;
                    Thread th = new Thread(delegate ()
                    {
                        ServerState st = new ServerState();
                        st.Checked = true;
                        st.Online = Hv.IsLocal(name) || Starter.IsReachable(name, 2000);
                        if (st.Online && !Hv.IsLocal(name))
                        {
                            // VMs liefert die laufende Abfrage (VmMonitor); hier nur MAC-Adressen lernen
                            st.Mac = Wol.Learn(name);
                            if (!learned.Contains(name)) st.Macs = Hv.GetMacs(name);
                        }
                        lock (result) result[name] = st;
                    });
                    th.IsBackground = true;
                    th.Start();
                    threads.Add(th);
                }
                foreach (Thread th in threads) th.Join(35000);
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        bool macChanged = false;
                        lock (result)
                            foreach (KeyValuePair<string, ServerState> kv in result)
                            {
                                ServerState prev = StateOf(kv.Key);
                                if (kv.Value.Online) { kv.Value.Vms = prev.Vms; kv.Value.Error = prev.Error; }
                                states[kv.Key] = kv.Value;
                                string old;
                                macs.TryGetValue(kv.Key, out old);
                                List<string> merged;
                                if (kv.Value.Macs != null && kv.Value.Macs.Count > 0)
                                {
                                    // alle Karten ersetzen die gespeicherte Liste (dazu die per ARP gefundene)
                                    merged = new List<string>(kv.Value.Macs);
                                    if (kv.Value.Mac != null && !merged.Contains(kv.Value.Mac)) merged.Insert(0, kv.Value.Mac);
                                    macsLearned.Add(kv.Key);
                                }
                                else
                                {
                                    merged = Wol.Split(old);
                                    if (kv.Value.Mac != null && !merged.Contains(kv.Value.Mac)) merged.Insert(0, kv.Value.Mac);
                                }
                                string joined = Wol.Join(merged);
                                if (joined.Length > 0 && joined != (old ?? ""))
                                {
                                    macs[kv.Key] = joined;
                                    macChanged = true;
                                }
                            }
                        if (macChanged) Wol.Save(macs);
                        lastCheck = DateTime.Now;
                        checking = false;
                        SyncMonitors();
                        Rebuild();
                        SyncManagerList();
                        if (recheck) { recheck = false; CheckNow(); }
                    });
                }
                catch { }
            });
        }

        // ---------- Zeichnen ----------

        void DrawRow(object sender, DrawItemEventArgs e)
        {
            Theme t = Theme.Current;
            Graphics g = e.Graphics;
            using (SolidBrush bg = new SolidBrush(t.Card)) g.FillRectangle(bg, e.Bounds);
            if (e.Index < 0 || e.Index >= list.Items.Count) return;
            Row row = (Row)list.Items[e.Index];

            bool sel = (e.State & DrawItemState.Selected) != 0 && row.Note == null;
            bool hov = e.Index == list.HoverIndex && row.Note == null;
            Rectangle r = new Rectangle(e.Bounds.X + 1, e.Bounds.Y + 1, e.Bounds.Width - 2, e.Bounds.Height - 2);
            Ui.DrawSelection(g, r, sel, hov);
            Color bgc = sel ? t.Selected : hov ? t.Hover : t.Card;

            int xs, xc, xm, xu;
            Columns(e.Bounds.Width, out xs, out xc, out xm, out xu);
            Font f = Theme.ListFont ?? Font;
            Font small = Theme.MetaFont ?? Font;
            int y = r.Y, h = r.Height;

            if (row.Vm == null && row.Note == null)
            {
                // Server-Zeile: Pfeil, Name (fett), Anzahl VMs, Status
                ServerState st = StateOf(row.Server);
                bool open = st.Online && !collapsed.Contains(row.Server);
                string chevron = Theme.IconFont != null ? (open ? "\uE70D" : "\uE76C") : (open ? "▾" : "▸");
                TextRenderer.DrawText(g, chevron, Theme.IconFont ?? f, new Rectangle(r.X + Theme.S(4), y, Theme.S(14), h),
                    st.Online ? t.Muted : t.Pending, bgc, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                Font bold = Theme.ListBold ?? f;
                string shown = Aliases.Show(aliases, row.Server);
                int nameW = TextRenderer.MeasureText(g, shown, bold, Size.Empty, TextFormatFlags.NoPadding).Width;
                Ui.Text(g, shown, bold, new Rectangle(r.X + Indent, y, Math.Min(nameW + 2, xs - r.X - Indent - Theme.S(4)), h), t.Text, bgc, false);
                string real = shown != row.Server ? row.Server : null;     // echter Name/IP klein dahinter
                if (st.Vms != null || real != null)
                {
                    string info = real ?? "";
                    if (st.Vms != null)
                    {
                        List<VmInfo> vis = VisibleVms(row.Server, st.Vms);
                        int run = vis.Count(x => x.Running);
                        info += (info.Length > 0 ? "  ·  " : "") + vis.Count + (vis.Count == 1 ? " VM" : " VMs") + (run > 0 ? ", " + run + (run == 1 ? Lang.T(" läuft", " running") : Lang.T(" laufen", " running")) : "");
                    }
                    int ix = r.X + Indent + nameW + Theme.S(8);
                    if (ix < xs - Theme.S(20)) Ui.Text(g, info, small, new Rectangle(ix, y, xs - ix - Theme.S(4), h), t.Muted, bgc, false);
                }
                string state; Color sc;
                if (!st.Checked) { state = Lang.T("Prüfe ...", "Checking ..."); sc = t.Pending; }
                else if (st.Online) { state = "Online"; sc = t.Online; }
                else { state = "Offline"; sc = t.Offline; }
                int d = Theme.S(6);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (SolidBrush b = new SolidBrush(sc)) g.FillEllipse(b, xs + Theme.S(4), y + (h - d) / 2, d, d);
                g.SmoothingMode = SmoothingMode.None;
                Ui.Text(g, state, small, new Rectangle(xs + Theme.S(4) + d + Theme.S(5), y, ColStatus - d - Theme.S(9), h), sc, bgc, false);
                return;
            }

            if (row.Note != null)
            {
                Ui.Text(g, row.Note, small, new Rectangle(r.X + Indent, y, r.Width - Indent - Theme.S(6), h), t.Muted, bgc, false);
                return;
            }

            // VM-Zeile
            VmInfo vm = row.Vm;
            int nx = r.X + Indent;
            string up = vm.UptimeText;
            if (!Wide && up.Length > 0)
            {
                Ui.Text(g, vm.Name, f, new Rectangle(nx, y + Theme.S(1), xs - nx, h / 2), t.Text, bgc, false);
                Ui.Text(g, Lang.T("läuft seit ", "running for ") + up, small, new Rectangle(nx, y + h / 2, xs - nx, h / 2 - Theme.S(1)), t.Muted, bgc, false);
            }
            else Ui.Text(g, vm.Name, f, new Rectangle(nx, y, xs - nx, h), t.Text, bgc, false);
            Color stc = vm.Running ? t.Online : (vm.State == 3 ? t.Muted : vm.CanStart ? t.Warning : t.Accent);
            Ui.Text(g, vm.StateText, small, new Rectangle(xs + Theme.S(4), y, ColStatus - Theme.S(4), h), stc, bgc, false);
            Ui.Text(g, vm.CpuText, small, new Rectangle(xc, y, ColCpu - Theme.S(4), h), t.Text, bgc, true);
            Ui.Text(g, vm.MemoryText, small, new Rectangle(xm, y, ColMem - Theme.S(4), h), t.Text, bgc, true);
            if (Wide) Ui.Text(g, up, small, new Rectangle(xu, y, ColUp, h), t.Text, bgc, true);
        }

        // Ansicht (schmal / breit) anwenden
        void ApplyView(bool resize)
        {
            if (resize) SaveBounds(Wide);           // Größe der bisherigen Ansicht merken
            Wide = Theme.LoadWide();
            MinimumSize = new Size(Theme.S(Wide ? 640 : 380), Theme.S(320));
            if (resize && !LoadBounds(Wide))
            {
                ClientSize = new Size(Theme.S(Wide ? 780 : 440), ClientSize.Height);
                Rectangle wa = Screen.FromControl(this).WorkingArea;       // im Bildschirm halten
                if (Right > wa.Right) Left = Math.Max(wa.Left, wa.Right - Width);
            }
            header.Invalidate();
            Rebuild();
        }

        // Fenstergröße und -position je Ansicht (schmal/breit) in Einstellungen.txt
        static string BoundsKey(bool wide) { return wide ? "Fenster.Breit" : "Fenster.Schmal"; }

        void SaveBounds(bool wide)
        {
            try
            {
                Rectangle b = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
                if (b.Width <= 0 || b.Height <= 0) return;
                Theme.Set(BoundsKey(wide), b.X + "," + b.Y + "," + b.Width + "," + b.Height + "," +
                          (WindowState == FormWindowState.Maximized ? "max" : "normal"));
            }
            catch { }
        }

        bool LoadBounds(bool wide)
        {
            try
            {
                string[] p = Theme.Get(BoundsKey(wide), "").Split(',');
                if (p.Length < 4) return false;
                Rectangle r = new Rectangle(int.Parse(p[0]), int.Parse(p[1]), int.Parse(p[2]), int.Parse(p[3]));
                r.Width = Math.Max(r.Width, MinimumSize.Width);
                r.Height = Math.Max(r.Height, MinimumSize.Height);
                // nur übernehmen, wenn das Fenster auf einem vorhandenen Bildschirm sichtbar ist
                if (!Screen.AllScreens.Any(sc => sc.WorkingArea.IntersectsWith(r))) return false;
                StartPosition = FormStartPosition.Manual;
                WindowState = FormWindowState.Normal;
                Bounds = r;
                if (p.Length > 4 && p[4] == "max") WindowState = FormWindowState.Maximized;
                return true;
            }
            catch { return false; }
        }

        // Server-Zeilen normal hoch, laufende VMs mit Betriebszeit zweizeilig (schmale Ansicht),
        // alle anderen VMs und Hinweise flach, damit mehr Einträge sichtbar sind
        static int RowHeight(Row r)
        {
            if (r.Note != null) return Theme.S(Wide ? 24 : 22);
            if (r.Vm == null) return Theme.S(Wide ? 30 : 28);
            if (!Wide && r.Vm.UptimeText.Length > 0) return Theme.S(34);
            return Theme.S(Wide ? 26 : 22);
        }

        // ---------- Bedienung ----------

        void Toggle(string server)
        {
            if (!StateOf(server).Online) return;
            if (!collapsed.Remove(server)) collapsed.Add(server);
            Rebuild();
        }

        void ListMouseDown(object sender, MouseEventArgs e)
        {
            int i = list.IndexFromPoint(e.Location);
            if (i < 0 || i >= list.Items.Count) return;
            Row row = (Row)list.Items[i];
            if (e.Button == MouseButtons.Right)
            {
                list.SelectedIndex = i;
                if (row.Vm != null) ShowVmMenu(row, e.Location);
                else if (row.Note == null) ShowServerMenu(row, e.Location);
            }
            else if (e.Button == MouseButtons.Left && row.Vm == null && row.Note == null && e.Clicks == 1 && e.X < Theme.S(34))
                Toggle(row.Server);
        }

        void ListDoubleClick(object sender, MouseEventArgs e)
        {
            int i = list.IndexFromPoint(e.Location);
            if (i < 0 || i >= list.Items.Count) return;
            Row row = (Row)list.Items[i];
            if (row.Vm != null) ConnectVm(row);
            else if (row.Note == null) Toggle(row.Server);
        }

        void ListKeyDown(object sender, KeyEventArgs e)
        {
            Row row = Selected;
            if (row == null) return;
            if (e.KeyCode == Keys.Enter)
            {
                if (row.Vm != null) ConnectVm(row); else if (row.Note == null) Toggle(row.Server);
                e.Handled = true;
            }
            else if ((e.KeyCode == Keys.Left && row.Vm == null && !collapsed.Contains(row.Server)) ||
                     (e.KeyCode == Keys.Right && row.Vm == null && collapsed.Contains(row.Server)))
            {
                Toggle(row.Server);
                e.Handled = true;
            }
            else if ((e.KeyCode == Keys.Apps || (e.KeyCode == Keys.F10 && e.Shift)) && row.Note == null)
            {
                Rectangle b = list.GetItemRectangle(list.SelectedIndex);
                if (row.Vm != null) ShowVmMenu(row, new Point(b.X + Theme.S(40), b.Bottom));
                else ShowServerMenu(row, new Point(b.X + Theme.S(40), b.Bottom));
                e.Handled = true;
            }
        }

        // Rechtsklick auf einen Server: Wake-on-LAN, MAC-Adresse eintragen
        void ShowServerMenu(Row row, Point at)
        {
            Theme t = Theme.Current;
            ServerState st = StateOf(row.Server);
            string mac;
            bool hasMac = macs.TryGetValue(row.Server, out mac);
            bool local = Hv.IsLocal(row.Server);
            string state = !st.Checked ? Lang.T("wird geprüft", "checking") : st.Online ? "Online" : "Offline";
            ContextMenuStrip m = Ui.Menu();
            string shownName = Aliases.Show(aliases, row.Server);
            m.Items.Add(Ui.MenuNote(shownName + (shownName != row.Server ? " (" + row.Server + ")" : "") + "  ·  " + state, true));

            if (local)
            {
                m.Items.Add(Item(Lang.T("Aufwecken", "Wake up"), "\uE7E8", t, false, null));
                m.Items.Add(Ui.MenuNote(Lang.T("Nicht möglich – das ist dieser PC", "Not possible – this is this PC"), false));
            }
            else
            {
                string mac0 = mac;
                m.Items.Add(Item(Lang.T("Aufwecken", "Wake up"), "\uE7E8", t, hasMac && !st.Online, delegate { Wake(row.Server, mac0); }));
                ToolStripMenuItem note = Ui.MenuNote(!hasMac ? Lang.T("MAC-Adresse noch unbekannt", "MAC address not known yet")
                                       : st.Online ? Lang.T("Läuft bereits  ·  MAC ", "Already running  ·  MAC ") + Wol.Short(mac)
                                       : Wol.Split(mac).Count > 1 ? Lang.T("Weckruf an ", "Wake-up to ") + Wol.Split(mac).Count + Lang.T(" Netzwerkkarten", " network adapters")
                                       : "MAC " + mac, false);
                m.Items.Add(note);
                if (hasMac && Wol.Split(mac).Count > 1) Ui.HoverTip(m, note, Ui.MacLines(mac), list);
                m.Items.Add(new ToolStripSeparator());
                m.Items.Add(Item(Lang.T("Neu starten", "Restart"), "\uE777", t, st.Online, delegate { ServerPower(row.Server, true); }));
                m.Items.Add(Item(Lang.T("Herunterfahren", "Shut down"), "\uE7E8", t, st.Online, delegate { ServerPower(row.Server, false); }));
                m.Items.Add(new ToolStripSeparator());
                m.Items.Add(Item(hasMac ? Lang.T("MAC-Adresse ändern …", "Change MAC address …") : Lang.T("MAC-Adresse eintragen …", "Enter MAC address …"), "\uE839", t, true,
                    delegate { EditMac(row.Server); }));
            }
            if (local) m.Items.Add(new ToolStripSeparator());
            m.Items.Add(Item(Lang.T("Anzeigename ändern …", "Change display name …"), "\uE8AC", t, true, delegate { EditAlias(row.Server); }));
            m.Show(list, at);
        }

        void EditAlias(string server)
        {
            string cur;
            aliases.TryGetValue(server, out cur);
            using (InputForm f = new InputForm(Lang.T("Anzeigename", "Display name"), Lang.T("Anzeigename für ", "Display name for ") + server + Lang.T(" (nur zur Anzeige in dieser Liste).\r\nLeer lassen, um wieder \"", " (only shown in this list).\r\nLeave empty to show \"") + server + Lang.T("\" anzuzeigen.", "\" again."),
                       cur, Lang.T("z. B. Büro-PC", "e.g. Office PC"), v => null))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
                string v = Aliases.Clean(f.Input.Box.Text);
                if (v.Length == 0 || v.Equals(server, StringComparison.OrdinalIgnoreCase)) aliases.Remove(server); else aliases[server] = v;
                Aliases.Save(aliases);
                Repair.Log(Lang.T("Anzeigename ", "Display name ") + server + ": " + (aliases.ContainsKey(server) ? aliases[server] : Lang.T("entfernt", "removed")));
                Rebuild();
                list.Invalidate();
            }
        }

        void EditMac(string server)
        {
            string mac;
            macs.TryGetValue(server, out mac);
            using (InputForm f = new InputForm(Lang.T("MAC-Adresse", "MAC address"), Lang.T("MAC-Adresse(n) von ", "MAC address(es) of ") + server + Lang.T(" für Wake-on-LAN, mehrere mit Komma trennen.\r\nLeer lassen, um sie zu entfernen.", " for Wake-on-LAN, separate several with commas.\r\nLeave empty to remove."),
                       mac, "z. B. 00-15-5D-01-02-03",
                       v => v.Trim().Length == 0 ? null : (Wol.Split(v).Count == 0 ? Lang.T("Keine gültige MAC-Adresse gefunden.", "No valid MAC address found.") : Wol.Validate(v))))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
                string v = f.Input.Box.Text.Trim();
                if (v.Length == 0) macs.Remove(server); else macs[server] = Wol.Join(Wol.Split(v));
                Wol.Save(macs);
                Repair.Log(Lang.T("MAC-Adresse ", "MAC address ") + server + ": " + (v.Length == 0 ? Lang.T("entfernt", "removed") : macs[server]));
                Rebuild();
            }
        }

        void Wake(string server, string mac)
        {
            busyText = Lang.T("Sende Weckruf an ", "Sending wake-up to ") + server + " ...";
            UpdateStatus();
            ThreadPool.QueueUserWorkItem(delegate
            {
                string err = Wol.Send(mac);
                Repair.Log("Wake-on-LAN " + server + " (" + mac + ")" + (err == null ? Lang.T(": gesendet", ": sent") : ": " + err));
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        if (err != null)
                        {
                            busyText = null;
                            UpdateStatus();
                            MessageBox.Show(this, Lang.T("Weckruf an ", "Wake-up to ") + server + Lang.T(" fehlgeschlagen:\r\n\r\n", " failed:\r\n\r\n") + err, Text,
                                MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            return;
                        }
                        busyText = Lang.T("Weckruf an ", "Wake-up to ") + server + Lang.T(" gesendet", " sent");
                        tips.SetToolTip(lblStatus, server + Lang.T(" erscheint, sobald er hochgefahren ist.", " appears as soon as it has started."));
                        UpdateStatus();
                        System.Windows.Forms.Timer once = new System.Windows.Forms.Timer();
                        once.Interval = 8000;
                        once.Tick += delegate { once.Stop(); once.Dispose(); busyText = null; UpdateStatus(); };
                        once.Start();
                    });
                }
                catch { }
            });
        }

        void ShowVmMenu(Row row, Point at)
        {
            Theme t = Theme.Current;
            VmInfo vm = row.Vm;
            ContextMenuStrip m = Ui.Menu();
            m.Items.Add(Ui.MenuNote(vm.Name + "  ·  " + vm.StateText, true));

            ToolStripMenuItem start = Item(Lang.T("Starten", "Start"), "\uE768", t, vm.CanStart, delegate { VmAction(row, "start"); });
            ToolStripMenuItem stop = Item(Lang.T("Herunterfahren", "Shut down"), "\uE7E8", t, vm.Running, delegate { VmAction(row, "shutdown"); });
            ToolStripMenuItem restart = Item(Lang.T("Neu starten", "Restart"), "\uE777", t, vm.Running, delegate { VmAction(row, "reboot"); });
            ToolStripMenuItem connect = Item(Lang.T("Verbinden", "Connect"), "\uE8A7", t, true, delegate { ConnectVm(row); });
            connect.Font = new Font(m.Font, FontStyle.Bold);
            m.Items.Add(connect);
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(start);
            m.Items.Add(stop);
            m.Items.Add(restart);
            m.Show(list, at);
        }

        static ToolStripMenuItem Item(string text, string glyph, Theme t, bool enabled, EventHandler click)
        {
            ToolStripMenuItem i = new ToolStripMenuItem(text);
            i.Image = Ui.GlyphImage(glyph, enabled ? t.Text : t.Muted);
            i.Enabled = enabled;
            i.Padding = new Padding(Theme.S(4), Theme.S(5), Theme.S(16), Theme.S(5));
            if (click != null) i.Click += click;
            return i;
        }

        void ConnectVm(Row row)
        {
            string err = Hv.Connect(row.Server, row.Vm.Id);
            if (err != null)
                MessageBox.Show(this, Lang.T("Verbinden fehlgeschlagen:\r\n\r\n", "Connect failed:\r\n\r\n") + err, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        // Ganzen Server neu starten / herunterfahren
        void ServerPower(string server, bool reboot)
        {
            ServerState st = StateOf(server);
            int running = st.Vms == null ? 0 : st.Vms.Count(v => v.Running);
            string what = reboot ? Lang.T("neu starten", "restart") : Lang.T("herunterfahren", "shut down");
            string vmText = running == 0 ? Lang.T("Auf dem Server läuft keine VM.", "No VM is running on the server.")
                : (running == 1 ? Lang.T("Auf dem Server läuft 1 VM.", "1 VM is running on the server.") : Lang.T("Auf dem Server laufen ", "VMs running on the server: ") + running + Lang.T(" VMs.", ".")) +
                  Lang.T("\r\nHyper-V behandelt sie nach ihrer automatischen Stopp-Aktion (speichern oder herunterfahren).", "\r\nHyper-V handles them according to their automatic stop action (save or shut down).");
            if (MessageBox.Show(this, Lang.T("Server " + server + " jetzt " + what + "?", "Server " + server + ": " + what + " now?") + "\r\n\r\n" + vmText +
                    Lang.T("\r\nOffene Programme und Anmeldungen auf dem Server werden ohne Rückfrage beendet.", "\r\nOpen programs and sessions on the server will be closed without asking."), Text,
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return;
            busyText = (reboot ? Lang.T("Starte neu: ", "Restarting: ") : Lang.T("Fahre herunter: ", "Shutting down: ")) + server + " ...";
            UpdateStatus();
            ThreadPool.QueueUserWorkItem(delegate
            {
                string err = Hv.PowerServer(server, reboot);
                Repair.Log("Server " + (reboot ? Lang.T("Neustart ", "Restart ") : Lang.T("Herunterfahren ", "Shutdown ")) + server + (err == null ? ": OK" : ": " + err));
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        busyText = null;
                        UpdateStatus();
                        if (err != null)
                            MessageBox.Show(this, server + Lang.T(" konnte nicht ", " could not be ") + (reboot ? Lang.T("neu gestartet", "restarted") : Lang.T("heruntergefahren", "shut down")) + Lang.T(" werden.\r\n\r\n", ".\r\n\r\n") + err, Text,
                                MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        CheckNow();
                    });
                }
                catch { }
            });
        }

        void VmAction(Row row, string action)
        {
            VmInfo vm = row.Vm;
            string server = row.Server;
            if (action != "start")
            {
                string what = action == "reboot" ? Lang.T("neu starten", "restart") : Lang.T("herunterfahren", "shut down");
                if (MessageBox.Show(this, Lang.T("VM \"" + vm.Name + "\" auf " + server + " " + what + "?", "VM \"" + vm.Name + "\" on " + server + ": " + what + "?"), Text,
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                    return;
            }
            string label = action == "start" ? Lang.T("Starte", "Starting") : action == "reboot" ? Lang.T("Starte neu:", "Restarting:") : Lang.T("Fahre herunter:", "Shutting down:");
            busyText = label + " " + vm.Name + " ...";
            UpdateStatus();
            ThreadPool.QueueUserWorkItem(delegate
            {
                string err = action == "start" ? Hv.Start(server, vm.Id) : Hv.Shutdown(server, vm.Id, action == "reboot");
                Repair.Log("VM " + action + " " + server + "\\" + vm.Name + (err == null ? ": OK" : ": " + err));
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        busyText = null;
                        UpdateStatus();
                        if (err != null)
                            MessageBox.Show(this, "\"" + vm.Name + Lang.T("\": Aktion fehlgeschlagen.\r\n\r\n", "\": action failed.\r\n\r\n") + err, Text,
                                MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        CheckNow();
                        System.Windows.Forms.Timer once = new System.Windows.Forms.Timer();
                        once.Interval = 4000;
                        once.Tick += delegate { once.Stop(); once.Dispose(); CheckNow(); };
                        once.Start();
                    });
                }
                catch { }
            });
        }

        void OpenSettings()
        {
            Dictionary<string, List<VmInfo>> known = new Dictionary<string, List<VmInfo>>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, ServerState> kv in states) if (kv.Value.Vms != null) known[kv.Key] = kv.Value.Vms;
            using (SettingsForm f = new SettingsForm(servers, known))
            {
                if (f.ShowDialog(this) == DialogResult.OK)
                {
                    if (f.LanguageChanged)
                    {
                        // Neue Sprache: Programm neu starten (alle Texte werden beim Start gesetzt)
                        SaveBounds(Wide);
                        Repair.Log("Sprache geändert: " + Lang.Setting);
                        Application.Restart();
                        return;
                    }
                    macs = Wol.Load();
                    hidden = HiddenVms.Load();
                    aliases = Aliases.Load();
                    if (Theme.LoadDark() != Theme.Current.Dark) { Theme.Current = Theme.Make(Theme.LoadDark()); ApplyTheme(); }
                    ApplyView(Wide != Theme.LoadWide());
                    LoadServers();
                    CheckNow();
                }
            }
        }
    }

    // Karte im Stil der Windows-11-Einstellungen: Symbol, Titel, Beschreibung, rechts ein Element
    class SettingCard : Panel
    {
        public string Glyph, Title, Description, Trail;
        public Control Accessory;
        bool clickable, hover;

        public SettingCard(string glyph, string title, string description, Control right, string trail)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                     ControlStyles.ResizeRedraw, true);
            Glyph = glyph; Title = title; Description = description; Accessory = right; Trail = trail;
            clickable = right == null;
            Height = Theme.S(56);
            Margin = new Padding(0, 0, 0, Theme.S(3));
            if (clickable) Cursor = Cursors.Hand;
            if (right != null) Controls.Add(right);
        }

        protected override void OnMouseEnter(EventArgs e) { if (clickable) { hover = true; Invalidate(); } base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (Accessory != null)
            {
                Size sz = Accessory.Size;
                Accessory.Location = new Point(Width - Theme.S(14) - sz.Width, (Height - sz.Height) / 2);
            }
        }

        public void ApplyTheme()
        {
            BackColor = Theme.Current.Card;      // Hintergrund für das Element rechts
            Invalidate(true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme t = Theme.Current;
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : t.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color fill = hover ? t.ControlHover : t.Card;
            using (GraphicsPath p = Theme.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Theme.S(6)))
            {
                using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, p);
                using (Pen pen = new Pen(t.CardBorder)) g.DrawPath(pen, p);
            }
            g.SmoothingMode = SmoothingMode.None;
            int x = Theme.S(14);
            if (Theme.IconFont != null && Glyph != null)
            {
                using (Font big = new Font(Theme.IconFont.FontFamily, 13f))
                    TextRenderer.DrawText(g, Glyph, big, new Rectangle(x, 0, Theme.S(20), Height), t.Text, fill,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                x += Theme.S(34);
            }
            int right = Accessory != null ? Accessory.Width + Theme.S(24) : Theme.S(40);
            int w = Width - x - right;
            Ui.Text(g, Title, Theme.UiFont, new Rectangle(x, Theme.S(9), w, Theme.S(20)), t.Text, fill, false);
            Ui.Text(g, Description, Theme.MetaFont, new Rectangle(x, Theme.S(29), w, Theme.S(18)), t.Muted, fill, false);
            if (Accessory == null && Trail != null)
            {
                if (Theme.IconFont != null)
                    TextRenderer.DrawText(g, Trail, Theme.IconFont, new Rectangle(Width - Theme.S(34), 0, Theme.S(20), Height), t.Muted, fill,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                else
                    TextRenderer.DrawText(g, "›", Theme.UiFont, new Rectangle(Width - Theme.S(34), 0, Theme.S(20), Height), t.Muted, fill,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }
    }

    // ======================================================================
    // Einstellungen: Server, Wake-on-LAN, ausgeblendete VMs, Ansicht, Protokoll
    // ======================================================================
    class SettingsForm : Form
    {
        TableLayoutPanel root = new TableLayoutPanel();
        Label lblServers = new Label();
        Label lblMore = new Label();
        FluentInput input = new FluentInput();
        FluentCard card = new FluentCard();
        FluentList list = new FluentList();
        FluentButton btnAdd = new FluentButton(Lang.T("Hinzufügen", "Add"), "\uE710", FluentButton.Kinds.Standard);
        FluentButton btnUp = new FluentButton("", "\uE74A", FluentButton.Kinds.Subtle);
        FluentButton btnDown = new FluentButton("", "\uE74B", FluentButton.Kinds.Subtle);
        FluentButton btnRemove = new FluentButton("", "\uE74D", FluentButton.Kinds.Subtle);
        FluentButton btnCancel = new FluentButton(Lang.T("Abbrechen", "Cancel"), null, FluentButton.Kinds.Standard);
        FluentButton btnSave = new FluentButton(Lang.T("Speichern", "Save"), "\uE74E", FluentButton.Kinds.Accent);
        FluentButton btnMac = new FluentButton("", "\uE839", FluentButton.Kinds.Subtle);
        FluentButton btnAlias = new FluentButton("", "\uE8AC", FluentButton.Kinds.Subtle);
        Label lblShow = new Label();
        FluentToggle chkWide = new FluentToggle("");
        SettingCard cardHide, cardWide, cardLog, cardGit, cardBackup, cardTool, cardLang;
        FluentButton btnLang = new FluentButton("", "\uE774", FluentButton.Kinds.Standard);
        string pendingLang;
        public bool LanguageChanged;
        FluentButton btnBackup = new FluentButton(Lang.T("Sichern …", "Back up …"), "\uE74E", FluentButton.Kinds.Standard);
        FluentButton btnRestore = new FluentButton(Lang.T("Wiederherstellen …", "Restore …"), "\uE896", FluentButton.Kinds.Standard);
        bool? pendingDark;      // Design aus einer Sicherung, wird beim Speichern übernommen
        const string GitHubUser = "kulmi84";
        const string GitHubRepo = "Hyper-V-Serverliste";
        ToolTip tips = new ToolTip();

        Dictionary<string, string> macs = Wol.Load();
        Dictionary<string, string> hidden = HiddenVms.Load();
        Dictionary<string, string> aliases = Aliases.Load();
        Dictionary<string, List<VmInfo>> known;
        bool aliasDirty;
        bool dirty, macsDirty, hiddenDirty;     // Serverliste / MAC-Adressen / ausgeblendete VMs geändert
        bool startWide;

        TextBox txtName { get { return input.Box; } }

        public SettingsForm(List<string> servers, Dictionary<string, List<VmInfo>> known)
        {
            this.known = known;
            Text = Lang.T("Einstellungen", "Settings");
            Font = Theme.UiFont;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(Theme.S(520), Theme.S(866));
            MinimumSize = new Size(Theme.S(440), Theme.S(600));
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            MaximizeBox = false;
            KeyPreview = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            root.Dock = DockStyle.Fill;
            root.Padding = new Padding(Theme.S(16), Theme.S(8), Theme.S(16), Theme.S(14));
            root.ColumnCount = 1;
            root.RowCount = 13;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));          // 0 "Server"
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));          // 1 Eingabe
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));     // 2 Liste + Symbol-Buttons
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));          // 3 Lang.T("Anzeige", "Display")
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));          // 4 VMs ausblenden
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));          // 5 Breite Ansicht
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));          // 6 "Info"
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));          // 7 Sichern / Wiederherstellen
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));          // 8 Server ohne Domäne (PowerShell-Tool)
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));          // 9 Protokoll
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));          // 10 GitHub
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));          // 11 Abbrechen / Speichern
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));          // 12 (Reserve)
            Controls.Add(root);

            Font section = new Font(Theme.HeadFont.FontFamily, 11.5f, Theme.HeadFont.Style);
            lblServers.Text = "Server";
            lblServers.Font = section;
            lblServers.AutoSize = true;
            lblServers.Margin = new Padding(0, 0, 0, Theme.S(8));
            root.Controls.Add(lblServers, 0, 0);

            // Eingabe + Hinzufügen (gleich hoch)
            TableLayoutPanel top = Ui.Grid(2);
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            input.Height = Theme.S(32);
            input.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            input.Margin = new Padding(0, 0, Theme.S(8), 0);
            Ui.Cue(txtName, Lang.T("Servername, z. B. HV-SERVER01", "Server name, e.g. HV-SERVER01"));
            top.Controls.Add(input, 0, 0);
            btnAdd.AutoSize = true;
            btnAdd.Margin = new Padding(0);
            btnAdd.Click += delegate { AddServer(); };
            top.Controls.Add(btnAdd, 1, 0);
            top.Margin = new Padding(0, 0, 0, Theme.S(8));
            root.Controls.Add(top, 0, 1);

            // Liste + Server-Aktionen rechts daneben (Nach oben, Nach unten, MAC-Adresse, Entfernen)
            TableLayoutPanel mid = new TableLayoutPanel();
            mid.ColumnCount = 2;
            mid.RowCount = 1;
            mid.Dock = DockStyle.Fill;
            mid.Margin = new Padding(0);
            mid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            mid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            mid.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            card.Dock = DockStyle.Fill;
            card.Padding = new Padding(Theme.S(3));
            card.Margin = new Padding(0);
            list.ItemHeight = Theme.S(32);
            list.DrawItem += DrawServer;
            // Mit der Maus über einem Server: alle MAC-Adressen anzeigen
            ToolTip macTip = Ui.MakeTip();
            string macTipText = null;
            list.MouseMove += delegate (object s2, MouseEventArgs e2)
            {
                int i = list.IndexFromPoint(e2.Location);
                string text = null, m2;
                if (i >= 0 && i < list.Items.Count && list.GetItemRectangle(i).Contains(e2.Location)
                    && macs.TryGetValue((string)list.Items[i], out m2) && Wol.Split(m2).Count > 1)
                    text = Ui.MacLines(m2);
                if (text == macTipText) return;
                macTipText = text;
                if (text == null) { macTip.SetToolTip(list, null); macTip.Hide(list); return; }
                Rectangle ir = list.GetItemRectangle(i);
                try
                {
                    macTip.SetToolTip(list, text);
                    macTip.Show(text, list, ir.Right - Theme.S(160), ir.Bottom + Theme.S(2));
                }
                catch { }
            };
            list.MouseLeave += delegate { macTipText = null; macTip.SetToolTip(list, null); macTip.Hide(list); };
            FormClosed += delegate { macTip.Dispose(); };
            list.KeyDown += (s, e) => { if (e.KeyCode == Keys.Delete) RemoveSelected(); };
            foreach (string s in servers) list.Items.Add(s);
            if (list.Items.Count > 0) list.SelectedIndex = 0;
            card.Controls.Add(list);
            mid.Controls.Add(card, 0, 0);
            FlowLayoutPanel side = new FlowLayoutPanel();
            side.FlowDirection = FlowDirection.TopDown;
            side.AutoSize = true;
            side.WrapContents = false;
            side.Margin = new Padding(Theme.S(6), 0, 0, 0);
            if (Theme.IconFont == null) { btnUp.Text = Lang.T("Hoch", "Up"); btnDown.Text = Lang.T("Runter", "Down"); btnAlias.Text = "Name"; btnMac.Text = "MAC"; btnRemove.Text = Lang.T("Entf.", "Del"); }
            foreach (FluentButton b in new[] { btnUp, btnDown, btnAlias, btnMac, btnRemove })
            {
                b.Small = true;
                b.AutoSize = true;
                b.Margin = new Padding(0, 0, 0, Theme.S(2));
                side.Controls.Add(b);
            }
            btnAlias.Margin = new Padding(0, Theme.S(10), 0, Theme.S(2));     // etwas Abstand zu den Pfeilen
            btnRemove.Margin = new Padding(0, Theme.S(10), 0, 0);
            tips.SetToolTip(btnUp, Lang.T("Nach oben", "Move up"));
            tips.SetToolTip(btnDown, Lang.T("Nach unten", "Move down"));
            tips.SetToolTip(btnRemove, Lang.T("Entfernen (Entf)", "Remove (Del)"));
            btnUp.Click += delegate { MoveItem(-1); };
            btnDown.Click += delegate { MoveItem(1); };
            btnMac.Click += delegate { EditMac(); };
            btnAlias.Click += delegate { EditAlias(); };
            tips.SetToolTip(btnAlias, Lang.T("Anzeigenamen ändern (z. B. Name statt IP-Adresse)", "Change display name (e.g. a name instead of an IP address)"));
            list.DoubleClick += delegate { EditAlias(); };
            btnRemove.Click += delegate { RemoveSelected(); };
            mid.Controls.Add(side, 1, 0);
            root.Controls.Add(mid, 0, 2);

            // Anzeige
            lblShow.Text = Lang.T("Anzeige", "Display");
            lblShow.Font = section;
            lblShow.AutoSize = true;
            lblShow.Margin = new Padding(0, Theme.S(16), 0, Theme.S(8));
            root.Controls.Add(lblShow, 0, 3);

            cardHide = new SettingCard("\uED1A", Lang.T("VMs ausblenden", "Hide VMs"), "", null, "\uE76C");
            cardHide.Click += delegate { PickVms(); };

            startWide = Theme.LoadWide();
            chkWide.Checked = startWide;
            chkWide.Size = new Size(Theme.S(44), Theme.S(24));
            cardWide = new SettingCard("\uE740", Lang.T("Breite Ansicht", "Wide view"), Lang.T("Alle Spalten wie im Hyper-V-Manager", "All columns like in Hyper-V Manager"), chkWide, null);

            // Sprache: Automatisch / Deutsch / English
            btnLang.Small = true;
            btnLang.Text = Lang.Label(Lang.Setting);
            btnLang.Size = new Size(Theme.S(150), btnLang.GetPreferredSize(Size.Empty).Height);
            btnLang.Click += delegate
            {
                ContextMenuStrip m = Ui.Menu();
                string cur = pendingLang ?? Lang.Setting;
                foreach (string opt in new[] { "Auto", "Deutsch", "English" })
                {
                    string o = opt;
                    ToolStripMenuItem it = new ToolStripMenuItem(Lang.Label(o));
                    it.Checked = cur.Equals(o, StringComparison.OrdinalIgnoreCase);
                    it.Click += delegate { pendingLang = o; btnLang.Text = Lang.Label(o); btnLang.Invalidate(); };
                    m.Items.Add(it);
                }
                m.Show(btnLang, new Point(0, btnLang.Height));
            };
            cardLang = new SettingCard("\uE774", "Sprache · Language",
                Lang.T("Automatisch: nach der Windows-Sprache", "Automatic: follows the Windows language"), btnLang, null);

            // Info
            lblMore.Text = Lang.T("Sicherung, Werkzeuge und Info", "Backup, tools and info");
            lblMore.Font = section;
            lblMore.AutoSize = true;
            lblMore.Margin = new Padding(0, Theme.S(16), 0, Theme.S(8));

            cardTool = new SettingCard("\uE90F", Lang.T("Server ohne Domäne einrichten", "Set up servers outside the domain"), Lang.T("PowerShell-Tool: TrustedHosts, WinRM, gespiegeltes Konto", "PowerShell tool: TrustedHosts, WinRM, mirrored account"), null, "\uE8A7");
            cardTool.Click += delegate
            {
                string err = PsTool.Start();
                if (err != null) MessageBox.Show(this, Lang.T("Das PowerShell-Tool konnte nicht gestartet werden:\r\n\r\n", "The PowerShell tool could not be started:\r\n\r\n") + err, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            };
            tips.SetToolTip(cardTool, Lang.T("Startet das Hyper-V Tool (PowerShell) für Server außerhalb der Domäne", "Starts the Hyper-V Tool (PowerShell) for servers outside the domain"));

            cardLog = new SettingCard("\uE7C3", Lang.T("Protokoll", "Log"), Lang.T("Abgleich, Weckrufe, VM- und Server-Aktionen", "Sync, wake-ups, VM and server actions"), null, "\uE8A7");
            cardLog.Click += delegate { OpenLog(); };

            Version v = Assembly.GetExecutingAssembly().GetName().Version;
            cardGit = new SettingCard("\uE943", "GitHub  ·  " + GitHubUser,
                "github.com/" + GitHubUser + "/" + GitHubRepo + "  ·  Version " + v.Major + "." + v.Minor, null, "\uE8A7");
            cardGit.Click += delegate
            {
                try { Process.Start("https://github.com/" + GitHubUser + "/" + GitHubRepo); }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            };
            tips.SetToolTip(cardGit, Lang.T("Repository im Browser öffnen", "Open repository in browser"));

            // Sichern / Wiederherstellen: zwei Buttons rechts in der Karte
            FlowLayoutPanel backupButtons = new FlowLayoutPanel();
            backupButtons.AutoSize = true;
            backupButtons.WrapContents = false;
            backupButtons.Margin = new Padding(0);
            foreach (FluentButton b in new[] { btnBackup, btnRestore })
            {
                b.Small = true;
                b.Size = b.GetPreferredSize(Size.Empty);
                b.Margin = new Padding(Theme.S(6), 0, 0, 0);
                backupButtons.Controls.Add(b);
            }
            backupButtons.Size = backupButtons.GetPreferredSize(Size.Empty);
            btnBackup.Click += delegate { Backup(); };
            btnRestore.Click += delegate { Restore(); };
            cardBackup = new SettingCard("\uE8F7", Lang.T("Einstellungen sichern", "Back up settings"), Lang.T("Für einen anderen PC", "For another PC"), backupButtons, null);
            tips.SetToolTip(btnBackup, Lang.T("Serverliste, MAC-Adressen, ausgeblendete VMs und Ansicht in eine Datei sichern", "Save server list, MAC addresses, hidden VMs and view to a file"));
            tips.SetToolTip(btnRestore, Lang.T("Sicherung einlesen; danach mit Speichern übernehmen", "Load a backup; apply it with Save"));

            foreach (SettingCard c in new[] { cardHide, cardWide, cardLang, cardBackup, cardTool, cardLog, cardGit }) { c.Dock = DockStyle.Fill; c.Height = Theme.S(52); }
            root.Controls.Add(cardHide, 0, 4);
            root.Controls.Add(cardWide, 0, 5);
            root.Controls.Add(cardLang, 0, 6);
            root.Controls.Add(lblMore, 0, 7);
            root.Controls.Add(cardBackup, 0, 8);
            root.Controls.Add(cardTool, 0, 9);
            root.Controls.Add(cardLog, 0, 10);
            root.Controls.Add(cardGit, 0, 11);

            // Abbrechen / Speichern (rechts, mit Abstand)
            TableLayoutPanel bottom = Ui.Grid(3);
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bottom.Margin = new Padding(0, Theme.S(16), 0, 0);
            btnSave.AutoSize = btnCancel.AutoSize = false;
            btnSave.Size = btnCancel.Size = new Size(Theme.S(120), Theme.S(32));
            btnCancel.Margin = new Padding(0, 0, Theme.S(8), 0);
            btnSave.Margin = new Padding(0);
            btnSave.Click += delegate { if (Save()) { DialogResult = DialogResult.OK; Close(); } };
            btnCancel.Click += delegate { Close(); };
            bottom.Controls.Add(btnCancel, 1, 0);
            bottom.Controls.Add(btnSave, 2, 0);
            root.Controls.Add(bottom, 0, 12);

            AcceptButton = btnAdd;
            txtName.Enter += delegate { AcceptButton = btnAdd; };
            list.Enter += delegate { AcceptButton = null; };
            list.SelectedIndexChanged += delegate { UpdateCards(); };
            KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) { Close(); e.Handled = true; } };
            FormClosing += (s, e) =>
            {
                if (DialogResult == DialogResult.OK || (!dirty && !macsDirty && !hiddenDirty && !aliasDirty && pendingDark == null && pendingLang == null && chkWide.Checked == startWide)) return;
                DialogResult r = MessageBox.Show(this, Lang.T("Änderungen speichern?", "Save changes?"), Text,
                    MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                if (r == DialogResult.Cancel) e.Cancel = true;
                else if (r == DialogResult.Yes)
                {
                    if (Save()) DialogResult = DialogResult.OK; else e.Cancel = true;
                }
            };

            Theme t = Theme.Current;
            BackColor = t.Bg;
            ForeColor = t.Text;
            Ui.Back(root, t.Bg);
            card.BackColor = t.Bg;
            list.ApplyTheme();
            lblServers.ForeColor = lblMore.ForeColor = lblShow.ForeColor = t.Text;
            input.ApplyTheme();
            foreach (SettingCard c in new[] { cardHide, cardWide, cardLang, cardBackup, cardTool, cardLog, cardGit }) c.ApplyTheme();
            backupButtons.BackColor = t.Card;
            UpdateCards();
            Shown += delegate { txtName.Focus(); };
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Ui.Caption(this);
        }

        void UpdateCards()
        {
            string server = list.SelectedItem as string;
            string mac;
            bool local = server != null && Hv.IsLocal(server);
            btnMac.Enabled = server != null && !local;
            tips.SetToolTip(btnMac, server == null ? Lang.T("MAC-Adresse (Wake-on-LAN)", "MAC address (Wake-on-LAN)")
                : local ? server + Lang.T(" ist dieser PC – kein Aufwecken nötig", " is this PC – no wake-up needed")
                : macs.TryGetValue(server, out mac) ? Lang.T("MAC-Adresse von ", "MAC address of ") + server + Lang.T(" ändern (", " – change (") + mac + ")"
                : Lang.T("MAC-Adresse von ", "MAC address of ") + server + Lang.T(" für Wake-on-LAN eintragen", " – enter for Wake-on-LAN"));
            int n = hidden.Count;
            cardHide.Description = n == 0 ? Lang.T("Keine VM ausgeblendet", "No VM hidden") : n == 1 ? Lang.T("1 VM ausgeblendet", "1 VM hidden") : n + Lang.T(" VMs ausgeblendet", " VMs hidden");
            cardHide.Invalidate();
        }

        void DrawServer(object sender, DrawItemEventArgs e)
        {
            Theme t = Theme.Current;
            Graphics g = e.Graphics;
            using (SolidBrush bg = new SolidBrush(t.Card)) g.FillRectangle(bg, e.Bounds);
            if (e.Index < 0 || e.Index >= list.Items.Count) return;
            bool sel = (e.State & DrawItemState.Selected) != 0;
            bool hov = e.Index == list.HoverIndex;
            Rectangle r = new Rectangle(e.Bounds.X + 1, e.Bounds.Y + 1, e.Bounds.Width - 2, e.Bounds.Height - 2);
            Ui.DrawSelection(g, r, sel, hov);
            Color bgc = sel ? t.Selected : hov ? t.Hover : t.Card;
            string name = (string)list.Items[e.Index];
            string mac;
            string info = Hv.IsLocal(name) ? Lang.T("dieser PC", "this PC") : macs.TryGetValue(name, out mac) ? Wol.Short(mac) : Lang.T("MAC fehlt", "MAC missing");
            int iw = Theme.S(140);
            Ui.Text(g, info, Theme.MetaFont, new Rectangle(r.Right - iw - Theme.S(10), r.Y, iw, r.Height), t.Muted, bgc, true);
            string shown = Aliases.Show(aliases, name);
            if (shown == name)
                Ui.Text(g, name, Theme.UiFont, new Rectangle(r.X + Theme.S(12), r.Y, r.Width - Theme.S(22) - iw, r.Height), t.Text, bgc, false);
            else
            {
                int w = TextRenderer.MeasureText(g, shown, Theme.UiFont, Size.Empty, TextFormatFlags.NoPadding).Width;
                int avail = r.Width - Theme.S(22) - iw;
                Ui.Text(g, shown, Theme.UiFont, new Rectangle(r.X + Theme.S(12), r.Y, Math.Min(w + 2, avail), r.Height), t.Text, bgc, false);
                int x2 = r.X + Theme.S(12) + w + Theme.S(8);
                if (x2 < r.X + Theme.S(12) + avail - Theme.S(20))
                    Ui.Text(g, name, Theme.MetaFont, new Rectangle(x2, r.Y, r.X + Theme.S(12) + avail - x2, r.Height), t.Muted, bgc, false);
            }
        }

        void EditAlias()
        {
            string server = list.SelectedItem as string;
            if (server == null) return;
            string cur;
            aliases.TryGetValue(server, out cur);
            using (InputForm f = new InputForm(Lang.T("Anzeigename", "Display name"), Lang.T("Anzeigename für ", "Display name for ") + server + Lang.T(" (nur zur Anzeige in der Liste).\r\nLeer lassen, um wieder \"", " (only shown in the list).\r\nLeave empty to show \"") + server + Lang.T("\" anzuzeigen.", "\" again."),
                       cur, Lang.T("z. B. Büro-PC", "e.g. Office PC"), v => null))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
                string v = Aliases.Clean(f.Input.Box.Text);
                if (v.Length == 0 || v.Equals(server, StringComparison.OrdinalIgnoreCase)) aliases.Remove(server); else aliases[server] = v;
                aliasDirty = true;
                list.Invalidate();
            }
        }

        void EditMac()
        {
            string server = list.SelectedItem as string;
            if (server == null) return;
            string mac;
            macs.TryGetValue(server, out mac);
            using (InputForm f = new InputForm(Lang.T("MAC-Adresse", "MAC address"), Lang.T("MAC-Adresse(n) von ", "MAC address(es) of ") + server + Lang.T(" für Wake-on-LAN, mehrere mit Komma trennen.\r\nLeer lassen, um sie zu entfernen.", " for Wake-on-LAN, separate several with commas.\r\nLeave empty to remove."),
                       mac, "z. B. 00-15-5D-01-02-03",
                       v => v.Trim().Length == 0 ? null : (Wol.Split(v).Count == 0 ? Lang.T("Keine gültige MAC-Adresse gefunden.", "No valid MAC address found.") : Wol.Validate(v))))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
                string v = f.Input.Box.Text.Trim();
                if (v.Length == 0) macs.Remove(server); else macs[server] = Wol.Join(Wol.Split(v));
                macsDirty = true;
                list.Invalidate();
                UpdateCards();
            }
        }

        void PickVms()
        {
            using (VmPickerForm f = new VmPickerForm(Servers(), known, hidden))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
                hidden = f.Hidden;
                hiddenDirty = true;
                UpdateCards();
            }
        }

        List<string> Servers() { return list.Items.Cast<string>().ToList(); }

        void AddServer()
        {
            string[] names = txtName.Text.Split(new[] { ';', ',', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (names.Length == 0) { txtName.Focus(); return; }
            foreach (string raw in names)
            {
                string n = raw.Trim().ToUpperInvariant();
                if (n.Length == 0) continue;
                if (!System.Text.RegularExpressions.Regex.IsMatch(n, @"^[A-Z0-9._-]+$"))
                {
                    MessageBox.Show(this, "\"" + raw + Lang.T("\" ist kein gültiger Servername.", "\" is not a valid server name."), Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    continue;
                }
                if (Servers().Any(s => string.Equals(s, n, StringComparison.OrdinalIgnoreCase)))
                {
                    MessageBox.Show(this, n + Lang.T(" steht schon in der Liste.", " is already in the list."), Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    continue;
                }
                list.Items.Add(n);
                list.SelectedIndex = list.Items.Count - 1;
                dirty = true;
            }
            txtName.Clear();
            txtName.Focus();
        }

        void RemoveSelected()
        {
            if (list.SelectedIndex < 0) return;
            int i = list.SelectedIndex;
            list.Items.RemoveAt(i);
            if (list.Items.Count > 0) list.SelectedIndex = Math.Min(i, list.Items.Count - 1);
            dirty = true;
            UpdateCards();
        }

        void MoveItem(int dir)
        {
            int i = list.SelectedIndex;
            int j = i + dir;
            if (i < 0 || j < 0 || j >= list.Items.Count) return;
            object item = list.Items[i];
            list.Items.RemoveAt(i);
            list.Items.Insert(j, item);
            list.SelectedIndex = j;
            dirty = true;
        }

        // ---------- Sichern / Wiederherstellen ----------
        // Dateiformat (Text, UTF-8):  [Server] Namen, [MAC] SERVER=MAC, [Ausgeblendet] SERVER|VM-ID|Name, [Anzeigenamen] SERVER=Name, [Einstellungen] Name=Wert

        void Backup()
        {
            using (SaveFileDialog d = new SaveFileDialog())
            {
                d.Title = Lang.T("Einstellungen sichern", "Back up settings");
                d.Filter = Lang.T("Hyper-V-Serverliste-Sicherung (*.hvsl)|*.hvsl|Alle Dateien (*.*)|*.*", "Hyper-V Serverliste backup (*.hvsl)|*.hvsl|All files (*.*)|*.*");
                d.FileName = "Hyper-V Serverliste " + Environment.MachineName + " " + DateTime.Now.ToString("yyyy-MM-dd") + ".hvsl";
                d.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                if (d.ShowDialog(this) != DialogResult.OK) return;
                Version v = Assembly.GetExecutingAssembly().GetName().Version;
                List<string> lines = new List<string>();
                lines.Add("# Hyper-V Serverliste – Sicherung");
                lines.Add("# Version " + v.Major + "." + v.Minor + ", erstellt " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + Lang.T(" auf ", " on ") +
                          Environment.MachineName + " (" + Environment.UserDomainName + "\\" + Environment.UserName + ")");
                lines.Add("[Server]");
                lines.AddRange(Servers());
                lines.Add("[MAC]");
                foreach (KeyValuePair<string, string> kv in macs.OrderBy(k => k.Key)) lines.Add(kv.Key + "=" + kv.Value);
                lines.Add("[Ausgeblendet]");
                foreach (KeyValuePair<string, string> kv in hidden.OrderBy(k => k.Key)) lines.Add(kv.Key + "|" + kv.Value);
                lines.Add("[Anzeigenamen]");
                foreach (KeyValuePair<string, string> kv in aliases.OrderBy(k => k.Key)) lines.Add(kv.Key + "=" + kv.Value);
                lines.Add("[Einstellungen]");
                lines.Add("Design=" + ((pendingDark ?? Theme.Current.Dark) ? "Dunkel" : "Hell"));
                lines.Add("Ansicht=" + (chkWide.Checked ? "Breit" : "Schmal"));
                lines.Add("Sprache=" + (pendingLang ?? Lang.Setting));
                try
                {
                    File.WriteAllLines(d.FileName, lines.ToArray(), new UTF8Encoding(true));
                    Repair.Log(Lang.T("Einstellungen gesichert: ", "Settings backed up: ") + d.FileName);
                    MessageBox.Show(this, Lang.T("Gesichert:\r\n", "Saved:\r\n") + d.FileName + "\r\n\r\n" + Servers().Count + Lang.T(" Server, ", " servers, ") + macs.Count +
                        Lang.T(" MAC-Adresse(n), ", " MAC address(es), ") + hidden.Count + Lang.T(" ausgeblendete VM(s), Design und Ansicht.", " hidden VM(s), theme and view."), Text,
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, Lang.T("Sichern fehlgeschlagen:\r\n\r\n", "Backup failed:\r\n\r\n") + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        void Restore()
        {
            string file;
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Title = Lang.T("Einstellungen wiederherstellen", "Restore settings");
                d.Filter = Lang.T("Hyper-V-Serverliste-Sicherung (*.hvsl)|*.hvsl|Alle Dateien (*.*)|*.*", "Hyper-V Serverliste backup (*.hvsl)|*.hvsl|All files (*.*)|*.*");
                d.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                if (d.ShowDialog(this) != DialogResult.OK) return;
                file = d.FileName;
            }

            List<string> rServers = new List<string>();
            Dictionary<string, string> rMacs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> rHidden = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> rAlias = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string rLang = null;
            string rDesign = null, rView = null;
            try
            {
                string section = "";
                foreach (string raw in File.ReadAllLines(file, Encoding.UTF8))
                {
                    string l = raw.Trim();
                    if (l.Length == 0 || l.StartsWith("#")) continue;
                    if (l.StartsWith("[") && l.EndsWith("]")) { section = l.Substring(1, l.Length - 2).ToLowerInvariant(); continue; }
                    if (section == "server")
                    {
                        string n = l.ToUpperInvariant();
                        if (System.Text.RegularExpressions.Regex.IsMatch(n, @"^[A-Z0-9._-]+$") &&
                            !rServers.Any(x => x.Equals(n, StringComparison.OrdinalIgnoreCase))) rServers.Add(n);
                    }
                    else if (section == "mac")
                    {
                        int i = l.IndexOf('=');
                        string mac = i > 0 ? Wol.Join(Wol.Split(l.Substring(i + 1))) : "";
                        if (mac.Length > 0) rMacs[l.Substring(0, i).Trim().ToUpperInvariant()] = mac;
                    }
                    else if (section == "ausgeblendet")
                    {
                        string[] p = l.Split(new[] { '|' }, 3);
                        if (p.Length >= 2) rHidden[HiddenVms.Key(p[0].Trim(), p[1].Trim())] = p.Length > 2 ? p[2] : "";
                    }
                    else if (section == "anzeigenamen")
                    {
                        int i = l.IndexOf('=');
                        string a = i > 0 ? Aliases.Clean(l.Substring(i + 1)) : "";
                        if (a.Length > 0) rAlias[l.Substring(0, i).Trim().ToUpperInvariant()] = a;
                    }
                    else if (section == "einstellungen")
                    {
                        int i = l.IndexOf('=');
                        if (i <= 0) continue;
                        string k = l.Substring(0, i).Trim(), v = l.Substring(i + 1).Trim();
                        if (k.Equals("Design", StringComparison.OrdinalIgnoreCase)) rDesign = v;
                        else if (k.Equals("Ansicht", StringComparison.OrdinalIgnoreCase)) rView = v;
                        else if (k.Equals("Sprache", StringComparison.OrdinalIgnoreCase)) rLang = v;
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, Lang.T("Die Sicherung konnte nicht gelesen werden:\r\n\r\n", "The backup could not be read:\r\n\r\n") + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            if (rServers.Count == 0 && rMacs.Count == 0 && rHidden.Count == 0 && rAlias.Count == 0 && rDesign == null && rView == null)
            {
                MessageBox.Show(this, Lang.T("In dieser Datei steht keine Sicherung der Hyper-V Serverliste.", "This file does not contain a Hyper-V Serverliste backup."), Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            DialogResult r = MessageBox.Show(this,
                Lang.T("Gefunden: ", "Found: ") + rServers.Count + Lang.T(" Server, ", " servers, ") + rMacs.Count + Lang.T(" MAC-Adresse(n), ", " MAC address(es), ") + rHidden.Count + Lang.T(" ausgeblendete VM(s), ", " hidden VM(s), ") + rAlias.Count + Lang.T(" Anzeigename(n)", " display name(s)") +
                (rDesign != null || rView != null ? Lang.T(", Design und Ansicht", ", theme and view") : "") + ".\r\n\r\n" +
                Lang.T("Ja: vorhandene Liste ersetzen\r\nNein: zur vorhandenen Liste hinzufügen\r\n\r\n", "Yes: replace the existing list\r\nNo: add to the existing list\r\n\r\n") +
                Lang.T("Übernommen wird erst mit \"Speichern\".", "Applied only with \"Save\"."),
                Lang.T("Einstellungen wiederherstellen", "Restore settings"), MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (r == DialogResult.Cancel) return;
            bool replace = r == DialogResult.Yes;

            if (replace) { list.Items.Clear(); macs.Clear(); hidden.Clear(); aliases.Clear(); }
            foreach (KeyValuePair<string, string> kv in rAlias) aliases[kv.Key] = kv.Value;
            aliasDirty = true;
            foreach (string sname in rServers)
                if (!Servers().Any(x => x.Equals(sname, StringComparison.OrdinalIgnoreCase))) list.Items.Add(sname);
            foreach (KeyValuePair<string, string> kv in rMacs) macs[kv.Key] = kv.Value;
            foreach (KeyValuePair<string, string> kv in rHidden) hidden[kv.Key] = kv.Value;
            if (rLang != null && new[] { "Auto", "Deutsch", "English" }.Any(x => x.Equals(rLang, StringComparison.OrdinalIgnoreCase))) { pendingLang = rLang; btnLang.Text = Lang.Label(rLang); }
            if (rView != null) chkWide.Checked = rView.Equals("Breit", StringComparison.OrdinalIgnoreCase);
            if (rDesign != null) pendingDark = !rDesign.Equals("Hell", StringComparison.OrdinalIgnoreCase);
            if (list.Items.Count > 0 && list.SelectedIndex < 0) list.SelectedIndex = 0;
            dirty = macsDirty = hiddenDirty = true;
            list.Invalidate();
            UpdateCards();
            Repair.Log(Lang.T("Sicherung eingelesen (", "Backup loaded (") + (replace ? Lang.T("ersetzt", "replaced") : Lang.T("hinzugefügt", "added")) + "): " + file);
        }

        void OpenLog()
        {
            try
            {
                if (!File.Exists(Repair.LogPath)) Repair.Log(Lang.T("Protokoll angelegt", "Log created"));
                Process.Start("notepad.exe", "\"" + Repair.LogPath + "\"");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, Lang.T("Protokoll konnte nicht geöffnet werden:\r\n", "Log could not be opened:\r\n") + ex.Message, Text,
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        static bool ManagerRunning() { return Repair.ManagerRunning(); }

        bool Save()
        {
            if (txtName.Text.Trim().Length > 0) AddServer();
            Theme.SaveWide(chkWide.Checked);
            if (pendingLang != null)
            {
                if (!pendingLang.Equals(Lang.Setting, StringComparison.OrdinalIgnoreCase)) { Theme.Set("Sprache", pendingLang); LanguageChanged = true; }
                pendingLang = null;
            }
            if (pendingDark != null) { Theme.SaveDark(pendingDark.Value); pendingDark = null; }
            if (macsDirty) { Wol.Save(macs); macsDirty = false; }
            if (aliasDirty) { Aliases.Save(aliases); aliasDirty = false; }
            if (hiddenDirty) { HiddenVms.Save(hidden); hiddenDirty = false; }
            if (!dirty) return true;          // Serverliste unverändert: Liste des Hyper-V-Managers nicht anfassen
            while (ManagerRunning())
            {
                DialogResult r = MessageBox.Show(this,
                    Lang.T("Der Hyper-V-Manager ist geöffnet.\r\n\r\n", "Hyper-V Manager is open.\r\n\r\n") +
                    Lang.T("Bitte den Hyper-V-Manager schließen und dann \"Wiederholen\" klicken.", "Please close Hyper-V Manager and then click \"Retry\"."),
                    Text, MessageBoxButtons.RetryCancel, MessageBoxIcon.Warning);
                if (r != DialogResult.Retry) return false;
            }
            try
            {
                List<string> servers = Servers();
                Repair.WriteMaster(servers);
                Repair.Log(Lang.T("Gespeichert (Programm): ", "Saved (app): ") + string.Join(", ", servers.ToArray()));
                Repair.Run(Lang.T("Gespeichert", "Saved"), null, false);
                dirty = false;
                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, Lang.T("Speichern fehlgeschlagen:\r\n\r\n", "Save failed:\r\n\r\n") + ex.Message, Text,
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
        }
    }
}
