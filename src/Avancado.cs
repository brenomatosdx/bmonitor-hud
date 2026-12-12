using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace PCMonitor
{
    // ══════════════════════════════════════════════════════════════════════════
    //  Checagens de hardware para a Checagem de saude: monitor, RAM, driver, discos e bateria
    // ══════════════════════════════════════════════════════════════════════════
    public class HRow { public int Status; public string Title = "", Detail = "", Button = ""; public Action Fix; }   // Status: 0 ok, 1 atencao, 2 info

    public static class DisplayInfo
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
        struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public ushort dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra; public uint dmFields;
            public int dmPositionX, dmPositionY; public uint dmDisplayOrientation, dmDisplayFixedOutput;
            public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
            public ushort dmLogPixels; public uint dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency, dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
        }
        [DllImport("user32.dll", CharSet = CharSet.Ansi)] static extern bool EnumDisplaySettings(string dev, int mode, ref DEVMODE dm);

        // Taxa atual e a maior que o monitor aceita na resolucao atual (monitor principal)
        public static bool Read(out int cur, out int max, out int w, out int h)
        {
            cur = max = w = h = 0;
            try
            {
                DEVMODE d = new DEVMODE(); d.dmSize = (ushort)Marshal.SizeOf(typeof(DEVMODE));
                if (!EnumDisplaySettings(null, -1, ref d)) return false;
                cur = (int)d.dmDisplayFrequency; w = (int)d.dmPelsWidth; h = (int)d.dmPelsHeight; max = cur;
                for (int i = 0; i < 400; i++)
                {
                    DEVMODE m = new DEVMODE(); m.dmSize = (ushort)Marshal.SizeOf(typeof(DEVMODE));
                    if (!EnumDisplaySettings(null, i, ref m)) break;
                    if (m.dmPelsWidth == d.dmPelsWidth && m.dmPelsHeight == d.dmPelsHeight && (int)m.dmDisplayFrequency > max) max = (int)m.dmDisplayFrequency;
                }
                return cur > 0;
            }
            catch { return false; }
        }

        public static HRow Row()
        {
            int cur, max, w, h; if (!Read(out cur, out max, out w, out h)) return null;
            HRow r = new HRow(); r.Title = string.Format(Lang.T("Taxa de atualiza\u00E7\u00E3o do monitor: {0} Hz"), cur);
            bool low = max >= cur + 20 && max * 10 >= cur * 13;
            r.Status = low ? 1 : 0;
            r.Detail = low ? string.Format(Lang.T("O monitor aceita at\u00E9 {0} Hz nesta resolu\u00E7\u00E3o ({1}x{2}), mas est\u00E1 em {3} Hz. Com {0} Hz o jogo fica bem mais fluido."), max, w, h, cur)
                           : string.Format(Lang.T("{0}x{1} a {2} Hz, o m\u00E1ximo que o monitor aceita."), w, h, cur);
            if (low)
            {
                r.Button = string.Format(Lang.T("Usar {0} Hz"), max);
                r.Fix = delegate
                {
                    List<DisplayIssue> l = DisplayCheck.Find();
                    string e = l.Count > 0 ? DisplayCheck.Fix(l[0]) : Lang.T("Não encontrei uma taxa maior para esta tela.");
                    MessageBox.Show(e ?? Lang.T("Pronto. A tela já está na taxa máxima."), Lang.T("Taxa de atualização"), MessageBoxButtons.OK, e == null ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
                    if (e != null) { try { Process.Start("ms-settings:display-advanced"); } catch { } }
                };
            }
            return r;
        }
    }

    public static class HwChecks
    {
        static string driverShort;

        static ManagementObject FirstGpu()
        {
            // a placa dedicada vale mais que os graficos integrados (ex.: "AMD Radeon(TM) Graphics" do processador)
            ManagementObject best = null; int bestScore = -1;
            using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Name, DriverVersion, DriverDate FROM Win32_VideoController"))
                foreach (ManagementObject o in s.Get())
                {
                    string n = Convert.ToString(o["Name"]); if (n == null || n.IndexOf("Basic", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Remote", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    int score = 1;
                    if (n.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Arc", StringComparison.OrdinalIgnoreCase) >= 0) score = 3;
                    else if (n.IndexOf("Radeon", StringComparison.OrdinalIgnoreCase) >= 0 && !n.Trim().EndsWith("Graphics", StringComparison.OrdinalIgnoreCase)) score = 3;
                    else if (n.IndexOf("Radeon", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Intel", StringComparison.OrdinalIgnoreCase) >= 0) score = 2;
                    if (score > bestScore) { bestScore = score; best = o; }
                }
            return best;
        }

        // NVIDIA grava 32.0.15.6094 mas o numero que o usuario conhece e 560.94
        public static string FriendlyDriver(string name, string v)
        {
            if (string.IsNullOrEmpty(v)) return "";
            if (name != null && name.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                string d = v.Replace(".", ""); if (d.Length >= 5) { string t = d.Substring(d.Length - 5); return t.Substring(0, 3) + "." + t.Substring(3); }
            }
            return v;
        }

        // Versao do driver da placa de video (usada para ligar o FPS das partidas ao driver)
        public static string DriverShort()
        {
            if (driverShort != null) return driverShort;
            try { using (ManagementObject o = FirstGpu()) driverShort = o == null ? "" : FriendlyDriver(Convert.ToString(o["Name"]), Convert.ToString(o["DriverVersion"])); }
            catch { driverShort = ""; }
            return driverShort;
        }

        // idade do driver da placa de video em dias (-1 se nao der para saber)
        public static int DriverAgeDays(out string ver)
        {
            ver = "";
            try
            {
                using (ManagementObject o = FirstGpu())
                {
                    if (o == null) return -1;
                    ver = FriendlyDriver(Convert.ToString(o["Name"]), Convert.ToString(o["DriverVersion"]));
                    DateTime dt = ManagementDateTimeConverter.ToDateTime(Convert.ToString(o["DriverDate"]));
                    return (int)(DateTime.Now - dt).TotalDays;
                }
            }
            catch { return -1; }
        }

        static HRow DriverRow()
        {
            try
            {
                using (ManagementObject o = FirstGpu())
                {
                    if (o == null) return null;
                    string name = Convert.ToString(o["Name"]), ver = FriendlyDriver(name, Convert.ToString(o["DriverVersion"]));
                    DateTime dt = DateTime.MinValue; try { dt = ManagementDateTimeConverter.ToDateTime(Convert.ToString(o["DriverDate"])); } catch { }
                    int days = dt > DateTime.MinValue ? (int)(DateTime.Now - dt).TotalDays : -1;
                    HRow r = new HRow(); r.Title = string.Format(Lang.T("Driver da placa de v\u00EDdeo: {0}"), ver);
                    bool old = days > 200; r.Status = old ? 1 : 0;
                    r.Detail = days < 0 ? name : (old ? string.Format(Lang.T("{0}: driver de {1} (h\u00E1 {2} meses). Drivers novos costumam trazer ganhos e corre\u00E7\u00F5es para jogos recentes."), name, dt.ToString("dd/MM/yyyy"), days / 30)
                                                       : string.Format(Lang.T("{0}: driver de {1}, recente."), name, dt.ToString("dd/MM/yyyy")));
                    string url = name.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0 ? "https://www.nvidia.com/Download/index.aspx" : (name.IndexOf("Radeon", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("AMD", StringComparison.OrdinalIgnoreCase) >= 0 ? "https://www.amd.com/en/support" : "https://www.intel.com/content/www/us/en/download-center/home.html");
                    r.Button = Lang.T("Ver drivers"); r.Fix = delegate { try { Process.Start(url); } catch { } };
                    return r;
                }
            }
            catch { return null; }
        }

        static HRow RamRow()
        {
            try
            {
                int n = 0, rated = 0, cfg = 0; long total = 0;
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Speed, ConfiguredClockSpeed, Capacity FROM Win32_PhysicalMemory"))
                    foreach (ManagementObject o in s.Get())
                    {
                        n++; try { rated = Math.Max(rated, Convert.ToInt32(o["Speed"])); } catch { } try { int c = Convert.ToInt32(o["ConfiguredClockSpeed"]); if (cfg == 0 || c < cfg) cfg = c; } catch { }
                        try { total += Convert.ToInt64(o["Capacity"]); } catch { }
                    }
                if (n == 0 || cfg == 0) return null;
                HRow r = new HRow(); r.Title = string.Format(Lang.T("Velocidade da mem\u00F3ria RAM: {0} MHz"), cfg);
                bool slow = rated > 0 && cfg * 100 < rated * 85, single = n == 1 && total >= 8L * 1073741824;
                r.Status = (slow || single) ? 1 : 0;
                string d = slow ? string.Format(Lang.T("Os pentes suportam {0} MHz, mas rodam a {1} MHz. Ative o XMP/EXPO na BIOS para usar a velocidade completa."), rated, cfg) : string.Format(Lang.T("{0} pente(s), rodando na velocidade esperada."), n);
                if (single) d += " " + Lang.T("Com um s\u00F3 pente a mem\u00F3ria trabalha em canal \u00FAnico; dois pentes (dual channel) costumam dar mais FPS.");
                r.Detail = d;
                return r;
            }
            catch { return null; }
        }

        static List<HRow> DiskRows()
        {
            List<HRow> l = new List<HRow>();
            try
            {
                ManagementScope sc = new ManagementScope(@"\\.\root\Microsoft\Windows\Storage"); sc.Connect();
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(sc, new ObjectQuery("SELECT * FROM MSFT_PhysicalDisk")))
                    foreach (ManagementObject d in s.Get())
                    {
                        string name = Convert.ToString(d["FriendlyName"]); int media = 0, health = 5; long size = 0;
                        try { media = Convert.ToInt32(d["MediaType"]); } catch { } try { health = Convert.ToInt32(d["HealthStatus"]); } catch { } try { size = Convert.ToInt64(d["Size"]); } catch { }
                        int wear = -1, temp = -1; long hours = -1;
                        try
                        {
                            foreach (ManagementObject rc in d.GetRelated("MSFT_StorageReliabilityCounter"))
                            {
                                try { if (rc["Wear"] != null) wear = Convert.ToInt32(rc["Wear"]); } catch { }
                                try { if (rc["Temperature"] != null) temp = Convert.ToInt32(rc["Temperature"]); } catch { }
                                try { if (rc["PowerOnHours"] != null) hours = Convert.ToInt64(rc["PowerOnHours"]); } catch { }
                            }
                        }
                        catch { }
                        string type = media == 3 ? "HDD" : (media == 4 ? "SSD" : "");
                        HRow r = new HRow(); r.Title = string.Format(Lang.T("Disco: {0}"), name + (type.Length > 0 ? " (" + type + ")" : "") + (size > 0 ? ", " + (size / 1000000000L) + " GB" : ""));
                        bool bad = (health != 0 && health != 5) || wear >= 80 || temp >= 70; r.Status = bad ? 1 : 0;
                        List<string> p = new List<string>(); p.Add(health == 0 ? Lang.T("sa\u00FAde OK") : (health == 5 ? Lang.T("sa\u00FAde n\u00E3o informada") : Lang.T("o Windows reporta problema de sa\u00FAde")));
                        if (wear >= 0) p.Add(string.Format(Lang.T("desgaste {0}%"), wear)); if (temp > 0) p.Add(temp + " \u00B0C"); if (hours > 0) p.Add(string.Format(Lang.T("{0} h ligado"), hours));
                        r.Detail = string.Join(" \u00B7 ", p.ToArray()) + (bad ? ". " + Lang.T("Fa\u00E7a backup dos arquivos importantes e acompanhe este disco.") : "");
                        l.Add(r);
                    }
            }
            catch { }
            return l;
        }

        // Bateria (notebook): carga, se esta no carregador e o desgaste
        public static bool HasBattery { get { try { return SystemInformation.PowerStatus.BatteryChargeStatus != BatteryChargeStatus.NoSystemBattery && SystemInformation.PowerStatus.BatteryChargeStatus != BatteryChargeStatus.Unknown; } catch { return false; } } }
        public static bool OnBattery { get { try { return HasBattery && SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Offline; } catch { return false; } } }

        static HRow BatteryRow()
        {
            if (!HasBattery) return null;
            int wear = -1;
            try
            {
                ManagementScope sc = new ManagementScope(@"\\.\root\WMI"); sc.Connect(); long design = 0, full = 0;
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(sc, new ObjectQuery("SELECT DesignedCapacity FROM BatteryStaticData"))) foreach (ManagementObject o in s.Get()) { design = Convert.ToInt64(o["DesignedCapacity"]); break; }
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(sc, new ObjectQuery("SELECT FullChargedCapacity FROM BatteryFullChargedCapacity"))) foreach (ManagementObject o in s.Get()) { full = Convert.ToInt64(o["FullChargedCapacity"]); break; }
                if (design > 0 && full > 0) wear = Math.Max(0, 100 - (int)(full * 100 / design));
            }
            catch { }
            PowerStatus ps = SystemInformation.PowerStatus;
            HRow r = new HRow(); r.Title = Lang.T("Bateria do notebook"); r.Status = wear >= 40 ? 1 : 0;
            r.Detail = string.Format(Lang.T("Carga {0}%, {1}."), (int)(ps.BatteryLifePercent * 100), ps.PowerLineStatus == PowerLineStatus.Online ? Lang.T("no carregador") : Lang.T("na bateria (o desempenho em jogos cai fora do carregador)"))
                     + (wear >= 0 ? " " + string.Format(Lang.T("Desgaste da bateria: {0}%."), wear) : "");
            return r;
        }

        // Todas as linhas de hardware (lento: consultas WMI; chamar fora da tela)
        public static List<HRow> Rows()
        {
            List<HRow> l = new List<HRow>();
            HRow r;
            r = DisplayInfo.Row(); if (r != null) l.Add(r);
            r = RamRow(); if (r != null) l.Add(r);
            r = DriverRow(); if (r != null) l.Add(r);
            l.AddRange(DiskRows());
            r = BatteryRow(); if (r != null) l.Add(r);
            r = MouseCheck.Row(); if (r != null) l.Add(r);
            r = PcieCheck.Row(); if (r != null) l.Add(r);
            r = FpsCap.Row(); if (r != null) l.Add(r);
            return l;
        }
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  Regressao de driver: o FPS de um jogo caiu depois que o driver da placa de video mudou
    // ══════════════════════════════════════════════════════════════════════════
    public static class DriverWatch
    {
        public static List<string> Analyze(List<SessionInfo> all)
        {
            List<string> res = new List<string>();
            Dictionary<string, List<SessionInfo>> by = new Dictionary<string, List<SessionInfo>>();
            foreach (SessionInfo s in all) { if (string.IsNullOrEmpty(s.Driver)) continue; List<SessionInfo> l; string k = s.Name.ToLowerInvariant(); if (!by.TryGetValue(k, out l)) { l = new List<SessionInfo>(); by[k] = l; } l.Add(s); }
            foreach (KeyValuePair<string, List<SessionInfo>> kv in by)
            {
                List<SessionInfo> l = kv.Value; l.Sort(delegate(SessionInfo a, SessionInfo b) { return a.Start.CompareTo(b.Start); });
                List<List<SessionInfo>> seg = new List<List<SessionInfo>>();
                foreach (SessionInfo s in l) { if (seg.Count == 0 || seg[seg.Count - 1][0].Driver != s.Driver) seg.Add(new List<SessionInfo>()); seg[seg.Count - 1].Add(s); }
                for (int i = 1; i < seg.Count; i++)
                {
                    List<SessionInfo> a = seg[i - 1], b = seg[i]; if (a.Count < 2 || b.Count < 2) continue;
                    double fa = Avg(a), fb = Avg(b); if (fa <= 0) continue; double drop = (fa - fb) * 100 / fa;
                    if (drop >= 7) res.Add(string.Format(Lang.T("Em {0}, o FPS m\u00E9dio caiu {1}% depois que o driver da placa de v\u00EDdeo mudou de {2} para {3} ({4} \u2192 {5} FPS). Se come\u00E7ou a travar, vale voltar ao driver anterior."), kv.Key, ((int)drop).ToString(), a[0].Driver, b[0].Driver, ((int)fa).ToString(), ((int)fb).ToString()));
                }
            }
            return res;
        }
        static double Avg(List<SessionInfo> l) { double s = 0, w = 0; foreach (SessionInfo x in l) { s += (double)x.AvgFps * x.Seconds; w += x.Seconds; } return w > 0 ? s / w : 0; }
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  Tendencia por jogo: recordes e FPS ao longo das semanas
    // ══════════════════════════════════════════════════════════════════════════
    public class TrendChart : Control
    {
        public List<SessionInfo> Data = new List<SessionInfo>();
        public TrendChart() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.Clear(Theme.Input); g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (Pen p = new Pen(Theme.Line2)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            using (Font f = new Font("Segoe UI", 7.5f))
            {
                if (Data.Count < 2) { TextRenderer.DrawText(g, Lang.T("S\u00F3 h\u00E1 uma partida deste jogo: o gr\u00E1fico aparece com duas ou mais."), f, new Rectangle(0, 0, Width, Height), Theme.Dim, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter); return; }
                int top = 22, bot = Height - 22, n = Data.Count; int max = 10; foreach (SessionInfo s in Data) if (s.AvgFps > max) max = s.AvgFps; max = (int)(max * 1.15) + 1;
                TextRenderer.DrawText(g, Lang.T("FPS m\u00E9dio por partida (verde = com Modo Gamer, ciano = sem)") + "  \u00B7  " + max + " FPS", f, new Point(6, 4), Theme.Dim, TextFormatFlags.NoPadding);
                PointF prev = PointF.Empty;
                for (int i = 0; i < n; i++)
                {
                    SessionInfo s = Data[i]; float x = 14 + (Width - 28) * (float)i / Math.Max(1, n - 1), y = bot - (float)s.AvgFps / max * (bot - top); PointF pt = new PointF(x, y);
                    if (i > 0) using (Pen pn = new Pen(Theme.Line2, 1.4f)) g.DrawLine(pn, prev, pt);
                    using (SolidBrush b = new SolidBrush(s.GameMode ? Theme.Lime : Theme.Accent2)) g.FillEllipse(b, x - 3.5f, y - 3.5f, 7, 7);
                    prev = pt;
                }
                TextRenderer.DrawText(g, Data[0].Start.ToString("dd/MM"), f, new Point(6, Height - 16), Theme.Dim, TextFormatFlags.NoPadding);
                TextRenderer.DrawText(g, Data[n - 1].Start.ToString("dd/MM"), f, new Point(Width - 40, Height - 16), Theme.Dim, TextFormatFlags.NoPadding);
            }
        }
    }

    public static class TrendData
    {
        public static List<string> Text(List<SessionInfo> l)   // l = partidas de UM jogo, em qualquer ordem
        {
            List<string> r = new List<string>(); if (l.Count == 0) return r;
            List<SessionInfo> s = new List<SessionInfo>(l); s.Sort(delegate(SessionInfo a, SessionInfo b) { return a.Start.CompareTo(b.Start); });
            SessionInfo best = s[0], bestLow = s[0]; int total = 0;
            foreach (SessionInfo x in s) { if (x.AvgFps > best.AvgFps) best = x; if (x.P1Fps > bestLow.P1Fps) bestLow = x; total += x.Seconds; }
            r.Add(string.Format(Lang.T("{0} partidas, {1} jogados no total."), s.Count, total >= 3600 ? (total / 3600.0).ToString("0.#") + " h" : (total / 60) + " min"));
            r.Add(string.Format(Lang.T("Melhor FPS m\u00E9dio: {0} (em {1})."), best.AvgFps, best.Start.ToString("dd/MM/yyyy")));
            r.Add(string.Format(Lang.T("Melhor 1% low: {0} (em {1})."), bestLow.P1Fps, bestLow.Start.ToString("dd/MM/yyyy")));
            if (s.Count >= 6)
            {
                int k = Math.Max(2, s.Count / 3); double a = 0, b = 0;
                for (int i = 0; i < k; i++) { a += s[i].AvgFps; b += s[s.Count - 1 - i].AvgFps; }
                a /= k; b /= k; double d = a > 0 ? (b - a) * 100 / a : 0;
                if (Math.Abs(d) < 3) r.Add(Lang.T("Tend\u00EAncia: o FPS est\u00E1 est\u00E1vel desde as primeiras partidas."));
                else r.Add(d > 0 ? string.Format(Lang.T("Tend\u00EAncia: o FPS m\u00E9dio das partidas recentes est\u00E1 {0}% maior que o das primeiras."), ((int)d).ToString()) : string.Format(Lang.T("Tend\u00EAncia: o FPS m\u00E9dio das partidas recentes est\u00E1 {0}% menor que o das primeiras."), ((int)(-d)).ToString()));
            }
            return r;
        }
    }

    public class TrendForm : Form
    {
        ComboBox game; TrendChart chart; TextBox text; Dictionary<string, List<SessionInfo>> by = new Dictionary<string, List<SessionInfo>>();

        public TrendForm()
        {
            Text = Lang.T("Tend\u00EAncia por jogo"); StartPosition = FormStartPosition.CenterScreen; ShowInTaskbar = true;
            Font = new Font("Segoe UI", 9); ClientSize = new Size(680, 520); MinimizeBox = false; MaximizeBox = false; FormBorderStyle = FormBorderStyle.FixedDialog;
            Label l = new Label(); l.Text = Lang.T("Jogo:"); l.SetBounds(10, 14, 50, 20); Controls.Add(l);
            game = new ComboBox(); game.DropDownStyle = ComboBoxStyle.DropDownList; game.SetBounds(60, 11, 260, 24); game.SelectedIndexChanged += delegate { Fill(); }; Controls.Add(game);
            chart = new TrendChart(); chart.SetBounds(10, 46, 660, 230); Controls.Add(chart);
            text = new TextBox(); text.Multiline = true; text.ReadOnly = true; text.ScrollBars = ScrollBars.Vertical; text.SetBounds(10, 286, 660, 180); Controls.Add(text);
            Button close = new GamerButton(); close.Text = Lang.T("Fechar"); close.SetBounds(570, 476, 100, 34); close.Click += delegate { Close(); }; Controls.Add(close);
            Theme.Apply(this);
            foreach (SessionInfo s in SessionStore.Load()) { List<SessionInfo> x; string k = s.Name.ToLowerInvariant(); if (!by.TryGetValue(k, out x)) { x = new List<SessionInfo>(); by[k] = x; } x.Add(s); }
            List<string> names = new List<string>(by.Keys); names.Sort(delegate(string a, string b) { return by[b].Count.CompareTo(by[a].Count); });
            foreach (string n in names) game.Items.Add(n);
            if (game.Items.Count > 0) game.SelectedIndex = 0; else text.Text = Lang.T("Ainda n\u00E3o h\u00E1 partidas gravadas.");
        }

        void Fill()
        {
            string k = game.SelectedItem as string; if (k == null) return;
            List<SessionInfo> l = new List<SessionInfo>(by[k]); l.Sort(delegate(SessionInfo a, SessionInfo b) { return a.Start.CompareTo(b.Start); });
            chart.Data = l; chart.Invalidate();
            text.Text = string.Join("\r\n\r\n", TrendData.Text(l).ConvertAll<string>(delegate(string s) { return "\u2022 " + s; }).ToArray());
        }
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  Diagnostico do Wi-Fi: canal, banda e redes vizinhas (netsh wlan)
    // ══════════════════════════════════════════════════════════════════════════
    public static class WifiScan
    {
        static string Run(string args)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("netsh", args); psi.UseShellExecute = false; psi.CreateNoWindow = true; psi.RedirectStandardOutput = true;
                using (Process p = Process.Start(psi)) { string o = p.StandardOutput.ReadToEnd(); p.WaitForExit(10000); return o; }
            }
            catch { return ""; }
        }
        public static string Interfaces() { return Run("wlan show interfaces"); }
        public static string Networks() { return Run("wlan show networks mode=bssid"); }

        class Ap { public string Ssid = ""; public int Channel, Signal; }

        static List<Ap> ParseNetworks(string text)
        {
            List<Ap> l = new List<Ap>(); string ssid = ""; int sig = -1;
            foreach (string line in text.Replace("\r", "").Split('\n'))
            {
                Match m = Regex.Match(line, @"^\s*SSID\s+\d+\s*:\s*(.*)$"); if (m.Success) { ssid = m.Groups[1].Value.Trim(); continue; }
                m = Regex.Match(line, @"^\s*(Signal|Sinal)\s*:\s*(\d+)\s*%"); if (m.Success) { sig = int.Parse(m.Groups[2].Value); continue; }
                m = Regex.Match(line, @"^\s*(Channel|Canal)\s*:\s*(\d+)"); if (m.Success) { Ap a = new Ap(); a.Ssid = ssid; a.Channel = int.Parse(m.Groups[2].Value); a.Signal = Math.Max(0, sig); l.Add(a); sig = -1; }
            }
            return l;
        }

        // Interpreta as duas saidas do netsh e devolve frases de diagnostico (vazio se nao for Wi-Fi)
        public static List<string> Analyze(string ifaceText, string netText)
        {
            List<string> r = new List<string>(); string mySsid = ""; int myCh = 0, mySig = -1;
            foreach (string line in ifaceText.Replace("\r", "").Split('\n'))
            {
                Match m = Regex.Match(line, @"^\s*SSID\s*:\s*(.+)$"); if (m.Success && mySsid.Length == 0) mySsid = m.Groups[1].Value.Trim();
                m = Regex.Match(line, @"^\s*(Channel|Canal)\s*:\s*(\d+)"); if (m.Success && myCh == 0) myCh = int.Parse(m.Groups[2].Value);
                m = Regex.Match(line, @"^\s*(Signal|Sinal)\s*:\s*(\d+)\s*%"); if (m.Success && mySig < 0) mySig = int.Parse(m.Groups[2].Value);
            }
            if (myCh == 0) return r;
            List<Ap> others = new List<Ap>(); foreach (Ap a in ParseNetworks(netText)) if (!string.Equals(a.Ssid, mySsid, StringComparison.OrdinalIgnoreCase) && a.Signal >= 25) others.Add(a);
            if (myCh <= 14)
            {
                Func<int, double> score = delegate(int ch) { double s = 0; foreach (Ap a in others) if (a.Channel <= 14 && Math.Abs(a.Channel - ch) <= 4) s += a.Signal / 100.0 * (a.Channel == ch ? 1.0 : 0.6); return s; };
                int near = 0; foreach (Ap a in others) if (a.Channel <= 14 && Math.Abs(a.Channel - myCh) <= 4) near++;
                r.Add(string.Format(Lang.T("Seu Wi-Fi é de 2,4 GHz (canal {0}) e há {1} rede(s) vizinha(s) no mesmo canal ou em canais que se sobrepõem."), myCh, near));
                int best = 1; foreach (int c in new int[] { 1, 6, 11 }) if (score(c) < score(best)) best = c;
                if (best != myCh && score(best) < score(myCh) * 0.7) r.Add(string.Format(Lang.T("O canal {0} está menos congestionado: troque o canal do roteador para ele (na página de configuração do roteador)."), best));
                r.Add(Lang.T("Se o roteador tiver banda de 5 GHz, use-a para jogar: ela é bem menos congestionada e tem menos variação."));
            }
            else
            {
                int same = 0; foreach (Ap a in others) if (a.Channel == myCh) same++;
                r.Add(string.Format(Lang.T("Seu Wi-Fi é de 5 GHz (canal {0}), uma boa escolha para jogar."), myCh) + (same >= 3 ? " " + string.Format(Lang.T("Mesmo assim há {0} redes no mesmo canal."), same) : ""));
            }
            if (mySig >= 0 && mySig < 60) r.Add(string.Format(Lang.T("O sinal está fraco ({0}%): aproxime-se do roteador ou use um cabo de rede."), mySig));
            return r;
        }
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  Painel no celular: pagina simples servida na rede local, protegida por uma chave
    // ══════════════════════════════════════════════════════════════════════════
    public static class PhoneServer
    {
        public const int Port = 8765; public static string TestPrefix;   // so para testes (sem administrador)
        static HttpListener l; static Sampler m; public static string LastError = ""; static bool has443;
        public static bool Running { get { return l != null && l.IsListening; } }
        public static string FirewallNote = "";   // vazio = porta liberada no firewall; senao, o motivo de nao ter dado certo
        const string RuleName = "BMonitor HUD - painel no celular";

        // O HttpListener usa o http.sys, entao o Windows NAO pergunta sobre o firewall: sem uma regra, o celular nunca consegue conectar
        // (principalmente em redes marcadas como "Publica"). A regra libera so a porta do painel, so para a rede local, e some ao desligar o painel.
        static bool Netsh(string args)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("netsh", args); psi.UseShellExecute = false; psi.CreateNoWindow = true; psi.RedirectStandardOutput = true; psi.RedirectStandardError = true;
                using (Process p = Process.Start(psi)) { p.StandardOutput.ReadToEnd(); if (!p.WaitForExit(10000)) { try { p.Kill(); } catch { } return false; } return p.ExitCode == 0; }
            }
            catch { return false; }
        }
        static void OpenFirewall()
        {
            if (TestPrefix != null) return;
            Netsh("advfirewall firewall delete rule name=\"" + RuleName + "\"");
            bool ok = Netsh("advfirewall firewall add rule name=\"" + RuleName + "\" dir=in action=allow protocol=TCP localport=" + Port + (has443 ? ",443" : "") + " remoteip=LocalSubnet profile=any");
            FirewallNote = ok ? "" : Lang.T("N\u00E3o consegui liberar a porta no firewall do Windows. Libere a porta TCP 8765 para a rede local, ou o celular n\u00E3o conecta.");
            Log.Write("Painel no celular: firewall " + (ok ? "liberado (porta " + Port + (has443 ? " e 443" : "") + ", so rede local)" : "FALHOU"));
        }
        static void CloseFirewall() { if (TestPrefix != null) return; Netsh("advfirewall firewall delete rule name=\"" + RuleName + "\""); }

        public static bool Start(Sampler s)
        {
            try
            {
                Stop(); m = s; GameAnalyzer.SessionEnded -= OnSessionEnded; GameAnalyzer.SessionEnded += OnSessionEnded; if (lastSession == null) LoadLastSession();
                GameAnalyzer.Alert -= OnAlert; GameAnalyzer.Alert += OnAlert;
                l = new HttpListener(); l.Prefixes.Add(TestPrefix ?? ("http://+:" + Port + "/")); l.Start(); LastError = "";
                if (TestPrefix == null) StartRefuse443();
                OpenFirewall();
                Thread th = new Thread(Loop); th.IsBackground = true; th.Start();
                return true;
            }
            catch (Exception ex) { LastError = ex.Message; l = null; Log.Write("Painel no celular: " + ex.Message); return false; }
        }

        // O Safari do iPhone tenta HTTPS antes de HTTP. Como o painel e HTTP, essa tentativa so falhava depois de ~12 s de espera (tempo esgotado).
        // Atender a porta 443 so para recusar a conexao na hora faz o Safari desistir do HTTPS logo e cair no HTTP. Cada tentativa fica no log.
        static System.Net.Sockets.TcpListener t443;
        static void StartRefuse443()
        {
            has443 = false;
            try
            {
                System.Net.Sockets.TcpListener tl = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Any, 443); tl.Start(); t443 = tl; has443 = true;
                Thread th = new Thread(delegate()
                {
                    while (true)
                    {
                        System.Net.Sockets.TcpClient cl;
                        try { cl = tl.AcceptTcpClient(); } catch { break; }
                        try { Log.Write("Painel: tentativa HTTPS na porta 443 de " + cl.Client.RemoteEndPoint + " (recusada de proposito)"); cl.Client.LingerState = new System.Net.Sockets.LingerOption(true, 0); cl.Close(); } catch { }
                    }
                });
                th.IsBackground = true; th.Start();
            }
            catch (Exception ex) { Log.Write("Painel: nao consegui atender a porta 443 (" + ex.Message + ")"); }
        }

        public static void Stop() { bool was = l != null; try { if (t443 != null) t443.Stop(); } catch { } t443 = null; try { if (l != null) { l.Stop(); l.Close(); } } catch { } l = null; if (was) CloseFirewall(); }

        static void Loop()
        {
            while (true)
            {
                HttpListener cur = l; if (cur == null || !cur.IsListening) break;
                HttpListenerContext c;
                try { c = cur.GetContext(); } catch { break; }
                // cada pedido em sua propria tarefa: um pedido lento (ex.: lista de programas, celular com Wi-Fi dormindo) nao trava os outros
                HttpListenerContext cc = c;
                ThreadPool.QueueUserWorkItem(delegate { try { Handle(cc); } catch { try { cc.Response.Abort(); } catch { } } });
            }
        }

        static void Send(HttpListenerContext c, int code, string type, string body)
        {
            byte[] b = Encoding.UTF8.GetBytes(body); c.Response.StatusCode = code; c.Response.ContentType = type + "; charset=utf-8"; c.Response.ContentLength64 = b.Length;
            c.Response.Headers["Cache-Control"] = "no-store"; c.Response.OutputStream.Write(b, 0, b.Length); c.Response.OutputStream.Close();
        }

        static void SendBytes(HttpListenerContext c, string type, byte[] b)
        {
            c.Response.StatusCode = 200; c.Response.ContentType = type; c.Response.ContentLength64 = b.Length; c.Response.Headers["Cache-Control"] = "no-store";
            c.Response.OutputStream.Write(b, 0, b.Length); c.Response.OutputStream.Close();
        }

        static string J(double v) { return v.ToString("0.#", CultureInfo.InvariantCulture); }

        // Texto seguro para dentro de uma string JSON (e JS)
        static string Esc(string t)
        {
            if (t == null) return "";
            StringBuilder b = new StringBuilder();
            foreach (char ch in t) { if (ch == '\\' || ch == '"') b.Append('\\').Append(ch); else if (ch < ' ') b.Append(' '); else b.Append(ch); }
            return b.ToString();
        }
        static string JsEsc(string t) { return Esc(t).Replace("'", "\\'"); }   // para dentro de aspas simples em JavaScript
        static string Hex(Color c) { return "#" + c.R.ToString("x2") + c.G.ToString("x2") + c.B.ToString("x2"); }

        // Frase curta sobre o que esta limitando o PC agora
        static string Verdict(Limit l)
        {
            switch (l)
            {
                case Limit.Cpu: return Lang.T("O limite agora é a CPU; a placa de vídeo está sobrando.");
                case Limit.Gpu: return Lang.T("O limite agora é a placa de vídeo (GPU), normal em jogos pesados.");
                case Limit.Ram: return Lang.T("A memória RAM está quase cheia.");
                case Limit.Vram: return Lang.T("A memória de vídeo está cheia.");
                case Limit.Temp: return Lang.T("A temperatura está no limite e o PC pode reduzir o desempenho.");
                case Limit.Cap: return Lang.T("O FPS está preso num limite (V-Sync ou limitador do jogo).");
                default: return Lang.T("Nada está no limite: desempenho equilibrado.");
            }
        }

        static string lastAlert = ""; static DateTime lastAlertAt = DateTime.MinValue;
        static void OnAlert(int kind, string msg) { lastAlert = msg ?? ""; lastAlertAt = DateTime.Now; }
        public static void PushAlert(string msg) { OnAlert(0, msg); }
        static string pageT = ""; static int pageSeq;
        public static void ForcePage(string t) { pageT = (t ?? "").Trim().ToLowerInvariant(); if (pageT.Length > 8) pageT = pageT.Substring(0, 8); pageSeq++; }
        static string cpuName;
        static string CpuNameCached()
        {
            if (cpuName != null) return cpuName;
            string n = "";
            try { using (System.Management.ManagementObjectSearcher q = new System.Management.ManagementObjectSearcher("SELECT Name FROM Win32_Processor")) foreach (System.Management.ManagementObject o in q.Get()) { n = Convert.ToString(o["Name"]).Trim(); break; } } catch { }
            cpuName = n; return n;
        }
        static SessionInfo lastSession;
        static void OnSessionEnded(SessionInfo i) { lastSession = i; }
        static void LoadLastSession()
        {
            try
            {
                SessionInfo best = null;
                foreach (SessionInfo i in SessionStore.Load()) if (best == null || i.Start > best.Start) best = i;
                if (best != null && (DateTime.Now - best.Start).TotalHours < 12) lastSession = best;
            }
            catch { }
        }

        public static Func<string, bool> OnAction;   // botoes do celular (ligar o Modo Gamer, limpar a RAM, barra compacta); definido pelo HUD

        public static string Json(Sampler s, int lv)
        {
            string game = s.GameName ?? ""; if (game.Length > 24) game = game.Substring(0, 24);
            Limit cur = GameAnalyzer.Active ? GameAnalyzer.Current : Limit.None;
            Color[] c = AppSettings.Colors;
            StringBuilder b = new StringBuilder();
            b.Append("{\"fps\":").Append(s.Fps).Append(",\"cpu\":").Append((int)s.CpuTotal).Append(",\"cpuT\":").Append(s.CpuTemp).Append(",\"gpu\":").Append(s.GpuUsage).Append(",\"gpuT\":").Append(s.GpuTemp)
             .Append(",\"ram\":").Append((int)s.RamPercent).Append(",\"ping\":").Append(s.PingMs)
             .Append(",\"vram\":\"").Append(s.GpuMemTotalMB >= 1024 && s.GpuMemUsedMB >= 0 ? J(s.GpuMemUsedMB / 1024.0) + "/" + J(s.GpuMemTotalMB / 1024.0) + " GB" : "").Append("\"")
             .Append(",\"vramP\":").Append(s.GpuMemTotalMB >= 1024 && s.GpuMemUsedMB >= 0 ? ((int)(s.GpuMemUsedMB * 100.0 / s.GpuMemTotalMB)).ToString() : "-1")
             .Append(",\"limit\":\"").Append(GameAnalyzer.Active ? LimitText.Short(cur) : "").Append("\",\"lc\":").Append((int)cur).Append(",\"act\":").Append(GameAnalyzer.Active ? 1 : 0)
             .Append(",\"gm\":").Append(GameMode.On ? 1 : 0).Append(",\"game\":\"").Append(Esc(game)).Append("\"")
             .Append(",\"vd\":\"").Append(GameAnalyzer.Active ? Esc(Verdict(cur)) : "").Append("\",\"title\":\"").Append(Esc(AppSettings.HudTitle)).Append("\"")
             .Append(",\"th\":{\"lo\":\"").Append(Hex(c[0])).Append("\",\"mid\":\"").Append(Hex(c[1])).Append("\",\"hi\":\"").Append(Hex(c[2])).Append("\",\"cr\":\"").Append(Hex(c[3])).Append("\",\"lb\":\"").Append(Hex(c[4])).Append("\",\"bg\":\"").Append(Hex(c[6])).Append("\"}");
            if (lastAlert.Length > 0 && (DateTime.Now - lastAlertAt).TotalSeconds < 60) b.Append(",\"al\":\"").Append(Esc(lastAlert.Length > 120 ? lastAlert.Substring(0, 120) : lastAlert)).Append("\"");
            b.Append(",\"cn\":\"").Append(Esc(CpuNameCached())).Append("\",\"gn\":\"").Append(Esc(s.GpuName ?? "")).Append("\",\"gw\":").Append(s.GpuPower).Append(",\"cw\":").Append(s.CpuPower)
             .Append(",\"ru\":").Append(J(s.RamUsedGB)).Append(",\"rt\":").Append(J(s.RamTotalGB)).Append(",\"nd\":").Append((long)s.NetDown).Append(",\"nu\":").Append((long)s.NetUp)
             .Append(",\"pl\":").Append(s.PingLoss).Append(",\"fl\":").Append(s.FpsLow1).Append(",\"fa\":").Append(s.FpsAvg);
            { string npt = NowPlaying.Title(); if (npt.Length > 0) b.Append(",\"np\":\"").Append(Esc(npt)).Append("\""); }
            { string stn = SteamNow.Name(); if (stn.Length > 0) b.Append(",\"st\":\"").Append(Esc(stn)).Append("\""); }
            b.Append(",\"fd\":").Append(Feeds.Json());
            b.Append(Live.Json());
            if (pageSeq > 0) b.Append(",\"pg\":{\"t\":\"").Append(Esc(pageT)).Append("\",\"s\":").Append(pageSeq).Append("}");
            if (lv >= 1) b.Append(",\"ib\":").Append(Inbox.Json()).Append(",\"ha\":").Append(HomeAssist.Configured() ? 1 : 0);
            b.Append(",\"dk\":[");
            DiskInfo[] dks = s.Disks; for (int di = 0; di < dks.Length && di < 6; di++) { if (di > 0) b.Append(','); b.Append("[\"").Append(Esc(dks[di].Letter ?? "")).Append("\",").Append((int)dks[di].Pct).Append(',').Append((int)Math.Max(0, dks[di].TotalGB - dks[di].UsedGB)).Append(']'); }
            b.Append(']');
            SessionInfo ls = lastSession;
            if (ls != null) b.Append(",\"ls\":{\"n\":\"").Append(Esc(ls.Name.Length > 24 ? ls.Name.Substring(0, 24) : ls.Name)).Append("\",\"avg\":").Append(ls.AvgFps).Append(",\"p1\":").Append(ls.P1Fps).Append(",\"st\":").Append(ls.Stutters)
             .Append(",\"ct\":").Append(ls.MaxCpuTemp).Append(",\"gt\":").Append(ls.MaxGpuTemp).Append(",\"lim\":\"").Append(Esc(LimitText.Long(ls.Main))).Append("\"}");
            b.Append(",\"ver\":\"").Append(Updater.VersionText).Append("\"");   // o painel aberto se recarrega quando o programa do PC muda de versao
            b.Append(",\"lv\":").Append(lv).Append(",\"rc\":").Append(AppSettings.RemoteOn ? 1 : 0);
            if (lv >= 1)
            {
                // Modo Foco (perfil 0 Economia, 1 Equilibrado, 2 Maximo), ultima nota da saude do PC e enderecos do PC (para o celular se achar se o IP mudar)
                int pf; if (!int.TryParse(Prefs.Get("perfil", "1"), out pf) || pf < 0 || pf > 2) pf = 1;
                DateTime hAt; int hs = HealthForm.LastScore(out hAt);
                b.Append(",\"pf\":").Append(pf).Append(",\"hs\":").Append(hs).Append(",\"hsa\":").Append(hs >= 0 ? (long)(DateTime.Now - hAt).TotalMinutes : -1);
                b.Append(",\"hn\":\"").Append(Esc(HostLabel())).Append("\",\"ad\":[");
                List<string> ips = CachedIps(); for (int i = 0; i < ips.Count; i++) b.Append(i > 0 ? "," : "").Append('"').Append(ips[i]).Append('"');
                b.Append("]");
            }
            if (lv >= 1 && ObsConfig.Enabled) b.Append(",\"ob\":").Append(ObsProto.StateJson(ObsClient.Snapshot(), Desk.WatchedMics()));
            if (lv >= 1) { string au = SysVol.Json(); if (au != null) b.Append(",\"au\":").Append(au); }
            if (lv >= 1) { bool nd, nm; Desk.AudioNeeds(out nd, out nm); if (nd || nm) b.Append(AppAudio.Json(nd, nm)); }   // Discord e microfone (so se a Mesa tem esses botoes)   // volume, mudo e nivel de som (widgets animados da Mesa)
            return b.Append("}").ToString();
        }

        // o app na tela inicial tem armazenamento separado do navegador: o token do aparelho pareado vai junto no endereco do atalho
        static string StartTk(string t) { return t != null && System.Text.RegularExpressions.Regex.IsMatch(t, "^[0-9a-fA-F]{16,128}$") ? "&t=" + t : ""; }

        // registro de quem acessa o painel (para achar problemas): pedidos frequentes (/d, /x/apps) so entram quando o estado do aparelho muda
        static readonly Dictionary<string, string> seenReq = new Dictionary<string, string>();
        static void LogReq(HttpListenerContext c, string path, string tk)
        {
            try
            {
                string ip = c.Request.RemoteEndPoint != null ? c.Request.RemoteEndPoint.Address.ToString() : "?";
                System.Collections.Specialized.NameValueCollection qq = c.Request.QueryString;
                string sig = (string.IsNullOrEmpty(tk) ? "sem-token" : "com-token") + " nivel=" + RemoteControl.LevelOf(tk)
                    + (qq["s"] != null ? " [app=" + qq["s"] + " token-no-endereco=" + qq["u"] + " token-guardado=" + qq["l"] + " inicio=" + (qq["f"] ?? "") + "]" : "");
                // consultas repetidas (numeros, musica, processos...) e o arrastar das barras de volume so entram no registro na primeira vez
                if ((c.Request.HttpMethod == "GET" && path != "/") || path == "/x/vol" || path == "/x/dcvol" || path == "/x/mixset")
                {
                    lock (seenReq) { string old; if (seenReq.TryGetValue(ip + path, out old) && old == sig) return; seenReq[ip + path] = sig; }
                }
                string ua = c.Request.UserAgent ?? ""; string kind = ua.Contains("iPhone") ? "iPhone" : ua.Contains("iPad") ? "iPad" : ua.Contains("Android") ? "Android" : "outro";
                Log.Write("Painel: " + c.Request.HttpMethod + " " + path + (path == "/pair" ? " modo=" + c.Request.QueryString["m"] : "") + (c.Request.QueryString["t"] != null ? " +token-no-endereco" : "") + " de " + ip + " [" + kind + "] " + sig);
            }
            catch { }
        }

        // o pedido veio do proprio PC? (loopback ou um dos enderecos deste PC: a conexao TCP nao deixa outro aparelho fingir isso)
        static bool IsSelf(System.Net.IPEndPoint ep)
        {
            if (ep == null) return false;
            System.Net.IPAddress a = ep.Address;
            if (System.Net.IPAddress.IsLoopback(a)) return true;
            try
            {
                foreach (System.Net.NetworkInformation.NetworkInterface ni in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
                    foreach (System.Net.NetworkInformation.UnicastIPAddressInformation u in ni.GetIPProperties().UnicastAddresses)
                        if (u.Address.Equals(a)) return true;
            }
            catch { }
            return false;
        }

        static void Handle(HttpListenerContext c)
        {
            string k = c.Request.QueryString["k"];
            if (string.IsNullOrEmpty(AppSettings.PhoneKey) || k != AppSettings.PhoneKey) { Send(c, 403, "text/plain", "403"); return; }
            string path = c.Request.Url.AbsolutePath, tk = c.Request.Headers["X-Tk"];
            bool post = c.Request.HttpMethod == "POST";
            LogReq(c, path, tk);
            if (path == "/pair")
            {
                // pareamento: m=1 Controlar, m=2 Administrar (com o PIN em p), m=0 automatico (so vale aberto no proprio PC).
                // Troca por um token que fica so no aparelho.
                int want; int.TryParse(c.Request.QueryString["m"], out want);
                bool self = IsSelf(c.Request.RemoteEndPoint);
                int plv = 0; string perr = "bad", nt = null;
                if (post && (want != 0 || self)) nt = RemoteControl.TryPair(want == 0 ? 2 : want, c.Request.Headers["X-Pin"], Query(c.Request.Url)["n"], self, out plv, out perr);
                else if (post) perr = "ask";
                Send(c, 200, "application/json", nt != null ? "{\"ok\":1,\"tk\":\"" + nt + "\",\"lv\":" + plv + "}" : "{\"ok\":0,\"e\":\"" + perr + "\"}"); return;
            }
            int lv = RemoteControl.LevelOf(tk);
            if (path == "/d") { Send(c, 200, "application/json", Json(m, lv)); return; }
            if (path == "/p")
            {
                // "o PC esta aqui?": usado pelo celular para achar o PC num endereco novo; responde so a quem tem a chave
                c.Response.Headers["Access-Control-Allow-Origin"] = "*";
                Send(c, 200, "application/json", "{\"ok\":1}"); return;
            }
            if (path.StartsWith("/x/")) { HandleRemote(c, path, lv, tk, post); return; }
            if (path == "/a")
            {
                // acoes do celular: so por POST (um link aberto sem querer nao pode ligar nada) e so as tres conhecidas
                string a = c.Request.QueryString["do"]; bool ok = false;
                if (post && (a == "game" || a == "clean" || a == "compact") && OnAction != null) { try { ok = OnAction(a); } catch { } Log.Write("Painel no celular: acao '" + a + "' " + (ok ? "feita" : "falhou")); }
                Send(c, ok ? 200 : 400, "application/json", ok ? "{\"ok\":1}" : "{\"ok\":0}"); return;
            }
            if (path == "/f")
            {
                // fontes do visual novo (Geist e Geist Mono, embutidas no programa): so as da lista, nunca um nome qualquer
                string fn = c.Request.QueryString["n"] ?? "";
                if (Array.IndexOf(PhoneFonts, fn) < 0) { Send(c, 404, "text/plain", "404"); return; }
                SendResource(c, fn, "font/ttf", 86400);
                return;
            }
            if (path == "/i")
            {
                // icone do atalho na tela inicial do celular (a logo do programa)
                try
                {
                    using (Stream rs = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("phone-icon.png"))
                    {
                        byte[] ib = new byte[rs.Length]; int got = 0; while (got < ib.Length) { int n = rs.Read(ib, got, ib.Length - got); if (n <= 0) break; got += n; }
                        c.Response.StatusCode = 200; c.Response.ContentType = "image/png"; c.Response.ContentLength64 = got; c.Response.Headers["Cache-Control"] = "max-age=3600";
                        c.Response.OutputStream.Write(ib, 0, got); c.Response.OutputStream.Close();
                    }
                }
                catch { Send(c, 404, "text/plain", "404"); }
                return;
            }
            if (path == "/m")
            {
                Send(c, 200, "application/manifest+json", "{\"name\":\"" + Esc(AppSettings.HudTitle) + "\",\"short_name\":\"BMonitor\",\"start_url\":\"/?k=" + Uri.EscapeDataString(k) + StartTk(c.Request.QueryString["t"]) + "\",\"display\":\"fullscreen\",\"icons\":[{\"src\":\"/i?k=" + Uri.EscapeDataString(k) + "\",\"sizes\":\"256x256\",\"type\":\"image/png\",\"purpose\":\"any\"}],\"background_color\":\"" + Hex(AppSettings.Colors[6]) + "\",\"theme_color\":\"" + Hex(AppSettings.Colors[6]) + "\"}");
                return;
            }
            // @@SELF@@: aberto no proprio PC (segunda tela) -> o painel passa a usar 127.0.0.1, que nao muda quando o IP da rede muda
            Send(c, 200, "text/html", Page().Replace("@@K@@", Uri.EscapeDataString(k)).Replace("@@SELF@@", IsSelf(c.Request.RemoteEndPoint) ? "1" : "0"));
        }

        // enderecos do PC na rede (guardados 30 s: o status e pedido 1 vez por segundo por aparelho)
        static List<string> ipCache = new List<string>(); static DateTime ipAt = DateTime.MinValue;
        static List<string> CachedIps()
        {
            lock (ipCache)
            {
                if ((DateTime.Now - ipAt).TotalSeconds > 30) { ipCache.Clear(); foreach (string[] a in Addresses()) if (!ipCache.Contains(a[1])) ipCache.Add(a[1]); ipAt = DateTime.Now; }
                return new List<string>(ipCache);
            }
        }
        // nome do PC na rede local (o celular tenta <nome>.local quando o IP muda)
        static string HostLabel()
        {
            string n = (Environment.MachineName ?? "").ToLowerInvariant();
            return System.Text.RegularExpressions.Regex.IsMatch(n, "^[a-z0-9-]{1,63}$") ? n : "";
        }

        // checagem de saude sem abrir a janela: monta os itens fora da tela (na thread da interface) e espera o hardware terminar
        static string HealthJson()
        {
            Form owner = Application.OpenForms.Count > 0 ? Application.OpenForms[0] : null;
            HealthForm f = null;
            MethodInvoker mk = delegate { f = new HealthForm(); IntPtr hw = f.Handle; };   // o handle deixa a checagem de hardware terminar sem mostrar a janela
            if (owner != null && owner.InvokeRequired) owner.Invoke(mk); else mk();
            if (f == null) return "{\"ok\":0}";
            f.Done.WaitOne(30000);
            StringBuilder b = new StringBuilder();
            MethodInvoker rd = delegate
            {
                b.Append("{\"ok\":1,\"s\":").Append(f.Score).Append(",\"i\":[");
                for (int i = 0; i < f.Found.Count; i++)
                    b.Append(i > 0 ? "," : "").Append("{\"st\":").Append(f.Found[i][0]).Append(",\"t\":\"").Append(Esc(f.Found[i][1])).Append("\",\"d\":\"").Append(Esc(f.Found[i][2])).Append("\"}");
                b.Append("]}");
                f.Dispose();
            };
            if (owner != null && owner.InvokeRequired) owner.Invoke(rd); else rd();
            return b.ToString();
        }

        // limpeza de disco: categorias com o tamanho que cada uma libera
        static string CleanScanJson()
        {
            List<CleanCat> l = DiskCleaner.Categories(); StringBuilder b = new StringBuilder("{\"ok\":1,\"c\":[");
            for (int i = 0; i < l.Count; i++)
            {
                long sz = 0; try { sz = DiskCleaner.Scan(l[i]); } catch { }
                b.Append(i > 0 ? "," : "").Append("{\"n\":\"").Append(Esc(l[i].Name)).Append("\",\"d\":\"").Append(Esc(l[i].Desc)).Append("\",\"z\":").Append(sz)
                 .Append(",\"f\":\"").Append(Esc(DiskCleaner.Fmt(sz))).Append("\",\"on\":").Append(l[i].Default ? 1 : 0).Append("}");
            }
            return b.Append("]}").ToString();
        }

        // limpa as categorias pedidas (indices separados por virgula); devolve o texto com o espaco liberado
        static string CleanRun(string sel, string dev)
        {
            if (string.IsNullOrEmpty(sel)) return null;
            List<CleanCat> l = DiskCleaner.Categories(); long total = 0; int n = 0;
            foreach (string x in sel.Split(','))
            {
                int i; if (!int.TryParse(x, out i) || i < 0 || i >= l.Count) continue;
                try { total += DiskCleaner.Clean(l[i]); n++; } catch { }
            }
            if (n == 0) return null;
            Log.Write("Painel (" + dev + "): limpeza de disco, " + n + " categoria(s), " + DiskCleaner.Fmt(total));
            return Lang.T("Limpeza concluída: ") + DiskCleaner.Fmt(total) + Lang.T(" liberados.");
        }

        // parametros do endereco sempre em UTF-8 (o HttpListener usa o codigo de pagina do Windows quando o pedido nao diz, e os acentos viravam "Ã¡")
        static System.Collections.Specialized.NameValueCollection Query(Uri u)
        {
            System.Collections.Specialized.NameValueCollection r = new System.Collections.Specialized.NameValueCollection();
            string qs = u == null ? "" : u.Query; if (qs.StartsWith("?")) qs = qs.Substring(1);
            foreach (string part in qs.Split('&'))
            {
                if (part.Length == 0) continue; int e = part.IndexOf('=');
                string k = e < 0 ? part : part.Substring(0, e), v = e < 0 ? "" : part.Substring(e + 1);
                try { k = Uri.UnescapeDataString(k.Replace('+', ' ')); v = Uri.UnescapeDataString(v.Replace('+', ' ')); } catch { }
                if (r[k] == null) r[k] = v;
            }
            return r;
        }

        static readonly string[] PhoneFonts = { "Geist-Regular.ttf", "Geist-SemiBold.ttf", "Geist-Bold.ttf", "GeistMono-Regular.ttf", "GeistMono-SemiBold.ttf" };

        // envia um arquivo embutido no programa (fonte do painel) com cache no aparelho
        static void SendResource(HttpListenerContext c, string res, string type, int maxAge)
        {
            try
            {
                using (Stream rs = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream(res))
                {
                    if (rs == null) { Send(c, 404, "text/plain", "404"); return; }
                    byte[] ib = new byte[rs.Length]; int got = 0; while (got < ib.Length) { int n = rs.Read(ib, got, ib.Length - got); if (n <= 0) break; got += n; }
                    c.Response.StatusCode = 200; c.Response.ContentType = type; c.Response.ContentLength64 = got; c.Response.Headers["Cache-Control"] = "max-age=" + maxAge;
                    c.Response.OutputStream.Write(ib, 0, got); c.Response.OutputStream.Close();
                }
            }
            catch { try { Send(c, 404, "text/plain", "404"); } catch { } }
        }

        // Controle do PC (so aparelhos pareados): programas abertos, energia e aparencia. Tudo que e perigoso exige nivel Administrador + PIN.
        static void HandleRemote(HttpListenerContext c, string path, int lv, string tk, bool post)
        {
            System.Collections.Specialized.NameValueCollection q = Query(c.Request.Url); string dev = RemoteControl.NameOf(tk);
            if (lv < 1) { Send(c, 403, "application/json", "{\"ok\":0,\"e\":\"perm\"}"); return; }
            if (!post)
            {
                if (path == "/x/apps") { Send(c, 200, "application/json", RemoteControl.AppsJson()); return; }
                if (path == "/x/mix")
                {
                    StringBuilder mb = new StringBuilder("{\"o\":["); List<OutDev.Dev> ds = OutDev.List();
                    for (int di = 0; di < ds.Count; di++) mb.Append(di > 0 ? "," : "").Append("{\"n\":\"").Append(Esc(ds[di].Name)).Append("\",\"d\":").Append(ds[di].Def ? 1 : 0).Append("}");
                    mb.Append("],\"a\":["); List<AppAudio.MixApp> ms = AppAudio.MixList();
                    for (int mi = 0; mi < ms.Count; mi++) mb.Append(mi > 0 ? "," : "").Append("{\"n\":\"").Append(Esc(ms[mi].Name)).Append("\",\"v\":").Append(ms[mi].Vol).Append(",\"m\":").Append(ms[mi].Mute ? 1 : 0).Append("}");
                    Send(c, 200, "application/json", mb.Append("]}").ToString()); return;
                }
                if (path == "/x/procs") { Send(c, 200, "application/json", RemoteControl.ProcsJson()); return; }
                if (path == "/x/media") { Send(c, 200, "application/json", MediaNow.Json()); return; }
                if (path == "/x/cover")
                {
                    byte[] cb = MediaNow.Cover();
                    if (cb == null || cb.Length < 8) { Send(c, 404, "text/plain", "404"); return; }
                    SendBytes(c, cb[0] == 0x89 ? "image/png" : "image/jpeg", cb); return;
                }
                if (path == "/x/agenda") { Send(c, 200, "application/json", Agenda.Get(q["u"])); return; }
                if (path == "/x/ha") { Send(c, 200, "application/json", HomeAssist.State(q["e"])); return; }
                if (path == "/x/s") { Send(c, 200, "application/json", SettingsJson()); return; }
                if (path == "/x/profiles") { Send(c, 200, "application/json", DeskPresets.ProfilesJson()); return; }
                if (path == "/x/deck") { Send(c, 200, "application/json", Desk.Get(q["d"]).Json()); return; }
                if (path == "/x/catalog") { Send(c, 200, "application/json", DeskPresets.CatalogJson(Desk.Catalog(q["d"]))); return; }
                if (path == "/x/health") { Log.Write("Painel (" + dev + "): checagem de saude"); Send(c, 200, "application/json", HealthJson()); return; }
                if (path == "/x/cleanscan")
                {
                    if (lv < 2) { Send(c, 403, "application/json", "{\"ok\":0,\"e\":\"perm\"}"); return; }
                    Send(c, 200, "application/json", CleanScanJson()); return;
                }
                Send(c, 405, "application/json", "{\"ok\":0}"); return;
            }
            if (path == "/x/perfil" || path == "/x/cleanrun")
            {
                if (lv < 2) { Send(c, 403, "application/json", "{\"ok\":0,\"e\":\"perm\"}"); return; }
                string msg = null;
                try
                {
                    if (path == "/x/perfil")
                    {
                        int p; if (int.TryParse(q["p"], out p) && p >= 0 && p <= 2) { msg = Boost.SetProfile(p, m); Log.Write("Painel (" + dev + "): perfil " + p); }
                    }
                    else msg = CleanRun(q["c"], dev);
                }
                catch (Exception ex) { Log.Write("Painel: " + ex.Message); }
                Send(c, msg != null ? 200 : 400, "application/json", msg != null ? "{\"ok\":1,\"m\":\"" + Esc(msg) + "\"}" : "{\"ok\":0}"); return;
            }
            bool ok = false; string err = "", dmsg = "";
            try
            {
                if (path == "/x/close") { long h; uint pid; if (long.TryParse(q["h"], out h) && uint.TryParse(q["p"], out pid)) ok = RemoteControl.CloseWindow(h, pid, dev); }
                else if (path == "/x/kill")
                {
                    if (lv < 2) err = "perm"; else if (!RemoteControl.CheckPin(c.Request.Headers["X-Pin"])) err = "pin";
                    else { int pid; ok = int.TryParse(q["p"], out pid) && RemoteControl.KillProcess(pid, dev); }
                }
                else if (path == "/x/mixset") { int mv; ok = int.TryParse(q["v"], out mv) && AppAudio.MixSet(q["n"], mv); }
                else if (path == "/x/mixmute") ok = AppAudio.MixMute(q["n"]);
                else if (path == "/x/outset") { ok = OutDev.SetDefaultByName(q["n"]); Log.Write("Controle remoto (" + dev + "): saida de audio " + (ok ? "trocada" : "recusada")); }
                else if (path == "/x/mediacmd") { double ms; double.TryParse(q["s"], NumberStyles.Float, CultureInfo.InvariantCulture, out ms); ok = MediaNow.Cmd(q["c"], ms); }
                else if (path == "/x/panic") ok = Live.Panic(q["on"] != "0");
                else if (path == "/x/inboxclear") { Inbox.Clear(); ok = true; }
                else if (path == "/x/type") { string tt = q["t"]; ok = !string.IsNullOrEmpty(tt) && tt.Length <= 400 && Desk.TypeText(tt); Log.Write("Controle remoto (" + dev + "): texto digitado do celular " + (ok ? "enviado" : "recusado")); }
                else if (path == "/x/haset") ok = HomeAssist.Act(q["e"], q["a"]);
                else if (path == "/x/haconf") { if (lv < 2) err = "perm"; else if (!RemoteControl.CheckPin(c.Request.Headers["X-Pin"])) err = "pin"; else { ok = HomeAssist.Conf(q["u"], q["t"]); Log.Write("Controle remoto (" + dev + "): Home Assistant " + (ok ? "configurado" : "recusado")); } }
                else if (path == "/x/feedset") { if (lv < 2) err = "perm"; else ok = Feeds.Set(q["n"], q["v"]); }
                else if (path == "/x/killname")
                {
                    if (lv < 2) err = "perm"; else if (!RemoteControl.CheckPin(c.Request.Headers["X-Pin"])) err = "pin";
                    else ok = RemoteControl.KillByName(q["n"], dev);
                }
                else if (path == "/x/power")
                {
                    string d = q["do"];
                    if (d == "lock" || d == "cancel" || d == "screen") ok = RemoteControl.Power(d, dev);
                    else if (d == "sleep" || d == "restart" || d == "shutdown")
                    {
                        if (lv < 2) err = "perm"; else if (!RemoteControl.CheckPin(c.Request.Headers["X-Pin"])) err = "pin"; else ok = RemoteControl.Power(d, dev);
                    }
                }
                else if (path == "/x/deckmv") { int mi, md; ok = int.TryParse(q["i"], out mi) && int.TryParse(q["m"], out md) && Desk.Get(q["d"]).Move(mi, md); }
                else if (path == "/x/deckset") { int si; ok = int.TryParse(q["i"], out si) && Desk.Get(q["d"]).SetLook(si, q["n"], q["c"], q["s"], q["t"]); }
                else if (path == "/x/deckorder") ok = Desk.Get(q["d"]).Reorder(q["o"]);
                else if (path == "/x/dcsetup") { if (lv < 2) err = "perm"; else { string dr = DiscordBot.RunFromPhone(); ok = dr == null; if (!ok) dmsg = dr; } }   // robo que cadastra F13/F14 no Discord
                else if (path == "/x/deckdel") { int di; ok = int.TryParse(q["i"], out di) && Desk.Get(q["d"]).Remove(di); }
                else if (path == "/x/deckadd") { int ai; ok = int.TryParse(q["p"], out ai) && Desk.Get(q["d"]).AddPreset(Desk.Catalog(q["d"]), ai); }
                else if (path == "/x/profile") { int pi; ok = int.TryParse(q["i"], out pi) && Desk.Get(q["d"] == "stream" ? "" : q["d"]).ApplyProfile(pi, q["r"] == "1"); }
                else if (path == "/x/vol") { int vv; ok = int.TryParse(q["v"], out vv) && vv >= 0 && vv <= 100 && SysVol.SetPercent(vv); }
                else if (path == "/x/dcvol") { int vv; ok = int.TryParse(q["v"], out vv) && vv >= 0 && vv <= 100 && AppAudio.SetDiscordPercent(vv); }
                else if (path == "/x/btn") { int bi; ok = int.TryParse(q["i"], out bi) && Desk.Get(q["d"]).Run(bi, dev); }
                else if (path == "/x/s") { if (RemoteControl.OnSetting != null) { ok = RemoteControl.OnSetting(q["set"], q["a"], q["b"]); Log.Write("Controle remoto (" + dev + "): ajuste '" + q["set"] + "' " + (ok ? "feito" : "recusado")); } }
            }
            catch (Exception ex) { Log.Write("Controle remoto: " + ex.Message); }
            Send(c, ok ? 200 : (err == "pin" ? 401 : err == "perm" ? 403 : 400), "application/json", "{\"ok\":" + (ok ? 1 : 0) + (err.Length > 0 ? ",\"e\":\"" + err + "\"" : "") + (dmsg.Length > 0 ? ",\"m\":" + new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(dmsg) : "") + "}");
        }

        static string HexRgb(int r, int g, int b) { return "#" + r.ToString("x2") + g.ToString("x2") + b.ToString("x2"); }
        static string SettingsJson()
        {
            StringBuilder b = new StringBuilder("{\"pr\":["); int[][] pr = SettingsForm.PresetRgb;
            for (int i = 0; i < pr.Length; i++)
            {
                int[] x = pr[i];
                b.Append(i > 0 ? "," : "").Append("{\"n\":\"").Append(Esc(SettingsForm.PresetNames[i])).Append("\",\"c\":[");
                for (int j = 0; j < 5; j++) b.Append(j > 0 ? "," : "").Append("\"").Append(HexRgb(x[j * 3], x[j * 3 + 1], x[j * 3 + 2])).Append("\"");
                b.Append(",\"").Append(HexRgb(x[15], x[16], x[17])).Append("\"]}");
            }
            Color[] cc = AppSettings.Colors; int[] idx = new int[] { 0, 1, 2, 3, 4, 6 };
            b.Append("],\"cur\":[");
            for (int j = 0; j < idx.Length; j++) b.Append(j > 0 ? "," : "").Append("\"").Append(Hex(cc[idx[j]])).Append("\"");
            b.Append("],\"tg\":{\"stream\":").Append(AppSettings.Streamer ? 1 : 0).Append(",\"f\":").Append(AppSettings.Fahrenheit ? 1 : 0).Append(",\"clock\":").Append(AppSettings.ShowClock ? 1 : 0).Append(",\"fps\":").Append(AppSettings.ShowFpsStats ? 1 : 0)
             .Append("},\"title\":\"").Append(Esc(AppSettings.HudTitle)).Append("\"}");
            return b.ToString();
        }
        // Textos da pagina (traduzidos) e frases de "personalidade", entregues como objetos JS
        static string Texts()
        {
            string[][] t = new string[][] {
                new string[] { "cpu", "CPU" }, new string[] { "gpu", "GPU" }, new string[] { "ram", "RAM" }, new string[] { "vram", "VRAM" }, new string[] { "ping", "Ping" },
                new string[] { "cpuT", Lang.T("CPU temp.") }, new string[] { "gpuT", Lang.T("GPU temp.") },
                new string[] { "noGame", Lang.T("Nenhum jogo em foco") }, new string[] { "avg", Lang.T("média") }, new string[] { "min", Lang.T("mín.") }, new string[] { "mn", Lang.T("mín") }, new string[] { "me", Lang.T("méd") }, new string[] { "mx", Lang.T("máx") },
                new string[] { "off", Lang.T("Sem conexão com o PC...") },
                new string[] { "aGame", Lang.T("Modo Gamer") }, new string[] { "aClean", Lang.T("Limpar RAM") }, new string[] { "aCompact", Lang.T("Barra compacta") },
                new string[] { "done", Lang.T("Pronto!") }, new string[] { "fail", Lang.T("Não deu certo") },
                new string[] { "edHint", Lang.T("Escolha o que aparece e a ordem dos cards: use as setas ou arraste os cards (fica salvo neste aparelho).") }, new string[] { "reset", Lang.T("Restaurar o padrão") },
                new string[] { "lastGame", Lang.T("Última partida") }, new string[] { "lim", Lang.T("Limite principal:") },
                new string[] { "sAvg", Lang.T("FPS médio") }, new string[] { "s1", "1% low" }, new string[] { "sSt", Lang.T("travadas") }, new string[] { "sT", Lang.T("temp. máx.") },
                new string[] { "alT", Lang.T("Temperatura alta: {0}°C") }, new string[] { "alP", Lang.T("Ping alto: {0} ms") }, new string[] { "alF", Lang.T("Queda forte de FPS!") },
                new string[] { "tPanel", Lang.T("Painel") }, new string[] { "tApps", Lang.T("Programas") }, new string[] { "tSet", Lang.T("Ajustes") }, new string[] { "tDesk", Lang.T("Mesa") }, new string[] { "pcPh", Lang.T("PIN do PC") }, new string[] { "pcGo", Lang.T("Entrar") }, new string[] { "hintShort", Lang.T("Este aparelho só mostra os números. O que ele pode fazer no PC? Controlar: programas, volume e Mesa. Administrar: também desligar e reiniciar (pede o PIN).") }, new string[] { "lvView", Lang.T("Só ver") }, new string[] { "lvCtl", Lang.T("Controlar") }, new string[] { "lvAdm", Lang.T("Administrar") }, new string[] { "hintLink", Lang.T("Parear para controlar") }, new string[] { "hintNone", Lang.T("Este aparelho ainda não está pareado, por isso só mostra os números. Para controlar o PC, no PC abra Ajustes > Segunda tela e leia o QR Code de lá.") }, new string[] { "hintBad", Lang.T("O pareamento deste aparelho não vale mais (foi removido no PC). Pareie de novo lendo o QR Code em Ajustes > Segunda tela.") }, new string[] { "instIos", Lang.T("Para abrir como um app: toque em Compartilhar e depois em Adicionar à Tela de Início.") }, new string[] { "instAnd", Lang.T("Para abrir como um app: toque no menu ⋮ do navegador e depois em Adicionar à tela inicial.") }, new string[] { "instNo", Lang.T("Agora não") }, new string[] { "dkEdit", Lang.T("Editar") }, new string[] { "dkFill", Lang.T("Preencher") }, new string[] { "dkDone", Lang.T("Concluir") }, new string[] { "dkName", Lang.T("Nome") }, new string[] { "dkCol", Lang.T("Cor") }, new string[] { "dkNoCol", Lang.T("Sem cor") }, new string[] { "dkSave", Lang.T("Salvar") }, new string[] { "dkHint", Lang.T("Arraste para mudar a ordem, toque para editar") }, new string[] { "noDesk", Lang.T("Nenhum widget na Mesa. Toque em Editar e depois em + para adicionar.") },
                new string[] { "szH", Lang.T("Tamanho") }, new string[] { "sz1", Lang.T("Pequeno") }, new string[] { "sz2", Lang.T("Largo") }, new string[] { "sz3", Lang.T("Grande") }, new string[] { "dkDel", Lang.T("Remover") }, new string[] { "dcSet", Lang.T("Configurar no Discord") }, new string[] { "dcSetH", Lang.T("O programa cadastra sozinho o atalho no Discord do PC (F13 para mutar, F14 para ensurdecer).") }, new string[] { "dcAsk", Lang.T("O PC vai abrir o Discord e cadastrar os atalhos sozinho. Não use o teclado e o mouse do PC até terminar (cerca de 20 segundos).") }, new string[] { "dcRun", Lang.T("Configurando no Discord...") }, new string[] { "dcOk", Lang.T("Pronto! O Discord agora muta com F13 e ensurdece com F14, e os botões Mutar mic e Ensurdecer do programa já usam essas teclas. Funciona com o jogo na frente.") }, new string[] { "dkDelQ", Lang.T("Remover {0} da Mesa?") }, new string[] { "addH", Lang.T("Adicionar widget") }, new string[] { "added", Lang.T("Adicionado") }, new string[] { "libRm", Lang.T("Removido da lista") }, new string[] { "dkFull", Lang.T("Limite de 24 widgets atingido") }, new string[] { "dkCancel", Lang.T("Cancelar") },
                new string[] { "appsH", Lang.T("Programas abertos") }, new string[] { "close", Lang.T("Fechar") }, new string[] { "force", Lang.T("Forçar") }, new string[] { "noApps", Lang.T("Nenhum programa com janela aberta.") },
                new string[] { "pwrH", Lang.T("Energia do PC") }, new string[] { "lock", Lang.T("Bloquear") }, new string[] { "sleep", Lang.T("Suspender") }, new string[] { "restart", Lang.T("Reiniciar") }, new string[] { "shutdown", Lang.T("Desligar") }, new string[] { "cancelPwr", Lang.T("Cancelar") },
                new string[] { "pinAsk", Lang.T("Digite o PIN para continuar") }, new string[] { "pinBad", Lang.T("PIN errado (ou bloqueado por alguns minutos).") }, new string[] { "confirmQ", Lang.T("Confirmar: {0}?") }, new string[] { "shutIn", Lang.T("O PC vai {0} em 20 segundos.") },
                new string[] { "setH", Lang.T("Aparência do HUD") }, new string[] { "themeH", Lang.T("Temas") }, new string[] { "colH", Lang.T("Cores") },
                new string[] { "cLo", Lang.T("Baixo (ok)") }, new string[] { "cMid", Lang.T("Médio") }, new string[] { "cHi", Lang.T("Alto") }, new string[] { "cCr", Lang.T("Crítico") }, new string[] { "cLb", Lang.T("Rótulos") }, new string[] { "cBg", Lang.T("Fundo") },
                new string[] { "tgH", Lang.T("Opções") }, new string[] { "tgStream", Lang.T("Modo streamer") }, new string[] { "tgF", Lang.T("Temperatura em °F") }, new string[] { "tgClock", Lang.T("Mostrar o relógio") }, new string[] { "tgFps", Lang.T("Média e 1% low do FPS") }, new string[] { "titleL", Lang.T("Título do HUD") },
                new string[] { "noPerm", Lang.T("Sem permissão para isso.") }, new string[] { "paired", Lang.T("Aparelho pareado!") }, new string[] { "pairFail", Lang.T("Não foi possível parear.") }, new string[] { "noPin", Lang.T("Defina um PIN no PC antes (Configurações > Painel remoto).") }, new string[] { "pairOff", Lang.T("O controle está desligado no PC.") }, new string[] { "pairedSelf", Lang.T("Aberto no próprio PC: entrou como Administrador.") },
                new string[] { "tStream", Lang.T("Stream") }, new string[] { "profH", Lang.T("Perfis prontos") }, new string[] { "profRep", Lang.T("Substituir") }, new string[] { "profAdd", Lang.T("Adicionar") }, new string[] { "profQ", Lang.T("Substituir todos os botões da Mesa pelo perfil {0}?") }, new string[] { "profOk", Lang.T("Perfil aplicado.") }, new string[] { "obsOff", Lang.T("OBS não conectado") }, new string[] { "obsLive", Lang.T("AO VIVO") }, new string[] { "obsOffline", Lang.T("OFFLINE") }, new string[] { "obsRec", Lang.T("Gravando") }, new string[] { "obsPaused", Lang.T("Pausado") }, new string[] { "obsStopQ", Lang.T("Parar a transmissão ao vivo?") }, new string[] { "obsStop", Lang.T("Parar") }, new string[] { "obsGone", Lang.T("Não encontrado no OBS") }, new string[] { "noStream", Lang.T("Nenhum widget na aba Stream. Crie no PC, em Ajustes > Segunda tela.") },
                new string[] { "pfH", Lang.T("Modo Foco") }, new string[] { "pf0", Lang.T("Economia") }, new string[] { "pf1", Lang.T("Equilibrado") }, new string[] { "pf2", Lang.T("Máximo") },
                new string[] { "pfS0", Lang.T("Eco") }, new string[] { "pfS1", Lang.T("Equil.") }, new string[] { "pfS2", Lang.T("Máx") },
                new string[] { "pfMaxQ", Lang.T("O perfil Máximo liga o Modo Foco e fecha os programas da lista dele. Continuar?") },
                new string[] { "mtH", Lang.T("Manutenção") }, new string[] { "hsH", Lang.T("Saúde do PC") }, new string[] { "hsGo", Lang.T("Checar agora") }, new string[] { "hsRunS", Lang.T("Checando...") },
                new string[] { "hsRun", Lang.T("Checando a saúde do PC, leva alguns segundos...") }, new string[] { "hsDone", Lang.T("Nota da saúde: {0}") },
                new string[] { "hsOk", Lang.T("{0} itens em ordem.") }, new string[] { "hsFix", Lang.T("Para corrigir, abra a Checagem de saúde no PC.") }, new string[] { "hsNone", Lang.T("Ainda não foi checado.") },
                new string[] { "agoN", Lang.T("agora") }, new string[] { "agoM", Lang.T("há {0} min") }, new string[] { "agoH", Lang.T("há {0} h") }, new string[] { "agoD", Lang.T("há {0} d") },
                new string[] { "clH", Lang.T("Limpeza de disco") }, new string[] { "clScan", Lang.T("Analisar") }, new string[] { "clScanning", Lang.T("Analisando...") },
                new string[] { "clHint", Lang.T("Veja quanto espaço dá para liberar antes de limpar.") }, new string[] { "clRun", Lang.T("Limpar") },
                new string[] { "clQ", Lang.T("Apagar {0} de arquivos? Não dá para desfazer.") }, new string[] { "clSel", Lang.T("Marcado: {0}") }, new string[] { "clNone", Lang.T("Marque pelo menos um item.") },
                new string[] { "seek", Lang.T("Procurando o PC na rede...") }, new string[] { "fixH", Lang.T("Endereço fixo") },
                new string[] { "fixT", Lang.T("Este PC também responde em {0}. Esse endereço não muda quando o IP do PC muda: abra por ele e adicione de novo à tela inicial.") },
                new string[] { "fixGo", Lang.T("Abrir pelo endereço fixo") }, new string[] { "fixOn", Lang.T("Você já está usando o endereço fixo deste PC.") }, new string[] { "pcsH", Lang.T("Seus PCs") }, new string[] { "pcsT", Lang.T("Para trocar de PC por aqui: no painel do outro PC, toque em Copiar link deste PC e cole aqui em Adicionar PC. Os PCs aparecem no topo do Painel.") }, new string[] { "pcsCopy", Lang.T("Copiar link deste PC") }, new string[] { "pcsCopied", Lang.T("Link copiado. Abra o painel do outro PC e toque em Adicionar PC.") }, new string[] { "pcsAdd", Lang.T("Adicionar PC") }, new string[] { "pcsAsk", Lang.T("Cole o link do painel do outro PC") }, new string[] { "pcsBad", Lang.T("Esse link não é de um painel do BMonitor.") }, new string[] { "pcsSame", Lang.T("Esse link é deste mesmo PC.") }, new string[] { "pcsDone", Lang.T("PC adicionado. Ele aparece no topo do Painel.") }, new string[] { "pcsDel", Lang.T("Remover") }, new string[] { "npNow", Lang.T("Tocando agora") }, new string[] { "kaDisk", Lang.T("Disco {0}") }, new string[] { "kaFree", Lang.T("{0} GB livres") }, new string[] { "kaVol", Lang.T("Volume") }, new string[] { "kaDrag", Lang.T("arraste") }, new string[] { "kaHum", Lang.T("umidade") }, new string[] { "wxD", Lang.T("Céu limpo|Parcialmente nublado|Nublado|Neblina|Garoa|Chuva|Neve|Pancadas de chuva|Tempestade") },
                new string[] { "wStart", Lang.T("Iniciar") },
                new string[] { "wRun", Lang.T("Contando") },
                new string[] { "wPaused", Lang.T("Pausado") },
                new string[] { "tDone", Lang.T("Acabou") },
                new string[] { "pmWork", Lang.T("Foco") },
                new string[] { "pmBreak", Lang.T("Pausa") },
                new string[] { "wBat", Lang.T("Bateria do celular") },
                new string[] { "wCharging", Lang.T("Carregando") },
                new string[] { "wDisks", Lang.T("Discos") },
                new string[] { "wNet", Lang.T("Rede") },
                new string[] { "wNoGame", Lang.T("Sem jogo da Steam") },
                new string[] { "wAmb", Lang.T("Ambiente") },
                new string[] { "mixH", Lang.T("Mixer de áudio") },
                new string[] { "mixApps", Lang.T("Volume por programa") },
                new string[] { "mixMute", Lang.T("Mutar") },
                new string[] { "mixMuted", Lang.T("Mudo") },
                new string[] { "mixNone", Lang.T("Nenhum programa com áudio agora") },
                new string[] { "mixOut", Lang.T("Saída de áudio") },
                new string[] { "wNow", Lang.T("Tocando agora") }, new string[] { "wNoMusic", Lang.T("Nada tocando") },
                new string[] { "tl_weather", Lang.T("Cidade (para escolher o estado: Campinas, São Paulo)") }, new string[] { "tl_world", Lang.T("Fuso (ex.: America/New_York)") }, new string[] { "tl_timer", Lang.T("Minutos") },
                new string[] { "tl_pomo", Lang.T("Foco e pausa em minutos (ex.: 25,5)") }, new string[] { "tl_name", Lang.T("Nome") }, new string[] { "tl_feed", Lang.T("Nome do valor (webhook)") },
                new string[] { "pgLbl", Lang.T("Página") },
                new string[] { "bgLens", Lang.T("Efeito de lente (refração)") },
                new string[] { "bgH", Lang.T("Fundo da página") },
                new string[] { "bgPick", Lang.T("Escolher imagem") },
                new string[] { "bgRm", Lang.T("Remover fundo") },
                new string[] { "bgDim", Lang.T("Escurecer") },
                new string[] { "bgBlur", Lang.T("Desfocar") },
                new string[] { "bgBig", Lang.T("Imagem grande demais para guardar") },
                new string[] { "fcCity", Lang.T("Trocar a cidade (ex.: Manaus, Amazonas)") },
                new string[] { "fcChange", Lang.T("Trocar") },
                new string[] { "ibT", Lang.T("Avisos") },
                new string[] { "ibNone", Lang.T("Nenhum aviso por enquanto") },
                new string[] { "ibClear", Lang.T("Limpar avisos") },
                new string[] { "agH", Lang.T("Agenda") },
                new string[] { "agNone", Lang.T("Sem compromissos") },
                new string[] { "agNoUrl", Lang.T("Informe o calendário") },
                new string[] { "agAll", Lang.T("Dia todo") },
                new string[] { "fcH", Lang.T("Previsão") },
                new string[] { "fcHour", Lang.T("Próximas horas") },
                new string[] { "fcDays", Lang.T("Próximos dias") },
                new string[] { "fcSun", Lang.T("Sol") },
                new string[] { "fcMoon", Lang.T("Lua") },
                new string[] { "fcAir", Lang.T("Qualidade do ar") },
                new string[] { "moons", Lang.T("Nova|Crescente|Quarto crescente|Gibosa crescente|Cheia|Gibosa minguante|Quarto minguante|Minguante") },
                new string[] { "aqiL", Lang.T("Boa|Moderada|Ruim para sensíveis|Ruim|Muito ruim|Perigosa") },
                new string[] { "cdNone", Lang.T("Informe AAAA-MM-DD=Nome") },
                new string[] { "cdToday", Lang.T("Hoje") },
                new string[] { "dpWeek", Lang.T("Semana") },
                new string[] { "dpYear", Lang.T("Ano") },
                new string[] { "quotes", Lang.T("Comece pelo mais difícil.|Um passo por vez já é avanço.|Pausa também faz parte do trabalho.|Foco em uma coisa até terminar.|O que você adia hoje pesa amanhã.|Feito é melhor que perfeito.|Respire fundo e recomece.|Pequenas rotinas sustentam grandes metas.|Descanse antes de precisar.|Hoje é um bom dia para terminar algo.|Ajuda é parte da jornada, não fraqueza.|Beba água e alongue as costas.") },
                new string[] { "haUrl", Lang.T("Endereço do Home Assistant (ex.: http://192.168.0.5:8123)") },
                new string[] { "haTok", Lang.T("Token de acesso de longa duração do Home Assistant") },
                new string[] { "haAsk", Lang.T("Guardar o acesso ao Home Assistant no PC?") },
                new string[] { "goOk", Lang.T("Confirmar") },
                new string[] { "haOk", Lang.T("Home Assistant conectado") },
                new string[] { "haSetup", Lang.T("Conectar") },
                new string[] { "wbBad", Lang.T("Endereço inválido: use https://") },
                new string[] { "tpH", Lang.T("Digitar no PC") },
                new string[] { "tpSub", Lang.T("O texto é colado onde o cursor do PC estiver") },
                new string[] { "tpPh", Lang.T("Escreva ou dite aqui (use o microfone do teclado do celular)") },
                new string[] { "tpSend", Lang.T("Enviar para o PC") },
                new string[] { "tpSent", Lang.T("Texto enviado") },
                new string[] { "lyBtn", Lang.T("Buscar a letra") },
                new string[] { "lyNone", Lang.T("Letra não encontrada") },
                new string[] { "oaOn", Lang.T("No ar") },
                new string[] { "oaMic", Lang.T("microfone") },
                new string[] { "oaCam", Lang.T("câmera") },
                new string[] { "oaMute", Lang.T("Silenciar tudo") },
                new string[] { "oaUnmute", Lang.T("Tirar o silêncio") },
                new string[] { "oaMuted", Lang.T("Som e microfones silenciados") },
                new string[] { "oaFree", Lang.T("Som liberado") },
                new string[] { "pgRule", Lang.T("Página trocada por uma regra") },
                new string[] { "tl_agenda", Lang.T("Endereço do calendário .ics (Google, Outlook ou iCloud)") },
                new string[] { "tl_cd", Lang.T("Data e nome (ex.: 2026-12-25=Natal)") },
                new string[] { "tl_web", Lang.T("Endereço da página (https://...)") },
                new string[] { "tl_ha", Lang.T("Entidade (ex.: light.sala)") },
                new string[] { "wkLbl", Lang.T("Tela ligada") }, new string[] { "wkNo", Lang.T("Este navegador não permite manter a tela ligada") },
                new string[] { "procsH", Lang.T("Processos") }, new string[] { "procsRam", Lang.T("Os que mais usam memória agora") }, new string[] { "procsN", Lang.T("{0} instâncias") }, new string[] { "procs1", Lang.T("1 instância") }, new string[] { "endB", Lang.T("Encerrar") }, new string[] { "endAll", Lang.T("Encerrar todos ({0})") }, new string[] { "endQ", Lang.T("Encerrar {0}?") }, new string[] { "endAllQ", Lang.T("Encerrar todas as instâncias de {0}?") }, new string[] { "startedAgo", Lang.T("iniciado há {0}") }, new string[] { "holdPw", Lang.T("Segure para confirmar") }, new string[] { "noProcs", Lang.T("Nenhum processo encontrado") }, new string[] { "procsLoad", Lang.T("Medindo os processos...") },
                new string[] { "pgFull", Lang.T("Completo") }, new string[] { "pgFps", Lang.T("Só FPS") }, new string[] { "pgLive", Lang.T("Para live") }, new string[] { "autoPg", Lang.T("Trocar sozinho para Só FPS durante o jogo") },
                new string[] { "tSys", Lang.T("Sistema") }, new string[] { "sysProc", Lang.T("Processador") }, new string[] { "sysGfx", Lang.T("Gráficos") }, new string[] { "sysMem", Lang.T("Memória") }, new string[] { "sysNet", Lang.T("Rede") }, new string[] { "sysGame", Lang.T("Jogo") }, new string[] { "sysLow", Lang.T("1% pior") }, new string[] { "sysLoss", Lang.T("perda") },
                new string[] { "foot", Lang.T("Mantenha o PC e o celular na mesma rede. Feche esta página quando não precisar.") } };
            StringBuilder b = new StringBuilder("{");
            for (int i = 0; i < t.Length; i++) b.Append(i > 0 ? "," : "").Append(t[i][0]).Append(":'").Append(JsEsc(t[i][1])).Append("'");
            return b.Append("}").ToString();
        }

        static string Moods()
        {
            string[][] m = new string[][] {
                new string[] { "idle", Lang.T("Tudo calmo por aqui... bora jogar?"), Lang.T("Painel pronto. Abra um jogo e eu acompanho.") },
                new string[] { "ok", Lang.T("PC feliz, partida liberada!"), Lang.T("Tudo tranquilo, jogue à vontade.") },
                new string[] { "gpu", Lang.T("A GPU está suando, mas aguenta!"), Lang.T("Placa de vídeo no talo: jogo pesado!") },
                new string[] { "cpu", Lang.T("O processador está sofrendo um pouco."), Lang.T("CPU no limite, e a GPU de folga.") },
                new string[] { "ram", Lang.T("A memória está apertada por aqui."), Lang.T("Memória quase cheia: feche alguma coisa.") },
                new string[] { "hot", Lang.T("Está esquentando por aqui!"), Lang.T("Temperatura alta: a ventilação está em dia?") },
                new string[] { "ping", Lang.T("Ping alto: a rede está pesada."), Lang.T("Conexão instável, cuidado com o lag.") },
                new string[] { "cap", Lang.T("FPS travado num limite, e o PC está de boa."), Lang.T("Limite de FPS ativo: o PC trabalha leve.") } };
            StringBuilder b = new StringBuilder("{");
            for (int i = 0; i < m.Length; i++)
            {
                b.Append(i > 0 ? "," : "").Append(m[i][0]).Append(":[");
                for (int j = 1; j < m[i].Length; j++) b.Append(j > 1 ? "," : "").Append("'").Append(JsEsc(m[i][j])).Append("'");
                b.Append("]");
            }
            return b.Append("}").ToString();
        }

        static string pageCache;
        static string Page()
        {
            if (pageCache == null)
            {
                using (Stream rs = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("phone.html"))
                using (StreamReader sr = new StreamReader(rs, Encoding.UTF8)) pageCache = sr.ReadToEnd();
            }
            return pageCache.Replace("@@S@@", Texts()).Replace("@@M@@", Moods());
        }
        // Enderecos do PC na rede local: {nome da placa de rede, IP}. O PC pode estar em mais de uma rede (cabo + Wi-Fi), e o celular
        // precisa estar na mesma da que for escolhida. Placas virtuais (VPN, VMware, Hyper-V...) ficam de fora; enderecos antigos vao para o fim.
        public static List<string[]> Addresses()
        {
            List<string[]> good = new List<string[]>(), old = new List<string[]>();
            try
            {
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback || ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    string desc = (ni.Description + " " + ni.Name).ToLowerInvariant();
                    if (desc.Contains("virtual") || desc.Contains("vmware") || desc.Contains("hyper-v") || desc.Contains("vethernet") || desc.Contains("vpn") || desc.Contains("tap-") || desc.Contains("bluetooth") || desc.Contains("loopback")) continue;
                    IPInterfaceProperties p = ni.GetIPProperties(); if (p.GatewayAddresses.Count == 0) continue;
                    foreach (UnicastIPAddressInformation u in p.UnicastAddresses)
                    {
                        if (u.Address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) continue;
                        string ip = u.Address.ToString(); if (ip.StartsWith("169.254.") || ip.StartsWith("127.")) continue;
                        (u.DuplicateAddressDetectionState == DuplicateAddressDetectionState.Preferred ? good : old).Add(new string[] { ni.Name, ip });
                    }
                }
            }
            catch { }
            good.Sort(delegate(string[] a, string[] b) { return string.Compare(a[0], b[0], StringComparison.OrdinalIgnoreCase); });   // "Ethernet" antes de "Wi-Fi"
            good.AddRange(old);
            return good;
        }

        public static int Pick;   // qual endereco da lista esta escolhido
        public static string UrlFor(string ip) { return "http://" + ip + ":" + Port + "/?k=" + AppSettings.PhoneKey; }

        // Endereco para abrir no celular (o escolhido; por padrao o primeiro da lista)
        public static string LocalUrl()
        {
            List<string[]> a = Addresses();
            if (a.Count == 0) return UrlFor("IP-DO-PC");
            return UrlFor(a[Math.Max(0, Math.Min(Pick, a.Count - 1))][1]);
        }

        // Segunda tela no proprio PC: abre o painel pelo 127.0.0.1 (nunca muda, entao o navegador nao perde os ajustes) no outro monitor.
        // Com navegador padrao do tipo Chrome/Edge/Brave, abre numa janela propria, sem barra de endereco, maximizada nesse monitor.
        public static bool OpenOnSecondScreen()
        {
            if (!Running) return false;
            string url = UrlFor("127.0.0.1");
            Screen s = Screen.PrimaryScreen; foreach (Screen x in Screen.AllScreens) if (!x.Primary) { s = x; break; }
            Rectangle w = s.WorkingArea;
            try
            {
                string exe = ChromiumDefault();
                if (exe != null)
                {
                    // o centro do monitor escolhido: mesmo com escala de tela diferente a janela cai nele e maximiza ali
                    string args = "--app=\"" + url + "\" --window-position=" + (w.X + w.Width / 4) + "," + (w.Y + w.Height / 4) + " --window-size=" + (w.Width / 2) + "," + (w.Height / 2) + " --start-maximized";
                    ProcessStartInfo psi = new ProcessStartInfo(exe, args); psi.UseShellExecute = false; Process.Start(psi);
                }
                else Process.Start(url);
                Log.Write("Painel: aberto na segunda tela" + (exe != null ? " (janela propria, " + Path.GetFileName(exe) + ")" : " (navegador padrao)") + " no monitor " + s.DeviceName);
                return true;
            }
            catch (Exception ex) { Log.Write("Painel: nao abri a segunda tela: " + ex.Message); return false; }
        }
        // navegador padrao, se for do tipo Chrome (aceita --app); null se for outro (Firefox...) ou nao achar
        static string ChromiumDefault()
        {
            try
            {
                string prog = null;
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\Shell\Associations\UrlAssociations\http\UserChoice"))
                    if (k != null) prog = k.GetValue("ProgId") as string;
                if (string.IsNullOrEmpty(prog)) return null;
                string cmd = null;
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.ClassesRoot.OpenSubKey(prog + @"\shell\open\command"))
                    if (k != null) cmd = k.GetValue("") as string;
                if (string.IsNullOrEmpty(cmd)) return null;
                cmd = cmd.Trim(); string exe = cmd.StartsWith("\"") ? cmd.Substring(1, Math.Max(0, cmd.IndexOf('"', 1) - 1)) : cmd.Split(' ')[0];
                string n = Path.GetFileName(exe).ToLowerInvariant();
                bool chromium = n == "chrome.exe" || n == "msedge.exe" || n == "brave.exe" || n == "vivaldi.exe" || n == "chromium.exe" || n == "thorium.exe";
                return chromium && File.Exists(exe) ? exe : null;
            }
            catch { return null; }
        }
    }
}
