using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.ServiceProcess;
using System.Text;
using System.Threading;

namespace PCMonitor
{
    // ══════════════════════════════════════════════════════════════════════════
    //  Escudo pre-partida: quando o jogo abre, confere o que costuma estragar a partida e ja resolve.
    //  Pausa o Windows Update e o OneDrive durante o jogo (e solta tudo no fim), limpa a RAM se estiver cheia
    //  e avisa o que nao da para resolver sozinho (disco cheio, calor, Wi-Fi fraco, antivirus, programas pesados).
    // ══════════════════════════════════════════════════════════════════════════
    public static class Shield
    {
        public static readonly string[] WuServices = { "wuauserv", "UsoSvc", "DoSvc", "BITS" };
        static readonly string[] Ignore = { "idle", "system", "registry", "dwm", "csrss", "audiodg", "secure system", "fontdrvhost", "lsass", "memory compression", "bmonitorhud", "explorer", "smss", "wininit", "services" };

        public static string LastSummary = "";
        public static bool Enabled { get { return Prefs.On("escudo"); } }
        public static bool Item(string k) { return Prefs.Get(k, "1") == "1"; }   // escudo_wu, escudo_od, escudo_ram, escudo_avisos

        static readonly object L = new object();
        static readonly List<string> stopped = new List<string>();
        static string odPath;
        static bool active;
        static int tickN;
        static string F() { return AppData.Combine("escudo.txt"); }

        static void SaveState()
        {
            try
            {
                if (stopped.Count == 0 && odPath == null) { File.Delete(F()); return; }
                StringBuilder b = new StringBuilder();
                foreach (string s in stopped) b.Append("svc|").Append(s).Append("\r\n");
                if (odPath != null) b.Append("od|").Append(odPath).Append("\r\n");
                Directory.CreateDirectory(Path.GetDirectoryName(F()));
                File.WriteAllText(F(), b.ToString(), Encoding.UTF8);
            }
            catch { }
        }

        static bool Running(string name) { Process[] p = Process.GetProcessesByName(name); bool r = p.Length > 0; foreach (Process x in p) x.Dispose(); return r; }

        static void StopUpdates()
        {
            foreach (string n in WuServices)
            {
                try
                {
                    using (ServiceController sc = new ServiceController(n))
                    {
                        if (sc.Status != ServiceControllerStatus.Running || !sc.CanStop) continue;
                        sc.Stop(); sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(15));
                        if (!stopped.Contains(n)) { stopped.Add(n); SaveState(); }
                    }
                }
                catch (Exception ex) { Log.Write("Escudo: " + n + ": " + ex.Message); }
            }
        }

