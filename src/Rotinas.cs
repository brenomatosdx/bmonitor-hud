using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Text;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace PCMonitor
{
    // Imagens para compartilhar: ficha do PC e comparacao antes/depois
    public static class ShareCards
    {
        static void Str(Graphics g, string t, Font f, Color c, float x, float y)
        {
            using (SolidBrush br = new SolidBrush(c)) g.DrawString(t, f, br, x, y, StringFormat.GenericTypographic);
        }

        static Bitmap Base(string title, string sub, int w, int h, out Graphics g)
        {
            Bitmap bmp = new Bitmap(w, h); g = Graphics.FromImage(bmp);
            g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.Clear(Theme.Bg);
            using (SolidBrush a = new SolidBrush(Theme.Accent)) g.FillRectangle(a, 0, 0, w, 3);
            Str(g, title, Fonts.SansSemi(22f), Theme.Text, 32, 28);
            Str(g, sub, Fonts.Sans(10f), Theme.Dim, 34, 66);
            Str(g, "BMonitor HUD v" + Updater.VersionText, Fonts.Mono(8.5f), Theme.Muted, 34, h - 28);
            return bmp;
        }

        public static Bitmap PcCard()
        {
            Graphics g; Bitmap bmp = Base(Lang.T("Ficha do PC"), Environment.MachineName + "  ·  " + DateTime.Now.ToString("dd/MM/yyyy"), 900, 520, out g);
            using (g)
            {
                int y = 110;
                foreach (string line in SystemInfo.Summary().Split(new string[] { "  |  " }, StringSplitOptions.RemoveEmptyEntries))
                {
                    int k = line.IndexOf(':'); string lab = k > 0 && k < 6 ? line.Substring(0, k) : "OS", val = k > 0 && k < 6 ? line.Substring(k + 1).Trim() : line;
                    Str(g, lab, Fonts.Mono(9f), Theme.Dim, 34, y + 3); Str(g, val, Fonts.Sans(12f), Theme.Text, 96, y); y += 32;
                }
                DateTime at; int sc = HealthForm.LastScore(out at);
                y += 10;
                Str(g, Lang.T("Saúde do PC"), Fonts.Sans(10f), Theme.Dim, 34, y); y += 22;
                Str(g, sc >= 0 ? sc + "/100" : "--", Fonts.MonoSemi(26f), sc >= 85 ? Theme.Accent : (sc >= 60 ? Theme.Warn : Theme.Danger), 32, y);
                if (sc >= 0) Str(g, Lang.T("verificado em ") + at.ToString("dd/MM/yyyy"), Fonts.Sans(9f), Theme.Muted, 150, y + 14);
                // recordes de FPS por jogo
                int rx = 480, ry = 110; Str(g, Lang.T("Melhores FPS médios"), Fonts.Sans(10f), Theme.Dim, rx, ry); ry += 28;
                Dictionary<string, SessionInfo> best = new Dictionary<string, SessionInfo>(StringComparer.OrdinalIgnoreCase);
                try { foreach (SessionInfo s in SessionStore.Load()) { if (s.Seconds < 120 || string.IsNullOrEmpty(s.Name)) continue; SessionInfo o; if (!best.TryGetValue(s.Name, out o) || s.AvgFps > o.AvgFps) best[s.Name] = s; } } catch { }
                List<SessionInfo> top = new List<SessionInfo>(best.Values); top.Sort(delegate(SessionInfo a, SessionInfo b) { return b.AvgFps.CompareTo(a.AvgFps); });
                if (top.Count == 0) Str(g, Lang.T("Sem partidas gravadas ainda."), Fonts.Sans(10f), Theme.Muted, rx, ry);
                for (int i = 0; i < Math.Min(6, top.Count); i++)
                {
                    Str(g, top[i].Name, Fonts.Sans(11f), Theme.Text, rx, ry);
                    Str(g, top[i].AvgFps + " FPS", Fonts.MonoSemi(12f), Theme.Accent, rx + 250, ry);
                    Str(g, "1% " + top[i].P1Fps, Fonts.Mono(9f), Theme.Dim, rx + 350, ry + 2); ry += 34;
                }
            }
            return bmp;
        }

        public static Bitmap GainsCard()
        {
            List<GainResult> l = Gains.All(); if (l.Count == 0) return null;
            int h = 150 + l.Count * 56 + 40;
            Graphics g; Bitmap bmp = Base(Lang.T("Antes e depois"), Lang.T("FPS de cada jogo antes e depois das otimizações"), 900, Math.Max(300, Math.Min(h, 900)), out g);
            using (g)
            {
                int y = 110;
                for (int i = 0; i < l.Count && y < bmp.Height - 80; i++)
                {
                    GainResult x = l[i];
                    Str(g, x.Game, Fonts.SansSemi(12f), Theme.Text, 34, y);
                    Str(g, x.Change, Fonts.Sans(8.5f), Theme.Dim, 34, y + 22);
                    Str(g, x.FpsB + " → " + x.FpsA + " FPS", Fonts.MonoSemi(13f), Theme.Text, 430, y);
                    Str(g, Gains.Pct(x.FpsPct), Fonts.MonoSemi(13f), x.FpsPct >= 0 ? Theme.Accent : Theme.Danger, 650, y);
                    Str(g, "1% " + x.LowB + " → " + x.LowA + (x.PingB > 0 || x.PingA > 0 ? "   ping " + x.PingB + " → " + x.PingA + " ms" : ""), Fonts.Mono(8.5f), Theme.Dim, 430, y + 24);
                    y += 56;
                }
            }
            return bmp;
        }

        // salva em PNG e copia para a area de transferencia
        public static void Share(IWin32Window owner, Bitmap bmp, string name)
        {
            if (bmp == null) return;
            using (bmp)
            {
                try { Clipboard.SetImage(bmp); } catch { }
                using (SaveFileDialog d = new SaveFileDialog())
                {
                    d.Filter = "PNG|*.png"; d.FileName = name + ".png";
                    if (d.ShowDialog(owner) == DialogResult.OK) { try { bmp.Save(d.FileName, ImageFormat.Png); } catch (Exception ex) { MessageBox.Show(owner, ex.Message, Lang.T("Salvar imagem"), MessageBoxButtons.OK, MessageBoxIcon.Warning); } }
                }
            }
        }
    }

    // Tarefas que rodam sozinhas: limpeza semanal, saude da live e numero no icone da bandeja
    public static class Routines
    {
        static System.Threading.Timer tm; static DateTime lastCheck = DateTime.MinValue;
        static long lastSkipped = -1, lastTotal = -1; static DateTime lastLiveAlert = DateTime.MinValue;

        public static void Start()
        {
            if (tm != null) return;
            tm = new System.Threading.Timer(delegate { try { Tick(); } catch { } }, null, 90000, 10000);
        }

        static void Tick()
        {
            // saude da live: quadros pulados pelo OBS
            try
            {
                ObsState st = ObsClient.Snapshot();
                if (st.Connected && st.Streaming)
                {
                    long sk, tot;
                    if (ObsClient.StreamStats(out sk, out tot))
                    {
                        if (lastTotal >= 0 && tot > lastTotal)
                        {
                            long dt = tot - lastTotal, ds = sk - lastSkipped;
                            if (dt >= 300 && ds * 100 / dt >= 3 && (DateTime.Now - lastLiveAlert).TotalMinutes >= 3)
                            { lastLiveAlert = DateTime.Now; Boost.Say(string.Format(Lang.T("A live está perdendo quadros no OBS ({0}% nos últimos instantes). Baixe a resolução ou o bitrate, ou feche programas pesados."), ds * 100 / dt)); }
                        }
                        lastSkipped = sk; lastTotal = tot;
                    }
                }
                else { lastSkipped = lastTotal = -1; }
            }
            catch { }
            // limpeza semanal de temporarios
            if ((DateTime.Now - lastCheck).TotalMinutes >= 30)
            {
                lastCheck = DateTime.Now;
                if (Prefs.On("manut_semanal") && !GameMode.On)
                {
                    long ticks; DateTime last = long.TryParse(Prefs.Get("manut_data", "0"), out ticks) ? new DateTime(ticks) : DateTime.MinValue;
                    if ((DateTime.Now - last).TotalDays >= 7)
                    {
                        Prefs.Set("manut_data", DateTime.Now.Ticks.ToString());
                        long freed = 0; try { freed = TempCleaner.Clean(); } catch { }
                        Boost.Say(string.Format(Lang.T("Manutenção semanal: {0} MB de arquivos temporários limpos."), freed / 1048576));
                    }
                }
            }
        }
    }

    // Icone da bandeja com um numero (temperatura da GPU)
    public static class TrayNumber
    {
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
        public static Icon Make(int value)
        {
            using (Bitmap bmp = new Bitmap(32, 32, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                    string s = value.ToString();
                    Color c = value >= 85 ? Theme.Danger : (value >= 75 ? Theme.Warn : Theme.Accent);
                    using (Font f = new Font("Segoe UI", s.Length > 2 ? 15f : 19f, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (Brush b = new SolidBrush(c))
                    {
                        SizeF sz = g.MeasureString(s, f);
                        g.DrawString(s, f, b, (32 - sz.Width) / 2f, (32 - sz.Height) / 2f);
                    }
                }
                IntPtr h = bmp.GetHicon();
                try { return (Icon)Icon.FromHandle(h).Clone(); } finally { DestroyIcon(h); }
            }
        }
    }

    // Relatorio de erro opcional: grava um arquivo local quando o programa cai; na abertura seguinte oferece copiar o texto
    // e abrir a pagina de problemas do projeto. Nada e enviado sozinho.
    public static class CrashReport
    {
        static string PathFile() { return Path.Combine(AppData.Dir, "ultimo_erro.txt"); }

        public static void Save(object ex)
        {
            try
            {
                string t = "BMonitor HUD " + Updater.VersionText + Environment.NewLine + "Windows " + Environment.OSVersion.Version
                    + ", .NET " + Environment.Version + Environment.NewLine + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + Environment.NewLine + Environment.NewLine + ex;
                File.WriteAllText(PathFile(), t);
            }
            catch { }
        }

        public static void OfferOnStart(IWin32Window owner)
        {
            try
            {
                string f = PathFile();
                if (!File.Exists(f)) return;
                string t = File.ReadAllText(f);
                File.Delete(f);
                DialogResult r = MessageBox.Show(Lang.T("O BMonitor HUD fechou por um erro da última vez. Quer copiar o relatório e abrir a página de problemas para avisar o desenvolvedor? Nada é enviado sozinho; o relatório não tem dados pessoais além do erro."),
                    Lang.T("Relatório de erro"), MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (r != DialogResult.Yes) return;
                try { Clipboard.SetText(t); } catch { }
                try { System.Diagnostics.Process.Start("https://github.com/brenomatosdx/bmonitor-hud/issues/new"); } catch { }
            }
            catch { }
        }
    }

    // Endereco fisico (MAC) da placa de rede em uso, para ligar o PC de longe por Wake-on-LAN (o PC desligado nao consegue se ligar sozinho)
    public static class WakeInfo
    {
        public static string Mac()
        {
            try
            {
                foreach (System.Net.NetworkInformation.NetworkInterface ni in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType != System.Net.NetworkInformation.NetworkInterfaceType.Ethernet && ni.NetworkInterfaceType != System.Net.NetworkInformation.NetworkInterfaceType.Wireless80211) continue;
                    string d = (ni.Description + " " + ni.Name).ToLowerInvariant();
                    if (d.Contains("virtual") || d.Contains("vmware") || d.Contains("hyper-v") || d.Contains("vethernet") || d.Contains("vpn")) continue;
                    if (ni.GetIPProperties().GatewayAddresses.Count == 0) continue;
                    byte[] b = ni.GetPhysicalAddress().GetAddressBytes();
                    if (b.Length != 6) continue;
                    string[] h = new string[6]; for (int i = 0; i < 6; i++) h[i] = b[i].ToString("X2");
                    return string.Join(":", h);
                }
            }
            catch { }
            return "";
        }
    }

    // Valores enviados por outros programas (webhook): o celular mostra no widget "feed"
    public static class Feeds
    {
        static readonly Dictionary<string, string[]> map = new Dictionary<string, string[]>();
        public static bool Set(string name, string value)
        {
            name = DeckStore.Clean(name, 24); value = DeckStore.Clean(value, 60); if (name.Length == 0) return false;
            foreach (char ch in name) if (!char.IsLetterOrDigit(ch) && ch != '_' && ch != '-') return false;
            lock (map) { if (map.Count >= 30 && !map.ContainsKey(name)) return false; map[name] = new string[] { value, DateTime.Now.Ticks.ToString() }; }
            return true;
        }
        public static bool TryNumber(string name, out double v)
        {
            v = 0; string[] x; lock (map) { if (!map.TryGetValue(name ?? "", out x)) return false; }
            return double.TryParse(x[0].Replace(',', '.').Trim().TrimEnd('%'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v);
        }
        public static string Json()
        {
            StringBuilder b = new StringBuilder("{"); bool first = true;
            lock (map) foreach (KeyValuePair<string, string[]> kv in map) { if (!first) b.Append(','); first = false; b.Append('"').Append(DeckStore.JsonEsc(kv.Key)).Append("\":\"").Append(DeckStore.JsonEsc(kv.Value[0])).Append('"'); }
            return b.Append('}').ToString();
        }
    }

    // Jogo aberto na Steam (o cliente grava o AppID em execucao no registro; o nome vem do arquivo appmanifest da biblioteca)
    public static class SteamNow
    {
        static string cached = ""; static int cachedId = -1; static DateTime at = DateTime.MinValue;
        public static string Name()
        {
            if ((DateTime.Now - at).TotalSeconds < 5) return cached;
            at = DateTime.Now;
            try
            {
                int id = 0; string root = "";
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
                {
                    if (k == null) { cached = ""; return cached; }
                    object v = k.GetValue("RunningAppID"); if (v is int) id = (int)v;
                    root = Convert.ToString(k.GetValue("SteamPath"));
                }
                if (id == 0) { cached = ""; cachedId = 0; return cached; }
                if (id == cachedId && cached.Length > 0) return cached;
                cachedId = id; cached = FindName(id, root);
            }
            catch { cached = ""; }
            return cached;
        }
        static string FindName(int id, string root)
        {
            List<string> libs = new List<string>(); if (root.Length > 0) libs.Add(Path.Combine(root.Replace('/', '\\'), "steamapps"));
            try
            {
                string vdf = Path.Combine(root.Replace('/', '\\'), @"steamapps\libraryfolders.vdf");
                if (File.Exists(vdf)) foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(vdf), @"""path""\s+""([^""]+)""")) libs.Add(Path.Combine(m.Groups[1].Value.Replace("\\\\", "\\"), "steamapps"));
            }
            catch { }
            foreach (string d in libs)
                try
                {
                    string f = Path.Combine(d, "appmanifest_" + id + ".acf"); if (!File.Exists(f)) continue;
                    System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(File.ReadAllText(f), @"""name""\s+""([^""]+)""");
                    if (m.Success) return m.Groups[1].Value;
                }
                catch { }
            return "Steam";
        }
    }

    // Musica tocando agora: o titulo da janela do player (Spotify, VLC, foobar etc.) ou da aba do navegador (YouTube, Spotify Web)
    public static class NowPlaying
    {
        static string cached = ""; static DateTime at = DateTime.MinValue;
        static readonly string[] players = new string[] { "spotify", "vlc", "foobar2000", "musicbee", "aimp", "itunes", "wmplayer", "winamp", "tidal", "deezer", "amazonmusic" };
        static readonly string[] browsers = new string[] { "chrome", "msedge", "firefox", "brave", "opera", "vivaldi" };
        public static string Title()
        {
            if ((DateTime.Now - at).TotalSeconds < 2) return cached;
            at = DateTime.Now; string best = "";
            try
            {
                foreach (System.Diagnostics.Process p in System.Diagnostics.Process.GetProcesses())
                {
                    try
                    {
                        string n = p.ProcessName.ToLowerInvariant(), t = p.MainWindowTitle; if (string.IsNullOrEmpty(t)) continue;
                        if (Array.IndexOf(players, n) >= 0)
                        {
                            string tl = t.ToLowerInvariant();
                            if (tl == "spotify" || tl == "spotify free" || tl == "spotify premium" || tl == "vlc media player" || tl == n) continue;
                            t = t.Replace(" - VLC media player", ""); best = t; break;
                        }
                        if (best.Length == 0 && Array.IndexOf(browsers, n) >= 0)
                        {
                            foreach (string suf in new string[] { " - YouTube Music", " - YouTube", " | Spotify" })
                            { int i = t.IndexOf(suf, StringComparison.Ordinal); if (i > 0) { best = t.Substring(0, i); break; } }
                        }
                    }
                    catch { }
                    finally { p.Dispose(); }
                }
            }
            catch { }
            cached = best.Length > 80 ? best.Substring(0, 80) : best; return cached;
        }
    }
}
