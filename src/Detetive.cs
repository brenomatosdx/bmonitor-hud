using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace PCMonitor
{
    // ══════════════════════════════════════════════════════════════════════════
    //  Detetive de engasgos: a cada segundo da partida guarda o que estava acontecendo no PC
    //  (programas usando CPU e disco, temperatura, memoria, ping). Quando o FPS cai, um quadro
    //  trava ou o ping sobe, anota o momento e a causa mais provavel.
    // ══════════════════════════════════════════════════════════════════════════
    public class StallEvent
    {
        public int Sec, Secs = 1;            // segundo da partida em que comecou e quantos segundos durou
        public DateTime When;
        public int Kind;                      // 0 queda de FPS, 1 travada, 2 ping alto
        public int FpsBefore, FpsLow, WorstMs, Ping;
        public int Cause;                     // Detective.C*
        public string Proc = "";              // processo suspeito (nome sem .exe)
        public int ProcCpu, ProcMBs, Temp;    // CPU do suspeito (% do total), disco (MB/s), temperatura

        public string Serialize()
        {
            return string.Join(";", new string[] { Sec.ToString(), Secs.ToString(), When.ToString("HH:mm:ss"), Kind.ToString(), FpsBefore.ToString(), FpsLow.ToString(),
                WorstMs.ToString(), Ping.ToString(), Cause.ToString(), (Proc ?? "").Replace(';', ' '), ProcCpu.ToString(), ProcMBs.ToString(), Temp.ToString() });
        }

        public static StallEvent Parse(string line, DateTime day)
        {
            string[] f = line.Split(';');
            if (f.Length < 13) return null;
            StallEvent e = new StallEvent();
            e.Sec = int.Parse(f[0]); e.Secs = int.Parse(f[1]);
            DateTime t; e.When = DateTime.TryParseExact(f[2], "HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out t) ? day.Date + t.TimeOfDay : day;
            e.Kind = int.Parse(f[3]); e.FpsBefore = int.Parse(f[4]); e.FpsLow = int.Parse(f[5]); e.WorstMs = int.Parse(f[6]); e.Ping = int.Parse(f[7]);
            e.Cause = int.Parse(f[8]); e.Proc = f[9]; e.ProcCpu = int.Parse(f[10]); e.ProcMBs = int.Parse(f[11]); e.Temp = int.Parse(f[12]);
            return e;
        }
    }

    public static class Detective
    {
        public const int CUnknown = 0, CHeat = 1, CVram = 2, CRam = 3, CProc = 4, CDisk = 5, CCpu = 6, CGpu = 7, CNet = 8;
        public static volatile Sampler Mon;                 // ultimo Sampler visto (para abrir o Diagnostico de rede)
        public static string LastSummary = "";              // resumo da ultima partida encerrada (aviso da bandeja)

        static List<StallEvent> events;
        static StallEvent last;
        static readonly Queue<int> fpsHist = new Queue<int>(), pingHist = new Queue<int>();

        // ── Leitura de todos os processos numa chamada so (CPU e disco de cada um) ──
        [DllImport("ntdll.dll")] static extern int NtQuerySystemInformation(int cls, IntPtr buf, int len, out int ret);
        class PSnap { public long Cpu, Io; public string Name; }
        static IntPtr buf = IntPtr.Zero; static int cap;
        static Dictionary<int, PSnap> prev; static long prevT;
        static int selfPid = -1;

        static Dictionary<int, PSnap> Snapshot()
        {
            if (IntPtr.Size != 8) return null;   // o programa roda em 64 bits; o layout abaixo e o de 64 bits
            if (buf == IntPtr.Zero) { cap = 1 << 20; buf = Marshal.AllocHGlobal(cap); }
            int ret, st = NtQuerySystemInformation(5, buf, cap, out ret);
            if (st == unchecked((int)0xC0000004))
            {
                Marshal.FreeHGlobal(buf); cap = Math.Max(ret + 65536, cap * 2); buf = Marshal.AllocHGlobal(cap);
                st = NtQuerySystemInformation(5, buf, cap, out ret);
            }
            if (st != 0) return null;
            Dictionary<int, PSnap> d = new Dictionary<int, PSnap>();
            long off = 0;
            while (true)
            {
                IntPtr p = new IntPtr(buf.ToInt64() + off);
                int next = Marshal.ReadInt32(p, 0);
                int pid = (int)Marshal.ReadInt64(p, 80);
                if (pid != 0)
                {
                    PSnap s = new PSnap();
                    s.Cpu = Marshal.ReadInt64(p, 40) + Marshal.ReadInt64(p, 48);       // tempo de usuario + kernel (100 ns)
                    s.Io = Marshal.ReadInt64(p, 232) + Marshal.ReadInt64(p, 240);      // bytes lidos + gravados
                    int len = Marshal.ReadInt16(p, 56) & 0xFFFF; IntPtr nb = Marshal.ReadIntPtr(p, 64);
                    string n = (nb != IntPtr.Zero && len > 0) ? Marshal.PtrToStringUni(nb, len / 2) : "System";
                    if (n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) n = n.Substring(0, n.Length - 4);
                    s.Name = n; d[pid] = s;
                }
                if (next <= 0) break;
                off += next;
                if (off >= cap) break;
            }
            return d;
        }

        static readonly string[] ignore = { "dwm", "csrss", "audiodg", "registry", "secure system", "fontdrvhost", "lsass" };

        public static void Begin()
        {
            events = new List<StallEvent>(); last = null; fpsHist.Clear(); pingHist.Clear(); prev = null;
        }

        public static void Discard() { events = null; last = null; }

        static int Median(Queue<int> q)
        {
            if (q.Count == 0) return 0;
            int[] a = q.ToArray(); Array.Sort(a); return a[a.Length / 2];
        }

        // Chamado 1 vez por segundo enquanto a partida esta sendo gravada
        public static void Tick(Sampler m, int sec, Limit lim, string gameName)
        {
            Mon = m;
            if (events == null) return;
            if (selfPid < 0) try { using (Process me = Process.GetCurrentProcess()) selfPid = me.Id; } catch { selfPid = 0; }

            // suspeitos: o programa (fora o jogo) que mais usou CPU e o que mais usou o disco neste segundo
            string cpuName = "", ioName = ""; double cpuTop = 0, ioTop = 0;
            long now = Stopwatch.GetTimestamp();
            Dictionary<int, PSnap> cur = null; try { cur = Snapshot(); } catch { }
            if (cur != null && prev != null)
            {
                double el = Math.Max(0.3, (now - prevT) / (double)Stopwatch.Frequency);
                int cores = Math.Max(1, Environment.ProcessorCount);
                foreach (KeyValuePair<int, PSnap> kv in cur)
                {
                    if (kv.Key == m.GamePid) continue;
                    PSnap a; if (!prev.TryGetValue(kv.Key, out a) || a.Name != kv.Value.Name) continue;
                    string ln = kv.Value.Name.ToLowerInvariant();
                    if (ln == gameName || Array.IndexOf(ignore, ln) >= 0) continue;
                    double cpu = (kv.Value.Cpu - a.Cpu) / 1e7 / el / cores * 100;
                    double io = (kv.Value.Io - a.Io) / el / 1048576.0;
                    if (cpu > cpuTop) { cpuTop = cpu; cpuName = kv.Value.Name; }
                    if (io > ioTop) { ioTop = io; ioName = kv.Value.Name; }
                }
                // um nucleo inteiro ocupado conta mesmo em CPUs com muitos nucleos
                if (cpuTop * cores / 100 < 0.6 && cpuTop < 12) { cpuTop = 0; cpuName = ""; }
            }
            if (cur != null) { prev = cur; prevT = now; }

            // o que aconteceu neste segundo
            int fps = m.Fps, med = Median(fpsHist), kind = -1;
            if (fpsHist.Count >= 15 && med >= 30 && fps > 0 && fps <= med * 0.65) kind = 0;
            else if (m.StutterWorstMs >= 100) kind = 1;
            int pmed = Median(pingHist);
            bool lag = m.PingMs > 0 && pingHist.Count >= 10 && pmed > 0 && m.PingMs >= Math.Max(80, pmed * 2 + 30);
            if (kind < 0 && lag) kind = 2;

            if (kind < 0)
            {
                if (fps > 0) { fpsHist.Enqueue(fps); if (fpsHist.Count > 30) fpsHist.Dequeue(); }
                if (m.PingMs > 0) { pingHist.Enqueue(m.PingMs); if (pingHist.Count > 30) pingHist.Dequeue(); }
                return;
            }

            StallEvent e = new StallEvent();
            e.Sec = sec; e.When = DateTime.Now; e.Kind = kind; e.FpsBefore = med; e.FpsLow = fps; e.WorstMs = m.StutterWorstMs; e.Ping = Math.Max(0, m.PingMs);
            Blame(e, m, lim, cpuName, cpuTop, ioName, ioTop);

            bool sameGroup = last != null && ((last.Kind == 2) == (kind == 2));
            if (sameGroup && sec - (last.Sec + last.Secs - 1) <= 3)
            {
                last.Secs = sec - last.Sec + 1;
                if (fps > 0 && fps < last.FpsLow) last.FpsLow = fps;
                if (e.WorstMs > last.WorstMs) last.WorstMs = e.WorstMs;
                if (e.Ping > last.Ping) last.Ping = e.Ping;
                if (last.Kind == 1 && kind == 0) last.Kind = 0;
                if (Weak(last.Cause) && !Weak(e.Cause)) { last.Cause = e.Cause; last.Proc = e.Proc; last.ProcCpu = e.ProcCpu; last.ProcMBs = e.ProcMBs; last.Temp = e.Temp; }
                return;
            }
            if (events.Count >= 300) return;
            events.Add(e); last = e;
        }

        static bool Weak(int c) { return c == CUnknown || c == CCpu || c == CGpu; }

        static void Blame(StallEvent e, Sampler m, Limit lim, string cpuName, double cpuTop, string ioName, double ioTop)
        {
            if (e.Kind == 2) { e.Cause = CNet; return; }
            bool vram = m.GpuMemTotalMB >= 1024 && m.GpuMemUsedMB >= 0 && m.GpuMemUsedMB * 100.0 / m.GpuMemTotalMB >= 95;
            if (m.GpuThermalLimit || m.GpuTemp >= 88 || m.CpuTemp >= 95) { e.Cause = CHeat; e.Temp = Math.Max(m.CpuTemp, m.GpuTemp); }
            else if (vram) e.Cause = CVram;
            else if (m.RamPercent >= 93 || string.Equals(cpuName, "Memory Compression", StringComparison.OrdinalIgnoreCase)) e.Cause = CRam;
            else if (cpuName.Length > 0) { e.Cause = CProc; e.Proc = cpuName; e.ProcCpu = (int)Math.Round(cpuTop); e.ProcMBs = ioName == cpuName ? (int)ioTop : 0; }
            else if (ioTop >= 40) { e.Cause = CDisk; e.Proc = ioName; e.ProcMBs = (int)Math.Round(ioTop); }
            else if (lim == Limit.Cpu) e.Cause = CCpu;
            else if (lim == Limit.Gpu) e.Cause = CGpu;
            else e.Cause = CUnknown;
        }

        // ── Gravacao junto da partida (Sessoes\<partida>.eventos.txt) ──
        static string EvPath(string csvFile) { return Path.Combine(SessionStore.Folder(), Path.GetFileNameWithoutExtension(csvFile) + ".eventos.txt"); }

        public static void End(string csvFile)
        {
            List<StallEvent> ev = events; events = null; last = null;
            LastSummary = "";
            if (ev == null) return;
            StringBuilder b = new StringBuilder("# detetive 1\r\n");
            foreach (StallEvent e in ev) b.Append(e.Serialize()).Append("\r\n");
            File.WriteAllText(EvPath(csvFile), b.ToString(), Encoding.UTF8);
            LastSummary = Summary(ev);
        }

        // null = partida gravada antes do detetive existir
        public static List<StallEvent> Load(SessionInfo s)
        {
            try
            {
                string p = EvPath(s.File);
                if (s.File.Length == 0 || !File.Exists(p)) return null;
                List<StallEvent> l = new List<StallEvent>();
                foreach (string line in File.ReadAllLines(p, Encoding.UTF8))
                {
                    if (line.Length == 0 || line[0] == '#') continue;
                    try { StallEvent e = StallEvent.Parse(line, s.Start); if (e != null) l.Add(e); } catch { }
                }
                return l;
            }
            catch { return null; }
        }

        // ── Textos ──
        public static string Friendly(string proc)
        {
            switch ((proc ?? "").ToLowerInvariant())
            {
                case "tiworker": case "trustedinstaller": case "mousocoreworker": case "usoclient": case "wuauclt": case "waasmedicagent": case "sihclient": return "Windows Update";
                case "msmpeng": case "mpdefendercoreservice": case "nissrv": case "mpcmdrun": return Lang.T("antivírus do Windows (Defender)");
                case "searchindexer": case "searchprotocolhost": case "searchfilterhost": return Lang.T("indexação de arquivos do Windows");
                case "compattelrunner": case "diagtrack": return Lang.T("telemetria do Windows");
                case "onedrive": return "OneDrive";
                case "chrome": return "Google Chrome";
                case "msedge": case "msedgewebview2": return "Microsoft Edge";
                case "firefox": return "Firefox";
                case "opera": case "opera_gx": return "Opera";
                case "discord": return "Discord";
                case "steam": case "steamwebhelper": return "Steam";
                case "epicgameslauncher": case "epicwebhelper": return "Epic Games";
                case "system": return Lang.T("Windows (drivers)");
                case "svchost": return Lang.T("serviço do Windows (svchost)");
                case "memory compression": return Lang.T("compressão de memória do Windows");
                case "": return "";
                default: return proc + ".exe";
            }
        }

        static string Group(StallEvent e)
        {
            if ((e.Cause == CProc || e.Cause == CDisk) && e.Proc.Length > 0) return Friendly(e.Proc);
            switch (e.Cause)
            {
                case CHeat: return Lang.T("calor");
                case CVram: return Lang.T("memória de vídeo cheia");
                case CRam: return Lang.T("memória RAM cheia");
                case CCpu: return Lang.T("cena pesada para a CPU");
                case CGpu: return Lang.T("cena pesada para a GPU");
                case CNet: return Lang.T("conexão");
                default: return Lang.T("causa não identificada");
            }
        }

        public static string KindText(StallEvent e)
        {
            if (e.Kind == 2) return string.Format(Lang.T("ping subiu para {0} ms"), e.Ping);
            if (e.Kind == 1) return string.Format(Lang.T("travada de {0} ms"), e.WorstMs);
            return string.Format(Lang.T("FPS caiu de {0} para {1}"), e.FpsBefore, e.FpsLow);
        }

        public static string CauseText(StallEvent e)
        {
            switch (e.Cause)
            {
                case CHeat: return string.Format(Lang.T("calor: o PC chegou a {0} °C e reduziu o clock"), e.Temp);
                case CVram: return Lang.T("memória de vídeo cheia: o jogo precisou buscar texturas na RAM");
                case CRam: return Lang.T("memória RAM cheia: o Windows passou a usar o disco como memória");
                case CProc: return string.Format(Lang.T("{0} usou {1}% da CPU nesse momento"), Friendly(e.Proc), e.ProcCpu) + (e.ProcMBs >= 5 ? string.Format(Lang.T(" e {0} MB/s do disco"), e.ProcMBs) : "");
                case CDisk: return string.Format(Lang.T("{0} usou o disco a {1} MB/s nesse momento"), Friendly(e.Proc), e.ProcMBs);
                case CCpu: return Lang.T("cena pesada para o processador (o próprio jogo)");
                case CGpu: return Lang.T("cena pesada para a placa de vídeo (o próprio jogo)");
                case CNet: return Lang.T("a conexão oscilou (Wi-Fi, roteador, provedor ou servidor do jogo)");
                default: return Lang.T("causa não identificada: o jogo pode estar carregando mapa ou texturas");
            }
        }

        public static string FixHint(StallEvent e)
        {
            string g = (e.Cause == CProc || e.Cause == CDisk) ? Friendly(e.Proc) : "";
            if (g == "Windows Update") return Lang.T("Pause as atualizações do Windows antes de jogar. O botão Resolver abre o Windows Update.");
            if (g == Lang.T("antivírus do Windows (Defender)")) return Lang.T("O antivírus fez uma verificação durante o jogo. Coloque a pasta do jogo nas exclusões ou agende a verificação para outro horário. O botão Resolver abre as configurações do antivírus.");
            if (g == Lang.T("indexação de arquivos do Windows")) return Lang.T("A pesquisa do Windows estava indexando arquivos. O Modo leve pode desligar esse serviço (botão Resolver).");
            if (g == "OneDrive") return Lang.T("O OneDrive estava sincronizando. Pause a sincronização enquanto joga (ícone da nuvem na bandeja > Pausar).");
            switch (e.Cause)
            {
                case CProc: case CDisk: return Lang.T("Feche esse programa antes de jogar, ou coloque ele na lista que o Modo Gamer fecha sozinho. O botão Resolver abre Programas pesados.");
                case CHeat: return Lang.T("Limpe a poeira e melhore a ventilação do gabinete. O botão Resolver abre a Checagem de saúde.");
                case CVram: return Lang.T("Baixe a qualidade das texturas no jogo.");
                case CRam: return Lang.T("Feche programas abertos antes de jogar. O botão Resolver abre Programas pesados.");
                case CCpu: return Lang.T("Reduza distância de visão, quantidade de NPCs e sombras.");
                case CGpu: return Lang.T("Reduza resolução, sombras e efeitos, ou use DLSS/FSR se o jogo tiver.");
                case CNet: return Lang.T("Se for Wi-Fi, use cabo ou chegue mais perto do roteador. O botão Resolver abre o Diagnóstico de rede.");
                default: return Lang.T("Se acontece sempre no mesmo ponto do jogo, é o próprio jogo carregando. Jogo instalado num SSD ajuda.");
            }
        }

        public static Action FixAction(StallEvent e)
        {
            string g = (e.Cause == CProc || e.Cause == CDisk) ? Friendly(e.Proc) : "";
            if (g == "Windows Update") return delegate { try { Process.Start("ms-settings:windowsupdate"); } catch { } };
            if (g == Lang.T("antivírus do Windows (Defender)")) return delegate { try { Process.Start("windowsdefender://threatsettings"); } catch { } };
            if (g == Lang.T("indexação de arquivos do Windows")) return delegate { new LightForm().Show(); };
            if (g == "OneDrive") return null;
            switch (e.Cause)
            {
                case CProc: case CDisk: case CRam: return delegate { new HogForm().Show(); };
                case CHeat: return delegate { new HealthForm().Show(); };
                case CNet: { Sampler m = Mon; if (m == null) return null; return delegate { new NetDoctorForm(m).Show(); }; }
                default: return null;
            }
        }

        // "5 engasgos: 3 por OneDrive, 2 por calor"
        public static string Summary(List<StallEvent> ev)
        {
            if (ev == null || ev.Count == 0) return "";
            Dictionary<string, int> n = new Dictionary<string, int>();
            foreach (StallEvent e in ev) { string g = Group(e); int c; n.TryGetValue(g, out c); n[g] = c + 1; }
            List<KeyValuePair<string, int>> l = new List<KeyValuePair<string, int>>(n);
            l.Sort(delegate(KeyValuePair<string, int> a, KeyValuePair<string, int> b) { return b.Value.CompareTo(a.Value); });
            StringBuilder s = new StringBuilder();
            s.Append(ev.Count == 1 ? Lang.T("1 engasgo") : string.Format(Lang.T("{0} engasgos"), ev.Count)).Append(": ");
            for (int i = 0; i < l.Count && i < 3; i++) { if (i > 0) s.Append(", "); s.Append(l[i].Value).Append(Lang.T(" por ")).Append(l[i].Key); }
            return s.ToString();
        }

        public static void OpenLatest(IWin32Window owner)
        {
            foreach (SessionInfo s in SessionStore.Load())
            {
                List<StallEvent> ev = Load(s);
                if (ev != null) { new DetectiveForm(s, ev).Show(); return; }
            }
            MessageBox.Show(owner, Lang.T("Ainda não há partidas analisadas pelo Detetive de engasgos. Jogue por mais de 1 minuto com o programa aberto e a análise aparece aqui sozinha."), Lang.T("Detetive de engasgos"), MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    // Linha do tempo dos engasgos de uma partida, com a causa e o botao para resolver
    public class DetectiveForm : Form
    {
        public DetectiveForm(SessionInfo s, List<StallEvent> ev)
        {
            Text = Lang.T("Detetive de engasgos");
            StartPosition = FormStartPosition.CenterScreen; ShowInTaskbar = true;
            Font = new Font(Lang.T("Segoe UI"), 9);
            ClientSize = new Size(700, 500);
            MinimizeBox = false; MaximizeBox = false; FormBorderStyle = FormBorderStyle.FixedDialog;

            Label top = new Label(); top.SetBounds(12, 10, 676, 20); top.Font = Fonts.SansSemi(10f);
            top.Text = string.Format(Lang.T("{0} – {1}, {2} min"), s.Name, s.Start.ToString("dd/MM/yyyy HH:mm"), s.Seconds / 60);
            Controls.Add(top);
            Label sum = new Label(); sum.SetBounds(12, 34, 676, 40); sum.ForeColor = Theme.Dim; Controls.Add(sum);

            ListView lv = new ListView(); lv.View = View.Details; lv.FullRowSelect = true; lv.MultiSelect = false; lv.HideSelection = false;
            lv.Columns.Add(Lang.T("Momento"), 64); lv.Columns.Add(Lang.T("Hora"), 64); lv.Columns.Add(Lang.T("O que aconteceu"), 170); lv.Columns.Add(Lang.T("Causa provável"), 370);
            lv.SetBounds(12, 78, 676, 300); Controls.Add(lv);

            TextBox hint = new TextBox(); hint.Multiline = true; hint.ReadOnly = true; hint.SetBounds(12, 386, 676, 60); Controls.Add(hint);
            GamerButton fix = new GamerButton(); fix.Text = Lang.T("Resolver..."); fix.Primary = true; fix.SetBounds(12, 456, 130, 32); fix.Enabled = false; Controls.Add(fix);
            GamerButton close = new GamerButton(); close.Text = Lang.T("Fechar"); close.SetBounds(588, 456, 100, 32); close.Click += delegate { Close(); }; Controls.Add(close);

            if (ev.Count == 0)
            {
                sum.Text = Lang.T("Nenhum engasgo nesta partida: o FPS não caiu de repente, nenhum quadro travou feio e o ping ficou estável.");
                hint.Text = "";
            }
            else
            {
                sum.Text = Detective.Summary(ev) + ". " + Lang.T("Selecione um momento para ver o que fazer.");
                foreach (StallEvent e in ev)
                {
                    ListViewItem li = new ListViewItem((e.Sec / 60) + ":" + (e.Sec % 60).ToString("00"));
                    li.SubItems.Add(e.When.ToString("HH:mm:ss"));
                    li.SubItems.Add(Detective.KindText(e) + (e.Secs > 1 ? string.Format(Lang.T(" ({0} s)"), e.Secs) : ""));
                    li.SubItems.Add(Detective.CauseText(e));
                    li.Tag = e; lv.Items.Add(li);
                }
            }
            Action act = null;
            lv.SelectedIndexChanged += delegate
            {
                if (lv.SelectedItems.Count != 1) return;
                StallEvent e = (StallEvent)lv.SelectedItems[0].Tag;
                hint.Text = Detective.FixHint(e);
                act = Detective.FixAction(e); fix.Enabled = act != null; fix.Invalidate();
            };
            fix.Click += delegate { if (act != null) try { act(); } catch (Exception ex) { Log.Write("Detetive: " + ex.Message); } };
            Theme.Apply(this);
            if (lv.Items.Count > 0) lv.Items[0].Selected = true;
        }
    }
}