        // ---------- inicio da partida ----------
        public static void Begin(Sampler m, int gamePid, string gameName)
        {
            LastSummary = "";
            if (!Enabled) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try { Run(m, gamePid, gameName ?? ""); }
                catch (Exception ex) { Log.Write("Escudo: " + ex.Message); }
            });
        }

        static void Run(Sampler m, int gamePid, string game)
        {
            List<string> done = new List<string>(), warn = new List<string>();
            lock (L)
            {
                active = true; tickN = 0;
                if (Item("escudo_wu"))
                {
                    if (Running("TiWorker") || Running("TrustedInstaller")) warn.Add(Lang.T("o Windows está instalando atualizações agora; o PC pode pesar até terminar"));
                    else { StopUpdates(); if (stopped.Count > 0) done.Add(Lang.T("Windows Update pausado")); }
                }
                if (Item("escudo_od"))
                {
                    foreach (Process p in Process.GetProcessesByName("OneDrive"))
                    {
                        try { if (odPath == null) odPath = p.MainModule.FileName; p.Kill(); p.WaitForExit(5000); } catch (Exception ex) { Log.Write("Escudo OneDrive: " + ex.Message); }
                        finally { p.Dispose(); }
                    }
                    if (odPath != null) { SaveState(); done.Add(Lang.T("OneDrive pausado")); }
                }
            }
            if (Item("escudo_ram") && m != null && m.RamPercent >= 80)
            {
                int was = (int)Math.Round(m.RamPercent);
                try { m.CleanRamAsync(); done.Add(string.Format(Lang.T("memória limpa (estava em {0}%)"), was)); } catch { }
            }
            if (Item("escudo_avisos")) Warnings(m, gamePid, game, warn);

            StringBuilder s = new StringBuilder();
            if (done.Count > 0) s.Append(string.Join(", ", done.ToArray()));
            if (warn.Count > 0) { if (s.Length > 0) s.Append(". "); s.Append(Lang.T("Atenção: ")).Append(string.Join("; ", warn.ToArray())); }
            if (s.Length == 0) s.Append(Lang.T("tudo certo para jogar"));
            LastSummary = Lang.T("Escudo: ") + s;
            Log.Write(LastSummary);
            if (done.Count > 0 || warn.Count > 0) Boost.Say(LastSummary);
        }

        static void Warnings(Sampler m, int gamePid, string game, List<string> warn)
        {
            // disco do sistema quase cheio (o Windows fica lento e o arquivo de paginacao nao cresce)
            try
            {
                DriveInfo d = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory));
                double gb = d.AvailableFreeSpace / 1073741824.0;
                if (gb < 15 || d.AvailableFreeSpace < d.TotalSize / 10) warn.Add(string.Format(Lang.T("disco {0} quase cheio ({1} GB livres)"), d.Name.TrimEnd('\\'), (int)gb));
            }
            catch { }
            // calor antes mesmo do jogo pesar
            if (m != null && m.CpuTemp >= 85) warn.Add(string.Format(Lang.T("processador já a {0} °C"), m.CpuTemp));
            if (m != null && m.GpuTemp >= 80) warn.Add(string.Format(Lang.T("placa de vídeo já a {0} °C"), m.GpuTemp));
            // Wi-Fi fraco
            try { int q = Wlan.Quality(); if (q >= 0 && q < 50) warn.Add(string.Format(Lang.T("Wi-Fi fraco ({0}%)"), q)); } catch { }

            // programas pesando agora (medido em 2 segundos)
            Dictionary<int, KeyValuePair<string, double>> a = CpuTimes();
            Thread.Sleep(2000);
            Dictionary<int, KeyValuePair<string, double>> b = CpuTimes();
            List<KeyValuePair<string, double>> heavy = new List<KeyValuePair<string, double>>();
            Dictionary<string, double> byName = new Dictionary<string, double>();
            foreach (KeyValuePair<int, KeyValuePair<string, double>> kv in b)
            {
                KeyValuePair<string, double> o;
                if (kv.Key == gamePid || !a.TryGetValue(kv.Key, out o)) continue;
                string n = kv.Value.Key.ToLowerInvariant();
                if (n == game.ToLowerInvariant() || Array.IndexOf(Ignore, n) >= 0) continue;
                double coreShare = (kv.Value.Value - o.Value) / 2.0;   // fracao de um nucleo
                double v; byName.TryGetValue(n, out v); byName[n] = v + coreShare;
            }
            foreach (KeyValuePair<string, double> kv in byName) if (kv.Value >= 0.3) heavy.Add(kv);
            heavy.Sort(delegate(KeyValuePair<string, double> x, KeyValuePair<string, double> y) { return y.Value.CompareTo(x.Value); });
            HashSet<string> shown = new HashSet<string>();
            for (int i = 0; i < heavy.Count && i < 2; i++)
            {
                string fr = Detective.Friendly(heavy[i].Key);
                if (!shown.Add(fr)) continue;
                int pct = (int)Math.Round(heavy[i].Value * 100 / Environment.ProcessorCount);
                if (fr == Lang.T("antivírus do Windows (Defender)")) warn.Add(Lang.T("o antivírus está fazendo uma verificação agora"));
                else warn.Add(string.Format(Lang.T("{0} usando {1}% da CPU"), fr, Math.Max(1, pct)));
            }

            // o que mais causou engasgos neste jogo nas ultimas partidas e esta aberto agora
            string culprit; int count;
            if (Recurring(game, out culprit, out count) && !shown.Contains(Detective.Friendly(culprit)) && Running(culprit))
                warn.Add(string.Format(Lang.T("{0} causou {1} engasgos nas suas últimas partidas deste jogo e está aberto"), Detective.Friendly(culprit), count));
        }

        static Dictionary<int, KeyValuePair<string, double>> CpuTimes()
        {
            Dictionary<int, KeyValuePair<string, double>> d = new Dictionary<int, KeyValuePair<string, double>>();
            foreach (Process p in Process.GetProcesses())
            {
                try { d[p.Id] = new KeyValuePair<string, double>(p.ProcessName, p.TotalProcessorTime.TotalSeconds); } catch { }
                finally { p.Dispose(); }
            }
            return d;
        }

        // processo (fora o jogo) que mais apareceu como causa nos engasgos das ultimas 10 partidas deste jogo
        public static bool Recurring(string game, out string proc, out int count)
        {
            proc = null; count = 0;
            if (game.Length == 0) return false;
            Dictionary<string, int> n = new Dictionary<string, int>();
            int seen = 0;
            foreach (SessionInfo s in SessionStore.Load())
            {
                if (!string.Equals(s.Name, game, StringComparison.OrdinalIgnoreCase)) continue;
                if (++seen > 10) break;
                List<StallEvent> ev = Detective.Load(s);
                if (ev == null) continue;
                foreach (StallEvent e in ev)
                {
                    if ((e.Cause != Detective.CProc && e.Cause != Detective.CDisk) || string.IsNullOrEmpty(e.Proc)) continue;
                    string k = e.Proc.ToLowerInvariant();
                    if (k.EndsWith(".exe")) k = k.Substring(0, k.Length - 4);
                    int v; n.TryGetValue(k, out v); n[k] = v + 1;
                }
            }
            foreach (KeyValuePair<string, int> kv in n) if (kv.Value > count) { count = kv.Value; proc = kv.Key; }
            return count >= 3;
        }

        // ---------- durante a partida: o Windows as vezes religa o Windows Update sozinho ----------
        public static void Tick()
        {
            if (!active || stopped.Count == 0) return;
            if (++tickN % 60 != 0) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                lock (L)
                {
                    if (!active) return;
                    foreach (string n in stopped.ToArray())
                    {
                        try { using (ServiceController sc = new ServiceController(n)) if (sc.Status == ServiceControllerStatus.Running && sc.CanStop) { sc.Stop(); sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(15)); } }
                        catch { }
                    }
                }
            });
        }

        // ---------- fim da partida: solta tudo ----------
        public static void End()
        {
            active = false;
            if (stopped.Count == 0 && odPath == null) return;
            Thread t = new Thread(Restore); t.IsBackground = false; t.Start();   // termina mesmo se o programa estiver fechando
        }

        static void Restore()
        {
            lock (L)
            {
                for (int i = stopped.Count - 1; i >= 0; i--)
                {
                    try
                    {
                        using (ServiceController sc = new ServiceController(stopped[i]))
                            if (sc.Status == ServiceControllerStatus.Stopped) { sc.Start(); sc.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(10)); }
                    }
                    catch (Exception ex) { Log.Write("Escudo: religar " + stopped[i] + ": " + ex.Message); }
                }
                stopped.Clear();
                if (odPath != null)
                {
                    // pelo Explorer, para o OneDrive abrir sem privilegio de administrador (ele recusa rodar elevado)
                    try { if (File.Exists(odPath) && !Running("OneDrive")) Process.Start("explorer.exe", "\"" + odPath + "\""); } catch (Exception ex) { Log.Write("Escudo: religar OneDrive: " + ex.Message); }
                    odPath = null;
                }
                SaveState();
                Log.Write("Escudo: Windows Update e OneDrive liberados");
            }
        }

        // Ao abrir o programa: se ele fechou de repente no meio de uma partida, solta o que ficou pausado
        public static void Recover()
        {
            try
            {
                if (!File.Exists(F())) return;
                lock (L)
                {
                    foreach (string line in File.ReadAllLines(F(), Encoding.UTF8))
                    {
                        int i = line.IndexOf('|'); if (i < 0) continue;
                        string k = line.Substring(0, i), v = line.Substring(i + 1).Trim();
                        if (k == "svc" && Array.IndexOf(WuServices, v) >= 0 && !stopped.Contains(v)) stopped.Add(v);
                        else if (k == "od" && v.EndsWith("OneDrive.exe", StringComparison.OrdinalIgnoreCase)) odPath = v;
                    }
                }
                Log.Write("Escudo: liberando o que ficou pausado após encerramento inesperado.");
                Restore();
            }
            catch (Exception ex) { Log.Write("Escudo Recover: " + ex.Message); }
        }
    }
}
