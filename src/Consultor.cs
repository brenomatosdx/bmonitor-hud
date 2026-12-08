using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Management;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace PCMonitor
{
    // Uma peca da tabela (precos.txt)
    public class UpPart
    {
        public string Kind = "", Name = "", Plat = ""; public string[] Keys = new string[0];
        public double Score, Price; public int Tdp, Vram, Gb;
    }

    // Uma sugestao do consultor
    public class UpOption
    {
        public string Title = "", Detail = "", Search = ""; public double Gain, Price; public bool Free; public string BestGame = ""; public double BestGain;
        public double PerK { get { return Price > 0 ? Gain * 100 / Price * 1000 : 0; } }   // % de FPS por R$ 1.000
    }

    // O PC de agora
    public class UpPc
    {
        public UpPart Cpu, Gpu; public string CpuName = "", GpuName = "";
        public int RamGb, RamModules, RamType;   // RamType 4 = DDR4, 5 = DDR5, 0 = nao sei
        public bool XmpOff;
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  Consultor de upgrade: qual peca trocar para ganhar mais FPS por real gasto
    // ══════════════════════════════════════════════════════════════════════════
    public static class UpgradeConsultant
    {
        const string Url = "https://raw.githubusercontent.com/" + "brenomatosdx/bmonitor-hud" + "/main/src/precos.txt";

        // ---------- tabela de pecas ----------
        public static string Norm(string s)
        {
            s = (s ?? "").ToLowerInvariant().Replace("(tm)", "").Replace("(r)", "").Replace("™", "").Replace("®", "");
            return Regex.Replace(s, "[^a-z0-9]", "");
        }

        public static List<UpPart> Parse(string txt)
        {
            List<UpPart> l = new List<UpPart>();
            foreach (string raw in (txt ?? "").Split('\n'))
            {
                string line = raw.Trim(); if (line.Length == 0 || line.StartsWith("#")) continue;
                string[] f = line.Split('|'); if (f.Length < 4) continue;
                UpPart p = new UpPart(); p.Kind = f[0].Trim().ToLowerInvariant();
                double v;
                if (p.Kind == "ram")
                {
                    p.Name = f[1].Trim(); int gb; int.TryParse(f[2], out gb); p.Gb = gb;
                    double.TryParse(f[3], NumberStyles.Float, CultureInfo.InvariantCulture, out v); p.Price = v;
                    l.Add(p); continue;
                }
                if (f.Length < 6) continue;
                string[] names = f[1].Split('/'); p.Name = names[0].Trim();
                List<string> keys = new List<string>(); foreach (string n in names) { string k = Norm(n); if (k.Length > 0) keys.Add(k); }
                p.Keys = keys.ToArray();
                double.TryParse(f[2], NumberStyles.Float, CultureInfo.InvariantCulture, out v); p.Score = v;
                double.TryParse(f[3], NumberStyles.Float, CultureInfo.InvariantCulture, out v); p.Price = v;
                int t;
                if (p.Kind == "gpu") { int.TryParse(f[4], out t); p.Tdp = t; int.TryParse(f[5], out t); p.Vram = t; }
                else { p.Plat = f[4].Trim().ToUpperInvariant(); int.TryParse(f[5], out t); p.Tdp = t; }
                if (p.Score > 0) l.Add(p);
            }
            return l;
        }

        public static string DataDate(string txt) { Match m = Regex.Match(txt ?? "", @"(?m)^data=(\d{4}-\d{2}-\d{2})"); return m.Success ? m.Groups[1].Value : ""; }

        // a peca da tabela que aparece no nome do Windows (o nome mais longo ganha: "RTX 4060 Ti" antes de "RTX 4060")
        public static UpPart Find(List<UpPart> cat, string kind, string wmiName)
        {
            string n = Norm(wmiName); UpPart best = null; int len = 0;
            if (n.Length == 0) return null;
            foreach (UpPart p in cat)
            {
                if (p.Kind != kind) continue;
                foreach (string k in p.Keys) if (k.Length > len && n.Contains(k)) { best = p; len = k.Length; }
            }
            return best;
        }

        static string Embedded()
        {
            try { using (Stream s = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("precos.txt")) if (s != null) using (StreamReader r = new StreamReader(s, Encoding.UTF8)) return r.ReadToEnd(); } catch { }
            return "";
        }
        static string CachePath() { return AppData.Combine("precos.txt"); }

        // a tabela mais nova entre a embutida e a baixada
        public static string CatalogText()
        {
            string a = Embedded(), b = "";
            try { if (File.Exists(CachePath())) b = File.ReadAllText(CachePath(), Encoding.UTF8); } catch { }
            if (b.Length > 0 && Parse(b).Count >= 20 && string.CompareOrdinal(DataDate(b), DataDate(a)) > 0) return b;
            return a;
        }

        // baixa a tabela do GitHub no maximo a cada 3 dias; devolve true se ficou mais nova
        public static bool Refresh()
        {
            try
            {
                if (File.Exists(CachePath()) && (DateTime.Now - File.GetLastWriteTime(CachePath())).TotalDays < 3) return false;
                string before = DataDate(CatalogText());
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
                HttpWebRequest r = (HttpWebRequest)WebRequest.Create(Url); r.UserAgent = "BMonitorHUD"; r.Timeout = 15000; r.ReadWriteTimeout = 15000;
                string txt;
                using (HttpWebResponse resp = (HttpWebResponse)r.GetResponse())
                {
                    if (resp.ResponseUri.Scheme != Uri.UriSchemeHttps || !resp.ResponseUri.Host.EndsWith("githubusercontent.com", StringComparison.OrdinalIgnoreCase)) return false;
                    using (Stream s = resp.GetResponseStream())
                    {
                        byte[] buf = new byte[256 * 1024 + 1]; int n = 0, k;
                        while (n < buf.Length && (k = s.Read(buf, n, buf.Length - n)) > 0) n += k;
                        if (n > 256 * 1024) return false;
                        txt = Encoding.UTF8.GetString(buf, 0, n);
                    }
                }
                if (Parse(txt).Count < 20 || DataDate(txt).Length == 0) return false;
                File.WriteAllText(CachePath(), txt, Encoding.UTF8);
                return string.CompareOrdinal(DataDate(txt), before) > 0;
            }
            catch (Exception ex) { Log.Write("Consultor: " + ex.Message); return false; }
        }

        // ---------- o PC de agora ----------
        public static UpPc ReadPc(List<UpPart> cat)
        {
            UpPc pc = new UpPc();
            try { using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Name FROM Win32_Processor")) foreach (ManagementObject o in s.Get()) { pc.CpuName = Convert.ToString(o["Name"]).Trim(); break; } } catch { }
            pc.Cpu = Find(cat, "cpu", pc.CpuName);
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Name FROM Win32_VideoController"))
                    foreach (ManagementObject o in s.Get())
                    {
                        string n = Convert.ToString(o["Name"]).Trim(); UpPart g = Find(cat, "gpu", n);
                        if (g != null && (pc.Gpu == null || g.Score > pc.Gpu.Score)) { pc.Gpu = g; pc.GpuName = n; }
                        else if (pc.GpuName.Length == 0) pc.GpuName = n;
                    }
            }
            catch { }
            try
            {
                long total = 0;
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Capacity, SMBIOSMemoryType FROM Win32_PhysicalMemory"))
                    foreach (ManagementObject o in s.Get())
                    {
                        pc.RamModules++; try { total += Convert.ToInt64(o["Capacity"]); } catch { }
                        int t = 0; try { t = Convert.ToInt32(o["SMBIOSMemoryType"]); } catch { }
                        if (t == 26) pc.RamType = 4; else if (t == 34) pc.RamType = 5;
                    }
                pc.RamGb = (int)Math.Round(total / 1073741824.0);
            }
            catch { }
            if (pc.RamType == 0 && pc.Cpu != null) pc.RamType = pc.Cpu.Plat == "AM5" || pc.Cpu.Plat == "LGA1851" ? 5 : 4;
            try { pc.XmpOff = RamCheck.Slow; } catch { }
            return pc;
        }

        // ---------- conta do ganho ----------
        // share = fracao do tempo em que a peca limitou; ratio = quanto a peca nova e mais rapida
        public static double Gain(double share, double ratio)
        {
            if (ratio <= 1 || share <= 0) return 0;
            share = Math.Min(1, share);
            return 1 / (share / ratio + (1 - share)) - 1;
        }

        public static List<SessionInfo> Usable(List<SessionInfo> all)
        {
            List<SessionInfo> l = new List<SessionInfo>();
            foreach (SessionInfo s in all) { if (s.Seconds >= 180) l.Add(s); if (l.Count >= 30) break; }   // as 30 mais recentes
            return l;
        }

        delegate double Share(SessionInfo s);

        // ganho medio (pesado pelo tempo jogado) e o jogo que mais ganha
        static void Over(List<SessionInfo> ss, Share share, double ratio, UpOption o)
        {
            double sum = 0, w = 0; Dictionary<string, double[]> per = new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase);
            foreach (SessionInfo s in ss)
            {
                double g = Gain(share(s), ratio); sum += g * s.Seconds; w += s.Seconds;
                string n = string.IsNullOrEmpty(s.Name) ? "?" : s.Name;
                double[] a; if (!per.TryGetValue(n, out a)) { a = new double[2]; per[n] = a; }
                a[0] += g * s.Seconds; a[1] += s.Seconds;
            }
            o.Gain = w > 0 ? sum / w : 0;
            foreach (KeyValuePair<string, double[]> kv in per) { double g = kv.Value[1] > 0 ? kv.Value[0] / kv.Value[1] : 0; if (g > o.BestGain) { o.BestGain = g; o.BestGame = kv.Key; } }
        }

        public static double Avg(List<SessionInfo> ss, Limit l)
        {
            double sum = 0, w = 0; foreach (SessionInfo s in ss) { sum += s.Pct[(int)l] * s.Seconds; w += s.Seconds; }
            return w > 0 ? sum / w / 100 : 0;
        }

        static string Pct(double g) { return "+" + Math.Round(g * 100) + "%"; }
        public static string Money(double v) { return "R$ " + v.ToString("#,0", CultureInfo.GetCultureInfo("pt-BR")); }
        static int PsuFor(int gpuTdp, int cpuTdp) { int w = gpuTdp + Math.Max(65, cpuTdp) + 150; return (int)Math.Ceiling(w / 50.0) * 50; }

        public static List<UpOption> Advise(List<UpPart> cat, UpPc pc, List<SessionInfo> ss, out string note)
        {
            note = "";
            List<UpOption> free = new List<UpOption>(), paid = new List<UpOption>();
            double cpuSh = Avg(ss, Limit.Cpu), gpuSh = Avg(ss, Limit.Gpu), ramSh = Avg(ss, Limit.Ram), vramSh = Avg(ss, Limit.Vram), tempSh = Avg(ss, Limit.Temp), capSh = Avg(ss, Limit.Cap);

            // ---- de graca ou quase ----
            if (pc.XmpOff)
            {
                UpOption o = new UpOption(); o.Free = true; o.Title = Lang.T("Ativar o XMP/EXPO na BIOS");
                Over(ss, delegate(SessionInfo s) { return (s.Pct[(int)Limit.Cpu] + s.Pct[(int)Limit.Ram]) / 100; }, 1.08, o);
                o.Detail = Lang.T("A memória está rodando abaixo da velocidade de fábrica. Ligar o perfil XMP (Intel) ou EXPO/DOCP (AMD) na BIOS é de graça e ajuda nos jogos que pesam no processador.");
                free.Add(o);
            }
            if (tempSh >= 0.05)
            {
                UpOption o = new UpOption(); o.Free = true; o.Title = Lang.T("Limpar o PC e melhorar a refrigeração");
                Over(ss, delegate(SessionInfo s) { return s.Pct[(int)Limit.Temp] / 100; }, 1.2, o);
                o.Detail = string.Format(Lang.T("As peças esquentaram a ponto de perder velocidade em {0}% do tempo. Limpar a poeira, trocar a pasta térmica ou melhorar o fluxo de ar devolve esse desempenho antes de qualquer compra."), Math.Round(tempSh * 100));
                free.Add(o);
            }
            if (capSh >= 0.2)
            {
                UpOption o = new UpOption(); o.Free = true; o.Title = Lang.T("Tirar ou aumentar o limite de FPS");
                o.Detail = string.Format(Lang.T("Em {0}% do tempo o FPS ficou preso num limite (V-Sync ou limitador do jogo). Nesse tempo nenhuma peça nova muda nada: confira o limite antes de comprar."), Math.Round(capSh * 100));
                free.Add(o);
            }
            if (pc.RamModules == 1 && pc.RamGb > 0)
            {
                UpPart m = null; foreach (UpPart p in cat) if (p.Kind == "ram" && p.Name == (pc.RamType == 5 ? "DDR5" : "DDR4") && p.Gb == pc.RamGb) m = p;
                UpOption o = new UpOption(); o.Title = string.Format(Lang.T("Segundo pente de {0} GB (dois canais)"), pc.RamGb);
                Over(ss, delegate(SessionInfo s) { return (s.Pct[(int)Limit.Cpu] + s.Pct[(int)Limit.Ram]) / 100; }, 1.15, o);
                o.Price = m != null ? m.Price : 0; o.Search = (pc.RamType == 5 ? "memoria ddr5 " : "memoria ddr4 ") + pc.RamGb + "gb";
                o.Detail = Lang.T("Com um pente só, a memória trabalha em um canal e o processador espera por ela. Um segundo pente igual ao seu ativa os dois canais.");
                if (o.Price > 0) paid.Add(o); else { o.Free = true; free.Add(o); }
            }
            else if (ramSh >= 0.05 && pc.RamGb > 0 && pc.RamGb < 32)
            {
                UpPart m = null; foreach (UpPart p in cat) if (p.Kind == "ram" && p.Name == (pc.RamType == 5 ? "DDR5" : "DDR4") && p.Gb == 16) m = p;
                if (m != null)
                {
                    UpOption o = new UpOption(); o.Title = string.Format(Lang.T("32 GB de memória {0} (2 × 16 GB)"), m.Name);
                    Over(ss, delegate(SessionInfo s) { return s.Pct[(int)Limit.Ram] / 100; }, 2, o);
                    o.Price = m.Price * 2; o.Search = "memoria " + m.Name.ToLowerInvariant() + " 32gb 2x16";
                    o.Detail = string.Format(Lang.T("A memória ficou cheia em {0}% do tempo das partidas, e aí o jogo engasga esperando o disco."), Math.Round(ramSh * 100));
                    paid.Add(o);
                }
            }

            // ---- placa de video ----
            if (pc.Gpu == null) note += Lang.T("Não reconheci a sua placa de vídeo na tabela, então não sugiro placas. ");
            else
            {
                List<UpOption> g = new List<UpOption>();
                foreach (UpPart p in cat)
                {
                    if (p.Kind != "gpu" || p.Price <= 0 || p.Score < pc.Gpu.Score * 1.15) continue;
                    UpOption o = new UpOption(); o.Title = string.Format(Lang.T("Placa de vídeo {0}"), p.Name); o.Price = p.Price; o.Search = p.Name;
                    double r = p.Score / pc.Gpu.Score; bool moreVram = p.Vram > pc.Gpu.Vram;
                    Over(ss, delegate(SessionInfo s) { return (s.Pct[(int)Limit.Gpu] + (moreVram ? s.Pct[(int)Limit.Vram] : 0)) / 100; }, r, o);
                    o.Detail = string.Format(Lang.T("{0}% mais rápida que a sua {1}."), Math.Round((r - 1) * 100), pc.Gpu.Name);
                    if (moreVram && pc.Gpu.Vram > 0) o.Detail += " " + string.Format(Lang.T("Memória de vídeo: {0} GB (a sua tem {1} GB)."), p.Vram, pc.Gpu.Vram);
                    if (p.Tdp - pc.Gpu.Tdp > 60) o.Detail += " " + string.Format(Lang.T("Consome mais: confira se a sua fonte tem pelo menos {0} W."), PsuFor(p.Tdp, pc.Cpu != null ? pc.Cpu.Tdp : 105));
                    g.Add(o);
                }
                PickBest(g, paid);
            }

            // ---- processador ----
            if (pc.Cpu == null) note += Lang.T("Não reconheci o seu processador na tabela, então não sugiro processadores. ");
            else
            {
                List<UpOption> c = new List<UpOption>(), kits = new List<UpOption>();
                foreach (UpPart p in cat)
                {
                    bool kit = p.Kind == "kit";
                    if ((p.Kind != "cpu" && !kit) || p.Price <= 0 || p.Score < pc.Cpu.Score * 1.12) continue;
                    if (!kit && p.Plat != pc.Cpu.Plat) continue;                       // so o que encaixa na placa-mae de agora
                    if (kit && (pc.Cpu.Plat == p.Plat)) continue;                      // ja esta na plataforma do kit: basta o processador
                    UpOption o = new UpOption(); o.Price = p.Price; double r = p.Score / pc.Cpu.Score;
                    o.Title = kit ? p.Name : string.Format(Lang.T("Processador {0}"), p.Name);
                    o.Search = kit ? p.Name.Split('+')[0].Trim() : p.Name;
                    Over(ss, delegate(SessionInfo s) { return (s.Pct[(int)Limit.Cpu] + (kit ? s.Pct[(int)Limit.Ram] : 0)) / 100; }, r, o);
                    o.Detail = kit ? string.Format(Lang.T("A sua placa-mãe ({0}) não aceita processadores bem mais rápidos: este conjunto troca processador, placa-mãe e memória. {1}% mais rápido em jogos que o seu {2}."), pc.Cpu.Plat, Math.Round((r - 1) * 100), pc.Cpu.Name)
                                   : string.Format(Lang.T("Encaixa na sua placa-mãe ({0}). {1}% mais rápido em jogos que o seu {2}; pode precisar atualizar a BIOS antes."), pc.Cpu.Plat, Math.Round((r - 1) * 100), pc.Cpu.Name);
                    (kit ? kits : c).Add(o);
                }
                PickBest(c, paid); PickBest(kits, paid);
            }

            paid.RemoveAll(delegate(UpOption o) { return o.Gain < 0.03; });
            paid.Sort(delegate(UpOption a, UpOption b) { return b.PerK.CompareTo(a.PerK); });
            free.Sort(delegate(UpOption a, UpOption b) { return b.Gain.CompareTo(a.Gain); });
            List<UpOption> all = new List<UpOption>(free); all.AddRange(paid);
            if (paid.Count == 0 && pc.Gpu != null && pc.Cpu != null) note += Lang.T("Nenhuma peça à venda na tabela daria um ganho que valha a compra nos jogos que você jogou. ");
            return all;
        }

        // de cada tipo de peca: a de melhor custo-beneficio e a mais forte que ainda vale a pena
        static void PickBest(List<UpOption> l, List<UpOption> into)
        {
            l.RemoveAll(delegate(UpOption o) { return o.Gain < 0.03; });
            if (l.Count == 0) return;
            UpOption value = l[0]; foreach (UpOption o in l) if (o.PerK > value.PerK) value = o;
            into.Add(value);
            UpOption strong = null;
            foreach (UpOption o in l) if (o != value && o.Gain > value.Gain * 1.25 && o.PerK >= value.PerK * 0.6 && (strong == null || o.Gain > strong.Gain)) strong = o;
            if (strong != null) into.Add(strong);
        }

        public static string Line(UpOption o)
        {
            if (o.Gain <= 0) return "";
            string s = Pct(o.Gain) + " " + Lang.T("de FPS em média");
            if (o.BestGame.Length > 0 && o.BestGain > o.Gain * 1.2) s += string.Format(Lang.T(" (até {0} no {1})"), Pct(o.BestGain), o.BestGame);
            return s;
        }

        public static void Open(IWin32Window owner) { new UpgradeForm().Show(owner); }
    }

    public class UpgradeForm : Form
    {
        readonly ListView lv = new ListView();
        readonly Label head = new Label(), detail = new Label(), foot = new Label();
        readonly Button kabum, pichau, ml;
        List<UpOption> opts = new List<UpOption>();

        public UpgradeForm()
        {
            Text = Lang.T("Consultor de upgrade");
            StartPosition = FormStartPosition.CenterScreen; ShowInTaskbar = true;
            Font = new Font(Lang.T("Segoe UI"), 9);
            ClientSize = new Size(820, 560); MinimumSize = new Size(680, 460);
            head.SetBounds(10, 8, 800, 58); head.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right; head.Text = Lang.T("Lendo as peças do seu PC..."); Controls.Add(head);
            lv.View = View.Details; lv.FullRowSelect = true; lv.HideSelection = false; lv.MultiSelect = false; lv.SetBounds(10, 70, 800, 270);
            lv.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            lv.Columns.Add(Lang.T("O que fazer"), 290); lv.Columns.Add(Lang.T("Ganho estimado"), 260); lv.Columns.Add(Lang.T("Preço"), 100); lv.Columns.Add(Lang.T("FPS por R$ 1.000"), 120);
            lv.SelectedIndexChanged += delegate { ShowSel(); };
            Controls.Add(lv);
            detail.SetBounds(10, 348, 800, 70); detail.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right; Controls.Add(detail);
            kabum = Shop(Lang.T("Ver na Kabum"), 10, "https://www.kabum.com.br/busca/{0}", "-");
            pichau = Shop(Lang.T("Ver na Pichau"), 150, "https://www.pichau.com.br/search?q={0}", "%20");
            ml = Shop(Lang.T("Ver no Mercado Livre"), 290, "https://lista.mercadolivre.com.br/{0}", "-");
            foot.SetBounds(10, 466, 800, 40); foot.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right; foot.ForeColor = Theme.Dim; Controls.Add(foot);
            Button close = new GamerButton(); close.Text = Lang.T("Fechar"); close.SetBounds(730, 516, 80, 32); close.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            close.Click += delegate { Close(); }; Controls.Add(close);
            Theme.Apply(this);
            foot.ForeColor = Theme.Dim;
            Shown += delegate { ThreadPool.QueueUserWorkItem(delegate { Work(false); }); };
        }

        Button Shop(string text, int x, string url, string space)
        {
            Button b = new GamerButton(); b.Text = text; b.SetBounds(x, 424, 132 + (text.Length > 14 ? 30 : 0), 30); b.Anchor = AnchorStyles.Bottom | AnchorStyles.Left; b.Enabled = false;
            b.Click += delegate
            {
                UpOption o = Sel(); if (o == null || o.Search.Length == 0) return;
                string q = Uri.EscapeDataString(o.Search.ToLowerInvariant()).Replace("%20", space);
                try { Process.Start(string.Format(url, q)); } catch { }
            };
            Controls.Add(b); return b;
        }
        UpOption Sel() { return lv.SelectedItems.Count == 0 ? null : lv.SelectedItems[0].Tag as UpOption; }

        void Work(bool second)
        {
            string txt = UpgradeConsultant.CatalogText();
            List<UpPart> cat = UpgradeConsultant.Parse(txt);
            UpPc pc = UpgradeConsultant.ReadPc(cat);
            List<SessionInfo> ss = new List<SessionInfo>(); try { ss = UpgradeConsultant.Usable(SessionStore.Load()); } catch { }
            string note = ""; List<UpOption> l = ss.Count >= 3 ? UpgradeConsultant.Advise(cat, pc, ss, out note) : new List<UpOption>();
            string date = UpgradeConsultant.DataDate(txt);
            try { BeginInvoke(new MethodInvoker(delegate { Render(pc, ss, l, note, date); })); } catch { return; }
            if (!second && UpgradeConsultant.Refresh()) Work(true);   // chegou tabela de precos mais nova: refaz
        }

        void Render(UpPc pc, List<SessionInfo> ss, List<UpOption> l, string note, string date)
        {
            if (IsDisposed) return;
            opts = l;
            StringBuilder h = new StringBuilder();
            h.Append(Lang.T("Seu PC: ")).Append(pc.Cpu != null ? pc.Cpu.Name : (pc.CpuName.Length > 0 ? pc.CpuName : "?")).Append(" · ").Append(pc.Gpu != null ? pc.Gpu.Name : (pc.GpuName.Length > 0 ? pc.GpuName : "?"));
            if (pc.RamGb > 0) h.Append(" · ").Append(pc.RamGb).Append(" GB ").Append(pc.RamType == 5 ? "DDR5" : pc.RamType == 4 ? "DDR4" : "").Append(" (").Append(string.Format(Lang.T("{0} pente(s)"), pc.RamModules)).Append(")");
            h.Append("\r\n");
            if (ss.Count >= 3)
                h.Append(string.Format(Lang.T("Nas suas últimas {0} partidas, a placa de vídeo limitou o FPS em {1}% do tempo e o processador em {2}%. O ganho estimado vale para os jogos que você jogou."), ss.Count, Math.Round(UpgradeConsultant.Avg(ss, Limit.Gpu) * 100), Math.Round(UpgradeConsultant.Avg(ss, Limit.Cpu) * 100)));
            else h.Append(Lang.T("Jogue pelo menos 3 partidas de 3 minutos com o programa aberto: o consultor usa o que limitou o FPS nelas para estimar o ganho de cada peça."));
            if (note.Length > 0) h.Append(" ").Append(note.Trim());
            head.Text = h.ToString();
            lv.BeginUpdate(); lv.Items.Clear();
            foreach (UpOption o in l)
            {
                ListViewItem it = new ListViewItem(o.Title); it.Tag = o;
                it.SubItems.Add(UpgradeConsultant.Line(o));
                it.SubItems.Add(o.Price > 0 ? UpgradeConsultant.Money(o.Price) : Lang.T("grátis"));
                it.SubItems.Add(o.Price > 0 && o.Gain > 0 ? "+" + o.PerK.ToString("0.0", CultureInfo.CurrentCulture) + "%" : (o.Gain > 0 ? Lang.T("melhor de todos") : "-"));
                if (o.Free) it.ForeColor = Color.FromArgb(90, 200, 120);
                lv.Items.Add(it);
            }
            lv.EndUpdate();
            if (lv.Items.Count > 0) lv.Items[0].Selected = true; else ShowSel();
            foot.Text = string.Format(Lang.T("Preços de referência de {0} em lojas brasileiras: confira o valor do dia na loja. O ganho é uma estimativa a partir de tabelas de desempenho e do que limitou as suas partidas."), date.Length == 10 ? date.Substring(8, 2) + "/" + date.Substring(5, 2) + "/" + date.Substring(0, 4) : "?");
        }

        void ShowSel()
        {
            UpOption o = Sel();
            detail.Text = o == null ? "" : o.Detail;
            kabum.Enabled = pichau.Enabled = ml.Enabled = o != null && o.Search.Length > 0;
        }
    }
}
