using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PCMonitor
{
    // ══════════════════════════════════════════════════════════════════════════
    //  Diagnostico de gargalo + gravacao das partidas
    // ══════════════════════════════════════════════════════════════════════════
    public enum Limit { None = 0, Cpu = 1, Gpu = 2, Ram = 3, Vram = 4, Temp = 5, Cap = 6 }

    public class SessionInfo
    {
        public DateTime Start;
        public string Name = "", File = "";
        public int Seconds, AvgFps, P1Fps, MaxCpuTemp, MaxGpuTemp, AvgPing, AvgCpu, AvgGpu, AvgRam;
        public double[] Pct = new double[7];   // % do tempo em cada Limit (0 = equilibrado)
        public bool GameMode;
        public string Driver = "";          // versao do driver da placa de video durante a partida
        public int Stutters, WorstMs;   // travadas (quadros muito lentos) na partida e a pior em ms

        public Limit Main
        {
            get
            {
                int best = 0; double v = 0;
                for (int i = 1; i < 7; i++) if (Pct[i] > v) { v = Pct[i]; best = i; }
                return v >= 15 ? (Limit)best : Limit.None;
            }
        }
    }

    // Perfil de um jogo: o que muda enquanto ele estiver em foco
    public class GameProfile
    {
        public string Name = "";
        public int BarMask = -1;        // itens da barra compacta neste jogo (-1 = usa a barra normal)
        public bool GmAuto = true;      // liga o Modo Gamer sozinho neste jogo (so vale se o Modo Gamer automatico estiver ligado)
        public bool Alerts = true;      // alertas durante o jogo
        public int Perf = -1;           // perfil de desempenho enquanto o jogo roda: -1 nao mudar, 0 Economia, 1 Equilibrado, 2 Maximo

        public string Serialize() { return Name + "|" + BarMask + "|" + (GmAuto ? 1 : 0) + "|" + (Alerts ? 1 : 0) + "|" + Perf; }
        public static GameProfile Parse(string v)
        {
            string[] f = v.Split('|');
            if (f.Length < 4 || f[0].Trim().Length == 0) return null;
            GameProfile p = new GameProfile();
            p.Name = f[0].Trim().ToLowerInvariant();
            int b; if (int.TryParse(f[1], out b)) p.BarMask = b < 0 ? -1 : (b & 2047);
            p.GmAuto = f[2] == "1"; p.Alerts = f[3] == "1";
            int pf; if (f.Length >= 5 && int.TryParse(f[4], out pf) && pf >= -1 && pf <= 2) p.Perf = pf;
            return p;
        }
    }

    public static class LimitText
    {
        public static string Short(Limit l)
        {
            switch (l) { case Limit.Cpu: return "CPU"; case Limit.Gpu: return "GPU"; case Limit.Ram: return "RAM"; case Limit.Vram: return "VRAM"; case Limit.Temp: return "TEMP"; case Limit.Cap: return "CAP"; default: return "OK"; }
        }
        public static string Long(Limit l)
        {
            switch (l)
            {
                case Limit.Cpu: return Lang.T("o processador (CPU)");
                case Limit.Gpu: return Lang.T("a placa de v\u00EDdeo (GPU)");
                case Limit.Ram: return Lang.T("a mem\u00F3ria RAM");
                case Limit.Vram: return Lang.T("a mem\u00F3ria de v\u00EDdeo (VRAM)");
                case Limit.Cap: return Lang.T("um limite de FPS (V-Sync ou limitador do jogo)");
                case Limit.Temp: return Lang.T("a temperatura");
                default: return Lang.T("nada em especial (equilibrado)");
            }
        }
        public static string Tip(Limit l) { return Tip(l, false); }
        public static string Tip(Limit l, bool oneCore)
        {
            if (l == Limit.Cpu && oneCore) return Lang.T("Um único núcleo da CPU está no limite (o jogo usa mal os outros) e a GPU está sobrando. Reduza distância de visão, NPCs e sombras; mais núcleos não ajudam, o que ajuda é uma CPU com mais desempenho por núcleo.");
            switch (l)
            {
                case Limit.Cap: return Lang.T("O FPS está preso num valor fixo (V-Sync ou limitador de FPS) e a CPU e a GPU estão sobrando. Para mais FPS, desligue o V-Sync ou aumente o limitador do jogo; se está bom assim, ótimo: o PC trabalha menos e esquenta menos.");
                case Limit.Cpu: return Lang.T("A CPU est\u00E1 no limite e a GPU est\u00E1 sobrando. Reduza dist\u00E2ncia de vis\u00E3o, quantidade de NPCs e sombras; feche programas em segundo plano e ligue o Modo Gamer.");
                case Limit.Gpu: return Lang.T("A placa de v\u00EDdeo est\u00E1 no limite (normal em jogos pesados). Para ganhar FPS: reduza resolu\u00E7\u00E3o, sombras, anti-aliasing e efeitos, ou use DLSS/FSR se o jogo tiver.");
                case Limit.Ram: return Lang.T("A mem\u00F3ria RAM est\u00E1 quase cheia. Feche navegador e outros programas e use Limpar mem\u00F3ria. Se acontecer sempre, mais RAM resolve.");
                case Limit.Vram: return Lang.T("A mem\u00F3ria de v\u00EDdeo est\u00E1 cheia. Baixe a qualidade das texturas ou a resolu\u00E7\u00E3o.");
                case Limit.Temp: return Lang.T("Temperatura no limite: o PC est\u00E1 reduzindo o desempenho para n\u00E3o esquentar. Limpe a poeira e melhore a ventila\u00E7\u00E3o.");
                default: return Lang.T("Sem gargalo claro: o desempenho est\u00E1 equilibrado.");
            }
        }
    }

    public static class GameAnalyzer
    {
        class Sample { public int Fps, Cpu, Gpu, Ram, CT, GT, Ping, St; public Limit L; }

        public static event Action<int, string> Alert;      // (tipo, texto) alerta durante o jogo
        public static volatile GameProfile Profile;         // perfil do jogo em foco (null = sem perfil)
        static int stN, worstMs;
        static int cTemp, cMem, cPing, cFps, cLoss;
        static readonly Queue<int> fpsHist = new Queue<int>(), stHist = new Queue<int>();
        static readonly DateTime[] lastAlert = new DateTime[6];
        static int cBat;
        static string profName = "";

        static void Raise(int kind, string text)
        {
            if (!AppSettings.AlertsOn) return;
            if (kind < 5 ? (AppSettings.AlertMask & (1 << kind)) == 0 : !AppSettings.BatteryAlert) return;
            GameProfile p = Profile; if (p != null && !p.Alerts) return;
            if ((DateTime.Now - lastAlert[kind]).TotalSeconds < 90) return;
            lastAlert[kind] = DateTime.Now;
            Action<int, string> h = Alert; if (h != null) { try { h(kind, text); } catch { } }
        }

        // Regras de alerta: cada uma so dispara depois de durar alguns segundos, e no maximo 1 vez a cada 90 s
        static void CheckAlerts(Sampler m)
        {
            if (gameSecs < 20) return;
            int hot = Math.Max(m.CpuTemp, m.GpuTemp);
            cBat = HwChecks.OnBattery ? cBat + 1 : 0;
            if (cBat == 10) Raise(5, Lang.T("Notebook na bateria: o desempenho cai fora do carregador. Ligue o carregador."));
            cTemp = (m.CpuTemp >= 95 || m.GpuTemp >= 88 || m.GpuThermalLimit) ? cTemp + 1 : 0;
            if (cTemp == 5)
            {
                if (m.GpuThermalLimit) Raise(0, Lang.T("A placa de vídeo está reduzindo o clock por calor, e o FPS cai sem aviso. Limpe a poeira, melhore a ventilação ou use uma curva de ventoinha mais forte."));
                else if (m.CpuTemp >= 95) Raise(0, string.Format(Lang.T("O processador está a {0} °C, perto do limite, e deve reduzir o clock. Confira o cooler, a pasta térmica e a ventilação do gabinete."), m.CpuTemp));
                else Raise(0, string.Format(Lang.T("Temperatura alta ({0} °C). Verifique a ventilação do PC."), hot));
            }
            bool vr = m.GpuMemTotalMB >= 1024 && m.GpuMemUsedMB >= 0 && m.GpuMemUsedMB * 100.0 / m.GpuMemTotalMB >= 95;
            cMem = (vr || m.RamPercent >= 93) ? cMem + 1 : 0;
            if (cMem == 10) Raise(1, vr ? Lang.T("Memória de vídeo cheia. Baixe a qualidade das texturas.") : Lang.T("Memória RAM quase cheia. Feche outros programas."));
            cPing = m.PingMs >= 150 ? cPing + 1 : 0;
            if (cPing == 8) Raise(2, string.Format(Lang.T("Ping alto: {0} ms. A conexão pode estar instável."), m.PingMs));
            cLoss = (m.PingMs >= 0 && (m.PingLoss >= 10 || m.PingJitter >= 60)) ? cLoss + 1 : 0;
            if (cLoss == 6) Raise(2, m.PingLoss >= 10 ? string.Format(Lang.T("Perda de pacotes de {0}%. No Wi-Fi, chegue mais perto do roteador ou use cabo; abra Wi-Fi e internet para testar."), m.PingLoss) : string.Format(Lang.T("A conexão está oscilando (jitter de {0} ms). Isso causa rubber-banding; cabo de rede costuma resolver."), m.PingJitter));
            fpsHist.Enqueue(m.Fps); if (fpsHist.Count > 40) fpsHist.Dequeue();
            if (fpsHist.Count >= 30)
            {
                int[] a = fpsHist.ToArray(); double old = 0, rec = 0;
                for (int i = 0; i < a.Length - 3; i++) old += a[i]; old /= (a.Length - 3);
                for (int i = a.Length - 3; i < a.Length; i++) rec += a[i]; rec /= 3;
                cFps = (old >= 40 && rec < old * 0.5) ? cFps + 1 : 0;
                if (cFps == 3) Raise(3, string.Format(Lang.T("Queda forte de FPS: de {0} para {1}."), (int)old, (int)rec));
            }
            stHist.Enqueue(m.StutterSec); if (stHist.Count > 10) stHist.Dequeue();
            int sum = 0; foreach (int v in stHist) sum += v;
            if (sum >= 6) Raise(4, string.Format(Lang.T("Travadas frequentes ({0} nos últimos 10 s)."), sum));
        }

        // Perfil do jogo em foco: troca a barra compacta enquanto ele estiver ativo
        static void ApplyProfile(string game)
        {
            if (game == profName) return;
            profName = game;
            GameProfile p = AppSettings.FindProfile(game);
            Profile = p;
            AppSettings.ProfBar = (p != null && p.BarMask >= 0) ? p.BarMask : -1;
        }

        public static volatile bool Active;                 // ha um jogo em foco desenhando quadros
        public static volatile Limit Current = Limit.None;  // o que mais limita agora (suavizado)
        public static volatile bool CpuOneCore;             // o limite de CPU e de um nucleo so (o resto da CPU esta folgado)
        public static event Action<SessionInfo> SessionEnded;

        static readonly Limit[] recent = new Limit[8];
        static int ri;
        static List<Sample> samples;
        static DateTime start;
        static string name = "", exePath = "";
        static int gameSecs, idleSecs, gmSecs;

        // Regras simples sobre o que ja medimos
        public static Limit Classify(Sampler m)
        {
            double cpuMax = m.CpuTotal;
            foreach (double c in m.CpuCores) if (c > cpuMax) cpuMax = c;
            int gpu = m.GpuUsage;
            if (m.GpuThermalLimit || m.CpuTemp >= 95 || m.GpuTemp >= 90) return Limit.Temp;
            if (m.GpuMemTotalMB >= 1024 && m.GpuMemUsedMB >= 0 && m.GpuMemUsedMB * 100.0 / m.GpuMemTotalMB >= 95) return Limit.Vram;   // graficos integrados (memoria dedicada pequena) nao entram
            if (m.RamPercent >= 93) return Limit.Ram;
            CpuOneCore = false;
            if (gpu >= 95 || (gpu >= 90 && cpuMax < 85)) return Limit.Gpu;
            if ((gpu < 0 || gpu < 90) && cpuMax >= 92) { CpuOneCore = m.CpuTotal < 55; return Limit.Cpu; }                       // um nucleo no maximo e o resto da CPU folgado = jogo preso numa thread
            if ((gpu < 0 || gpu < 80) && cpuMax >= 85 && m.CpuTotal < 55) { CpuOneCore = true; return Limit.Cpu; }
            // quadros muito regulares (variacao < 7%) com CPU e GPU sobrando: o FPS esta preso em V-Sync ou num limitador
            if (m.Fps >= 20 && m.FrameAvgMs > 0 && m.FrameSdMs / m.FrameAvgMs < 0.07 && (gpu < 0 || gpu < 85) && cpuMax < 85) return Limit.Cap;
            return Limit.None;
        }

        static Limit Mode(Limit[] a)
        {
            int[] n = new int[7];
            foreach (Limit l in a) n[(int)l]++;
            int best = 0;
            for (int i = 1; i < 7; i++) if (n[i] > n[best]) best = i;
            return (Limit)best;
        }

        // Chamado 1 vez por segundo pelo Sampler
        public static void Tick(Sampler m)
        {
            bool game = m.GamePid != 0 && m.Fps > 0;
            Active = game;
            if (game)
            {
                Limit l = Classify(m);
                recent[ri++ % recent.Length] = l;
                Current = Mode(recent);
                idleSecs = 0; gameSecs++;
                ApplyProfile(m.GameName);
                try { CheckAlerts(m); } catch { }
                if (samples == null && gameSecs >= 10)
                {
                    samples = new List<Sample>(); gmSecs = 0; stN = 0; worstMs = 0;
                    try { Detective.Begin(); } catch { }
                    start = DateTime.Now.AddSeconds(-gameSecs);
                    try { using (Process p = Process.GetProcessById(m.GamePid)) name = p.ProcessName; } catch { name = "jogo"; }
                    exePath = ""; try { using (Process p = Process.GetProcessById(m.GamePid)) exePath = p.MainModule.FileName; } catch { }
                    try { AutoPilot.Measure = m.FrameRange; AutoPilot.Begin(m.GamePid, m.GameName ?? ""); } catch (Exception ex) { Log.Write("Piloto: " + ex.Message); }
                    try { Shield.Begin(m, m.GamePid, m.GameName ?? ""); } catch (Exception ex) { Log.Write("Escudo: " + ex.Message); }
                }
                if (samples != null)
                {
                    Sample s = new Sample();
                    s.Fps = m.Fps; s.Cpu = (int)Math.Round(m.CpuTotal); s.Gpu = Math.Max(0, m.GpuUsage); s.Ram = (int)Math.Round(m.RamPercent);
                    s.CT = Math.Max(0, m.CpuTemp); s.GT = Math.Max(0, m.GpuTemp); s.Ping = Math.Max(0, m.PingMs); s.L = l; s.St = m.StutterSec;
                    stN += m.StutterSec; if (m.StutterWorstMs > worstMs) worstMs = m.StutterWorstMs;
                    samples.Add(s);
                    if (GameMode.On) gmSecs++;
                    try { Detective.Tick(m, samples.Count - 1, l, m.GameName ?? ""); } catch (Exception ex) { Log.Write("Detetive: " + ex.Message); }
                    try { AutoPilot.Tick(); } catch (Exception ex) { Log.Write("Piloto: " + ex.Message); }
                    try { Shield.Tick(); } catch { }
                }
            }
            else
            {
                Current = Limit.None;
                if (profName.Length > 0) { profName = ""; Profile = null; AppSettings.ProfBar = -1; }
                cTemp = cMem = cPing = cFps = 0; fpsHist.Clear(); stHist.Clear();
                if (samples != null) { if (++idleSecs >= 45) End(); }
                else gameSecs = 0;
            }
            try { HealthTrend.Tick(m, game); } catch { }
            try { Boost.Tick(m, game); } catch { }
        }

        public static void Flush() { try { if (samples != null) End(); } catch { } try { HealthTrend.Save(); } catch { } }

        static void End()
        {
            List<Sample> s = samples; samples = null; gameSecs = 0; idleSecs = 0;
            try { AutoPilot.End(); } catch (Exception ex) { Log.Write("Piloto: " + ex.Message); }
            try { Shield.End(); } catch (Exception ex) { Log.Write("Escudo: " + ex.Message); }
            if (s == null || s.Count < 60) { Detective.Discard(); return; }   // partidas com menos de 1 minuto nao entram no historico
            SessionInfo info = new SessionInfo();
            info.Start = start; info.Name = name; info.Seconds = s.Count; info.GameMode = gmSecs * 2 > s.Count;
            info.Stutters = stN; info.WorstMs = worstMs; try { info.Driver = HwChecks.DriverShort(); } catch { }
            long sf = 0, sc = 0, sg = 0, sr = 0, sp = 0; int np = 0; int[] cnt = new int[7];
            List<int> fps = new List<int>();
            foreach (Sample x in s)
            {
                sf += x.Fps; sc += x.Cpu; sg += x.Gpu; sr += x.Ram; if (x.Ping > 0) { sp += x.Ping; np++; }
                if (x.CT > info.MaxCpuTemp) info.MaxCpuTemp = x.CT;
                if (x.GT > info.MaxGpuTemp) info.MaxGpuTemp = x.GT;
                cnt[(int)x.L]++; fps.Add(x.Fps);
            }
            int n = s.Count;
            info.AvgFps = (int)(sf / n); info.AvgCpu = (int)(sc / n); info.AvgGpu = (int)(sg / n); info.AvgRam = (int)(sr / n);
            info.AvgPing = np > 0 ? (int)(sp / np) : 0;
            fps.Sort(); info.P1Fps = fps[Math.Max(0, (int)(n * 0.01))];
            for (int i = 0; i < 7; i++) info.Pct[i] = cnt[i] * 100.0 / n;
            try { SessionStore.Save(info, s.ConvertAll<string>(delegate(Sample x) { return string.Join(",", new string[] { x.Fps.ToString(), x.Cpu.ToString(), x.Gpu.ToString(), x.Ram.ToString(), x.CT.ToString(), x.GT.ToString(), x.Ping.ToString(), ((int)x.L).ToString(), x.St.ToString() }); })); }
            catch (Exception ex) { Log.Write("Relatorio: " + ex.Message); }
            info.File = info.Start.ToString("yyyyMMdd_HHmmss") + ".csv";
            try { Detective.End(info.File); } catch (Exception ex) { Log.Write("Detetive: " + ex.Message); }
            try { GfxTuner.OnMatch(name, exePath, info); } catch (Exception ex) { Log.Write("Gráficos: " + ex.Message); }
            Action<SessionInfo> h = SessionEnded; if (h != null) h(info);
        }
    }

    public static class SessionStore
    {
        static string Dir()
        {
            string d = AppData.Combine("Sessoes");
            Directory.CreateDirectory(d);
            return d;
        }
        public static string Folder() { return Dir(); }
        static string Num(double v) { return v.ToString("0.#", CultureInfo.InvariantCulture); }

        public static void Save(SessionInfo i, List<string> rows)
        {
            string file = i.Start.ToString("yyyyMMdd_HHmmss") + ".csv";
            File.WriteAllText(Path.Combine(Dir(), file), "fps,cpu,gpu,ram,cpuTemp,gpuTemp,ping,limite,travadas\r\n" + string.Join("\r\n", rows.ToArray()) + "\r\n", Encoding.UTF8);
            string[] f = new string[] { i.Start.ToString("yyyy-MM-dd HH:mm:ss"), i.Name.Replace(';', ' '), i.Seconds.ToString(), i.AvgFps.ToString(), i.P1Fps.ToString(),
                i.MaxCpuTemp.ToString(), i.MaxGpuTemp.ToString(), i.AvgPing.ToString(), i.AvgCpu.ToString(), i.AvgGpu.ToString(), i.AvgRam.ToString(), i.GameMode ? "1" : "0",
                Num(i.Pct[0]), Num(i.Pct[1]), Num(i.Pct[2]), Num(i.Pct[3]), Num(i.Pct[4]), Num(i.Pct[5]), file, i.Stutters.ToString(), i.WorstMs.ToString(), Num(i.Pct[6]), (i.Driver ?? "").Replace(';', ' ') };
            File.AppendAllText(Path.Combine(Dir(), "resumo.csv"), string.Join(";", f) + "\r\n", Encoding.UTF8);
        }

        public static List<SessionInfo> Load()
        {
            List<SessionInfo> l = new List<SessionInfo>();
            string p = Path.Combine(Dir(), "resumo.csv");
            if (!File.Exists(p)) return l;
            foreach (string line in File.ReadAllLines(p, Encoding.UTF8))
            {
                try
                {
                    string[] f = line.Split(';');
                    if (f.Length < 19) continue;
                    SessionInfo i = new SessionInfo();
                    i.Start = DateTime.ParseExact(f[0], "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                    i.Name = f[1]; i.Seconds = int.Parse(f[2]); i.AvgFps = int.Parse(f[3]); i.P1Fps = int.Parse(f[4]);
                    i.MaxCpuTemp = int.Parse(f[5]); i.MaxGpuTemp = int.Parse(f[6]); i.AvgPing = int.Parse(f[7]);
                    i.AvgCpu = int.Parse(f[8]); i.AvgGpu = int.Parse(f[9]); i.AvgRam = int.Parse(f[10]); i.GameMode = f[11] == "1";
                    for (int k = 0; k < 6; k++) i.Pct[k] = double.Parse(f[12 + k], CultureInfo.InvariantCulture);
                    i.File = f[18];
                    if (f.Length >= 21) { int.TryParse(f[19], out i.Stutters); int.TryParse(f[20], out i.WorstMs); }
                    if (f.Length >= 22) double.TryParse(f[21], NumberStyles.Float, CultureInfo.InvariantCulture, out i.Pct[6]);
                    if (f.Length >= 23) i.Driver = f[22];
                    l.Add(i);
                }
                catch { }
            }
            l.Sort(delegate(SessionInfo a, SessionInfo b) { return b.Start.CompareTo(a.Start); });
            return l;
        }

        public static List<int[]> Samples(string file)
        {
            List<int[]> r = new List<int[]>();
            try
            {
                string p = Path.Combine(Dir(), file);
                if (!File.Exists(p)) return r;
                string[] lines = File.ReadAllLines(p, Encoding.UTF8);
                for (int k = 1; k < lines.Length; k++)
                {
                    string[] f = lines[k].Split(',');
                    if (f.Length < 8) continue;
                    int[] v = new int[9];
                    for (int j = 0; j < 8; j++) v[j] = int.Parse(f[j]);
                    if (f.Length > 8) int.TryParse(f[8], out v[8]);
                    r.Add(v);
                }
            }
            catch { }
            return r;
        }
    }

    // Grafico de FPS da partida, com uma faixa colorida embaixo mostrando o gargalo de cada momento
    public class FpsChart : Control
    {
        List<int[]> data = new List<int[]>();
        public FpsChart() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); }
        public void SetData(List<int[]> d) { data = d ?? new List<int[]>(); marked = -1; Stalls = null; Invalidate(); }
        public List<StallEvent> Stalls;   // engasgos achados pelo detetive (faixa vermelha no grafico)
        int marked = -1;
        public event Action<int[], int> PointClicked;   // amostra (1 por segundo) e o segundo da partida
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (data.Count < 2) return;
            int idx = (int)((long)(e.X - 1) * data.Count / Math.Max(1, Width - 3)); idx = Math.Max(0, Math.Min(data.Count - 1, idx));
            marked = idx; Invalidate();
            Action<int[], int> h = PointClicked; if (h != null) h(data[idx], idx);
        }

        static Color LimitColor(int l)
        {
            switch (l) { case 1: return Color.FromArgb(222, 150, 60); case 2: return Color.FromArgb(120, 160, 205); case 3: return Color.FromArgb(160, 140, 205); case 4: return Color.FromArgb(200, 125, 170); case 5: return Color.FromArgb(220, 85, 85); case 6: return Color.FromArgb(125, 132, 142); default: return Color.FromArgb(58, 63, 69); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Input);
            int w = Width - 1, h = Height - 1;
            using (Pen p = new Pen(Theme.Line2)) g.DrawRectangle(p, 0, 0, w, h);
            if (data.Count < 2)
            {
                using (Font f = new Font(Lang.T("Segoe UI"), 9))
                    TextRenderer.DrawText(g, Lang.T("Selecione uma partida na lista para ver o gr\u00E1fico"), f, new Rectangle(0, 0, Width, Height), Theme.Dim, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return;
            }
            int n = data.Count, top = 18, bottom = h - 14;
            int max = 10;
            foreach (int[] s in data) if (s[0] > max) max = s[0];
            max = (int)(max * 1.1) + 1;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (Pen grid = new Pen(Theme.Line)) for (int k = 1; k < 4; k++) { int y = top + (bottom - top) * k / 4; g.DrawLine(grid, 1, y, w - 1, y); }
            PointF prev = PointF.Empty; bool have = false;
            using (Pen line = new Pen(Theme.Accent, 1.6f))
                for (int x = 1; x < w - 1; x++)
                {
                    int i0 = (int)((long)(x - 1) * n / (w - 2)), i1 = Math.Max(i0 + 1, (int)((long)x * n / (w - 2)));
                    if (i1 > n) i1 = n;
                    double sum = 0; int c = 0; int lim = 0; bool st = false;
                    for (int i = i0; i < i1; i++) { sum += data[i][0]; c++; if (data[i][7] != 0) lim = data[i][7]; if (data[i].Length > 8 && data[i][8] > 0) st = true; }
                    if (c == 0) continue;
                    if (st) using (Pen sp = new Pen(Color.FromArgb(255, 230, 80))) g.DrawLine(sp, x, 14, x, top);
                    float y = bottom - (float)((sum / c) / max * (bottom - top));
                    if (have) g.DrawLine(line, prev, new PointF(x, y));
                    prev = new PointF(x, y); have = true;
                    using (Pen lp = new Pen(LimitColor(lim))) g.DrawLine(lp, x, h - 8, x, h - 2);
                }
            if (Stalls != null)
                using (Brush eb = new SolidBrush(Color.FromArgb(70, 230, 70, 70)))
                    foreach (StallEvent ev in Stalls)
                    {
                        int ex0 = 1 + (int)((long)ev.Sec * (w - 2) / n), ex1 = 1 + (int)((long)(ev.Sec + ev.Secs) * (w - 2) / n);
                        g.FillRectangle(eb, ex0, top, Math.Max(2, ex1 - ex0), bottom - top);
                    }
            if (marked >= 0 && marked < n)
            {
                int mx = 1 + (int)((long)marked * (w - 2) / n);
                using (Pen mp = new Pen(Color.White, 1f)) g.DrawLine(mp, mx, top, mx, h - 2);
            }
            using (Font f = new Font(Lang.T("Segoe UI"), 7.5f))
            {
                TextRenderer.DrawText(g, max + " FPS", f, new Point(4, 2), Theme.Dim, TextFormatFlags.NoPadding);
                TextRenderer.DrawText(g, Lang.T("faixa de baixo: cinza ok, laranja CPU, ciano GPU, roxo RAM, rosa VRAM, vermelho temp. | amarelo = travada, faixa vermelha = engasgo"), f, new Point(90, 2), Theme.Dim, TextFormatFlags.NoPadding);
            }
        }
    }

    public class ReportForm : Form
    {
        ListView lv; TextBox detail; FpsChart chart; Label pointInfo; List<SessionInfo> all = new List<SessionInfo>();

        public ReportForm()
        {
            Text = Lang.T("Relat\u00F3rios das partidas");
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = true;
            Font = new Font(Lang.T("Segoe UI"), 9);
            ClientSize = new Size(720, 640);
            MinimizeBox = false; MaximizeBox = false;
            FormBorderStyle = FormBorderStyle.FixedDialog;

            Label top = new Label();
            top.Text = Lang.T("Cada partida (1 min ou mais) \u00E9 gravada sozinha. Selecione uma para ver o diagn\u00F3stico, ou selecione DUAS (ex.: sem e com o Modo Gamer) e clique em Comparar.");
            top.SetBounds(10, 8, 700, 36); Controls.Add(top);

            lv = new ListView();
            lv.View = View.Details; lv.FullRowSelect = true; lv.MultiSelect = true; lv.HideSelection = false;
            lv.Columns.Add(Lang.T("Data"), 105); lv.Columns.Add("Jogo", 130); lv.Columns.Add(Lang.T("Dura\u00E7\u00E3o"), 65); lv.Columns.Add("FPS m\u00E9dio", 75); lv.Columns.Add("FPS m\u00EDn.", 65); lv.Columns.Add(Lang.T("Limitou"), 90); lv.Columns.Add(Lang.T("Travadas"), 70); lv.Columns.Add("Gamer", 60);
            lv.SetBounds(10, 48, 700, 170);
            lv.SelectedIndexChanged += delegate { ShowSelected(); };
            Controls.Add(lv);

            detail = new TextBox(); detail.Multiline = true; detail.ReadOnly = true; detail.ScrollBars = ScrollBars.Vertical;
            detail.SetBounds(10, 226, 700, 170); Controls.Add(detail);

            chart = new FpsChart(); chart.SetBounds(10, 404, 700, 156); Controls.Add(chart);
            pointInfo = new Label(); pointInfo.SetBounds(10, 564, 700, 28); pointInfo.ForeColor = Theme.Dim; pointInfo.Text = Lang.T("Clique no gr\u00E1fico para ver o que acontecia naquele segundo."); Controls.Add(pointInfo);
            chart.PointClicked += delegate(int[] p, int sec)
            {
                Limit lm = (Limit)Math.Max(0, Math.Min(6, p[7]));
                pointInfo.ForeColor = Theme.Text;
                pointInfo.Text = string.Format(Lang.T("{0}: FPS {1} \u00B7 CPU {2}% \u00B7 GPU {3}% \u00B7 RAM {4}% \u00B7 temp. CPU {5} \u00B0C, GPU {6} \u00B0C \u00B7 ping {7} ms \u00B7 limite: {8}{9}"), (sec / 60) + ":" + (sec % 60).ToString("00"), p[0], p[1], p[2], p[3], p[4], p[5], p[6], LimitText.Short(lm), p.Length > 8 && p[8] > 0 ? string.Format(Lang.T(" \u00B7 {0} travada(s)"), p[8]) : "");
                if (chart.Stalls != null)
                    foreach (StallEvent ev in chart.Stalls)
                        if (sec >= ev.Sec - 2 && sec <= ev.Sec + ev.Secs + 1) { pointInfo.Text += "\n" + Lang.T("Engasgo: ") + Detective.KindText(ev) + " \u2013 " + Detective.CauseText(ev); break; }
            };

            Button cmp = new GamerButton(); cmp.Text = Lang.T("Comparar as 2 selecionadas"); cmp.SetBounds(10, 596, 190, 32);
            cmp.Click += delegate { Compare(); };
            Button open = new GamerButton(); open.Text = Lang.T("Abrir pasta"); open.SetBounds(206, 596, 90, 32);
            open.Click += delegate { try { Process.Start("explorer.exe", SessionStore.Folder()); } catch { } };
            Button adv = new GamerButton(); adv.Text = Lang.T("Recomendações"); adv.SetBounds(302, 596, 120, 32);
            adv.Click += delegate { detail.Text = Advisor.Analyze(all); chart.SetData(null); };
            Button exp = new GamerButton(); exp.Text = Lang.T("Exportar ▾"); exp.SetBounds(428, 596, 100, 32);
            ContextMenuStrip em = new ContextMenuStrip(); Theme.StyleMenu(em);
            em.Items.Add(Lang.T("Salvar como imagem (PNG)..."), null, delegate { SessionInfo s = One(); if (s != null) { try { ReportExport.Export(this, s); } catch (Exception ex) { MessageBox.Show(this, Lang.T("Não foi possível salvar: ") + ex.Message); } } });
            em.Items.Add(Lang.T("Copiar resumo (para colar no Discord ou no suporte)"), null, delegate { SessionInfo s = One(); if (s != null) { try { Clipboard.SetText(ReportExport.Text(s)); MessageBox.Show(this, Lang.T("Resumo copiado. Cole onde quiser (Ctrl+V)."), "Exportar"); } catch { } } });
            exp.Click += delegate { em.Show(exp, new Point(0, exp.Height)); };
            Controls.Add(exp);
            Button eng = new GamerButton(); eng.Text = Lang.T("Engasgos..."); eng.SetBounds(534, 596, 90, 32);
            eng.Click += delegate { SessionInfo s = One(); if (s == null) return; List<StallEvent> ev = Detective.Load(s); if (ev == null) MessageBox.Show(this, Lang.T("Esta partida foi gravada antes do Detetive de engasgos existir. As próximas partidas já vêm com a análise."), Lang.T("Detetive de engasgos"), MessageBoxButtons.OK, MessageBoxIcon.Information); else new DetectiveForm(s, ev).Show(); };
            Controls.Add(eng);
            Button close = new GamerButton(); close.Text = Lang.T("Fechar"); close.SetBounds(630, 596, 80, 32);
            close.Click += delegate { Close(); };
            Controls.Add(cmp); Controls.Add(open); Controls.Add(adv); Controls.Add(close);

            Theme.Apply(this);
            Reload();
        }

        SessionInfo One()
        {
            if (lv.SelectedItems.Count != 1) { MessageBox.Show(this, "Selecione uma partida na lista.", "Exportar", MessageBoxButtons.OK, MessageBoxIcon.Information); return null; }
            return (SessionInfo)lv.SelectedItems[0].Tag;
        }

        void Reload()
        {
            all = SessionStore.Load();
            lv.Items.Clear();
            foreach (SessionInfo s in all)
            {
                ListViewItem li = new ListViewItem(s.Start.ToString("dd/MM HH:mm"));
                li.SubItems.Add(s.Name); li.SubItems.Add((s.Seconds / 60) + " min"); li.SubItems.Add(s.AvgFps.ToString()); li.SubItems.Add(s.P1Fps.ToString());
                li.SubItems.Add(LimitText.Short(s.Main)); li.SubItems.Add(s.Stutters.ToString()); li.SubItems.Add(s.GameMode ? Lang.T("sim") : Lang.T("n\u00E3o"));
                li.Tag = s; lv.Items.Add(li);
            }
            detail.Text = all.Count == 0 ? Lang.T("Ainda n\u00E3o h\u00E1 partidas gravadas. Jogue por mais de 1 minuto com o programa aberto e a partida aparece aqui sozinha.") : Lang.T("Selecione uma partida.");
        }

        void ShowSelected()
        {
            if (lv.SelectedItems.Count != 1) return;
            SessionInfo s = (SessionInfo)lv.SelectedItems[0].Tag;
            StringBuilder b = new StringBuilder();
            b.AppendLine(string.Format(Lang.T("{0} \u2013 {1}, {2} min {3} s   (Modo Gamer: {4})"), s.Name, s.Start.ToString("dd/MM/yyyy HH:mm"), s.Seconds / 60, s.Seconds % 60, s.GameMode ? Lang.T("ligado") : Lang.T("desligado")));
            b.AppendLine("FPS m\u00E9dio " + s.AvgFps + Lang.T("   \u00B7   FPS m\u00EDnimo t\u00EDpico (1% dos segundos) ") + s.P1Fps);
            b.AppendLine("CPU m\u00E9dia " + s.AvgCpu + Lang.T("%   \u00B7   GPU m\u00E9dia ") + s.AvgGpu + Lang.T("%   \u00B7   RAM m\u00E9dia ") + s.AvgRam + "%");
            b.AppendLine(Lang.T("Temperatura m\u00E1x.: CPU ") + s.MaxCpuTemp + Lang.T(" \u00B0C, GPU ") + s.MaxGpuTemp + " \u00B0C" + (s.AvgPing > 0 ? Lang.T("   \u00B7   Ping m\u00E9dio ") + s.AvgPing + " ms" : ""));
            b.AppendLine(Lang.T("Tempo por limite: CPU ") + (int)s.Pct[1] + Lang.T("%, GPU ") + (int)s.Pct[2] + Lang.T("%, RAM ") + (int)s.Pct[3] + Lang.T("%, VRAM ") + (int)s.Pct[4] + Lang.T("%, temperatura ") + (int)s.Pct[5] + Lang.T("%, equilibrado ") + (int)s.Pct[0] + "%");
            double perMin = s.Seconds > 0 ? s.Stutters * 60.0 / s.Seconds : 0;
            b.AppendLine(Lang.T("Travadas (quadros muito lentos): ") + s.Stutters + (s.Stutters > 0 ? " (" + perMin.ToString("0.0") + Lang.T(" por minuto, a pior de ") + s.WorstMs + " ms)" : "") + "  \u2013  " + (perMin < 1 ? "fluido" : (perMin < 3 ? Lang.T("algumas travadas") : Lang.T("muitas travadas"))));
            b.AppendLine();
            b.AppendLine(Lang.T("Diagn\u00F3stico: o que mais limitou foi ") + LimitText.Long(s.Main) + ".");
            b.Append(LimitText.Tip(s.Main));
            List<StallEvent> ev = Detective.Load(s);
            if (ev != null)
            {
                b.AppendLine(); b.AppendLine();
                b.Append(Lang.T("Detetive de engasgos: ") + (ev.Count == 0 ? Lang.T("nenhum engasgo nesta partida.") : Detective.Summary(ev) + Lang.T(". Clique em Engasgos... para ver a linha do tempo e o que fazer.")));
            }
            detail.Text = b.ToString();
            chart.SetData(SessionStore.Samples(s.File));
            chart.Stalls = ev;
        }

        static string Delta(double a, double b, string unit, bool higherIsBetter)
        {
            double d = b - a; string pct = a > 0 ? " (" + (d >= 0 ? "+" : "") + (d * 100 / a).ToString("0", CultureInfo.InvariantCulture) + "%)" : "";
            string mark = Math.Abs(d) < Math.Max(1.5, a * 0.02) ? "=" : ((d > 0) == higherIsBetter ? Lang.T("melhor") : Lang.T("pior"));
            return a.ToString("0") + " \u2192 " + b.ToString("0") + unit + pct + "  [" + mark + "]";
        }

        void Compare()
        {
            if (lv.SelectedItems.Count != 2) { MessageBox.Show(this, Lang.T("Selecione exatamente 2 partidas (segure Ctrl e clique)."), Lang.T("Comparar"), MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            SessionInfo x = (SessionInfo)lv.SelectedItems[0].Tag, y = (SessionInfo)lv.SelectedItems[1].Tag;
            SessionInfo a = x.Start <= y.Start ? x : y, b = x.Start <= y.Start ? y : x;   // a = antes, b = depois
            StringBuilder s = new StringBuilder();
            s.AppendLine(string.Format(Lang.T("ANTES:  {0}, {1}, {2} min, Modo Gamer {3}"), a.Name, a.Start.ToString("dd/MM HH:mm"), a.Seconds / 60, a.GameMode ? Lang.T("ligado") : Lang.T("desligado")));
            s.AppendLine(string.Format(Lang.T("DEPOIS: {0}, {1}, {2} min, Modo Gamer {3}"), b.Name, b.Start.ToString("dd/MM HH:mm"), b.Seconds / 60, b.GameMode ? Lang.T("ligado") : Lang.T("desligado")));
            if (!string.Equals(a.Name, b.Name, StringComparison.OrdinalIgnoreCase)) s.AppendLine(Lang.T("Aten\u00E7\u00E3o: s\u00E3o jogos diferentes, a compara\u00E7\u00E3o n\u00E3o \u00E9 justa."));
            s.AppendLine();
            s.AppendLine(Lang.T("FPS m\u00E9dio:      ") + Delta(a.AvgFps, b.AvgFps, "", true));
            s.AppendLine(Lang.T("FPS m\u00EDnimo:     ") + Delta(a.P1Fps, b.P1Fps, "", true));
            s.AppendLine(Lang.T("Temp. CPU m\u00E1x.: ") + Delta(a.MaxCpuTemp, b.MaxCpuTemp, " \u00B0C", false));
            s.AppendLine(Lang.T("Temp. GPU m\u00E1x.: ") + Delta(a.MaxGpuTemp, b.MaxGpuTemp, " \u00B0C", false));
            if (a.AvgPing > 0 && b.AvgPing > 0) s.AppendLine(Lang.T("Ping m\u00E9dio:     ") + Delta(a.AvgPing, b.AvgPing, " ms", false));
            s.AppendLine(Lang.T("Travadas por minuto: ") + Delta(a.Seconds > 0 ? a.Stutters * 60.0 / a.Seconds : 0, b.Seconds > 0 ? b.Stutters * 60.0 / b.Seconds : 0, "", false));
            s.AppendLine(Lang.T("Tempo limitado pela CPU: ") + (int)a.Pct[1] + "% \u2192 " + (int)b.Pct[1] + "%");
            double d = a.AvgFps > 0 ? (b.AvgFps - a.AvgFps) * 100.0 / a.AvgFps : 0;
            s.Append(Lang.T("Resumo: ") + (Math.Abs(d) < 3 ? Lang.T("FPS praticamente igual (diferen\u00E7a menor que 3%, pode ser s\u00F3 varia\u00E7\u00E3o da cena).") : (d > 0 ? Lang.T("FPS m\u00E9dio subiu ") + d.ToString("0") + "%." : Lang.T("FPS m\u00E9dio caiu ") + (-d).ToString("0") + "%.")));
            detail.Text = s.ToString();
        }
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  Segundo plano: baixa a prioridade (nao fecha) dos programas que mais usam CPU
    // ══════════════════════════════════════════════════════════════════════════
    public static class BackgroundTools
    {
        class Low { public int Pid; public long StartTicks; public ProcessPriorityClass Old; }
        static readonly List<Low> lowered = new List<Low>();
        // nunca mexe em streaming, chat de voz e utilitarios de overlay/driver
        static readonly string[] Keep = { "obs64", "obs32", "obs", "streamlabs", Lang.T("streamlabs obs"), "discord", "teamspeak", "ts3client_win64", "mumble", "voicemeeter", "voicemeeterpro",
            Lang.T("nvidia share"), "nvcontainer", "rtss", "msiafterburner", "steamwebhelper_game" };

        public static string Lower(int foregroundPid)
        {
            int me = Process.GetCurrentProcess().Id;
            Process[] all = Process.GetProcesses();
            Dictionary<int, double> t0 = new Dictionary<int, double>();
            foreach (Process p in all) { try { t0[p.Id] = p.TotalProcessorTime.TotalSeconds; } catch { } }
            Thread.Sleep(1000);
            List<KeyValuePair<double, Process>> hot = new List<KeyValuePair<double, Process>>();
            foreach (Process p in all)
            {
                try
                {
                    double before;
                    if (p.Id == me || p.Id == foregroundPid || !t0.TryGetValue(p.Id, out before)) { p.Dispose(); continue; }
                    double u = p.TotalProcessorTime.TotalSeconds - before;   // segundos de CPU em ~1 s = fracao de um nucleo
                    string n = p.ProcessName.ToLowerInvariant();
                    if (u < 0.03 || ProgramTools.IsProtected(n) || Array.IndexOf(Keep, n) >= 0 || AppSettings.GameList.Contains(n)) { p.Dispose(); continue; }
                    hot.Add(new KeyValuePair<double, Process>(u, p));
                }
                catch { try { p.Dispose(); } catch { } }
            }
            hot.Sort(delegate(KeyValuePair<double, Process> a, KeyValuePair<double, Process> b) { return b.Key.CompareTo(a.Key); });
            List<string> done = new List<string>();
            for (int i = 0; i < hot.Count; i++)
            {
                Process p = hot[i].Value;
                try
                {
                    if (done.Count < 8 && p.PriorityClass == ProcessPriorityClass.Normal)
                    {
                        Low l = new Low(); l.Pid = p.Id; l.StartTicks = p.StartTime.Ticks; l.Old = p.PriorityClass;
                        p.PriorityClass = ProcessPriorityClass.BelowNormal;
                        lowered.Add(l);
                        string n = p.ProcessName; if (!done.Contains(n)) done.Add(n);
                    }
                }
                catch { }
                finally { p.Dispose(); }
            }
            if (done.Count == 0) return Lang.T("Segundo plano: nenhum programa pesado encontrado");
            Log.Write("Segundo plano: prioridade reduzida em " + string.Join(", ", done.ToArray()));
            return Lang.T("Segundo plano: prioridade reduzida em ") + done.Count + Lang.T(" programa(s) (") + string.Join(", ", done.ToArray()) + ")";
        }

        public static void Restore()
        {
            foreach (Low l in lowered)
            {
                try
                {
                    using (Process p = Process.GetProcessById(l.Pid))
                        if (p.StartTime.Ticks == l.StartTicks) p.PriorityClass = l.Old;   // so se for o mesmo processo
                }
                catch { }
            }
            lowered.Clear();
        }
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  Programas que iniciam com o Windows (liga/desliga pelo mesmo mecanismo do Gerenciador de Tarefas)
    // ══════════════════════════════════════════════════════════════════════════
    public class StartItem
    {
        public string Name = "", Command = "", Source = "";
        public RegistryHive Hive; public string ApprovedKey = "", ApprovedName = "";
        public bool Enabled, Protected;
    }

    public static class StartupTools
    {
        const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";
        static readonly string[] Keep = { "securityhealth", "defender", "realtek", "rtkaud", "nvidia", "igfx", "intel", "amd", "radeon", "ctfmon", "onedrive" };

        static RegistryKey Open(RegistryHive h, string sub, bool write)
        {
            using (RegistryKey b = RegistryKey.OpenBaseKey(h, RegistryView.Registry64))
                return write ? b.CreateSubKey(sub) : b.OpenSubKey(sub, false);
        }

        static bool IsEnabled(RegistryHive h, string key, string name)
        {
            try
            {
                using (RegistryKey k = Open(h, Approved + key, false))
                {
                    if (k == null) return true;
                    byte[] v = k.GetValue(name) as byte[];
                    if (v == null || v.Length == 0) return true;
                    return (v[0] & 1) == 0;   // 2/6 = ativo, 3 = desativado
                }
            }
            catch { return true; }
        }

        public static bool SetEnabled(StartItem it, bool on)
        {
            try
            {
                using (RegistryKey k = Open(it.Hive, Approved + it.ApprovedKey, true))
                {
                    byte[] v = new byte[12]; v[0] = (byte)(on ? 2 : 3);
                    if (!on) BitConverter.GetBytes(DateTime.Now.ToFileTime()).CopyTo(v, 4);
                    k.SetValue(it.ApprovedName, v, RegistryValueKind.Binary);
                }
                it.Enabled = on;
                return true;
            }
            catch (Exception ex) { Log.Write("Inicializacao: " + ex.Message); return false; }
        }

        static void AddRun(List<StartItem> l, RegistryHive h, string sub, string approvedKey, string label)
        {
            try
            {
                using (RegistryKey k = Open(h, sub, false))
                {
                    if (k == null) return;
                    foreach (string n in k.GetValueNames())
                    {
                        StartItem s = new StartItem(); s.Name = n; s.Command = Convert.ToString(k.GetValue(n)); s.Source = label;
                        s.Hive = h; s.ApprovedKey = approvedKey; s.ApprovedName = n; s.Enabled = IsEnabled(h, approvedKey, n);
                        string low = (n + " " + s.Command).ToLowerInvariant();
                        foreach (string kp in Keep) if (low.Contains(kp)) s.Protected = true;
                        l.Add(s);
                    }
                }
            }
            catch { }
        }

        static void AddFolder(List<StartItem> l, string dir, RegistryHive h, string label)
        {
            try
            {
                if (!Directory.Exists(dir)) return;
                foreach (string f in Directory.GetFiles(dir))
                {
                    string fn = Path.GetFileName(f);
                    if (fn.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                    StartItem s = new StartItem(); s.Name = Path.GetFileNameWithoutExtension(f); s.Command = f; s.Source = label;
                    s.Hive = h; s.ApprovedKey = "StartupFolder"; s.ApprovedName = fn; s.Enabled = IsEnabled(h, "StartupFolder", fn);
                    l.Add(s);
                }
            }
            catch { }
        }

        public static List<StartItem> List()
        {
            List<StartItem> l = new List<StartItem>();
            AddRun(l, RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Run", "Run", "Usu\u00E1rio");
            AddRun(l, RegistryHive.LocalMachine, @"Software\Microsoft\Windows\CurrentVersion\Run", "Run", "Todos os usu\u00E1rios");
            AddRun(l, RegistryHive.LocalMachine, @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", "Run32", "Todos (32 bits)");
            AddFolder(l, Environment.GetFolderPath(Environment.SpecialFolder.Startup), RegistryHive.CurrentUser, Lang.T("Pasta Inicializar"));
            AddFolder(l, Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), RegistryHive.LocalMachine, Lang.T("Pasta Inicializar (todos)"));
            return l;
        }
    }

    public class StartupForm : Form
    {
        ListView lv; List<StartItem> items = new List<StartItem>();

        public StartupForm()
        {
            Text = Lang.T("Programas que iniciam com o Windows");
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = true;
            Font = new Font(Lang.T("Segoe UI"), 9);
            ClientSize = new Size(700, 500);
            MinimizeBox = false; MaximizeBox = false;
            FormBorderStyle = FormBorderStyle.FixedDialog;

            Label top = new Label();
            top.Text = Lang.T("Marcados = iniciam com o Windows. Desmarque o que voc\u00EA n\u00E3o precisa logo ao ligar o PC (menos programas = boot mais r\u00E1pido e mais mem\u00F3ria livre). Nada \u00E9 apagado: voc\u00EA pode marcar de novo a qualquer momento. Itens de sistema e drivers ficam em cinza.");
            top.SetBounds(10, 8, 680, 52); Controls.Add(top);

            lv = new ListView();
            lv.View = View.Details; lv.CheckBoxes = true; lv.FullRowSelect = true;
            lv.Columns.Add(Lang.T("Programa"), 180); lv.Columns.Add(Lang.T("Fabricante"), 150); lv.Columns.Add(Lang.T("Origem"), 110); lv.Columns.Add("Comando", 220);
            lv.SetBounds(10, 64, 680, 380);
            lv.ItemCheck += delegate(object s, ItemCheckEventArgs e) { StartItem it = lv.Items[e.Index].Tag as StartItem; if (it != null && it.Protected) e.NewValue = e.CurrentValue; };
            Controls.Add(lv);

            Button save = new GamerButton(); save.Text = Lang.T("Aplicar"); save.SetBounds(10, 454, 110, 32);
            save.Click += delegate { Apply(); };
            Button close = new GamerButton(); close.Text = Lang.T("Fechar"); close.SetBounds(590, 454, 100, 32);
            close.Click += delegate { Close(); };
            Controls.Add(save); Controls.Add(close);
            Theme.Apply(this);
            Reload();
        }

        // fabricante do programa (campo "Empresa" do exe), para a pessoa reconhecer o que esta desativando
        static string Maker(string cmd)
        {
            try
            {
                string c = Environment.ExpandEnvironmentVariables((cmd ?? "").Trim()), exe;
                if (c.StartsWith("\"")) { int e = c.IndexOf('"', 1); exe = e > 1 ? c.Substring(1, e - 1) : c.Substring(1); }
                else { int e = c.ToLowerInvariant().IndexOf(".exe"); exe = e > 0 ? c.Substring(0, e + 4) : c; }
                if (!File.Exists(exe)) return "";
                return System.Diagnostics.FileVersionInfo.GetVersionInfo(exe).CompanyName ?? "";
            }
            catch { return ""; }
        }

        void Reload()
        {
            items = StartupTools.List();
            lv.Items.Clear();
            foreach (StartItem s in items)
            {
                ListViewItem li = new ListViewItem(s.Name);
                li.SubItems.Add(Maker(s.Command)); li.SubItems.Add(s.Source); li.SubItems.Add(s.Command);
                li.Tag = s; li.Checked = s.Enabled;
                if (s.Protected) li.ForeColor = Color.Gray;
                lv.Items.Add(li);
            }
        }

        void Apply()
        {
            int changed = 0, failed = 0;
            foreach (ListViewItem li in lv.Items)
            {
                StartItem s = li.Tag as StartItem;
                if (s == null || s.Protected || li.Checked == s.Enabled) continue;
                if (StartupTools.SetEnabled(s, li.Checked)) changed++; else failed++;
            }
            MessageBox.Show(this, changed + Lang.T(" item(ns) alterado(s).") + (failed > 0 ? "\n" + failed + Lang.T(" n\u00E3o puderam ser alterados.") : "") + Lang.T("\nO efeito vale a partir do pr\u00F3ximo in\u00EDcio do Windows."), Lang.T("Inicializa\u00E7\u00E3o"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            Reload();
        }
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  Checagem de saude do PC para jogos
    // ══════════════════════════════════════════════════════════════════════════
    public static class TempCleaner
    {
        static string[] Dirs()
        {
            return new string[] { Path.GetTempPath(), Path.Combine(Environment.GetEnvironmentVariable("SystemRoot") ?? @"C:\Windows", "Temp") };
        }

        // arquivos temporarios com mais de 1 dia
        public static long Scan()
        {
            long total = 0; DateTime limit = DateTime.Now.AddDays(-1);
            foreach (string d in Dirs()) total += Walk(d, limit, false);
            return total;
        }
        public static long Clean()
        {
            long total = 0; DateTime limit = DateTime.Now.AddDays(-1);
            foreach (string d in Dirs()) total += Walk(d, limit, true);
            return total;
        }

        static long Walk(string dir, DateTime limit, bool delete)
        {
            long sum = 0;
            try
            {
                foreach (string f in Directory.GetFiles(dir))
                {
                    try
                    {
                        FileInfo fi = new FileInfo(f);
                        if (fi.LastWriteTime > limit) continue;
                        long len = fi.Length;
                        if (delete) { fi.Delete(); }
                        sum += len;
                    }
                    catch { }
                }
                foreach (string s in Directory.GetDirectories(dir))
                {
                    sum += Walk(s, limit, delete);
                    if (delete) { try { if (Directory.GetFileSystemEntries(s).Length == 0) Directory.Delete(s); } catch { } }
                }
            }
            catch { }
            return sum;
        }
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  Aviso discreto na tela durante o jogo (nao rouba o foco, nao capta cliques)
    // ══════════════════════════════════════════════════════════════════════════
    public class AlertToast : Form
    {
        readonly string text; readonly System.Windows.Forms.Timer life = new System.Windows.Forms.Timer();
        static AlertToast current;

        public static void Show(string msg)
        {
            try { if (current != null && !current.IsDisposed) current.Close(); } catch { }
            AlertToast t = new AlertToast(msg); current = t; t.Show();
        }

        AlertToast(string msg)
        {
            text = msg;
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.Manual;
            BackColor = Color.FromArgb(20, 22, 30);
            Font = new Font(Lang.T("Segoe UI"), 9.5f, FontStyle.Bold);
            Size sz = TextRenderer.MeasureText(msg, Font);
            Size = new Size(Math.Min(560, sz.Width + 44), 38);
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(wa.Left + (wa.Width - Width) / 2, wa.Top + 46);
            Opacity = 0.93;
            life.Interval = 6000; life.Tick += delegate { life.Stop(); Close(); };
            Shown += delegate { life.Start(); };
        }

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get { CreateParams cp = base.CreateParams; cp.ExStyle |= 0x08000000 | 0x80 | 0x20; return cp; }   // NOACTIVATE | TOOLWINDOW | TRANSPARENT (clique passa direto)
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            using (Pen p = new Pen(Theme.Warn, 2)) g.DrawRectangle(p, 1, 1, Width - 3, Height - 3);
            using (SolidBrush b = new SolidBrush(Theme.Warn)) g.FillRectangle(b, 1, 1, 6, Height - 2);
            TextRenderer.DrawText(g, text, Font, new Rectangle(14, 0, Width - 18, Height), Color.White, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        }
        protected override void Dispose(bool d) { if (d) life.Dispose(); base.Dispose(d); }
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  Saude do PC ao longo do tempo: temperatura em repouso e espaco em disco, uma linha por dia
    // ══════════════════════════════════════════════════════════════════════════
    public static class HealthTrend
    {
        class Day { public DateTime D; public double Cpu, Gpu; public int NCpu, NGpu; public double FreeGB, TotalGB; }

        static double sumC, sumG; static int nC, nG; static int ticks;
        public static string TestDir;   // so para testes
        static string File_() { if (TestDir != null) return Path.Combine(TestDir, "saude.csv"); return AppData.Combine("saude.csv"); }
        static string MarkFile() { return Path.Combine(Path.GetDirectoryName(File_()), "saude_aviso.txt"); }

        // 1x por segundo: so conta quando o PC esta em repouso (sem jogo e CPU baixa)
        public static void Tick(Sampler m, bool game)
        {
            if (!game && m.CpuTotal < 15)
            {
                if (m.CpuTemp > 0 && m.CpuTemp < 120) { sumC += m.CpuTemp; nC++; }
                if (m.GpuUsage >= 0 && m.GpuUsage < 10 && m.GpuTemp > 0 && m.GpuTemp < 120) { sumG += m.GpuTemp; nG++; }
            }
            if (++ticks % 900 == 0) Save();
        }

        static List<Day> Load()
        {
            List<Day> l = new List<Day>();
            try
            {
                if (!File.Exists(File_())) return l;
                foreach (string line in File.ReadAllLines(File_()))
                {
                    string[] f = line.Split(';');
                    if (f.Length < 7) continue;
                    try
                    {
                        Day d = new Day(); d.D = DateTime.ParseExact(f[0], "yyyy-MM-dd", CultureInfo.InvariantCulture);
                        d.Cpu = double.Parse(f[1], CultureInfo.InvariantCulture); d.NCpu = int.Parse(f[2]); d.Gpu = double.Parse(f[3], CultureInfo.InvariantCulture); d.NGpu = int.Parse(f[4]);
                        d.FreeGB = double.Parse(f[5], CultureInfo.InvariantCulture); d.TotalGB = double.Parse(f[6], CultureInfo.InvariantCulture);
                        l.Add(d);
                    }
                    catch { }
                }
            }
            catch { }
            return l;
        }

        public static void Save()
        {
            if (nC < 120 && nG < 120) return;   // menos de 2 min em repouso: nada confiavel
            List<Day> l = Load();
            DateTime today = DateTime.Today;
            Day d = l.Find(delegate(Day x) { return x.D == today; });
            if (d == null) { d = new Day(); d.D = today; l.Add(d); }
            if (nC >= 60) { d.Cpu = (d.Cpu * d.NCpu + sumC) / (d.NCpu + nC); d.NCpu += nC; }
            if (nG >= 60) { d.Gpu = (d.Gpu * d.NGpu + sumG) / (d.NGpu + nG); d.NGpu += nG; }
            sumC = sumG = 0; nC = nG = 0;
            try { DriveInfo di = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)); d.FreeGB = di.TotalFreeSpace / 1073741824.0; d.TotalGB = di.TotalSize / 1073741824.0; } catch { }
            l.Sort(delegate(Day a, Day b) { return a.D.CompareTo(b.D); });
            while (l.Count > 400) l.RemoveAt(0);
            StringBuilder sb = new StringBuilder();
            foreach (Day x in l)
                sb.AppendLine(string.Join(";", new string[] { x.D.ToString("yyyy-MM-dd"), x.Cpu.ToString("0.0", CultureInfo.InvariantCulture), x.NCpu.ToString(), x.Gpu.ToString("0.0", CultureInfo.InvariantCulture), x.NGpu.ToString(), x.FreeGB.ToString("0.0", CultureInfo.InvariantCulture), x.TotalGB.ToString("0.0", CultureInfo.InvariantCulture) }));
            System.IO.File.WriteAllText(File_(), sb.ToString(), Encoding.UTF8);
        }

        static double Avg(List<Day> l, int from, int count, bool cpu)
        {
            double s = 0; int n = 0;
            for (int i = from; i < from + count && i < l.Count; i++) { double v = cpu ? l[i].Cpu : l[i].Gpu; int c = cpu ? l[i].NCpu : l[i].NGpu; if (c > 0 && v > 0) { s += v; n++; } }
            return n > 0 ? s / n : 0;
        }

        // Lista de avisos (vazia = tudo normal) e um resumo para a tela de saude
        public static List<string> Analyze(out string summary)
        {
            List<string> w = new List<string>(); summary = "";
            List<Day> all = Load();
            List<Day> cpuDays = all.FindAll(delegate(Day x) { return x.NCpu > 0 && x.Cpu > 0; });
            List<Day> gpuDays = all.FindAll(delegate(Day x) { return x.NGpu > 0 && x.Gpu > 0; });
            StringBuilder sb = new StringBuilder();
            if (all.Count == 0) { summary = Lang.T("Ainda coletando: o programa registra a temperatura em repouso e o espaço em disco 1 vez por dia. Em cerca de 2 semanas aparecem tendências aqui."); return w; }
            int span = (int)(all[all.Count - 1].D - all[0].D).TotalDays;
            if (cpuDays.Count > 0) sb.Append(Lang.T("Temperatura em repouso (média recente): CPU ") + Avg(cpuDays, Math.Max(0, cpuDays.Count - 5), 5, true).ToString("0") + " °C");
            if (gpuDays.Count > 0) sb.Append((sb.Length > 0 ? ", " : Lang.T("Temperatura em repouso (média recente): ")) + "GPU " + Avg(gpuDays, Math.Max(0, gpuDays.Count - 5), 5, false).ToString("0") + " °C");
            if (sb.Length > 0) sb.Append(".  ");
            if (span < 14 || all.Count < 6) { sb.Append(Lang.T("Histórico de ") + all.Count + Lang.T(" dia(s) com dados; tendências aparecem com 2 semanas ou mais.")); }
            else
            {
                sb.Append(Lang.T("Histórico de ") + span + Lang.T(" dias.  "));
                if (cpuDays.Count >= 8)
                {
                    double b = Avg(cpuDays, 0, 4, true), r = Avg(cpuDays, cpuDays.Count - 4, 4, true);
                    if (r - b >= 6) w.Add(string.Format(Lang.T("A temperatura da CPU em repouso subiu de {0} para {1} °C em {2} dias. Pode ser poeira ou pasta térmica ressecada: limpe o PC e confira os coolers."), b.ToString("0"), r.ToString("0"), span));
                }
                if (gpuDays.Count >= 8)
                {
                    double b = Avg(gpuDays, 0, 4, false), r = Avg(gpuDays, gpuDays.Count - 4, 4, false);
                    if (r - b >= 6) w.Add(string.Format(Lang.T("A temperatura da GPU em repouso subiu de {0} para {1} °C em {2} dias. Limpe a poeira da placa de vídeo e confira os ventiladores."), b.ToString("0"), r.ToString("0"), span));
                }
                Day last = all[all.Count - 1];
                Day old = all.Find(delegate(Day x) { return (last.D - x.D).TotalDays <= 30 && x.TotalGB > 0; });
                if (old != null && last.TotalGB > 0)
                {
                    double lost = old.FreeGB - last.FreeGB, pct = last.FreeGB * 100 / last.TotalGB, days = Math.Max(1, (last.D - old.D).TotalDays);
                    if (lost >= 15 && pct < 25) w.Add(Lang.T("O disco do sistema perdeu ") + lost.ToString("0") + Lang.T(" GB livres em ") + days.ToString("0") + Lang.T(" dias e restam ") + last.FreeGB.ToString("0") + " GB (" + pct.ToString("0") + Lang.T("%). Libere espaço antes que falte."));
                }
                if (w.Count == 0) sb.Append(Lang.T("Nenhuma piora detectada."));
            }
            Day cur = all[all.Count - 1];
            if (cur.TotalGB > 0 && cur.FreeGB * 100 / cur.TotalGB < 10 && w.Count == 0) w.Add(Lang.T("O disco do sistema está com menos de 10% livre (") + cur.FreeGB.ToString("0") + Lang.T(" GB). Libere espaço."));
            summary = sb.ToString();
            return w;
        }

        // Para o aviso na bandeja: no maximo 1 vez a cada 7 dias
        public static string NoticeDue()
        {
            try
            {
                string s; List<string> w = Analyze(out s);
                if (w.Count == 0) return null;
                if (System.IO.File.Exists(MarkFile()))
                {
                    DateTime d; if (DateTime.TryParseExact(System.IO.File.ReadAllText(MarkFile()).Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) && (DateTime.Today - d).TotalDays < 7) return null;
                }
                System.IO.File.WriteAllText(MarkFile(), DateTime.Today.ToString("yyyy-MM-dd"));
                return w[0];
            }
            catch { return null; }
        }
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  Recomendacoes a partir do historico das partidas
    // ══════════════════════════════════════════════════════════════════════════
    public static class Advisor
    {
        public static string Analyze(List<SessionInfo> all)
        {
            StringBuilder b = new StringBuilder();
            Dictionary<string, List<SessionInfo>> by = new Dictionary<string, List<SessionInfo>>();
            foreach (SessionInfo s in all) { List<SessionInfo> l; if (!by.TryGetValue(s.Name, out l)) { l = new List<SessionInfo>(); by[s.Name] = l; } if (l.Count < 10) l.Add(s); }   // 'all' vem do mais novo ao mais antigo
            int games = 0;
            foreach (KeyValuePair<string, List<SessionInfo>> kv in by)
            {
                List<SessionInfo> l = kv.Value;
                if (l.Count < 2) continue;
                games++;
                List<string> tips = new List<string>();
                int[] cnt = new int[7];
                double perMin = 0, ping = 0, ram = 0, ct = 0, gt = 0; int np = 0;
                foreach (SessionInfo s in l)
                {
                    cnt[(int)s.Main]++;
                    perMin += s.Seconds > 0 ? s.Stutters * 60.0 / s.Seconds : 0;
                    if (s.AvgPing > 0) { ping += s.AvgPing; np++; }
                    ram += s.AvgRam; ct += s.MaxCpuTemp; gt += s.MaxGpuTemp;
                }
                int n = l.Count; perMin /= n; ram /= n; ct /= n; gt /= n; if (np > 0) ping /= np;
                for (int k = 1; k < 7; k++)
                    if (cnt[k] * 100 >= n * 60)
                        tips.Add(string.Format(Lang.T("Em {0} das {1} últimas partidas, o que mais limitou foi {2}. {3}"), cnt[k], n, LimitText.Long((Limit)k), LimitText.Tip((Limit)k)));
                if (perMin >= 3) tips.Add(Lang.T("Travadas frequentes (") + perMin.ToString("0.0") + Lang.T(" por minuto em média). Se o jogo está em HD comum, instalar em SSD, atualizar o driver da placa de vídeo e limpar o cache de shaders costumam ajudar.") + (ram >= 85 ? Lang.T(" A RAM média está alta (") + ram.ToString("0") + Lang.T("%): feche outros programas.") : ""));
                if (gt >= 85 || ct >= 90) tips.Add(Lang.T("Temperaturas altas nas partidas (CPU até ") + ct.ToString("0") + " °C, GPU até " + gt.ToString("0") + Lang.T(" °C). Limpe a poeira, melhore o fluxo de ar e evite jogar com o PC em local fechado."));
                if (ping >= 100) tips.Add(Lang.T("Ping médio alto (") + ping.ToString("0") + Lang.T(" ms). Prefira cabo de rede ao Wi-Fi, feche downloads e testes de velocidade, e escolha o servidor mais próximo do jogo."));
                // com x sem Modo Gamer
                double fg = 0, fn = 0; int ng = 0, nn = 0;
                foreach (SessionInfo s in l) { if (s.GameMode) { fg += s.AvgFps; ng++; } else { fn += s.AvgFps; nn++; } }
                if (ng >= 2 && nn >= 2)
                {
                    fg /= ng; fn /= nn; double d = fn > 0 ? (fg - fn) * 100 / fn : 0;
                    if (d >= 5) tips.Add(Lang.T("Com o Modo Gamer o FPS médio é ") + d.ToString("0") + Lang.T("% maior (") + fn.ToString("0") + " → " + fg.ToString("0") + Lang.T("). Vale ligar sempre neste jogo (ative o automático na aba Jogos)."));
                    else if (d <= -5) tips.Add(Lang.T("Com o Modo Gamer o FPS médio ficou ") + (-d).ToString("0") + Lang.T("% menor (") + fn.ToString("0") + " → " + fg.ToString("0") + Lang.T("). Neste jogo é melhor deixá-lo desligado (em Perfis por jogo)."));
                    else tips.Add(Lang.T("O Modo Gamer não mudou o FPS neste jogo (diferença menor que 5%)."));
                }
                b.AppendLine("■ " + kv.Key.ToUpperInvariant() + "  (" + n + Lang.T(" partidas analisadas, FPS médio ") + (int)Mean(l) + ")");
                if (tips.Count == 0) b.AppendLine(Lang.T("   Nada a corrigir: desempenho equilibrado e sem travadas frequentes."));
                foreach (string t in tips) b.AppendLine("   • " + t);
                b.AppendLine();
            }
            List<string> dw = new List<string>(); try { dw = DriverWatch.Analyze(all); } catch { }
            if (dw.Count > 0) { b.AppendLine("■ " + Lang.T("DRIVER DA PLACA DE VÍDEO")); foreach (string s in dw) b.AppendLine("   • " + s); b.AppendLine(); games++; }
            if (games == 0) return Lang.T("Ainda não há dados suficientes. As recomendações aparecem quando um mesmo jogo tem 2 ou mais partidas gravadas (cada uma com mais de 1 minuto).");
            return b.ToString().TrimEnd();
        }
        static double Mean(List<SessionInfo> l) { double s = 0; foreach (SessionInfo x in l) s += x.AvgFps; return l.Count > 0 ? s / l.Count : 0; }
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  Perfis por jogo
    // ══════════════════════════════════════════════════════════════════════════
    public class ProfilesForm : Form
    {
        static readonly string[] BarNames = { "FPS", Lang.T("GPU uso"), Lang.T("GPU temperatura"), Lang.T("GPU consumo (W)"), Lang.T("CPU uso"), Lang.T("CPU temperatura"), "RAM", Lang.T("Rede"), Lang.T("CPU consumo (W)"), "Ping", Lang.T("Gargalo (LIMITE)") };
        static readonly int[] BarBits = { 1, 2, 4, 8, 16, 32, 64, 128, 256, 512, 1024 };
        Segmented perf; ListBox games; CheckBox own, gm, alerts; CheckBox[] bars = new CheckBox[11]; Label hint;

        public ProfilesForm()
        {
            Text = Lang.T("Perfis por jogo");
            StartPosition = FormStartPosition.CenterScreen; ShowInTaskbar = true;
            Font = new Font(Lang.T("Segoe UI"), 9); ClientSize = new Size(640, 470);
            MinimizeBox = false; MaximizeBox = false; FormBorderStyle = FormBorderStyle.FixedDialog;

            Label top = new Label(); top.Text = Lang.T("Escolha um jogo e defina o que muda enquanto ele estiver aberto. Ao sair do jogo, tudo volta ao normal. Jogos aparecem aqui se estiverem na sua lista (aba Jogos) ou já tiverem partidas gravadas.");
            top.SetBounds(10, 8, 620, 36); Controls.Add(top);

            games = new ListBox(); games.SetBounds(10, 50, 190, 360); games.SelectedIndexChanged += delegate { LoadSel(); }; Controls.Add(games);

            own = new CheckBox(); own.Text = Lang.T("Usar uma barra compacta própria neste jogo"); own.SetBounds(215, 50, 400, 22);
            own.CheckedChanged += delegate { foreach (CheckBox c in bars) c.Enabled = own.Checked; };
            Controls.Add(own);
            for (int i = 0; i < 11; i++)
            {
                CheckBox c = new CheckBox(); c.Text = BarNames[i]; c.Checked = true; c.Enabled = false;
                c.SetBounds(235 + (i % 2) * 190, 76 + (i / 2) * 24, 185, 22); bars[i] = c; Controls.Add(c);
            }
            gm = new CheckBox(); gm.Text = Lang.T("Ligar o Modo Gamer sozinho neste jogo"); gm.SetBounds(215, 215, 410, 22); Controls.Add(gm);
            alerts = new CheckBox(); alerts.Text = Lang.T("Mostrar alertas durante este jogo"); alerts.SetBounds(215, 240, 400, 22); Controls.Add(alerts);
            Label pl = new Label(); pl.Text = Lang.T("Perfil de desempenho enquanto este jogo estiver aberto"); pl.SetBounds(215, 272, 410, 20); Controls.Add(pl);
            perf = new Segmented(); perf.Items = new string[] { Lang.T("Não mudar"), Lang.T("Economia"), Lang.T("Equilibrado"), Lang.T("Máximo") }; perf.Selected = 0; perf.SetBounds(215, 296, 410, 32); Controls.Add(perf);
            hint = new Label(); hint.SetBounds(215, 336, 410, 44); hint.Text = ""; Controls.Add(hint);

            Button save = new GamerButton(); save.Text = Lang.T("Salvar perfil"); save.SetBounds(215, 390, 130, 32); save.Click += delegate { SaveSel(); }; Controls.Add(save);
            Button del = new GamerButton(); del.Text = Lang.T("Remover perfil"); del.SetBounds(355, 390, 130, 32); del.Click += delegate { DelSel(); }; Controls.Add(del);
            Button close = new GamerButton(); close.Text = Lang.T("Fechar"); close.SetBounds(530, 428, 100, 32); close.Click += delegate { Close(); }; Controls.Add(close);
            Theme.Apply(this);
            Fill();
        }

        void Fill()
        {
            List<string> names = new List<string>();
            foreach (string n in AppSettings.GameList) if (!names.Contains(n)) names.Add(n);
            foreach (GameProfile p in AppSettings.Profiles) if (!names.Contains(p.Name)) names.Add(p.Name);
            try { foreach (SessionInfo s in SessionStore.Load()) { string n = s.Name.ToLowerInvariant(); if (n.Length > 0 && !names.Contains(n)) names.Add(n); } } catch { }
            names.Sort();
            games.Items.Clear();
            foreach (string n in names) games.Items.Add(n);
            if (games.Items.Count > 0) games.SelectedIndex = 0;
            else hint.Text = Lang.T("Nenhum jogo ainda. Adicione jogos na aba Jogos (Escolher jogos...) ou jogue uma partida de mais de 1 minuto.");
        }

        void LoadSel()
        {
            string n = games.SelectedItem as string; if (n == null) return;
            GameProfile p = AppSettings.FindProfile(n);
            own.Checked = p != null && p.BarMask >= 0;
            int mask = (p != null && p.BarMask >= 0) ? p.BarMask : AppSettings.BarMask;
            for (int i = 0; i < 11; i++) { bars[i].Checked = (mask & BarBits[i]) != 0; bars[i].Enabled = own.Checked; }
            gm.Checked = p == null || p.GmAuto; alerts.Checked = p == null || p.Alerts; perf.Selected = p == null ? 0 : p.Perf + 1; perf.Invalidate();
            hint.Text = p == null ? Lang.T("Este jogo ainda não tem perfil: usa as configurações normais.") : Lang.T("Perfil salvo: vale só enquanto este jogo estiver em foco.");
        }

        void SaveSel()
        {
            string n = games.SelectedItem as string; if (n == null) return;
            GameProfile p = AppSettings.FindProfile(n);
            if (p == null) { p = new GameProfile(); p.Name = n; AppSettings.Profiles.Add(p); }
            int mask = 0; for (int i = 0; i < 11; i++) if (bars[i].Checked) mask |= BarBits[i];
            p.BarMask = own.Checked ? mask : -1; p.GmAuto = gm.Checked; p.Alerts = alerts.Checked; p.Perf = Math.Max(0, perf.Selected) - 1;
            AppSettings.Save(); hint.Text = Lang.T("Perfil salvo.");
        }

        void DelSel()
        {
            string n = games.SelectedItem as string; if (n == null) return;
            GameProfile p = AppSettings.FindProfile(n);
            if (p != null) { AppSettings.Profiles.Remove(p); AppSettings.Save(); }
            LoadSel(); hint.Text = Lang.T("Perfil removido.");
        }
    }

    public class HealthForm : Form
    {
        Panel box; ScoreMeter score; int penalty;

        // itens encontrados (estado 0 ok, 1 atencao, 2 informacao; titulo; detalhe) e aviso de fim, para o painel do celular
        public readonly List<string[]> Found = new List<string[]>();
        public readonly System.Threading.ManualResetEvent Done = new System.Threading.ManualResetEvent(false);
        public int Score { get { return Math.Max(0, 100 - penalty); } }

        // ultima nota calculada (no PC ou pelo celular), guardada entre aberturas do programa
        public static int LastScore(out DateTime at)
        {
            at = DateTime.MinValue; string[] p = Prefs.Get("saude_nota", "").Split('|'); int sc; long t;
            if (p.Length != 2 || !int.TryParse(p[0], out sc) || !long.TryParse(p[1], out t)) return -1;
            try { at = new DateTime(t); } catch { return -1; }
            return sc;
        }

        // nota de 0 a 100: cada item que pede atencao tira 8 pontos
        void UpdateScore(bool final)
        {
            int s = Math.Max(0, 100 - penalty);
            string word = s >= 85 ? Lang.T("ótima") : (s >= 60 ? Lang.T("boa, dá para melhorar") : Lang.T("precisa de atenção"));
            score.Set(s, word, !final);
            if (final) { Prefs.Set("saude_nota", s + "|" + DateTime.Now.Ticks); Done.Set(); }
            
        }

        public HealthForm()
        {
            Text = Lang.T("Checagem de sa\u00FAde para jogos");
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = true;
            Font = new Font(Lang.T("Segoe UI"), 9);
            ClientSize = new Size(680, 560);
            MinimizeBox = false; MaximizeBox = false;
            FormBorderStyle = FormBorderStyle.FixedDialog;

            Label top = new Label();
            top.Text = Lang.T("Itens do Windows que influenciam o desempenho em jogos. Os bot\u00F5es Corrigir s\u00F3 mudam configura\u00E7\u00F5es simples, que voc\u00EA pode reverter em Configura\u00E7\u00F5es do Windows.");
            top.SetBounds(10, 8, 660, 36); Controls.Add(top);

            score = new ScoreMeter(); score.Caption = Lang.T("Saúde do PC"); score.SetBounds(10, 46, 660, 52); Controls.Add(score);
            box = new Panel(); box.SetBounds(10, 108, 660, 396); box.AutoScroll = true; Controls.Add(box);

            Button re = new GamerButton(); re.Text = Lang.T("Verificar de novo"); re.SetBounds(10, 514, 150, 32);
            re.Click += delegate { Build(); };
            Button close = new GamerButton(); close.Text = Lang.T("Fechar"); close.SetBounds(570, 514, 100, 32);
            close.Click += delegate { Close(); };
            Controls.Add(re); Controls.Add(close);
            Theme.Apply(this);
            Build();
        }

        static object RegGet(RegistryHive h, string key, string name)
        {
            try
            {
                using (RegistryKey b = RegistryKey.OpenBaseKey(h, RegistryView.Registry64))
                using (RegistryKey k = b.OpenSubKey(key)) return k == null ? null : k.GetValue(name);
            }
            catch { return null; }
        }
        static bool RegSet(RegistryHive h, string key, string name, int v)
        {
            try
            {
                using (RegistryKey b = RegistryKey.OpenBaseKey(h, RegistryView.Registry64))
                using (RegistryKey k = b.CreateSubKey(key)) { k.SetValue(name, v, RegistryValueKind.DWord); }
                return true;
            }
            catch { return false; }
        }
        static int Int(object o, int def) { try { return o == null ? def : Convert.ToInt32(o); } catch { return def; } }

        string row(ref int y, int status, string title, string detail, string btn, Action fix)
        {
            if (status == 1) penalty += 8;
            Found.Add(new string[] { status.ToString(), title ?? "", detail ?? "" });
            StatusIcon st = new StatusIcon(status == 0 ? 0 : (status == 1 ? 1 : 2));
            st.SetBounds(4, y, 28, 28); box.Controls.Add(st);
            Label t = new Label(); t.Text = title; t.Font = Fonts.SansSemi(9.5f); t.ForeColor = Theme.Text; t.SetBounds(36, y, 440, 20); box.Controls.Add(t);
            Label d = new Label(); d.Text = detail; d.ForeColor = Theme.Dim; box.Controls.Add(d);
            int dh = Math.Max(36, TextRenderer.MeasureText(detail ?? "", d.Font, new Size(440, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + 4);
            d.SetBounds(36, y + 20, 440, dh);
            if (fix != null)
            {
                Button b = new GamerButton(); b.Text = btn; b.SetBounds(482, y + 8, 152, 30);
                b.Click += delegate { fix(); };
                box.Controls.Add(b);
            }
            y += 62 + (dh - 36);
            return "";
        }

        void Build()
        {
            box.SuspendLayout();
            box.Controls.Clear();
            penalty = 0; Found.Clear(); Done.Reset();
            int y = 0;

            // 1) Modo de Jogo do Windows
            bool gm = Int(RegGet(RegistryHive.CurrentUser, @"Software\Microsoft\GameBar", "AutoGameModeEnabled"), 1) != 0;
            row(ref y, gm ? 0 : 1, Lang.T("Modo de Jogo do Windows"), gm ? Lang.T("Ligado: o Windows prioriza o jogo e evita atualiza\u00E7\u00F5es durante a partida.") : Lang.T("Desligado: ligue para o Windows priorizar o jogo."),
                "Ligar", gm ? null : (Action)delegate { RegSet(RegistryHive.CurrentUser, @"Software\Microsoft\GameBar", "AutoGameModeEnabled", 1); RegSet(RegistryHive.CurrentUser, @"Software\Microsoft\GameBar", "AllowAutoGameMode", 1); Build(); });

            // 2) Gravacao em segundo plano
            bool dvr = (RegGet(RegistryHive.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled") != null && Int(RegGet(RegistryHive.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled"), 0) != 0)
                    || (RegGet(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled") != null && Int(RegGet(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled"), 0) != 0);
            row(ref y, dvr ? 1 : 0, Lang.T("Grava\u00E7\u00E3o de tela em segundo plano (Xbox Game Bar)"), dvr ? Lang.T("Ligada: grava o jogo o tempo todo e pode custar FPS. Desligue se n\u00E3o usa.") : Lang.T("Desligada: sem custo de desempenho."),
                "Desligar", dvr ? (Action)delegate { RegSet(RegistryHive.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled", 0); RegSet(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", 0); Build(); } : null);

            // 3) Plano de energia
            string plan = "";
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("powercfg", "/getactivescheme"); psi.UseShellExecute = false; psi.CreateNoWindow = true; psi.RedirectStandardOutput = true;
                using (Process p = Process.Start(psi)) { plan = p.StandardOutput.ReadToEnd(); p.WaitForExit(5000); }
            }
            catch { }
            bool saver = plan.ToLowerInvariant().Contains("a1841308-3541-4fab-bc81-f71556f20b4a");
            int pi = plan.IndexOf('('), pe = plan.LastIndexOf(')');
            string planName = pi >= 0 && pe > pi ? plan.Substring(pi + 1, pe - pi - 1) : Lang.T("n\u00E3o identificado");
            bool perfOn = PerfPlan.IsOn();
            row(ref y, perfOn ? 0 : (saver ? 1 : 2), Lang.T("Plano de energia: ") + planName,
                perfOn ? Lang.T("Alta performance ligada: processador no m\u00E1ximo, refrigera\u00E7\u00E3o ativa e sem economia de energia. Em notebook gasta mais bateria e esquenta mais. Desligue para voltar ao plano de antes.")
                       : (saver ? Lang.T("Economia de energia reduz o desempenho. Ligue a alta performance para o programa criar e usar um plano pr\u00F3prio, sem mexer nos seus planos.") : Lang.T("Liga um plano de alta performance criado pelo programa (CPU no m\u00E1ximo, refrigera\u00E7\u00E3o ativa). Os seus planos n\u00E3o s\u00E3o alterados e voc\u00EA desliga quando quiser.")),
                perfOn ? Lang.T("Desligar") : Lang.T("Ligar alta performance"),
                (Action)delegate
                {
                    Cursor = Cursors.WaitCursor;
                    string err = perfOn ? PerfPlan.TurnOff() : PerfPlan.TurnOn();
                    Cursor = Cursors.Default;
                    if (err == null) Changes.Add(perfOn ? Lang.T("Plano de energia normal") : Lang.T("Plano de energia de alto desempenho"), perfOn ? "power:off" : "power:on");
                    if (err != null) MessageBox.Show(this, err, Lang.T("Plano de energia"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    Build();
                });

            // 4) HAGS
            int hags = Int(RegGet(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode"), 0);
            int hs = GpuScheduling.State();
            row(ref y, 2, Lang.T("Agendamento de GPU acelerado por hardware: ") + (hs == 2 ? Lang.T("ligado") : (hs == 1 ? Lang.T("desligado") : Lang.T("n\u00E3o dispon\u00EDvel"))),
                hs == 0 ? Lang.T("Este PC ou o driver da placa de v\u00EDdeo n\u00E3o oferece esse recurso.") : Lang.T("Pode ajudar ou atrapalhar conforme a placa e o jogo; teste os dois e compare nos Relat\u00F3rios. A mudan\u00E7a s\u00F3 vale depois de reiniciar o PC."),
                hs == 2 ? Lang.T("Desligar") : Lang.T("Ligar"),
                hs == 0 ? null : (Action)delegate
                {
                    bool want = hs != 2;
                    if (!GpuScheduling.Set(want)) { MessageBox.Show(this, Lang.T("N\u00E3o foi poss\u00EDvel mudar essa configura\u00E7\u00E3o."), Lang.T("Agendamento de GPU"), MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
                    Changes.Add(want ? Lang.T("Agendamento de GPU ligado") : Lang.T("Agendamento de GPU desligado"), want ? "gpu:1" : "gpu:0");
                    Build();
                    if (MessageBox.Show(this, Lang.T("Pronto. A mudan\u00E7a s\u00F3 vale depois de reiniciar o PC.\n\nReiniciar agora? Salve o que estiver aberto antes."), Lang.T("Agendamento de GPU"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                    { try { Process.Start("shutdown.exe", "/r /t 15"); } catch { } }
                });

            // 5) Programas de inicializacao
            int startN = 0; try { foreach (StartItem s in StartupTools.List()) if (s.Enabled) startN++; } catch { }
            row(ref y, startN > 10 ? 1 : 0, startN + Lang.T(" programa(s) iniciam com o Windows"), startN > 10 ? Lang.T("Muitos programas na inicializa\u00E7\u00E3o consomem mem\u00F3ria e CPU o tempo todo. Desative os que n\u00E3o precisa.") : Lang.T("Quantidade razo\u00E1vel."),
                Lang.T("Gerenciar..."), (Action)delegate { using (StartupForm f = new StartupForm()) f.ShowDialog(this); Build(); });

            // 6) Disco do sistema
            try
            {
                DriveInfo di = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory));
                double freePct = di.TotalFreeSpace * 100.0 / di.TotalSize;
                bool low = freePct < 15 || di.TotalFreeSpace < 20L * 1024 * 1024 * 1024;
                row(ref y, low ? 1 : 0, Lang.T("Espa\u00E7o livre no disco do sistema: ") + (di.TotalFreeSpace / 1073741824L) + " GB (" + (int)freePct + "%)", low ? Lang.T("Pouco espa\u00E7o deixa o Windows e os jogos mais lentos. Libere espa\u00E7o (jogos que n\u00E3o usa, arquivos tempor\u00E1rios).") : Lang.T("Espa\u00E7o suficiente."), null, null);
            }
            catch { }

            // 7) Temporarios
            long tmp = 0; try { tmp = TempCleaner.Scan(); } catch { }
            row(ref y, tmp > 500L * 1048576 ? 1 : 2, Lang.T("Arquivos tempor\u00E1rios antigos: ") + (tmp / 1048576L) + " MB", Lang.T("Arquivos da pasta Temp com mais de 1 dia. Apagar \u00E9 seguro; os que est\u00E3o em uso s\u00E3o ignorados. A limpeza completa tamb\u00E9m cobre lixeira, cache do Windows Update e relat\u00F3rios de erro."), Lang.T("Limpeza de disco..."),
                (Action)delegate { using (CleanupForm f = new CleanupForm()) f.ShowDialog(this); Build(); });

            // 7b) Programas pesados em segundo plano
            row(ref y, 2, Lang.T("Programas pesados em segundo plano"), Lang.T("Mostra o que mais usa memória e CPU agora. Marque e encerre o que você não precisa antes de jogar; a memória é liberada na hora."), Lang.T("Encerrar apps..."),
                (Action)delegate { using (HogForm f = new HogForm()) f.ShowDialog(this); Build(); });

            // 7c) Efeitos visuais do Windows
            bool fx = VisualFx.IsOn();
            row(ref y, 2, Lang.T("Efeitos visuais do Windows: ") + (fx ? Lang.T("reduzidos") : Lang.T("padrão")),
                fx ? Lang.T("Transparência e animações desligadas para liberar GPU e memória. Restaure quando quiser: o programa guardou como estava antes.")
                   : Lang.T("Desliga transparência e animações do Windows, que usam GPU e memória. Ajuda em PCs mais fracos e é reversível."),
                fx ? Lang.T("Restaurar efeitos") : Lang.T("Reduzir efeitos"),
                (Action)delegate
                {
                    Cursor = Cursors.WaitCursor;
                    string err = fx ? VisualFx.TurnOff() : VisualFx.TurnOn();
                    Cursor = Cursors.Default;
                    if (err != null) MessageBox.Show(this, err, Lang.T("Efeitos visuais"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    Build();
                });

            // 7d) Rede e DNS
            row(ref y, 2, Lang.T("Rede e DNS") + (NetTools.IsApplied() ? Lang.T(": trocado pelo programa") : ""), Lang.T("Limpa o cache DNS, mede a resposta de 4 servidores e troca para o mais rápido com um clique (dá para voltar ao anterior)."), Lang.T("Rede e DNS..."),
                (Action)delegate { using (NetForm f = new NetForm()) f.ShowDialog(this); Build(); });

            // 8) RAM instalada
            double ramGb = 0; try { using (System.Management.ManagementObjectSearcher s = new System.Management.ManagementObjectSearcher("SELECT TotalPhysicalMemory FROM Win32_ComputerSystem")) foreach (System.Management.ManagementObject o in s.Get()) ramGb = Convert.ToDouble(o["TotalPhysicalMemory"]) / 1073741824.0; } catch { }
            if (ramGb > 0)
                row(ref y, ramGb <= 8.5 ? 1 : 0, Lang.T("Mem\u00F3ria RAM instalada: ") + ramGb.ToString("0") + " GB", ramGb <= 8.5 ? Lang.T("Com 8 GB ou menos, feche o navegador e outros programas ao jogar e use Limpar mem\u00F3ria. Mais RAM \u00E9 a melhoria mais barata.") : Lang.T("Boa quantidade para jogos atuais."), null, null);

            // 9) Tendencia ao longo do tempo (temperatura em repouso e disco)
            try
            {
                string sum; List<string> warn = HealthTrend.Analyze(out sum);
                foreach (string w in warn) row(ref y, 1, Lang.T("Atenção: piora ao longo do tempo"), w, null, null);
                if (warn.Count == 0) row(ref y, 2, Lang.T("Tendência ao longo do tempo"), sum, null, null);
            }
            catch { }

            // hardware (monitor, RAM, driver, discos, bateria): consultas lentas, feitas em segundo plano
            int token = ++buildToken; hwY = y;
            row(ref y, 2, Lang.T("Verificando o hardware..."), Lang.T("Monitor, memória, driver, discos e bateria."), null, null);
            box.ResumeLayout();
            UpdateScore(false);
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                List<HRow> rows = new List<HRow>(); List<string> reg = new List<string>();
                try { rows = HwChecks.Rows(); } catch { }
                try { reg = DriverWatch.Analyze(SessionStore.Load()); } catch { }
                // pelo celular a janela e criada sem aparecer: espera o handle existir antes de voltar para ela
                for (int w = 0; w < 50 && !IsHandleCreated && !IsDisposed; w++) System.Threading.Thread.Sleep(100);
                try { BeginInvoke(new MethodInvoker(delegate { AddHardwareRows(token, rows, reg); })); } catch { }
            });
        }

        int buildToken, hwY;
        void AddHardwareRows(int token, List<HRow> rows, List<string> reg)
        {
            if (token != buildToken || IsDisposed) return;
            box.SuspendLayout();
            for (int k = 0; k < 3 && box.Controls.Count > 0; k++) box.Controls.RemoveAt(box.Controls.Count - 1);   // remove a linha "Verificando..."
            if (Found.Count > 0) Found.RemoveAt(Found.Count - 1);
            int y = hwY;
            foreach (string s in reg) row(ref y, 1, Lang.T("Possível regressão após trocar o driver"), s, null, null);
            foreach (HRow r in rows) row(ref y, r.Status, r.Title, r.Detail, r.Button, r.Fix);
            box.ResumeLayout();
            UpdateScore(true);
        }
    }
}
