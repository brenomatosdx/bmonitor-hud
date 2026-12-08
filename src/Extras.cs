using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace PCMonitor
{
    // ══════════════════════════════════════════════════════════════════════════
    //  Pasta de dados do programa: normalmente %APPDATA%\BMonitorHUD; no modo portatil (arquivo
    //  portatil.txt ao lado do .exe) fica em "Dados", ao lado do .exe, e nada vai para o AppData.
    // ══════════════════════════════════════════════════════════════════════════
    public static class AppData
    {
        static string Exe() { return AppDomain.CurrentDomain.BaseDirectory; }
        static string Marker() { return Path.Combine(Exe(), "portatil.txt"); }
        public static bool Portable { get { return File.Exists(Marker()); } }
        public static string Dir
        {
            get
            {
                string d = Portable ? Path.Combine(Exe(), "Dados") : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BMonitorHUD");
                try { Directory.CreateDirectory(d); } catch { }
                return d;
            }
        }
        public static string Combine(params string[] parts) { string p = Dir; foreach (string s in parts) p = Path.Combine(p, s); return p; }

        // Liga/desliga o modo portatil. Ao ligar, copia o historico atual para a pasta Dados. Devolve null se deu certo, ou o motivo.
        public static string SetPortable(bool on)
        {
            try
            {
                if (on)
                {
                    string target = Path.Combine(Exe(), "Dados"); Directory.CreateDirectory(target);
                    string src = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BMonitorHUD");
                    if (Directory.Exists(src)) CopyNew(src, target);
                    File.WriteAllText(Marker(), "Modo portatil do BMonitor HUD: os dados ficam na pasta Dados, ao lado do programa. Apague este arquivo para voltar ao normal.\r\n");
                }
                else if (File.Exists(Marker())) File.Delete(Marker());
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }
        static void CopyNew(string from, string to)
        {
            foreach (string f in Directory.GetFiles(from)) { string t = Path.Combine(to, Path.GetFileName(f)); if (!File.Exists(t)) { try { File.Copy(f, t); } catch { } } }
            foreach (string d in Directory.GetDirectories(from)) { string t = Path.Combine(to, Path.GetFileName(d)); Directory.CreateDirectory(t); CopyNew(d, t); }
        }
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  Memoria de video (VRAM) de qualquer GPU, pelos contadores do Windows "GPU Adapter Memory"
    //  (uso dedicado por placa) + o total gravado no registro pelo driver. Serve para AMD e Intel,
    //  onde nao ha NVML. Com mais de uma placa (dedicada + integrada), vale a que usa mais memoria.
    // ══════════════════════════════════════════════════════════════════════════
    // Menu lateral das configuracoes: lista de categorias sempre visivel, com contador de resultados da busca
    public class NavList : Control
    {
        public List<string> Items = new List<string>();
        public List<string> Icons = new List<string>();   // nome do icone vetorial de cada item (Glyph.Draw)
        public int[] Hits = new int[0];          // resultados da busca por categoria (-1 = sem busca ativa)
        public string Footer = "";               // texto discreto no rodape (versao do app)
        public int[] Order;                      // ordem de exibicao: indice do item, ou -1 para um divisor (null = ordem natural)
        int sel = 0, hover = -1; const int RowH = 34, Gap = 2, SepH = 21, Pad = 4;
        public event EventHandler SelectedChanged;
        public int Selected { get { return sel; } set { if (value != sel && value >= 0 && value < Items.Count) { sel = value; Invalidate(); EventHandler h = SelectedChanged; if (h != null) h(this, EventArgs.Empty); } } }
        protected override void WndProc(ref Message m) { if (EdgeHit.Pass(this, ref m)) return; base.WndProc(ref m); }
        public NavList() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true); TabStop = true; }

        int[] Seq() { if (Order != null) return Order; int[] o = new int[Items.Count]; for (int i = 0; i < o.Length; i++) o[i] = i; return o; }
        // retangulo de cada item na ordem de exibicao (divisores ocupam um espaco menor)
        Dictionary<int, Rectangle> RowRects()
        {
            Dictionary<int, Rectangle> d = new Dictionary<int, Rectangle>(); int y = Pad;
            foreach (int i in Seq())
            {
                if (i < 0) { y += SepH; continue; }
                if (i < Items.Count) d[i] = new Rectangle(8, y, Width - 17, RowH);
                y += RowH + Gap;
            }
            return d;
        }
        int HitAt(Point p) { foreach (KeyValuePair<int, Rectangle> kv in RowRects()) if (kv.Value.Contains(p)) return kv.Key; return -1; }

        protected override void OnMouseMove(MouseEventArgs e) { int h = HitAt(e.Location); if (h != hover) { hover = h; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { int i = HitAt(e.Location); if (i >= 0) { Focus(); Selected = i; } base.OnMouseDown(e); }
        protected override bool IsInputKey(Keys k) { return k == Keys.Up || k == Keys.Down || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            List<int> vis = new List<int>(); foreach (int i in Seq()) if (i >= 0 && i < Items.Count) vis.Add(i);
            int p = vis.IndexOf(sel);
            if (e.KeyCode == Keys.Down && p >= 0 && p < vis.Count - 1) Selected = vis[p + 1];
            else if (e.KeyCode == Keys.Up && p > 0) Selected = vis[p - 1];
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            // estilo Cockpit: item selecionado numa superficie um tom acima com borda fina; divisor entre os grupos
            Graphics g = e.Graphics; g.Clear(Theme.Bg);
            Font f = Fonts.Sans(9.5f), fs = Fonts.Mono(8.5f);
            int y = Pad;
            using (Pen ln = new Pen(Theme.Line))
                foreach (int i in Seq())
                {
                    if (i < 0) { g.DrawLine(ln, 18, y + SepH / 2 - 1, Width - 19, y + SepH / 2 - 1); y += SepH; continue; }
                    if (i >= Items.Count) continue;
                    Rectangle r = new Rectangle(8, y, Width - 17, RowH); y += RowH + Gap;
                    bool isSel = i == sel, none = Hits.Length > i && Hits[i] == 0;
                    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    if (isSel) Theme.RoundBox(g, r, 8, Theme.Panel2, Theme.Line2);
                    else if (i == hover) Theme.RoundBox(g, r, 8, Theme.Panel, Color.Empty);
                    Color c = isSel ? Theme.Text : (none ? Theme.Muted : Theme.Dim);
                    int tx = r.X + 12;
                    if (i < Icons.Count && Icons[i] != null) { Glyph.Draw(g, Icons[i], r.X + 10, r.Y + (r.Height - 16) / 2f, 16, isSel ? Theme.Accent : c); tx = r.X + 36; }
                    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
                    TextRenderer.DrawText(g, Items[i], f, new Rectangle(tx, r.Y, r.Width - (tx - r.X) - 34, r.Height), c, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                    if (Hits.Length > i && Hits[i] > 0)
                        TextRenderer.DrawText(g, Hits[i].ToString(), fs, new Rectangle(r.X, r.Y, r.Width - 10, r.Height), isSel ? Theme.Text : Theme.Dim, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                }
            if (Footer.Length > 0) TextRenderer.DrawText(g, Footer, Fonts.Mono(8f), new Point(24, Height - 30), Theme.Muted, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            using (Pen p = new Pen(Theme.Line)) g.DrawLine(p, Width - 1, 0, Width - 1, Height);
        }
    }

    // Moldura da busca do menu lateral: caixa arredondada com o icone de lupa; o TextBox sem borda fica dentro
    public class SearchFrame : Panel
    {
        public SearchFrame() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); BackColor = Theme.Input; }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.Clear(Theme.Bg);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            bool f = false; foreach (Control c in Controls) if (c.Focused) f = true;
            Theme.RoundBox(g, new Rectangle(0, 0, Width - 1, Height - 1), 8, Theme.Input, f ? Theme.Dim : Theme.Line2);
            Glyph.Draw(g, "search", 10, (Height - 14) / 2f, 14, Theme.Muted);
        }
    }

    // Contadores de desempenho do Windows pela PDH (pdh.dll), com nomes em INGLES em qualquer idioma do Windows.
    // O PerformanceCounter do .NET falha em alguns PCs ("o servico nao pode ser iniciado"); a PDH funciona (e o que o Get-Counter usa).
    // Aceita caminhos com curinga, ex.: \GPU Adapter Memory(*)\Dedicated Usage, e devolve um valor por instancia.
    public class PdhArray : IDisposable
    {
        [System.Runtime.InteropServices.DllImport("pdh.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern uint PdhOpenQuery(string src, IntPtr user, out IntPtr q);
        [System.Runtime.InteropServices.DllImport("pdh.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern uint PdhAddEnglishCounterW(IntPtr q, string path, IntPtr user, out IntPtr c);
        [System.Runtime.InteropServices.DllImport("pdh.dll")] static extern uint PdhCollectQueryData(IntPtr q);
        [System.Runtime.InteropServices.DllImport("pdh.dll")] static extern uint PdhGetFormattedCounterArrayW(IntPtr c, uint fmt, ref uint size, out uint count, IntPtr buf);
        [System.Runtime.InteropServices.DllImport("pdh.dll")] static extern uint PdhCloseQuery(IntPtr q);
        const uint PDH_MORE_DATA = 0x800007D2, FMT_DOUBLE = 0x200;

        IntPtr q = IntPtr.Zero, c = IntPtr.Zero; bool collected;
        public readonly string Path;
        public PdhArray(string path)
        {
            Path = path;
            if (PdhOpenQuery(null, IntPtr.Zero, out q) != 0) throw new InvalidOperationException("PdhOpenQuery");
            uint r = PdhAddEnglishCounterW(q, path, IntPtr.Zero, out c);
            if (r != 0) { PdhCloseQuery(q); q = IntPtr.Zero; throw new InvalidOperationException("PdhAddEnglishCounter 0x" + r.ToString("X")); }
        }

        // Valores atuais por instancia (vazio na primeira chamada, que so marca o ponto de partida dos contadores de taxa)
        public Dictionary<string, double> Read()
        {
            Dictionary<string, double> d = new Dictionary<string, double>();
            if (q == IntPtr.Zero) return d;
            if (PdhCollectQueryData(q) != 0) return d;
            if (!collected) { collected = true; return d; }
            uint size = 0, count = 0;
            uint r = PdhGetFormattedCounterArrayW(c, FMT_DOUBLE, ref size, out count, IntPtr.Zero);
            if (r != PDH_MORE_DATA || size == 0) return d;
            IntPtr buf = System.Runtime.InteropServices.Marshal.AllocHGlobal((int)size);
            try
            {
                if (PdhGetFormattedCounterArrayW(c, FMT_DOUBLE, ref size, out count, buf) != 0) return d;
                int itemSize = IntPtr.Size + 16, valOff = IntPtr.Size + 8;   // { szName, { CStatus (+ padding), union } }
                for (int i = 0; i < count; i++)
                {
                    IntPtr item = new IntPtr(buf.ToInt64() + (long)i * itemSize);
                    string name = System.Runtime.InteropServices.Marshal.PtrToStringUni(System.Runtime.InteropServices.Marshal.ReadIntPtr(item));
                    uint status = (uint)System.Runtime.InteropServices.Marshal.ReadInt32(item, IntPtr.Size);
                    if (name == null || (status != 0 && status != 1)) continue;   // 0 = valido, 1 = valido (novo dado)
                    d[name] = BitConverter.Int64BitsToDouble(System.Runtime.InteropServices.Marshal.ReadInt64(item, valOff));
                }
            }
            finally { System.Runtime.InteropServices.Marshal.FreeHGlobal(buf); }
            return d;
        }

        public void Dispose() { if (q != IntPtr.Zero) { PdhCloseQuery(q); q = IntPtr.Zero; } }
    }

    public class GpuMemory
    {
        PdhArray pdh;
        bool failed; int totalMb = -2;

        // Total de VRAM dedicada (MB) das placas de video instaladas: o maior valor que os drivers gravam
        public static int TotalFromRegistry()
        {
            long best = 0;
            try
            {
                using (Microsoft.Win32.RegistryKey b = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64))
                using (Microsoft.Win32.RegistryKey cls = b.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
                {
                    if (cls != null)
                        foreach (string sub in cls.GetSubKeyNames())
                        {
                            long v = 0;
                            try
                            {
                                using (Microsoft.Win32.RegistryKey k = cls.OpenSubKey(sub))
                                {
                                    if (k == null) continue;
                                    object o = k.GetValue("HardwareInformation.qwMemorySize");
                                    if (o == null) o = k.GetValue("HardwareInformation.MemorySize");
                                    v = ToLong(o);
                                }
                            }
                            catch { }
                            if (v > best) best = v;
                        }
                }
            }
            catch { }
            return (int)Math.Min(int.MaxValue, best / 1048576L);
        }

        static long ToLong(object o)
        {
            if (o == null) return 0;
            if (o is long) return (long)o;
            if (o is int) return (uint)(int)o;
            byte[] bs = o as byte[];
            if (bs != null && bs.Length >= 4) { if (bs.Length >= 8) return BitConverter.ToInt64(bs, 0); return BitConverter.ToUInt32(bs, 0); }
            return 0;
        }

        public bool Read(out int usedMb, out int total)
        {
            usedMb = -1; total = -1;
            if (failed) return false;
            try
            {
                if (totalMb == -2) totalMb = TotalFromRegistry();
                if (totalMb <= 0) return false;
                if (pdh == null) pdh = new PdhArray(@"\GPU Adapter Memory(*)\Dedicated Usage");
                double max = -1;
                foreach (double v in pdh.Read().Values) if (v > max) max = v;   // a placa que mais usa memoria dedicada
                if (max < 0) return false;
                usedMb = (int)Math.Round(max / 1048576.0); total = totalMb;
                return true;
            }
            catch (Exception ex) { failed = true; Log.Write("VRAM (contadores) indisponível: " + ex.Message); return false; }
        }
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  Especificacoes do PC (para o relatorio exportado)
    // ══════════════════════════════════════════════════════════════════════════
    public static class SystemInfo
    {
        static string cpu = "", gpu = "", os = ""; static double ramGb; static bool done;

        static void Load()
        {
            if (done) return; done = true;
            try { using (System.Management.ManagementObjectSearcher s = new System.Management.ManagementObjectSearcher("SELECT Name FROM Win32_Processor")) foreach (System.Management.ManagementObject o in s.Get()) { cpu = Convert.ToString(o["Name"]).Trim(); break; } } catch { }
            try
            {
                using (System.Management.ManagementObjectSearcher s = new System.Management.ManagementObjectSearcher("SELECT Name FROM Win32_VideoController"))
                    foreach (System.Management.ManagementObject o in s.Get())
                    {
                        string n = Convert.ToString(o["Name"]).Trim();
                        if (n.Length == 0 || n.IndexOf("Basic", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Remote", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                        if (gpu.Length == 0 || n.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Radeon", StringComparison.OrdinalIgnoreCase) >= 0 && gpu.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) < 0) gpu = n;
                    }
            }
            catch { }
            try { using (System.Management.ManagementObjectSearcher s = new System.Management.ManagementObjectSearcher("SELECT TotalPhysicalMemory FROM Win32_ComputerSystem")) foreach (System.Management.ManagementObject o in s.Get()) ramGb = Convert.ToDouble(o["TotalPhysicalMemory"]) / 1073741824.0; } catch { }
            try { using (System.Management.ManagementObjectSearcher s = new System.Management.ManagementObjectSearcher("SELECT Caption FROM Win32_OperatingSystem")) foreach (System.Management.ManagementObject o in s.Get()) { os = Convert.ToString(o["Caption"]).Trim(); break; } } catch { }
        }

        public static string Summary()
        {
            Load();
            List<string> p = new List<string>();
            if (cpu.Length > 0) p.Add("CPU: " + cpu);
            if (gpu.Length > 0) p.Add("GPU: " + gpu);
            if (ramGb > 0) p.Add("RAM: " + ramGb.ToString("0") + " GB");
            if (os.Length > 0) p.Add(os);
            return string.Join("  |  ", p.ToArray());
        }
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  Exportar o relatorio de uma partida: imagem (PNG) e texto
    // ══════════════════════════════════════════════════════════════════════════
    public static class ReportExport
    {
        public static string Text(SessionInfo s)
        {
            StringBuilder b = new StringBuilder();
            double perMin = s.Seconds > 0 ? s.Stutters * 60.0 / s.Seconds : 0;
            b.AppendLine(string.Format(Lang.T("BMonitor HUD – {0} ({1}, {2} min)"), s.Name, s.Start.ToString("dd/MM/yyyy HH:mm"), s.Seconds / 60));
            b.AppendLine(string.Format(Lang.T("FPS médio {0} | FPS mínimo {1} | travadas {2} ({3}/min)"), s.AvgFps, s.P1Fps, s.Stutters, perMin.ToString("0.0")));
            b.AppendLine("CPU " + s.AvgCpu + Lang.T("% | GPU ") + s.AvgGpu + Lang.T("% | RAM ") + s.AvgRam + Lang.T("% | temp. máx. CPU ") + s.MaxCpuTemp + Lang.T(" °C, GPU ") + s.MaxGpuTemp + " °C" + (s.AvgPing > 0 ? Lang.T(" | ping ") + s.AvgPing + " ms" : ""));
            b.AppendLine(Lang.T("Limitou: ") + LimitText.Long(s.Main) + Lang.T(" | Modo Gamer: ") + (s.GameMode ? Lang.T("ligado") : Lang.T("desligado")));
            string sp = SystemInfo.Summary(); if (sp.Length > 0) b.AppendLine(sp);
            return b.ToString().TrimEnd();
        }

        static void Str(Graphics g, string t, Font f, Color c, float x, float y)
        {
            using (SolidBrush br = new SolidBrush(c)) g.DrawString(t, f, br, x, y, StringFormat.GenericTypographic);
        }

        public static Bitmap Render(SessionInfo s, List<int[]> samples)
        {
            const int W = 900, H = 640;
            Bitmap bmp = new Bitmap(W, H);
            Color bg = Theme.Bg, card = Theme.Panel, lime = Theme.Accent, dim = Theme.Dim, white = Theme.Text;
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                g.Clear(bg);
                using (SolidBrush a = new SolidBrush(lime)) g.FillRectangle(a, 0, 0, W, 3);
                Font f1 = Fonts.SansSemi(22f), f2 = Fonts.Sans(10f), f3 = Fonts.Sans(9f), big = Fonts.MonoSemi(24f), small = Fonts.Mono(8.5f);
                {
                    Str(g, s.Name, f1, white, 28, 22);
                    Str(g, string.Format(Lang.T("{0}  ·  {1} min {2} s  ·  Modo Gamer {3}"), s.Start.ToString("dd/MM/yyyy HH:mm"), s.Seconds / 60, s.Seconds % 60, s.GameMode ? Lang.T("ligado") : Lang.T("desligado")), f2, dim, 30, 64);

                    double perMin = s.Seconds > 0 ? s.Stutters * 60.0 / s.Seconds : 0;
                    string[] lab = { Lang.T("FPS MÉDIO"), Lang.T("FPS MÍNIMO"), Lang.T("TRAVADAS / MIN"), Lang.T("LIMITOU") };
                    string[] val = { s.AvgFps.ToString(), s.P1Fps.ToString(), perMin.ToString("0.0"), LimitText.Short(s.Main) };
                    Color[] col = { white, white, perMin < 1 ? white : (perMin < 3 ? Theme.Warn : Theme.Danger), s.Main == Limit.None ? white : Theme.Warn };
                    for (int i = 0; i < 4; i++)
                    {
                        int x = 28 + i * 213;
                        using (SolidBrush cb = new SolidBrush(card)) g.FillRectangle(cb, x, 100, 201, 86);
                        Str(g, lab[i], small, dim, x + 14, 110);
                        Str(g, val[i], big, col[i], x + 12, 130);
                    }
                    string l2 = Lang.T("CPU média ") + s.AvgCpu + Lang.T("%   ·   GPU média ") + s.AvgGpu + Lang.T("%   ·   RAM média ") + s.AvgRam + Lang.T("%   ·   Temp. máx. CPU ") + s.MaxCpuTemp + Lang.T(" °C / GPU ") + s.MaxGpuTemp + " °C" + (s.AvgPing > 0 ? Lang.T("   ·   Ping ") + s.AvgPing + " ms" : "");
                    Str(g, l2, f3, white, 30, 202);

                    FpsChart ch = new FpsChart(); ch.Size = new Size(844, 200); ch.SetData(samples);
                    using (Bitmap cbm = new Bitmap(844, 200)) { ch.DrawToBitmap(cbm, new Rectangle(0, 0, 844, 200)); g.DrawImage(cbm, 28, 232); }
                    ch.Dispose();

                    string diag = Lang.T("Diagnóstico: o que mais limitou foi ") + LimitText.Long(s.Main) + ". " + LimitText.Tip(s.Main);
                    RectangleF r = new RectangleF(30, 450, W - 60, 90);
                    using (SolidBrush br = new SolidBrush(white)) g.DrawString(diag, f2, br, r);
                    string sp = SystemInfo.Summary();
                    if (sp.Length > 0) { using (SolidBrush br = new SolidBrush(dim)) g.DrawString(sp, f3, br, new RectangleF(30, 560, W - 60, 40)); }
                    Str(g, Lang.T("Gerado pelo BMonitor HUD"), small, lime, 30, H - 30);
                }
            }
            return bmp;
        }

        public static void Export(IWin32Window owner, SessionInfo s)
        {
            using (SaveFileDialog d = new SaveFileDialog())
            {
                d.Filter = "Imagem PNG|*.png"; d.FileName = "BMonitor-" + s.Name + "-" + s.Start.ToString("yyyyMMdd-HHmm") + ".png";
                d.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
                if (d.ShowDialog(owner) != DialogResult.OK) return;
                using (Bitmap b = Render(s, SessionStore.Samples(s.File))) b.Save(d.FileName, ImageFormat.Png);
                try { Process.Start("explorer.exe", "/select,\"" + d.FileName + "\""); } catch { }
            }
        }
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  Teste de estabilidade: carga total na CPU por 0,5 a 5 min, acompanhando temperatura e clock
    // ══════════════════════════════════════════════════════════════════════════
    public class StabChart : Control
    {
        public List<float> Temp = new List<float>(), Clock = new List<float>();   // clock em % do inicial
        public StabChart() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.Clear(Theme.Input); g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Pen p = new Pen(Theme.Line2)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            using (Font f = new Font(Lang.T("Segoe UI"), 7.5f))
            {
                TextRenderer.DrawText(g, Lang.T("vermelho = temperatura da CPU, ciano = clock (100% = início do teste)"), f, new Point(6, 3), Theme.Dim, TextFormatFlags.NoPadding);
                if (Temp.Count < 2) return;
                int top = 20, bot = Height - 8, n = Math.Max(Temp.Count, Clock.Count);
                Plot(g, Temp, 30, 105, Color.FromArgb(255, 70, 80), top, bot, Width, n);
                Plot(g, Clock, 50, 120, Color.FromArgb(0, 220, 255), top, bot, Width, n);
            }
        }
        static void Plot(Graphics g, List<float> v, float min, float max, Color c, int top, int bot, int w, int n)
        {
            if (v.Count < 2) return;
            PointF[] pts = new PointF[v.Count];
            for (int i = 0; i < v.Count; i++)
            {
                float t = Math.Max(0, Math.Min(1, (v[i] - min) / (max - min)));
                pts[i] = new PointF(6 + (w - 12) * (float)i / Math.Max(1, n - 1), bot - t * (bot - top));
            }
            using (Pen p = new Pen(c, 1.8f)) g.DrawLines(p, pts);
        }
    }

    public class StabilityForm : Form
    {
        readonly Sampler m;
        ComboBox dur; Button go; Label live, warn; ProgressBar bar; TextBox result; StabChart chart; System.Windows.Forms.Timer tick;
        List<Thread> workers = new List<Thread>(); volatile bool run; static double sink;
        int elapsed, total; float baseTemp; double baseClock;
        List<float> temps = new List<float>(), clocks = new List<float>(), gpus = new List<float>(); bool aborted;

        public StabilityForm(Sampler sampler)
        {
            m = sampler;
            Text = Lang.T("Teste de estabilidade"); StartPosition = FormStartPosition.CenterScreen; ShowInTaskbar = true;
            Font = new Font(Lang.T("Segoe UI"), 9); ClientSize = new Size(620, 520);
            MinimizeBox = false; MaximizeBox = false; FormBorderStyle = FormBorderStyle.FixedDialog;

            Label top = new Label(); top.Text = Lang.T("Coloca a CPU em 100% por alguns minutos e mostra se a temperatura e o clock se mantêm. Serve para quem fez overclock, trocou o cooler ou desconfia que o PC esquenta e perde desempenho.");
            top.SetBounds(10, 8, 600, 38); Controls.Add(top);
            warn = new Label(); warn.Text = Lang.T("Atenção: o PC fica pesado durante o teste. Feche jogos e salve seu trabalho. O teste para sozinho se a CPU passar de 98 °C."); warn.ForeColor = Theme.Warn; warn.SetBounds(10, 48, 600, 36); Controls.Add(warn);

            Label dl = new Label(); dl.Text = Lang.T("Duração:"); dl.SetBounds(10, 92, 70, 22); Controls.Add(dl);
            dur = new ComboBox(); dur.DropDownStyle = ComboBoxStyle.DropDownList; dur.Items.AddRange(new object[] { Lang.T("30 segundos"), Lang.T("1 minuto"), Lang.T("2 minutos"), Lang.T("5 minutos") }); dur.SelectedIndex = 1; dur.SetBounds(80, 89, 130, 24); Controls.Add(dur);
            go = new GamerButton(); go.Text = Lang.T("Iniciar teste"); go.SetBounds(225, 86, 150, 32); go.Click += delegate { if (run) Finish(true); else Start(); }; Controls.Add(go);

            bar = new ProgressBar(); bar.SetBounds(10, 128, 600, 16); Controls.Add(bar);
            live = new Label(); live.SetBounds(10, 150, 600, 22); live.Text = Lang.T("Pronto para iniciar."); Controls.Add(live);
            chart = new StabChart(); chart.SetBounds(10, 178, 600, 130); Controls.Add(chart);
            result = new TextBox(); result.Multiline = true; result.ReadOnly = true; result.ScrollBars = ScrollBars.Vertical; result.SetBounds(10, 316, 600, 154); Controls.Add(result);
            Button close = new GamerButton(); close.Text = Lang.T("Fechar"); close.SetBounds(510, 478, 100, 32); close.Click += delegate { Close(); }; Controls.Add(close);

            tick = new System.Windows.Forms.Timer(); tick.Interval = 1000; tick.Tick += delegate { Step(); };
            Theme.Apply(this);
        }

        // Clock efetivo da CPU em MHz = frequencia base x desempenho do processador (passa de 100% no boost).
        // Usa a PDH (nomes em ingles em qualquer idioma); o PerformanceCounter do .NET falha em alguns PCs.
        PdhArray pdhPerf, pdhFreq; bool clockLogged;
        static double TotalOf(Dictionary<string, double> d)
        {
            double v;
            if (d.TryGetValue("_Total", out v) || d.TryGetValue("0,_Total", out v)) return v;
            foreach (KeyValuePair<string, double> kv in d) if (kv.Key.EndsWith("_Total", StringComparison.OrdinalIgnoreCase)) return kv.Value;
            return -1;
        }
        double Clock()
        {
            try
            {
                if (pdhPerf == null)
                {
                    pdhPerf = new PdhArray(@"\Processor Information(*)\% Processor Performance"); pdhFreq = new PdhArray(@"\Processor Information(*)\Processor Frequency");
                    pdhPerf.Read(); pdhFreq.Read(); return -1;   // a primeira leitura so marca o ponto de partida
                }
                double perf = TotalOf(pdhPerf.Read()), freq = TotalOf(pdhFreq.Read());
                return perf > 0 && freq > 0 ? freq * perf / 100.0 : -1;
            }
            catch (Exception ex) { if (!clockLogged) { clockLogged = true; Log.Write("Clock da CPU indisponivel: " + ex.Message); } return -1; }
        }

        void Start()
        {
            if (GameAnalyzer.Active) { MessageBox.Show(this, Lang.T("Há um jogo em andamento. Feche o jogo antes de fazer o teste."), Lang.T("Teste de estabilidade"), MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            int[] secs = { 30, 60, 120, 300 }; total = secs[Math.Max(0, dur.SelectedIndex)];
            temps.Clear(); clocks.Clear(); gpus.Clear(); chart.Temp.Clear(); chart.Clock.Clear(); aborted = false; elapsed = 0; baseClock = -1;
            Clock();
            baseTemp = m.CpuTemp; result.Text = ""; bar.Maximum = total; bar.Value = 0;
            run = true;
            for (int i = 0; i < Environment.ProcessorCount; i++)
            {
                Thread t = new Thread(delegate()
                {
                    double x = 1.0001;
                    while (run) { for (int k = 0; k < 100000; k++) x = Math.Sqrt(x * 1.0000001 + k) * Math.Sin(x) + 1.5; sink = x; }
                });
                t.IsBackground = true; t.Priority = ThreadPriority.BelowNormal; t.Start(); workers.Add(t);
            }
            go.Text = Lang.T("Parar"); dur.Enabled = false; tick.Start();
        }

        void Step()
        {
            elapsed++;
            double clk = Clock();
            float ct = m.CpuTemp;
            if (ct >= 0) temps.Add(ct);
            if (m.GpuTemp >= 0) gpus.Add(m.GpuTemp);
            if (clk > 0) { if (baseClock < 0 && elapsed >= 2) baseClock = clk; clocks.Add((float)clk); if (baseClock > 0) chart.Clock.Add((float)(clk * 100 / baseClock)); }
            if (ct >= 0) chart.Temp.Add(ct);
            chart.Invalidate();
            bar.Value = Math.Min(total, elapsed);
            live.Text = Lang.T("Tempo ") + elapsed + "/" + total + Lang.T(" s   ·   CPU ") + (int)m.CpuTotal + Lang.T("%   ·   Temperatura ") + (ct >= 0 ? ct + " °C" : Lang.T("sem leitura")) + Lang.T("   ·   Clock ") + (clk > 0 ? (int)clk + " MHz" : Lang.T("sem leitura"));
            if (ct >= 98) { aborted = true; Finish(false); return; }
            if (elapsed >= total) Finish(false);
        }

        void Finish(bool byUser)
        {
            run = false; tick.Stop(); workers.Clear();
            go.Text = Lang.T("Iniciar teste"); dur.Enabled = true;
            if (byUser) { result.Text = Lang.T("Teste interrompido por você. Para um resultado confiável, deixe terminar."); return; }
            result.Text = Evaluate();
        }

        static float Mean(List<float> l, int from, int count)
        {
            double s = 0; int n = 0;
            for (int i = from; i < from + count && i < l.Count; i++) { s += l[i]; n++; }
            return n > 0 ? (float)(s / n) : 0;
        }

        // Regras simples sobre o que foi medido durante a carga
        public string Evaluate()
        {
            StringBuilder b = new StringBuilder();
            bool hasT = temps.Count >= 5, hasC = clocks.Count >= 12;
            float peak = 0; foreach (float t in temps) if (t > peak) peak = t;
            float tail = hasT ? Mean(temps, Math.Max(0, temps.Count - 10), 10) : 0;
            float slope = hasT && temps.Count >= 20 ? (Mean(temps, temps.Count - 5, 5) - Mean(temps, temps.Count - 15, 5)) / 10f : 0;   // °C por segundo nos ultimos 10 s
            double c1 = hasC ? Mean(clocks, 0, 10) : 0, c2 = hasC ? Mean(clocks, clocks.Count - 10, 10) : 0;
            double drop = c1 > 0 ? (c1 - c2) * 100 / c1 : 0;
            string verdict;
            if (aborted) verdict = Lang.T("INTERROMPIDO POR SEGURANÇA: a CPU passou de 98 °C. Pare, limpe o PC e revise o cooler e a pasta térmica antes de repetir.");
            else if (!hasT) verdict = Lang.T("SEM LEITURA DE TEMPERATURA: não dá para avaliar o calor. Abra o programa como administrador e ative o driver de sensores (Configurações > Geral).");
            else if (peak >= 95) verdict = Lang.T("QUENTE DEMAIS: a CPU chegou a ") + (int)peak + Lang.T(" °C. Melhore a refrigeração (limpeza, fluxo de ar, cooler ou pasta térmica).");
            else if (drop >= 10 && peak >= 85) verdict = Lang.T("THROTTLING POR CALOR: o clock caiu ") + (int)drop + Lang.T("% com a CPU a ") + (int)peak + Lang.T(" °C. O PC reduz o desempenho para não esquentar.");
            else if (drop >= 10) verdict = Lang.T("CLOCK CAIU ") + (int)drop + Lang.T("% sem calor excessivo: provavelmente limite de energia/BIOS ou plano de energia. Confira o plano em Alto desempenho.");
            else if (slope > 0.3f && elapsed < 120) verdict = Lang.T("AINDA ESQUENTANDO: a temperatura ainda estava subindo no fim. Repita com 5 minutos para ter certeza.");
            else verdict = Lang.T("ESTÁVEL: temperatura e clock se mantiveram durante a carga total.");
            b.AppendLine(Lang.T("RESULTADO: ") + verdict);
            b.AppendLine();
            b.AppendLine(Lang.T("Duração: ") + elapsed + " s" + (hasT ? Lang.T("   ·   Temperatura: início ") + (int)baseTemp + Lang.T(" °C, pico ") + (int)peak + Lang.T(" °C, final ") + (int)tail + " °C" : ""));
            if (hasC) b.AppendLine(Lang.T("Clock médio: primeiros 10 s ") + (int)c1 + Lang.T(" MHz, últimos 10 s ") + (int)c2 + Lang.T(" MHz (") + (drop >= 0 ? "-" : "+") + Math.Abs((int)drop) + "%)");
            if (gpus.Count > 0) { float gp = 0; foreach (float t in gpus) if (t > gp) gp = t; b.AppendLine(Lang.T("Temperatura máx. da GPU durante o teste: ") + (int)gp + Lang.T(" °C (a GPU não recebe carga neste teste)")); }
            b.AppendLine();
            b.Append(Lang.T("Este teste usa só a CPU. Para testar a placa de vídeo, jogue ou rode um benchmark e veja o relatório da partida."));
            return b.ToString();
        }

        protected override void OnFormClosing(FormClosingEventArgs e) { run = false; try { tick.Stop(); } catch { } base.OnFormClosing(e); }
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  Assistente da primeira abertura
    // ══════════════════════════════════════════════════════════════════════════
    public class WelcomeForm : Form
    {
        int page; Panel[] pages = new Panel[4]; Button back, next; bool scanned;
        RadioButton[] bar = new RadioButton[3], style = new RadioButton[3];
        CheckBox auto, gm; Label step;
        public bool Applied;

        public WelcomeForm()
        {
            Text = Lang.T("Bem-vindo ao BMonitor HUD"); StartPosition = FormStartPosition.CenterScreen; ShowInTaskbar = true;
            Font = new Font(Lang.T("Segoe UI"), 9.5f); ClientSize = new Size(560, 380);
            MinimizeBox = false; MaximizeBox = false; FormBorderStyle = FormBorderStyle.FixedDialog;

            for (int i = 0; i < 4; i++) { pages[i] = new Panel(); pages[i].SetBounds(0, 0, 560, 320); Controls.Add(pages[i]); }

            // 1) o que acompanhar
            Head(pages[0], Lang.T("O que você quer ver na barra compacta?"), Lang.T("A barra fica no topo da tela mostrando o desempenho do PC. Você muda tudo depois nas Configurações."));
            string[] t1 = { Lang.T("Completo para jogos: FPS, GPU, CPU, RAM, temperaturas, ping e aviso de gargalo"), Lang.T("Básico: FPS, uso da GPU, da CPU e da RAM"), Lang.T("Mínimo: só FPS e uso da GPU") };
            for (int i = 0; i < 3; i++) { bar[i] = Radio(pages[0], t1[i], 100 + i * 46); }
            bar[0].Checked = true;

            // 2) como joga
            Head(pages[1], Lang.T("Como você joga?"), Lang.T("Isso ajusta os avisos que aparecem durante o jogo."));
            string[] t2 = { Lang.T("Competitivo (tiro, MOBA, corrida online): ping sempre visível e todos os avisos"), Lang.T("Jogos pesados (gráficos altos): temperaturas e aviso de gargalo, sem avisos de ping"), Lang.T("Casual: só avisos importantes (calor e memória cheia)") };
            for (int i = 0; i < 3; i++) { style[i] = Radio(pages[1], t2[i], 100 + i * 46); }
            style[0].Checked = true;

            // 3) ajustes finais
            Head(pages[2], Lang.T("Últimos ajustes"), Lang.T("Tudo isso pode ser mudado depois."));
            auto = new CheckBox(); auto.Text = Lang.T("Abrir o BMonitor HUD junto com o Windows"); auto.Checked = true; auto.SetBounds(30, 100, 500, 26); pages[2].Controls.Add(auto);
            gm = new CheckBox(); gm.Text = Lang.T("Ligar o Modo Gamer sozinho quando eu abrir um jogo"); gm.Checked = false; gm.SetBounds(30, 136, 500, 26); pages[2].Controls.Add(gm);
            Button pick = new GamerButton(); pick.Text = Lang.T("Escolher meus jogos..."); pick.SetBounds(50, 172, 200, 32);
            pick.Click += delegate { try { using (GamePickerForm gp = new GamePickerForm()) { if (gp.ShowDialog(this) == DialogResult.OK && AppSettings.GameList.Count > 0) gm.Checked = true; } } catch { } };
            pages[2].Controls.Add(pick);
            Label n = new Label(); n.Text = Lang.T("O Modo Gamer automático só funciona para os jogos escolhidos. Se pular, você escolhe depois na aba Jogos."); n.SetBounds(50, 212, 480, 40); n.ForeColor = Theme.Dim; pages[2].Controls.Add(n);

            // 4) o que foi encontrado no PC
            Head(pages[3], Lang.T("Seu PC"), Lang.T("O programa olhou o seu PC. Se algo estiver limitando o desempenho, dá para corrigir já."));
            Label found = new Label(); found.Name = "found"; found.Text = Lang.T("Verificando..."); found.ForeColor = Theme.Dim; found.SetBounds(30, 100, 500, 24); pages[3].Controls.Add(found);

            step = new Label(); step.SetBounds(20, 340, 200, 22); step.ForeColor = Theme.Dim; Controls.Add(step);
            back = new GamerButton(); back.Text = Lang.T("Voltar"); back.SetBounds(330, 332, 100, 34); back.Click += delegate { Go(page - 1); }; Controls.Add(back);
            next = new GamerButton(); next.Text = Lang.T("Avançar"); next.SetBounds(440, 332, 110, 34); next.Click += delegate { if (page < 3) Go(page + 1); else { Apply(); Applied = true; DialogResult = DialogResult.OK; Close(); } }; Controls.Add(next);
            Theme.Apply(this);
            Go(0);
        }

        static void Head(Panel p, string title, string sub)
        {
            Label t = new Label(); t.Text = title; t.Font = Fonts.SansSemi(15f); t.SetBounds(24, 18, 510, 34); p.Controls.Add(t);
            Label s = new Label(); s.Text = sub; s.ForeColor = Theme.Dim; s.SetBounds(26, 56, 510, 36); p.Controls.Add(s);
        }
        static RadioButton Radio(Panel p, string text, int y)
        {
            RadioButton r = new RadioButton(); r.Text = text; r.SetBounds(34, y, 500, 40); p.Controls.Add(r); return r;
        }

        void Go(int i)
        {
            page = Math.Max(0, Math.Min(3, i));
            for (int k = 0; k < 4; k++) pages[k].Visible = k == page;
            back.Enabled = page > 0; next.Text = page < 3 ? Lang.T("Avançar") : Lang.T("Concluir");
            step.Text = string.Format(Lang.T("Passo {0} de 4"), page + 1);
            if (page == 3 && !scanned) { scanned = true; ScanPc(); }
        }

        // Le o hardware e as checagens fora da tela e mostra o resultado
        void ScanPc()
        {
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                string cpu = "", gpu = ""; double ram = 0; List<DisplayIssue> hz = new List<DisplayIssue>(); bool slow = false, mouse = false;
                try { using (System.Management.ManagementObjectSearcher s = new System.Management.ManagementObjectSearcher("SELECT Name FROM Win32_Processor")) foreach (System.Management.ManagementObject o in s.Get()) { cpu = Convert.ToString(o["Name"]).Trim(); break; } } catch { }
                try { using (System.Management.ManagementObjectSearcher s = new System.Management.ManagementObjectSearcher("SELECT Name FROM Win32_VideoController")) foreach (System.Management.ManagementObject o in s.Get()) { string n = Convert.ToString(o["Name"]); if (n.IndexOf("Basic", StringComparison.OrdinalIgnoreCase) < 0) { if (gpu.Length == 0 || n.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0 || (n.IndexOf("Radeon", StringComparison.OrdinalIgnoreCase) >= 0 && gpu.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) < 0)) gpu = n; } } } catch { }
                try { using (System.Management.ManagementObjectSearcher s = new System.Management.ManagementObjectSearcher("SELECT TotalPhysicalMemory FROM Win32_ComputerSystem")) foreach (System.Management.ManagementObject o in s.Get()) ram = Convert.ToDouble(o["TotalPhysicalMemory"]) / 1073741824.0; } catch { }
                try { hz = DisplayCheck.Find(); slow = RamCheck.Slow; mouse = MouseCheck.On; } catch { }
                try { BeginInvoke(new MethodInvoker(delegate { if (!IsDisposed) ShowScan(cpu, gpu, ram, hz, slow, mouse); })); } catch { }
            });
        }

        void ShowScan(string cpu, string gpu, double ram, List<DisplayIssue> hz, bool slow, bool mouse)
        {
            Panel p = pages[3];
            Control[] arr = new Control[p.Controls.Count]; p.Controls.CopyTo(arr, 0);
            foreach (Control c in arr) if (c.Name == "found") { p.Controls.Remove(c); c.Dispose(); }
            Label hw = new Label(); hw.Text = cpu + Environment.NewLine + gpu + Environment.NewLine + ram.ToString("0") + " GB RAM"; hw.ForeColor = Theme.Text; hw.SetBounds(30, 98, 500, 60); p.Controls.Add(hw);
            int y = 166, n = 0;
            foreach (DisplayIssue d in hz)
            {
                DisplayIssue cur = d; Button b = null;
                b = ScanRow(p, ref y, string.Format(Lang.T("{0} abaixo da taxa máxima"), cur.Label), string.Format(Lang.T("Está em {0} Hz e aceita {1} Hz."), cur.CurHz, cur.MaxHz), string.Format(Lang.T("Usar {0} Hz"), cur.MaxHz),
                    delegate { string e = DisplayCheck.Fix(cur); if (e != null) MessageBox.Show(this, e, Lang.T("Taxa de atualização"), MessageBoxButtons.OK, MessageBoxIcon.Warning); else { b.Enabled = false; b.Text = Lang.T("Feito"); } });
                n++;
            }
            if (slow) { ScanRow(p, ref y, Lang.T("Memória abaixo da velocidade de fábrica"), Lang.T("Ative o XMP/EXPO na BIOS."), null, null); n++; }
            if (mouse)
            {
                Button b = null;
                b = ScanRow(p, ref y, Lang.T("Precisão do ponteiro do mouse ligada"), Lang.T("Atrapalha a mira em jogos."), Lang.T("Desligar"),
                    delegate { string e = MouseCheck.Disable(); if (e != null) MessageBox.Show(this, e, Lang.T("Mouse"), MessageBoxButtons.OK, MessageBoxIcon.Warning); else { b.Enabled = false; b.Text = Lang.T("Feito"); } });
                n++;
            }
            if (n == 0) ScanRow(p, ref y, Lang.T("Tudo certo"), Lang.T("Tela, memória e mouse já estão bem configurados."), null, null);
        }

        static Button ScanRow(Panel p, ref int y, string title, string detail, string btn, Action act)
        {
            Label t = new Label(); t.Text = title; t.Font = Fonts.SansSemi(9.5f); t.SetBounds(30, y, 360, 20); p.Controls.Add(t);
            Label d = new Label(); d.Text = detail; d.ForeColor = Theme.Dim; d.SetBounds(30, y + 20, 360, 20); p.Controls.Add(d);
            Button b = null;
            if (act != null) { b = new GamerButton(); b.Text = btn; b.SetBounds(400, y + 6, 130, 30); b.Click += delegate { act(); }; p.Controls.Add(b); }
            y += 46; return b;
        }

        // Traduz as escolhas em configuracoes
        void Apply()
        {
            int mask = bar[0].Checked ? 2047 : (bar[1].Checked ? (1 | 2 | 16 | 64) : (1 | 2));
            if (style[0].Checked) { if (mask != 3) mask |= 512; AppSettings.AlertMask = 31; AppSettings.PingGame = true; }       // competitivo
            else if (style[1].Checked) { if (mask != 3) mask |= 4 | 32 | 1024; AppSettings.AlertMask = 1 | 2 | 8 | 16; }          // pesados
            else AppSettings.AlertMask = 1 | 2;                                                                                 // casual
            AppSettings.BarMask = mask & 2047;
            AppSettings.AlertsOn = true;
            AppSettings.GmAuto = gm.Checked && AppSettings.GameList.Count > 0;
            try { if (auto.Checked) { if (!Autostart.IsEnabled()) Autostart.Enable(); } else if (Autostart.IsEnabled()) Autostart.Disable(); } catch { }
        }
    }
}
