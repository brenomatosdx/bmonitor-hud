using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Management;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("PC Monitor HUD")]
[assembly: System.Reflection.AssemblyDescription("Monitor de desempenho do PC (CPU, GPU, RAM, rede, FPS) com overlay para jogos")]
[assembly: System.Reflection.AssemblyCompany("PC Monitor HUD")]
[assembly: System.Reflection.AssemblyProduct("PC Monitor HUD")]
[assembly: System.Reflection.AssemblyCopyright("Copyright 2026")]
[assembly: System.Reflection.AssemblyVersion("2.5.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("2.5.0.0")]

namespace PCMonitor
{
    public class DiskInfo { public string Letter; public double Pct; public double UsedGB; public double TotalGB; }
    public class ProcInfo { public string Name; public double MemMB; }

    public static class Log
    {
        public static void Write(string msg)
        {
            string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + msg + "\r\n";
            try { File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "PCMonitorHUD.log"), line); return; } catch { }
            try { File.AppendAllText(Path.Combine(Path.GetTempPath(), "PCMonitorHUD.log"), line); } catch { }
        }
    }

    // Configurações salvas em PCMonitorHUD.ini (mesma pasta do .exe)
    public static class AppSettings
    {
        public static int OpacityFull = 95;
        public static int OpacityBar = 85;
        public static bool ClickThroughBar = false;
        public static bool SingleColor = false;
        // 0 baixo, 1 médio, 2 alto, 3 crítico, 4 rótulos, 5 cor única
        public static Color[] Colors = new Color[6];
        // Barra superior: bits 1 FPS, 2 GPU uso, 4 GPU temp, 8 GPU W, 16 CPU uso, 32 CPU temp, 64 RAM, 128 Rede
        public static int BarMask = 255;
        public static bool GmPowerPlan = true, GmGpuFans = true, GmCleanRam = false, GmClosePrograms = false;
        public static bool AutoRam = false;
        public static int AutoRamLimit = 85, AutoRamCooldown = 3;
        public static List<string> CloseList = new List<string>();
        public static bool UseSensors = true, SensorPrompted = false, GmBoardFans = true;
        public static int[] HkMods = new int[4], HkKeys = new int[4];   // Modo Gamer, Limpar RAM, Mostrar/ocultar, Barra/Janela

        public static bool Bar(int bit) { return (BarMask & bit) != 0; }

        static AppSettings() { Defaults(); }

        public static void Defaults()
        {
            OpacityFull = 95; OpacityBar = 85; ClickThroughBar = false; SingleColor = false;
            Colors[0] = Color.FromArgb(255, 140, 255, 0);
            Colors[1] = Color.FromArgb(255, 0, 230, 255);
            Colors[2] = Color.FromArgb(255, 255, 170, 0);
            Colors[3] = Color.FromArgb(255, 255, 60, 80);
            Colors[4] = Color.FromArgb(180, 140, 155, 175);
            Colors[5] = Color.FromArgb(255, 255, 255, 255);
            BarMask = 255;
            GmPowerPlan = true; GmGpuFans = true; GmCleanRam = false; GmClosePrograms = false;
            AutoRam = false; AutoRamLimit = 85; AutoRamCooldown = 3;
            CloseList = new List<string>();
            UseSensors = true; GmBoardFans = true;   // SensorPrompted não é resetado
            HkMods = new int[4]; HkKeys = new int[4];
        }

        public static string Serialize()
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            sb.AppendLine("OpacityFull=" + OpacityFull);
            sb.AppendLine("OpacityBar=" + OpacityBar);
            sb.AppendLine("ClickThroughBar=" + (ClickThroughBar ? 1 : 0));
            sb.AppendLine("SingleColor=" + (SingleColor ? 1 : 0));
            for (int i = 0; i < Colors.Length; i++)
                sb.AppendLine("C" + i + "=" + string.Format("{0:X2}{1:X2}{2:X2}{3:X2}", Colors[i].A, Colors[i].R, Colors[i].G, Colors[i].B));
            sb.AppendLine("BarMask=" + BarMask);
            sb.AppendLine("GmPowerPlan=" + (GmPowerPlan ? 1 : 0));
            sb.AppendLine("GmGpuFans=" + (GmGpuFans ? 1 : 0));
            sb.AppendLine("GmCleanRam=" + (GmCleanRam ? 1 : 0));
            sb.AppendLine("GmClosePrograms=" + (GmClosePrograms ? 1 : 0));
            sb.AppendLine("AutoRam=" + (AutoRam ? 1 : 0));
            sb.AppendLine("AutoRamLimit=" + AutoRamLimit);
            sb.AppendLine("AutoRamCooldown=" + AutoRamCooldown);
            sb.AppendLine("CloseList=" + string.Join("|", CloseList.ToArray()));
            sb.AppendLine("UseSensors=" + (UseSensors ? 1 : 0));
            sb.AppendLine("SensorPrompted=" + (SensorPrompted ? 1 : 0));
            sb.AppendLine("GmBoardFans=" + (GmBoardFans ? 1 : 0));
            for (int i = 0; i < 4; i++) sb.AppendLine("Hk" + i + "=" + HkMods[i] + "," + HkKeys[i]);
            return sb.ToString();
        }

        public static void Deserialize(string text)
        {
            foreach (string raw in text.Split('\n'))
            {
                try
                {
                    string line = raw.Trim();
                    int eq = line.IndexOf('=');
                    if (eq < 1) continue;
                    string k = line.Substring(0, eq), v = line.Substring(eq + 1);
                    if (k == "OpacityFull") OpacityFull = Math.Max(20, Math.Min(100, int.Parse(v)));
                    else if (k == "OpacityBar") OpacityBar = Math.Max(20, Math.Min(100, int.Parse(v)));
                    else if (k == "ClickThroughBar") ClickThroughBar = v == "1";
                    else if (k == "SingleColor") SingleColor = v == "1";
                    else if (k == "BarMask") BarMask = int.Parse(v) & 255;
                    else if (k == "GmPowerPlan") GmPowerPlan = v == "1";
                    else if (k == "GmGpuFans") GmGpuFans = v == "1";
                    else if (k == "GmCleanRam") GmCleanRam = v == "1";
                    else if (k == "GmClosePrograms") GmClosePrograms = v == "1";
                    else if (k == "AutoRam") AutoRam = v == "1";
                    else if (k == "AutoRamLimit") AutoRamLimit = Math.Max(50, Math.Min(95, int.Parse(v)));
                    else if (k == "AutoRamCooldown") AutoRamCooldown = Math.Max(1, Math.Min(60, int.Parse(v)));
                    else if (k == "UseSensors") UseSensors = v == "1";
                    else if (k == "SensorPrompted") SensorPrompted = v == "1";
                    else if (k == "GmBoardFans") GmBoardFans = v == "1";
                    else if (k.Length == 3 && k.StartsWith("Hk"))
                    {
                        int i = k[2] - '0';
                        string[] pr = v.Split(',');
                        if (i >= 0 && i < 4 && pr.Length == 2) { HkMods[i] = int.Parse(pr[0]) & 7; HkKeys[i] = int.Parse(pr[1]); }
                    }
                    else if (k == "CloseList")
                    {
                        List<string> l = new List<string>();
                        foreach (string part in v.Split('|')) if (part.Trim().Length > 0) l.Add(part.Trim());
                        CloseList = l;
                    }
                    else if (k.Length == 2 && k[0] == 'C')
                    {
                        int i = k[1] - '0';
                        if (i >= 0 && i < Colors.Length && v.Length == 8)
                            Colors[i] = Color.FromArgb(Convert.ToInt32(v.Substring(0, 2), 16), Convert.ToInt32(v.Substring(2, 2), 16),
                                                       Convert.ToInt32(v.Substring(4, 2), 16), Convert.ToInt32(v.Substring(6, 2), 16));
                    }
                }
                catch { }
            }
        }

        static string Dir1() { return AppDomain.CurrentDomain.BaseDirectory; }
        static string Dir2() { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PCMonitorHUD"); }

        public static void Load()
        {
            foreach (string d in new string[] { Dir1(), Dir2() })
            {
                try
                {
                    string f = Path.Combine(d, "PCMonitorHUD.ini");
                    if (File.Exists(f)) { Deserialize(File.ReadAllText(f)); return; }
                }
                catch { }
            }
        }

        public static void Save()
        {
            try { File.WriteAllText(Path.Combine(Dir1(), "PCMonitorHUD.ini"), Serialize()); return; } catch { }
            try { Directory.CreateDirectory(Dir2()); File.WriteAllText(Path.Combine(Dir2(), "PCMonitorHUD.ini"), Serialize()); } catch { }
        }
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  NVIDIA via NVML (nvml.dll já vem com o driver): temperatura, uso, potência e ventoinhas
    // ══════════════════════════════════════════════════════════════════════════
    public class Nvml
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr LoadLibrary(string path);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi)] static extern IntPtr GetProcAddress(IntPtr h, string name);

        [StructLayout(LayoutKind.Sequential)] struct NvUtil { public uint gpu; public uint memory; }

        delegate int DInit();
        delegate int DGetCount(out uint n);
        delegate int DGetHandle(uint idx, out IntPtr dev);
        delegate int DGetName(IntPtr dev, System.Text.StringBuilder sb, uint len);
        delegate int DGetTemp(IntPtr dev, int sensor, out uint t);
        delegate int DGetUtil(IntPtr dev, out NvUtil u);
        delegate int DGetPower(IntPtr dev, out uint mw);
        delegate int DNumFans(IntPtr dev, out uint n);
        delegate int DSetFan(IntPtr dev, uint fan, uint speed);
        delegate int DSetDef(IntPtr dev, uint fan);

        DGetTemp getTemp; DGetUtil getUtil; DGetPower getPower; DNumFans numFans; DSetFan setFan; DSetDef setDef;
        IntPtr[] devs = new IntPtr[0];

        public bool Ok;
        public string Name = "";
        public int Usage = -1, Temp = -1, Power = -1;

        static T Fn<T>(IntPtr h, params string[] names) where T : class
        {
            foreach (string n in names)
            {
                IntPtr p = GetProcAddress(h, n);
                if (p != IntPtr.Zero) return Marshal.GetDelegateForFunctionPointer(p, typeof(T)) as T;
            }
            return null;
        }

        public bool Init()
        {
            string[] paths = new string[] {
                "nvml.dll",
                Path.Combine(Environment.SystemDirectory, "nvml.dll"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "NVIDIA Corporation\\NVSMI\\nvml.dll") };
            IntPtr h = IntPtr.Zero;
            foreach (string p in paths) { h = LoadLibrary(p); if (h != IntPtr.Zero) break; }
            if (h == IntPtr.Zero) return false;

            DInit init = Fn<DInit>(h, "nvmlInit_v2", "nvmlInit");
            DGetCount cnt = Fn<DGetCount>(h, "nvmlDeviceGetCount_v2", "nvmlDeviceGetCount");
            DGetHandle gh = Fn<DGetHandle>(h, "nvmlDeviceGetHandleByIndex_v2", "nvmlDeviceGetHandleByIndex");
            DGetName gn = Fn<DGetName>(h, "nvmlDeviceGetName");
            if (init == null || cnt == null || gh == null) return false;
            if (init() != 0) return false;
            uint n;
            if (cnt(out n) != 0 || n == 0) return false;
            devs = new IntPtr[n];
            for (uint i = 0; i < n; i++) { IntPtr d; if (gh(i, out d) != 0) return false; devs[i] = d; }

            getTemp = Fn<DGetTemp>(h, "nvmlDeviceGetTemperature");
            getUtil = Fn<DGetUtil>(h, "nvmlDeviceGetUtilizationRates");
            getPower = Fn<DGetPower>(h, "nvmlDeviceGetPowerUsage");
            numFans = Fn<DNumFans>(h, "nvmlDeviceGetNumFans");
            setFan = Fn<DSetFan>(h, "nvmlDeviceSetFanSpeed_v2");
            setDef = Fn<DSetDef>(h, "nvmlDeviceSetDefaultFanSpeed_v2");

            if (gn != null)
            {
                System.Text.StringBuilder sb = new System.Text.StringBuilder(96);
                if (gn(devs[0], sb, 96) == 0) Name = sb.ToString();
            }
            Ok = true;
            return true;
        }

        public void Poll()
        {
            if (!Ok) return;
            IntPtr d = devs[0];
            uint t; NvUtil u; uint mw;
            if (getTemp != null && getTemp(d, 0, out t) == 0) Temp = (int)t;
            if (getUtil != null && getUtil(d, out u) == 0) Usage = (int)u.gpu;
            if (getPower != null && getPower(d, out mw) == 0) Power = (int)Math.Round(mw / 1000.0);
        }

        // Ventoinhas da(s) placa(s) de vídeo NVIDIA. Retorna texto curto com o resultado real.
        public string SetFans(int percent)
        {
            if (!Ok || setFan == null) return "GPU: driver n\u00E3o oferece controle de ventoinha";
            int ok = 0, notSup = 0, other = 0, lastErr = 0;
            foreach (IntPtr d in devs)
            {
                uint nf = 0;
                if (numFans != null) { if (numFans(d, out nf) != 0) nf = 0; }
                if (nf == 0) nf = 1;
                for (uint f = 0; f < nf; f++)
                {
                    int r = setFan(d, f, (uint)percent);
                    if (r == 0) ok++; else if (r == 3) notSup++; else { other++; lastErr = r; }
                }
            }
            if (ok > 0) return "GPU: ventoinhas em " + percent + "%";
            if (notSup > 0) return "GPU: driver n\u00E3o permite controlar ventoinhas";
            return "GPU: falha ao controlar ventoinhas (c\u00F3d. " + lastErr + ")";
        }

        public void RestoreFans()
        {
            if (!Ok || setDef == null) return;
            foreach (IntPtr d in devs)
            {
                uint nf = 0;
                if (numFans != null) { if (numFans(d, out nf) != 0) nf = 0; }
                if (nf == 0) nf = 1;
                for (uint f = 0; f < nf; f++) { try { setDef(d, f); } catch { } }
            }
        }
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  Programas: listar candidatos e fechar (nunca mexe em processos do sistema)
    // ══════════════════════════════════════════════════════════════════════════
    public class ProgItem { public string Name; public string Title = ""; public int Count; public double MemMB; public bool HasWindow; }

    public static class ProgramTools
    {
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);

        static readonly string[] Protected = new string[] {
            "system", "idle", "registry", "smss", "csrss", "wininit", "winlogon", "services", "lsass", "svchost",
            "explorer", "dwm", "fontdrvhost", "sihost", "taskhostw", "ctfmon", "runtimebroker", "applicationframehost",
            "textinputhost", "shellexperiencehost", "startmenuexperiencehost", "searchhost", "searchapp", "searchindexer",
            "securityhealthsystray", "securityhealthservice", "msmpeng", "nissrv", "audiodg", "spoolsv", "wudfhost",
            "conhost", "dllhost", "backgroundtaskhost", "lockapp", "systemsettings", "pcmonitorhud", "taskmgr",
            "nvcontainer", "nvdisplay.container", "nvidia share", "rtss", "msiafterburner",
            "easyanticheat", "easyanticheat_eos", "beservice", "bedaisy", "vgc", "vgtray", "faceit", "ricochet" };

        public static bool IsProtected(string name)
        {
            string n = name.ToLowerInvariant();
            foreach (string p in Protected) if (n == p) return true;
            return false;
        }

        public static int ForegroundPid()
        {
            uint pid;
            GetWindowThreadProcessId(GetForegroundWindow(), out pid);
            return (int)pid;
        }

        public static List<ProgItem> List(bool includeBackground)
        {
            Dictionary<string, ProgItem> d = new Dictionary<string, ProgItem>(StringComparer.OrdinalIgnoreCase);
            Process me = Process.GetCurrentProcess();
            int own = me.Id, session = me.SessionId;
            string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            foreach (Process p in Process.GetProcesses())
            {
                try
                {
                    if (p.Id <= 4 || p.Id == own || p.SessionId != session) continue;
                    string n = p.ProcessName;
                    if (IsProtected(n)) continue;
                    string path;
                    try { path = p.MainModule.FileName; } catch { continue; } // sem acesso = provavelmente sistema
                    if (path.StartsWith(win, StringComparison.OrdinalIgnoreCase)) continue;
                    bool hasWin = p.MainWindowHandle != IntPtr.Zero && p.MainWindowTitle.Length > 0;
                    ProgItem it;
                    if (!d.TryGetValue(n, out it)) { it = new ProgItem(); it.Name = n; d[n] = it; }
                    it.Count++;
                    it.MemMB += p.WorkingSet64 / 1048576.0;
                    if (hasWin) { it.HasWindow = true; if (it.Title.Length == 0) it.Title = p.MainWindowTitle; }
                }
                catch { }
                finally { p.Dispose(); }
            }
            List<ProgItem> l = new List<ProgItem>();
            foreach (ProgItem it in d.Values) if (includeBackground || it.HasWindow) l.Add(it);
            l.Sort(delegate(ProgItem a, ProgItem b) { return b.MemMB.CompareTo(a.MemMB); });
            return l;
        }

        // Fecha os programas pelos nomes. Janelas: pedido educado de fechamento. Sem janela: encerra.
        public static string CloseNames(IList<string> names, bool force, int excludePid)
        {
            int closed = 0, failed = 0;
            Process me = Process.GetCurrentProcess();
            int own = me.Id, session = me.SessionId;
            int fg = ForegroundPid();
            List<Process> waiting = new List<Process>();
            foreach (string name in names)
            {
                if (IsProtected(name)) continue;
                Process[] ps;
                try { ps = Process.GetProcessesByName(name); } catch { continue; }
                foreach (Process p in ps)
                {
                    try
                    {
                        if (p.Id == own || p.Id == excludePid || p.Id == fg || p.SessionId != session) { p.Dispose(); continue; }
                        if (p.MainWindowHandle != IntPtr.Zero) { p.CloseMainWindow(); waiting.Add(p); }
                        else { p.Kill(); closed++; p.Dispose(); }
                    }
                    catch { failed++; try { p.Dispose(); } catch { } }
                }
            }
            DateTime end = DateTime.Now.AddSeconds(4);
            foreach (Process p in waiting)
            {
                try
                {
                    int ms = (int)Math.Max(0, (end - DateTime.Now).TotalMilliseconds);
                    if (p.WaitForExit(ms)) closed++;
                    else if (force) { p.Kill(); closed++; }
                    else failed++;
                }
                catch { failed++; }
                finally { p.Dispose(); }
            }
            return string.Format("Programas: {0} fechado(s){1}", closed, failed > 0 ? ", " + failed + " n\u00E3o fechou" : "");
        }
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  MODO GAMER: plano de energia + refrigeração ativa + ventoinhas da GPU + RAM + programas
    //  (tudo reversível ao desligar)
    // ══════════════════════════════════════════════════════════════════════════
    public static class GameMode
    {
        public static volatile bool On;
        static string prevScheme;
        static string tempScheme;
        static int lastExit;
        static readonly System.Text.RegularExpressions.Regex GuidRx = new System.Text.RegularExpressions.Regex(
            "[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");
        const string HighPerf = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";
        const string Ultimate = "e9a42b02-d5df-448d-aa00-03f14749eb61";

        static string Powercfg(string args)
        {
            ProcessStartInfo psi = new ProcessStartInfo("powercfg", args);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            using (Process p = Process.Start(psi))
            {
                string o = p.StandardOutput.ReadToEnd();
                p.WaitForExit(8000);
                lastExit = p.HasExited ? p.ExitCode : -1;
                return o;
            }
        }

        static string PowerOn()
        {
            string cur = Powercfg("/getactivescheme");
            System.Text.RegularExpressions.Match m = GuidRx.Match(cur);
            if (!m.Success) return "Energia: n\u00E3o consegui ler o plano atual";
            string active = m.Value.ToLowerInvariant();
            string target = null;
            prevScheme = null; tempScheme = null;

            if (active == HighPerf || active == Ultimate) target = active;
            else
            {
                prevScheme = active;
                Powercfg("/setactive " + HighPerf);
                if (lastExit == 0) target = HighPerf;
                else
                {
                    // plano "Alto desempenho" não existe neste PC: cria uma cópia temporária
                    string o = Powercfg("-duplicatescheme " + HighPerf);
                    System.Text.RegularExpressions.Match n = GuidRx.Match(o);
                    if (n.Success)
                    {
                        tempScheme = n.Value;
                        Powercfg("/setactive " + tempScheme);
                        if (lastExit == 0) target = tempScheme;
                    }
                }
            }
            if (target == null) { prevScheme = null; return "Energia: n\u00E3o foi poss\u00EDvel ativar Alto Desempenho"; }

            foreach (string a in new string[] { "/setacvalueindex", "/setdcvalueindex" })
            {
                Powercfg(a + " " + target + " SUB_PROCESSOR SYSCOOLPOL 1");      // refrigeração ATIVA (ventoinha antes de reduzir clock)
                Powercfg(a + " " + target + " SUB_PROCESSOR PROCTHROTTLEMIN 100"); // processador sempre em 100%
            }
            Powercfg("/setactive " + target);
            return "Energia: Alto Desempenho + refrigera\u00E7\u00E3o ativa";
        }

        static string PowerOff()
        {
            if (prevScheme == null && tempScheme == null) return "Energia: plano mantido";
            if (prevScheme != null) Powercfg("/setactive " + prevScheme);
            if (tempScheme != null) { Powercfg("/delete " + tempScheme); }
            prevScheme = null; tempScheme = null;
            return "Energia: plano anterior restaurado";
        }

        public static List<string> Enable(Sampler mon)
        {
            List<string> lines = new List<string>();
            if (AppSettings.GmPowerPlan)
            {
                try { lines.Add(PowerOn()); } catch (Exception ex) { Log.Write("Energia: " + ex); lines.Add("Energia: erro ao usar o powercfg"); }
            }
            if (AppSettings.GmGpuFans)
            {
                try { lines.Add(mon.SetGpuFans(100)); } catch (Exception ex) { Log.Write("GPU fans: " + ex); lines.Add("GPU: erro ao controlar ventoinhas"); }
            }
            if (AppSettings.GmBoardFans)
            {
                try { lines.Add(mon.SetBoardFans(100)); }
                catch (Exception ex) { Log.Write("Board fans: " + ex); lines.Add("Ventoinhas: erro ao controlar"); }
            }
            if (AppSettings.GmCleanRam)
            {
                try { mon.CleanRamAsync(); lines.Add("RAM: limpeza iniciada"); } catch { }
            }
            if (AppSettings.GmClosePrograms && AppSettings.CloseList.Count > 0)
            {
                try { lines.Add(ProgramTools.CloseNames(AppSettings.CloseList, false, 0)); } catch (Exception ex) { Log.Write("Programas: " + ex); lines.Add("Programas: erro ao fechar"); }
            }
            On = true;
            return lines;
        }

        public static List<string> Disable(Sampler mon)
        {
            List<string> lines = new List<string>();
            try { lines.Add(PowerOff()); } catch { }
            try { mon.RestoreGpuFans(); } catch { }
            try { mon.RestoreBoardFans(); lines.Add("Ventoinhas: modo autom\u00E1tico"); } catch { }
            On = false;
            return lines;
        }
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  Recursos embutidos no próprio .exe (bibliotecas de sensores e instalador do driver)
    // ══════════════════════════════════════════════════════════════════════════
    // Driver PawnIO (assinado) - necessário para o Windows permitir a leitura da temperatura da CPU
    // e o controle das ventoinhas da placa-mãe. O instalador oficial vai dentro deste .exe.
    public static class PawnIo
    {
        public static bool Installed()
        {
            try
            {
                using (Microsoft.Win32.RegistryKey bk = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64))
                using (Microsoft.Win32.RegistryKey k = bk.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\PawnIO"))
                    return k != null;
            }
            catch { return false; }
        }

        // devolve "" se deu certo, ou o motivo da falha
        static string Run(string args)
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Driver\\PawnIO_setup.exe");
            if (!File.Exists(path)) return "arquivo Driver\\PawnIO_setup.exe n\u00E3o encontrado ao lado do programa";
            ProcessStartInfo psi = new ProcessStartInfo(path, args);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            string result = "";
            using (Process p = Process.Start(psi))
            {
                if (!p.WaitForExit(180000)) result = "tempo esgotado";
                else if (p.ExitCode != 0) result = "c\u00F3digo de sa\u00EDda " + p.ExitCode;
            }
            return result;
        }

        public static string Install()
        {
            string r = Run("-install -silent");
            Log.Write("PawnIO install: " + (r.Length == 0 ? "ok" : r));
            return r;
        }

        public static string Uninstall()
        {
            string r = Run("-uninstall -silent");
            Log.Write("PawnIO uninstall: " + (r.Length == 0 ? "ok" : r));
            return r;
        }
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  Sensores avançados via LibreHardwareMonitorLib (embutida): temperatura da CPU / GPU e ventoinhas
    // ══════════════════════════════════════════════════════════════════════════
    // Uso da GPU por contadores do Windows ("GPU Engine"): funciona em AMD, NVIDIA e Intel
    public class GpuEngineUsage
    {
        PerformanceCounter[] ctr = new PerformanceCounter[0];
        string[] keys = new string[0];
        DateTime lastList = DateTime.MinValue;
        bool failed;

        public int Read()
        {
            if (failed) return -1;
            try
            {
                if ((DateTime.Now - lastList).TotalSeconds > 6) Refresh();
                Dictionary<string, double> sum = new Dictionary<string, double>();
                for (int i = 0; i < ctr.Length; i++)
                {
                    try
                    {
                        double v = ctr[i].NextValue();
                        double c; sum.TryGetValue(keys[i], out c);
                        sum[keys[i]] = c + v;
                    }
                    catch { }
                }
                double max = -1;
                foreach (double v in sum.Values) if (v > max) max = v;
                return max < 0 ? -1 : (int)Math.Round(Math.Min(100, max));
            }
            catch (Exception ex)
            {
                failed = true;
                Log.Write("GPU Engine (contadores) indispon\u00EDvel: " + ex.Message);
                return -1;
            }
        }

        void Refresh()
        {
            lastList = DateTime.Now;
            PerformanceCounterCategory cat = new PerformanceCounterCategory("GPU Engine");
            string[] inst = cat.GetInstanceNames();
            List<PerformanceCounter> l = new List<PerformanceCounter>();
            List<string> k = new List<string>();
            foreach (string n in inst)
            {
                if (l.Count >= 250) break;
                if (n.IndexOf("engtype_3D", StringComparison.OrdinalIgnoreCase) < 0) continue;
                int a = n.IndexOf("_luid_", StringComparison.Ordinal), b = n.IndexOf("_phys_", StringComparison.Ordinal);
                k.Add(a >= 0 && b > a ? n.Substring(a, b - a) : "x");
                l.Add(new PerformanceCounter("GPU Engine", "Utilization Percentage", n, true));
            }
            foreach (PerformanceCounter old in ctr) { try { old.Dispose(); } catch { } }
            ctr = l.ToArray(); keys = k.ToArray();
        }
    }

    public class HwMon
    {
        LibreHardwareMonitor.Hardware.Computer pc;
        public bool Ok;
        public int CpuTemp = -1, GpuTemp = -1, GpuLoad = -1;
        public int ControlCount;
        public string Error = "";
        List<LibreHardwareMonitor.Hardware.IControl> touched = new List<LibreHardwareMonitor.Hardware.IControl>();

        public bool FullMode;      // CPU + placa-mãe (precisa do driver PawnIO)
        public string GpuName = "";

        public bool Open(bool full)
        {
            try
            {
                Close();
                pc = new LibreHardwareMonitor.Hardware.Computer();
                pc.IsCpuEnabled = full;
                pc.IsGpuEnabled = true;          // GPU (AMD/NVIDIA/Intel) não precisa de driver extra
                pc.IsMotherboardEnabled = full;
                FullMode = full;
                pc.Open();
                Ok = true;
                Error = "";
                CountControls();
                return true;
            }
            catch (Exception ex)
            {
                Ok = false;
                Error = ex.Message;
                Log.Write("Sensores: falha ao abrir: " + ex);
                return false;
            }
        }

        public void Close()
        {
            try { if (pc != null) pc.Close(); } catch { }
            pc = null; Ok = false;
            CpuTemp = -1; GpuTemp = -1; GpuLoad = -1; ControlCount = 0;
        }

        static void Walk(LibreHardwareMonitor.Hardware.IHardware hw, Action<LibreHardwareMonitor.Hardware.IHardware> f)
        {
            f(hw);
            foreach (LibreHardwareMonitor.Hardware.IHardware s in hw.SubHardware) Walk(s, f);
        }

        void CountControls()
        {
            int n = 0;
            foreach (LibreHardwareMonitor.Hardware.IHardware top in pc.Hardware)
                Walk(top, delegate(LibreHardwareMonitor.Hardware.IHardware hw)
                {
                    foreach (LibreHardwareMonitor.Hardware.ISensor s in hw.Sensors)
                        if (s.SensorType == LibreHardwareMonitor.Hardware.SensorType.Control && s.Control != null) n++;
                });
            ControlCount = n;
        }

        class GpuCand { public string Name; public int Temp = -1, Load = -1; public bool Integrated; }

        public void Poll()
        {
            if (!Ok || pc == null) return;
            int pkg = -1, tctl = -1, coreMax = -1, anyCpu = -1;
            List<GpuCand> gpus = new List<GpuCand>();
            foreach (LibreHardwareMonitor.Hardware.IHardware top in pc.Hardware)
            {
                Walk(top, delegate(LibreHardwareMonitor.Hardware.IHardware hw)
                {
                    try { hw.Update(); } catch { return; }
                    bool cpu = hw.HardwareType == LibreHardwareMonitor.Hardware.HardwareType.Cpu;
                    bool gpuHw = hw.HardwareType == LibreHardwareMonitor.Hardware.HardwareType.GpuNvidia
                              || hw.HardwareType == LibreHardwareMonitor.Hardware.HardwareType.GpuAmd
                              || hw.HardwareType == LibreHardwareMonitor.Hardware.HardwareType.GpuIntel;
                    if (!cpu && !gpuHw) return;
                    GpuCand gc = null;
                    if (gpuHw)
                    {
                        gc = new GpuCand();
                        gc.Name = hw.Name ?? "";
                        gc.Integrated = gc.Name.EndsWith("Graphics", StringComparison.OrdinalIgnoreCase)
                                     || hw.HardwareType == LibreHardwareMonitor.Hardware.HardwareType.GpuIntel;
                        gpus.Add(gc);
                    }
                    foreach (LibreHardwareMonitor.Hardware.ISensor s in hw.Sensors)
                    {
                        if (!s.Value.HasValue) continue;
                        float v = s.Value.Value;
                        string n = s.Name ?? "";
                        if (s.SensorType == LibreHardwareMonitor.Hardware.SensorType.Temperature)
                        {
                            if (v < 1 || v > 149 || n.IndexOf("Distance", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                            int t = (int)Math.Round(v);
                            if (cpu)
                            {
                                if (n.IndexOf("Package", StringComparison.OrdinalIgnoreCase) >= 0) pkg = t;
                                else if (n.IndexOf("Tctl", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Tdie", StringComparison.OrdinalIgnoreCase) >= 0) { if (t > tctl) tctl = t; }
                                else if (n.IndexOf("Max", StringComparison.OrdinalIgnoreCase) >= 0) coreMax = t;
                                else if (t > anyCpu) anyCpu = t;
                            }
                            else if (gc != null && (n.IndexOf("Core", StringComparison.OrdinalIgnoreCase) >= 0 || gc.Temp < 0)) gc.Temp = t;
                        }
                        else if (gc != null && s.SensorType == LibreHardwareMonitor.Hardware.SensorType.Load
                                 && n.IndexOf("Core", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            gc.Load = (int)Math.Round(v);
                        }
                    }
                });
            }
            CpuTemp = pkg >= 0 ? pkg : (tctl >= 0 ? tctl : (coreMax >= 0 ? coreMax : anyCpu));

            // várias GPUs (ex.: Radeon dedicada + gráficos integrados): escolhe a dedicada / mais ativa
            GpuCand best = null; int bestScore = -1;
            foreach (GpuCand g in gpus)
            {
                int score = (g.Integrated ? 0 : 1000) + (g.Load > 0 ? g.Load : 0) + (g.Temp >= 0 ? 1 : 0);
                if (score > bestScore) { bestScore = score; best = g; }
            }
            if (best != null) { GpuTemp = best.Temp; GpuLoad = best.Load; GpuName = best.Name; }
            else { GpuTemp = -1; GpuLoad = -1; }
        }

        // Coloca TODOS os controles de ventoinha encontrados (placa-mãe, GPU...) na porcentagem pedida
        public string SetFans(int percent)
        {
            if (!Ok || pc == null) return "Ventoinhas: sensores desativados";
            int n = 0, fail = 0;
            foreach (LibreHardwareMonitor.Hardware.IHardware top in pc.Hardware)
                Walk(top, delegate(LibreHardwareMonitor.Hardware.IHardware hw)
                {
                    foreach (LibreHardwareMonitor.Hardware.ISensor s in hw.Sensors)
                    {
                        if (s.SensorType != LibreHardwareMonitor.Hardware.SensorType.Control || s.Control == null) continue;
                        try { s.Control.SetSoftware(percent); touched.Add(s.Control); n++; }
                        catch { fail++; }
                    }
                });
            if (n > 0) return "Ventoinhas: " + n + " controle(s) em " + percent + "%";
            if (fail > 0) return "Ventoinhas: falha ao controlar";
            return "Ventoinhas: nenhum controle compat\u00EDvel";
        }

        public void RestoreFans()
        {
            foreach (LibreHardwareMonitor.Hardware.IControl c in touched)
            {
                try { c.SetDefault(); } catch { }
            }
            touched.Clear();
        }
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  Atalhos de teclado globais
    // ══════════════════════════════════════════════════════════════════════════
    public static class HotkeyUtil
    {
        // modificadores: 1 Alt, 2 Ctrl, 4 Shift
        public static string Describe(int mods, int vk)
        {
            if (vk == 0) return "(nenhum)";
            List<string> p = new List<string>();
            if ((mods & 2) != 0) p.Add("Ctrl");
            if ((mods & 1) != 0) p.Add("Alt");
            if ((mods & 4) != 0) p.Add("Shift");
            Keys k = (Keys)vk;
            string name = k.ToString();
            if (vk >= 0x30 && vk <= 0x39) name = ((char)vk).ToString();
            p.Add(name);
            return string.Join(" + ", p.ToArray());
        }
    }

    public class HotkeyBox : TextBox
    {
        public int Mods, Vk;
        public event EventHandler Changed;

        public HotkeyBox()
        {
            ReadOnly = true;
            BackColor = SystemColors.Window;
            ShortcutsEnabled = false;
            Text = HotkeyUtil.Describe(0, 0);
        }

        public void SetKey(int mods, int vk)
        {
            Mods = mods; Vk = vk;
            Text = HotkeyUtil.Describe(mods, vk);
        }

        protected override bool IsInputKey(Keys keyData) { return (keyData & Keys.KeyCode) != Keys.Tab; }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            e.Handled = true; e.SuppressKeyPress = true;
            Keys k = e.KeyCode;
            if ((k == Keys.Back || k == Keys.Delete) && e.Modifiers == Keys.None)
            {
                SetKey(0, 0);
                if (Changed != null) Changed(this, EventArgs.Empty);
                return;
            }
            if (k == Keys.ControlKey || k == Keys.ShiftKey || k == Keys.Menu || k == Keys.LWin || k == Keys.RWin) return;
            int mods = (e.Control ? 2 : 0) | (e.Alt ? 1 : 0) | (e.Shift ? 4 : 0);
            if (mods == 0) return; // exige Ctrl, Alt ou Shift
            SetKey(mods, (int)k);
            if (Changed != null) Changed(this, EventArgs.Empty);
        }
    }

    public static class AppIcon
    {
        static Icon cached;
        public static Icon Get()
        {
            if (cached != null) return cached;
            try { cached = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            if (cached == null) cached = SystemIcons.Application;
            return cached;
        }
    }

    static class Native
    {
        [DllImport("user32.dll")] public static extern bool ReleaseCapture();
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr hWnd, int index);
        [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr hWnd, int index, int value);
        [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
    }


    // ══════════════════════════════════════════════════════════════════════════
    //  FPS via ETW (eventos de "Present" do próprio Windows) - sem programas de terceiros.
    //  Precisa de administrador. Conta os quadros apresentados por processo (DXGI = DX10/11/12, D3D9 = DX9).
    // ══════════════════════════════════════════════════════════════════════════
    public class EtwFps
    {
        public volatile string Status = "iniciando...";
        public volatile bool Running;

        const string SessionName = "PCMonitorHUD_FPS";
        static readonly Guid DxgiGuid = new Guid("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9");
        static readonly Guid D3D9Guid = new Guid("783ACA0A-790E-4D7F-8451-AA850511C6B9");
        static readonly long DxgiA, DxgiB, D3d9A, D3d9B;

        static EtwFps()
        {
            byte[] d = DxgiGuid.ToByteArray();
            DxgiA = BitConverter.ToInt64(d, 0); DxgiB = BitConverter.ToInt64(d, 8);
            d = D3D9Guid.ToByteArray();
            D3d9A = BitConverter.ToInt64(d, 0); D3d9B = BitConverter.ToInt64(d, 8);
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate void EventRecordCb(IntPtr rec);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern uint StartTrace(out ulong handle, string name, IntPtr props);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern uint ControlTrace(ulong handle, string name, IntPtr props, uint code);
        [DllImport("advapi32.dll")] static extern uint EnableTraceEx2(ulong handle, ref Guid provider, uint control, byte level, ulong matchAny, ulong matchAll, uint timeout, IntPtr parameters);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern ulong OpenTrace(IntPtr logfile);
        [DllImport("advapi32.dll")] static extern uint ProcessTrace(ulong[] handles, uint count, IntPtr start, IntPtr end);
        [DllImport("advapi32.dll")] static extern uint CloseTrace(ulong handle);

        EventRecordCb cb;
        Thread th;
        ulong session;
        volatile bool stop;
        readonly object lk = new object();
        readonly Dictionary<int, Queue<long>> frames = new Dictionary<int, Queue<long>>();
        readonly long freq = Stopwatch.Frequency;

        public void Start()
        {
            th = new Thread(Main2);
            th.IsBackground = true;
            th.Name = "ETW-FPS";
            th.Start();
        }

        public void Stop()
        {
            stop = true;
            try { StopSession(); } catch { }
        }

        // EVENT_TRACE_PROPERTIES montada à mão (layout x64): 120 bytes + nomes
        const int Total = 1144;
        static IntPtr MakeProps(bool forStart)
        {
            IntPtr p = Marshal.AllocHGlobal(Total);
            Marshal.Copy(new byte[Total], 0, p, Total);
            Marshal.WriteInt32(p, 0, Total);            // Wnode.BufferSize
            Marshal.WriteInt32(p, 40, 1);               // Wnode.ClientContext = 1 (relógio QPC)
            Marshal.WriteInt32(p, 44, 0x00020000);      // WNODE_FLAG_TRACED_GUID
            if (forStart)
            {
                Marshal.WriteInt32(p, 48, 64);          // BufferSize (KB)
                Marshal.WriteInt32(p, 52, 4);           // MinimumBuffers
                Marshal.WriteInt32(p, 56, 64);          // MaximumBuffers
                Marshal.WriteInt32(p, 64, 0x100);       // EVENT_TRACE_REAL_TIME_MODE
                Marshal.WriteInt32(p, 68, 1);           // FlushTimer (s)
            }
            Marshal.WriteInt32(p, 112, forStart ? 0 : 120 + 512); // LogFileNameOffset
            Marshal.WriteInt32(p, 116, 120);                      // LoggerNameOffset
            for (int i = 0; i < SessionName.Length; i++) Marshal.WriteInt16(p, 120 + 2 * i, (short)SessionName[i]);
            return p;
        }

        void StopSession()
        {
            IntPtr p = MakeProps(false);
            try { ControlTrace(0, SessionName, p, 1); } finally { Marshal.FreeHGlobal(p); }
        }

        void Main2()
        {
            try
            {
                if (IntPtr.Size != 8) { Status = "requer Windows 64 bits"; return; }

                IntPtr props = MakeProps(true);
                uint err = StartTrace(out session, SessionName, props);
                Marshal.FreeHGlobal(props);
                if (err == 183) // sessão antiga de uma execução anterior: encerra e recria
                {
                    StopSession();
                    props = MakeProps(true);
                    err = StartTrace(out session, SessionName, props);
                    Marshal.FreeHGlobal(props);
                }
                if (err != 0)
                {
                    Status = err == 5 ? "execute como Administrador" : "erro ETW " + err;
                    Log.Write("ETW StartTrace erro " + err);
                    return;
                }

                Guid g1 = DxgiGuid, g2 = D3D9Guid;
                uint e1 = EnableTraceEx2(session, ref g1, 1, 5, ulong.MaxValue, 0, 0, IntPtr.Zero);
                uint e2 = EnableTraceEx2(session, ref g2, 1, 5, ulong.MaxValue, 0, 0, IntPtr.Zero);
                if (e1 != 0 && e2 != 0)
                {
                    Status = "falha ao ativar eventos (" + e1 + ")";
                    Log.Write("ETW EnableTraceEx2 erros " + e1 + " / " + e2);
                    StopSession();
                    return;
                }

                // EVENT_TRACE_LOGFILEW (x64): 448 bytes
                IntPtr lf = Marshal.AllocHGlobal(448);
                Marshal.Copy(new byte[448], 0, lf, 448);
                IntPtr nm = Marshal.StringToHGlobalUni(SessionName);
                Marshal.WriteIntPtr(lf, 8, nm);                        // LoggerName
                Marshal.WriteInt32(lf, 28, 0x10001100);                // REAL_TIME | EVENT_RECORD | RAW_TIMESTAMP
                cb = new EventRecordCb(OnEvent);
                Marshal.WriteIntPtr(lf, 424, Marshal.GetFunctionPointerForDelegate(cb)); // EventRecordCallback

                ulong h = OpenTrace(lf);
                if (h == ulong.MaxValue)
                {
                    Status = "falha ao abrir o trace";
                    Log.Write("ETW OpenTrace falhou");
                    StopSession();
                    return;
                }

                Running = true;
                Status = "ok";
                Log.Write("ETW FPS ativo.");
                ProcessTrace(new ulong[] { h }, 1, IntPtr.Zero, IntPtr.Zero); // bloqueia até a sessão ser encerrada
                Running = false;
                CloseTrace(h);
                Marshal.FreeHGlobal(nm);
                Marshal.FreeHGlobal(lf);
                if (!stop) Status = "encerrado";
            }
            catch (Exception ex)
            {
                Running = false;
                Status = "indispon\u00EDvel";
                Log.Write("ETW falhou: " + ex.Message);
            }
        }

        // EVENT_RECORD (x64): ProcessId @12, TimeStamp @16, ProviderId @24, EventDescriptor.Id @40
        void OnEvent(IntPtr rec)
        {
            try
            {
                long a = Marshal.ReadInt64(rec, 24), b = Marshal.ReadInt64(rec, 32);
                int id = Marshal.ReadInt16(rec, 40) & 0xFFFF;
                bool hit = false;
                if (a == DxgiA && b == DxgiB) hit = (id == 42 || id == 45);   // Present_Start / PresentMultiplaneOverlay_Start
                else if (a == D3d9A && b == D3d9B) hit = (id == 1);           // D3D9 Present_Start
                if (!hit) return;

                int pid = Marshal.ReadInt32(rec, 12);
                long ts = Marshal.ReadInt64(rec, 16);
                long now = Stopwatch.GetTimestamp();
                if (Math.Abs(now - ts) > freq * 60) ts = now; // relógio inesperado: usa a hora de chegada

                lock (lk)
                {
                    Queue<long> q;
                    if (!frames.TryGetValue(pid, out q)) { q = new Queue<long>(); frames[pid] = q; }
                    q.Enqueue(ts);
                    while (q.Count > 0 && q.Peek() < ts - 2 * freq) q.Dequeue();
                }
            }
            catch { }
        }

        // FPS do processo = quadros na última 1 s (a partir do evento mais recente)
        public int GetFps(int pid)
        {
            lock (lk)
            {
                Queue<long> q;
                if (!frames.TryGetValue(pid, out q) || q.Count < 3) return -1;
                long[] arr = q.ToArray();
                long newest = arr[arr.Length - 1];
                if (Stopwatch.GetTimestamp() - newest > freq * 3 / 2) return -1; // parou de apresentar quadros
                long limit = newest - freq;
                int i = arr.Length - 1;
                while (i > 0 && arr[i - 1] >= limit) i--;
                int n = arr.Length - i;
                if (n < 2) return -1;
                double span = (arr[arr.Length - 1] - arr[i]) / (double)freq;
                if (span <= 0) return -1;
                return (int)Math.Round((n - 1) / span);
            }
        }

        public void Prune()
        {
            lock (lk)
            {
                long now = Stopwatch.GetTimestamp();
                List<int> dead = new List<int>();
                foreach (KeyValuePair<int, Queue<long>> kv in frames)
                    if (kv.Value.Count == 0 || now - kv.Value.ToArray()[kv.Value.Count - 1] > freq * 10) dead.Add(kv.Key);
                foreach (int k in dead) frames.Remove(k);
            }
        }
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  Coletor de métricas (thread de fundo)
    // ══════════════════════════════════════════════════════════════════════════
    public class Sampler
    {
        public volatile bool Enabled = true;
        public double CpuTotal;
        public double[] CpuCores = new double[0];
        public double RamUsedGB, RamTotalGB, RamPercent;
        public int GpuUsage = -1, GpuTemp = -1, GpuPower = -1;
        public string GpuName = "";
        public DiskInfo[] Disks = new DiskInfo[0];
        public double NetDown, NetUp;
        public int CpuTemp = -1;
        public ProcInfo[] TopProcs = new ProcInfo[0];
        public int Fps = -1;
        public string FpsHint = "";
        public string CleanMsg = "";
        public DateTime CleanMsgTime = DateTime.MinValue;

        volatile bool stop;
        volatile bool cleaning;
        Thread thread;
        Process nv;
        EtwFps etw = new EtwFps();
        Nvml nvml = new Nvml();
        HwMon hw = new HwMon();
        GpuEngineUsage gpuEng = new GpuEngineUsage();
        readonly object hwLock = new object();
        public string CpuTempHint = "";
        DateTime lastAutoClean = DateTime.MinValue;
        public string GpuHint = "";
        int lastFg;
        int ownPid = Process.GetCurrentProcess().Id;
        long pIdle, pKernel, pUser;
        bool havePrevCpu;
        long[] prevCoreIdle, prevCoreTotal;
        long prevRecv = -1, prevSent = -1;
        Stopwatch netWatch = new Stopwatch();
        NetworkInterface[] nics = new NetworkInterface[0];

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        class MEMORYSTATUSEX
        {
            public uint dwLength; public uint dwMemoryLoad;
            public ulong ullTotalPhys; public ulong ullAvailPhys;
            public ulong ullTotalPageFile; public ulong ullAvailPageFile;
            public ulong ullTotalVirtual; public ulong ullAvailVirtual; public ulong ullAvailExtendedVirtual;
            public MEMORYSTATUSEX() { dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX)); }
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        static extern bool GlobalMemoryStatusEx([In, Out] MEMORYSTATUSEX lpBuffer);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        [DllImport("ntdll.dll")] static extern int NtQuerySystemInformation(int cls, IntPtr buf, int len, out int ret);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("psapi.dll")] static extern bool EmptyWorkingSet(IntPtr h);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        static extern IntPtr OpenFileMapping(uint access, bool inherit, string name);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr MapViewOfFile(IntPtr hMap, uint access, uint hi, uint lo, UIntPtr bytes);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool UnmapViewOfFile(IntPtr p);

        public void Start()
        {
            try { etw.Start(); } catch (Exception ex) { Log.Write("etw.Start: " + ex.Message); }
            thread = new Thread(Run);
            thread.IsBackground = true;
            thread.Priority = ThreadPriority.BelowNormal;
            thread.Start();
        }

        public void Stop()
        {
            stop = true;
            try { etw.Stop(); } catch { }
            try { lock (hwLock) hw.Close(); } catch { }
            try { if (nv != null && !nv.HasExited) nv.Kill(); } catch { }
        }

        void Run()
        {
            try { RunInner(); }
            catch (Exception ex) { Log.Write("Sampler falhou: " + ex); }
        }

        void RunInner()
        {
            try { if (!nvml.Init()) StartNvidia(); } catch { StartNvidia(); }
            try { StartSensors(); } catch (Exception ex) { Log.Write("Sensores: " + ex.Message); }
            GpuHint = (nvml.Ok || nv != null || hw.Ok) ? "" : "sensores de GPU indispon\u00EDveis (veja o log)";
            int tick = 0;
            while (!stop)
            {
                if (Enabled)
                {
                    try { ReadCpu(); } catch { }
                    try { ReadRam(); } catch { }
                    try { CheckAutoRam(); } catch { }
                    try { ReadGpu(); } catch { }
                    if (tick % 2 == 0) { try { PollSensors(); } catch (Exception ex) { Log.Write("PollSensors: " + ex.Message); } }
                    try { ReadNet(tick); } catch { }
                    try { Fps = ReadFps(); } catch { Fps = -1; }
                    if (tick % 5 == 0) { try { ReadProcs(); } catch { } }
                    if (tick % 10 == 0) { try { ReadDisks(); } catch { } }
                    if (tick % 5 == 2) { try { ReadCpuTemp(); } catch { } }
                    if (tick == 3 && GpuName.Length == 0) { try { FallbackGpuName(); } catch { } }
                    tick++;
                }
                Thread.Sleep(1000);
            }
        }

        // CPU total: GetSystemTimes (direto do Windows, sem contadores que variam por idioma/PC)
        void ReadCpu()
        {
            long i, k, u;
            if (GetSystemTimes(out i, out k, out u))
            {
                if (havePrevCpu)
                {
                    long dIdle = i - pIdle, dTotal = (k - pKernel) + (u - pUser); // kernel já inclui idle
                    if (dTotal > 0) CpuTotal = Math.Round(Math.Max(0, Math.Min(100, (dTotal - dIdle) * 100.0 / dTotal)), 1);
                }
                pIdle = i; pKernel = k; pUser = u; havePrevCpu = true;
            }
            try { ReadCores(); } catch { }
        }

        // Por núcleo: NtQuerySystemInformation(SystemProcessorPerformanceInformation)
        void ReadCores()
        {
            int n = Environment.ProcessorCount;
            int cap = n * 64;
            IntPtr buf = Marshal.AllocHGlobal(cap);
            try
            {
                int ret;
                if (NtQuerySystemInformation(8, buf, cap, out ret) != 0) return;
                int per = ret / n;
                if (per < 24) return;
                int cnt = Math.Min(n, 32);
                bool init = prevCoreIdle != null && prevCoreIdle.Length == cnt;
                if (!init) { prevCoreIdle = new long[cnt]; prevCoreTotal = new long[cnt]; }
                double[] a = new double[cnt];
                for (int c = 0; c < cnt; c++)
                {
                    long idle = Marshal.ReadInt64(buf, c * per);
                    long total = Marshal.ReadInt64(buf, c * per + 8) + Marshal.ReadInt64(buf, c * per + 16);
                    if (init)
                    {
                        long dI = idle - prevCoreIdle[c], dT = total - prevCoreTotal[c];
                        a[c] = dT > 0 ? Math.Round(Math.Max(0, Math.Min(100, (dT - dI) * 100.0 / dT)), 1) : 0;
                    }
                    prevCoreIdle[c] = idle; prevCoreTotal[c] = total;
                }
                if (init) CpuCores = a;
            }
            finally { Marshal.FreeHGlobal(buf); }
        }

        void ReadRam()
        {
            MEMORYSTATUSEX m = new MEMORYSTATUSEX();
            if (!GlobalMemoryStatusEx(m)) return;
            double total = m.ullTotalPhys / 1073741824.0;
            double used = (m.ullTotalPhys - m.ullAvailPhys) / 1073741824.0;
            RamTotalGB = Math.Round(total, 1);
            RamUsedGB = Math.Round(used, 1);
            RamPercent = total > 0 ? Math.Round(used / total * 100, 1) : 0;
        }

        double AvailMB()
        {
            MEMORYSTATUSEX m = new MEMORYSTATUSEX();
            GlobalMemoryStatusEx(m);
            return m.ullAvailPhys / 1048576.0;
        }

        static string FindSmi()
        {
            string[] c = new string[] {
                Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "NVIDIA Corporation\\NVSMI\\nvidia-smi.exe") };
            foreach (string p in c) if (File.Exists(p)) return p;
            return "nvidia-smi";
        }

        void ReadGpu()
        {
            if (nvml.Ok)
            {
                nvml.Poll();
                GpuUsage = nvml.Usage; GpuTemp = nvml.Temp; GpuPower = nvml.Power;
                if (nvml.Name.Length > 0) GpuName = nvml.Name;
                return;
            }
            // sem NVIDIA: se os sensores ainda não deram o uso da GPU, tenta os contadores do Windows
            if (GpuUsage < 0)
            {
                int u = gpuEng.Read();
                if (u >= 0) GpuUsage = u;
            }
        }

        void CheckAutoRam()
        {
            if (!AppSettings.AutoRam) return;
            if (RamPercent < AppSettings.AutoRamLimit) return;
            if ((DateTime.Now - lastAutoClean).TotalMinutes < AppSettings.AutoRamCooldown) return;
            lastAutoClean = DateTime.Now;
            CleanRam(true);
        }

        public string SetGpuFans(int pct)
        {
            if (!nvml.Ok) return "GPU: driver NVIDIA (NVML) n\u00E3o encontrado";
            return nvml.SetFans(pct);
        }

        public void RestoreGpuFans() { nvml.RestoreFans(); }

        void StartNvidia()
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(FindSmi(),
                    "--query-gpu=utilization.gpu,temperature.gpu,power.draw,name --format=csv,noheader,nounits -lms 1500");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                nv = Process.Start(psi);
                nv.OutputDataReceived += OnNvLine;
                nv.BeginOutputReadLine();
            }
            catch { nv = null; }
        }

        void OnNvLine(object sender, DataReceivedEventArgs e)
        {
            try { ParseNv(e.Data); } catch { }
        }

        void ParseNv(string data)
        {
            if (data == null || !Enabled) return;
            string[] p = data.Split(',');
            if (p.Length < 4) return;
            int u, t; double w;
            if (int.TryParse(p[0].Trim(), out u)) GpuUsage = u;
            if (int.TryParse(p[1].Trim(), out t)) GpuTemp = t;
            if (double.TryParse(p[2].Trim(), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out w)) GpuPower = (int)Math.Round(w);
            GpuName = p[3].Trim();
        }

        void FallbackGpuName()
        {
            using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Name FROM Win32_VideoController"))
            {
                foreach (ManagementObject o in s.Get()) { GpuName = Convert.ToString(o["Name"]); o.Dispose(); break; }
            }
        }

        void ReadDisks()
        {
            List<DiskInfo> l = new List<DiskInfo>();
            foreach (DriveInfo d in DriveInfo.GetDrives())
            {
                try
                {
                    if (d.DriveType == DriveType.Fixed && d.IsReady)
                    {
                        double total = d.TotalSize, free = d.TotalFreeSpace, used = total - free;
                        DiskInfo di = new DiskInfo();
                        di.Letter = d.Name.TrimEnd('\\');
                        di.Pct = total > 0 ? Math.Round(used / total * 100, 1) : 0;
                        di.UsedGB = Math.Round(used / 1073741824.0, 1);
                        di.TotalGB = Math.Round(total / 1073741824.0, 1);
                        l.Add(di);
                    }
                }
                catch { }
            }
            Disks = l.ToArray();
        }

        void ReadNet(int tick)
        {
            if (tick % 10 == 0 || nics.Length == 0)
            {
                List<NetworkInterface> l = new List<NetworkInterface>();
                foreach (NetworkInterface n in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback) l.Add(n);
                }
                nics = l.ToArray();
            }
            long r = 0, s = 0;
            foreach (NetworkInterface n in nics)
            {
                try { IPv4InterfaceStatistics st = n.GetIPv4Statistics(); r += st.BytesReceived; s += st.BytesSent; } catch { }
            }
            double el = netWatch.Elapsed.TotalSeconds;
            if (prevRecv >= 0 && el > 0)
            {
                NetDown = Math.Max(0, (r - prevRecv) / el);
                NetUp = Math.Max(0, (s - prevSent) / el);
            }
            prevRecv = r; prevSent = s;
            netWatch.Reset(); netWatch.Start();
        }

        // ── Sensores avançados (LibreHardwareMonitorLib embutida + driver PawnIO) ──
        void StartSensors()
        {
            lock (hwLock)
            {
                // GPU sempre (AMD/NVIDIA/Intel); CPU e placa-mãe só se o driver estiver instalado e a opção ligada
                bool full = AppSettings.UseSensors && PawnIo.Installed();
                hw.Open(full);
            }
        }

        public void RestartSensors()
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                try { StartSensors(); } catch (Exception ex) { Log.Write("RestartSensors: " + ex.Message); }
            });
        }

        public void StopSensors() { lock (hwLock) hw.Close(); }

        void PollSensors()
        {
            lock (hwLock)
            {
                if (!hw.Ok) return;
                hw.Poll();
                if (hw.CpuTemp >= 0) { CpuTemp = hw.CpuTemp; CpuTempHint = ""; }
                if (!nvml.Ok)
                {
                    if (hw.GpuName.Length > 0) GpuName = hw.GpuName;
                    if (hw.GpuLoad >= 0) GpuUsage = hw.GpuLoad;
                    if (hw.GpuTemp >= 0) { GpuTemp = hw.GpuTemp; GpuHint = ""; }
                    else GpuHint = "sem leitura de temperatura nesta GPU";
                }
            }
        }

        public string SetBoardFans(int pct)
        {
            lock (hwLock)
            {
                if (!hw.Ok) return PawnIo.Installed() ? "Ventoinhas: sensores desativados" : "Ventoinhas: driver de sensores ausente";
                return hw.SetFans(pct);
            }
        }

        public void RestoreBoardFans() { lock (hwLock) hw.RestoreFans(); }

        string ComputeTempHint()
        {
            if (!AppSettings.UseSensors) return "sensores desligados (\u2699 > Sensores)";
            if (!PawnIo.Installed()) return "driver n\u00E3o instalado (\u2699 > Sensores)";
            if (!hw.Ok) return "falha ao abrir sensores (veja o log)";
            return "sem leitura nesta CPU";
        }

        public string SensorStatus()
        {
            bool inst = PawnIo.Installed();
            string t = CpuTemp >= 0 ? CpuTemp + " \u00B0C" : "sem leitura";
            return "Driver PawnIO: " + (inst ? "instalado" : "N\u00C3O instalado") +
                   "\nSensores: " + (hw.Ok ? (hw.FullMode ? "ativos (CPU + placa-m\u00E3e + GPU)" : "ativos (s\u00F3 GPU)") : "inativos") +
                   "\nGPU: " + (GpuName.Length > 0 ? GpuName : "n\u00E3o detectada") + (GpuTemp >= 0 ? "  " + GpuTemp + " \u00B0C" : "") +
                   "\nTemperatura da CPU: " + t +
                   "\nControles de ventoinha encontrados: " + hw.ControlCount;
        }

        void ReadCpuTemp()
        {
            if (hw.Ok && hw.CpuTemp >= 0) return;   // já vem do sensor avançado
            int t = -1;
            string[] scopes = new string[] { "root\\LibreHardwareMonitor", "root\\OpenHardwareMonitor" };
            foreach (string sc in scopes)
            {
                try
                {
                    using (ManagementObjectSearcher s = new ManagementObjectSearcher(sc,
                        "SELECT Value FROM Sensor WHERE SensorType='Temperature' AND Name LIKE '%CPU%'"))
                    {
                        foreach (ManagementObject o in s.Get())
                        {
                            float v = Convert.ToSingle(o["Value"]);
                            o.Dispose();
                            if (v > 0 && v < 150) { t = (int)Math.Round(v); break; }
                        }
                    }
                }
                catch { }
                if (t > 0) break;
            }
            if (t < 0)
            {
                try
                {
                    using (ManagementObjectSearcher s = new ManagementObjectSearcher("root\\WMI",
                        "SELECT CurrentTemperature FROM MSAcpi_ThermalZoneTemperature"))
                    {
                        foreach (ManagementObject o in s.Get())
                        {
                            double c = Convert.ToDouble(o["CurrentTemperature"]) / 10.0 - 273.15;
                            o.Dispose();
                            if (c > 0 && c < 150) { t = (int)Math.Round(c); break; }
                        }
                    }
                }
                catch { }
            }
            CpuTemp = t;
            CpuTempHint = t >= 0 ? "" : ComputeTempHint();
        }

        void ReadProcs()
        {
            Dictionary<string, double> d = new Dictionary<string, double>();
            foreach (Process p in Process.GetProcesses())
            {
                try
                {
                    if (p.Id > 4)
                    {
                        string n = p.ProcessName;
                        double cur; d.TryGetValue(n, out cur);
                        d[n] = cur + p.WorkingSet64 / 1048576.0;
                    }
                }
                catch { }
                finally { p.Dispose(); }
            }
            List<ProcInfo> l = new List<ProcInfo>();
            foreach (KeyValuePair<string, double> kv in d)
            {
                ProcInfo pi = new ProcInfo(); pi.Name = kv.Key; pi.MemMB = Math.Round(kv.Value); l.Add(pi);
            }
            l.Sort(delegate(ProcInfo a, ProcInfo b) { return b.MemMB.CompareTo(a.MemMB); });
            int cnt = Math.Min(5, l.Count);
            ProcInfo[] res = new ProcInfo[cnt];
            l.CopyTo(0, res, 0, cnt);
            TopProcs = res;
        }

        // FPS: 1º ETW (nativo do Windows, processo em primeiro plano); 2º RTSS, se estiver aberto
        int ReadFps()
        {
            int fps = -1;
            if (etw.Running)
            {
                uint pid;
                GetWindowThreadProcessId(GetForegroundWindow(), out pid);
                int p = (int)pid;
                if (p == 0 || p == ownPid) p = lastFg; else lastFg = p; // nosso HUD/configurações em foco: mantém o último app
                if (p != 0) fps = etw.GetFps(p);
                etw.Prune();
            }
            if (fps <= 0)
            {
                try { int r = ReadRtss(); if (r > 0) fps = r; } catch { }
            }
            if (fps > 0) FpsHint = "";
            else if (etw.Running) FpsHint = "Abra um jogo (DirectX) para ver o FPS";
            else FpsHint = "FPS: " + etw.Status;
            return fps;
        }

        int ReadRtss()
        {
            IntPtr hMap = OpenFileMapping(0x0004, false, "RTSSSharedMemoryV2");
            if (hMap == IntPtr.Zero) return -1;
            IntPtr p = MapViewOfFile(hMap, 0x0004, 0, 0, UIntPtr.Zero);
            if (p == IntPtr.Zero) { CloseHandle(hMap); return -1; }
            int fps = -1;
            try
            {
                int sig = Marshal.ReadInt32(p, 0);
                if (sig != 0x52545353) return -1; // 'RTSS'
                int ver = Marshal.ReadInt32(p, 4);
                int entrySize = Marshal.ReadInt32(p, 8);
                int arrOff = Marshal.ReadInt32(p, 12);
                int arrSize = Marshal.ReadInt32(p, 16);
                if (ver < 0x00020000 || entrySize < 280 || arrSize <= 0 || arrSize > 256) return -1;
                for (int i = 0; i < arrSize; i++)
                {
                    IntPtr e = new IntPtr(p.ToInt64() + arrOff + (long)i * entrySize);
                    int pid = Marshal.ReadInt32(e, 0);
                    if (pid == 0) continue;
                    uint t0 = (uint)Marshal.ReadInt32(e, 268);
                    uint t1 = (uint)Marshal.ReadInt32(e, 272);
                    uint frames = (uint)Marshal.ReadInt32(e, 276);
                    uint frameTimeUs = (uint)Marshal.ReadInt32(e, 280);
                    int f = -1;
                    if (t1 > t0 && frames > 0) f = (int)Math.Round(1000.0 * frames / (t1 - t0));
                    else if (frameTimeUs > 0) f = (int)Math.Round(1000000.0 / frameTimeUs);
                    if (f > fps) fps = f;
                }
            }
            finally { UnmapViewOfFile(p); CloseHandle(hMap); }
            return fps;
        }

        public void CleanRamAsync() { CleanRam(false); }

        void CleanRam(bool auto)
        {
            if (cleaning) return;
            cleaning = true;
            uint fgp; GetWindowThreadProcessId(GetForegroundWindow(), out fgp);
            int fg = (int)fgp, keepPid = lastFg; // nunca limpa o programa em primeiro plano (o jogo)
            Thread th = new Thread(delegate()
            {
                try
                {
                    double before = AvailMB();
                    int cleaned = 0;
                    foreach (Process p in Process.GetProcesses())
                    {
                        try
                        {
                            if (p.Id > 4 && p.Id != fg && p.Id != keepPid && p.Id != ownPid)
                            {
                                IntPtr h = OpenProcess(0x0500, false, p.Id);
                                if (h != IntPtr.Zero) { EmptyWorkingSet(h); CloseHandle(h); cleaned++; }
                            }
                        }
                        catch { }
                        finally { p.Dispose(); }
                    }
                    Thread.Sleep(300);
                    double freed = Math.Max(0, AvailMB() - before);
                    CleanMsg = (auto ? "Auto: " : "") + string.Format("RAM liberada: {0:N0} MB ({1} proc.)", freed, cleaned);
                }
                catch { CleanMsg = "Memoria otimizada!"; }
                CleanMsgTime = DateTime.Now;
                cleaning = false;
            });
            th.IsBackground = true;
            th.Priority = ThreadPriority.BelowNormal;
            th.Start();
        }
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  Janela do HUD
    // ══════════════════════════════════════════════════════════════════════════
    public class HudForm : Form
    {
        // ── Tema (edite as cores aqui: FromArgb(opacidade, R, G, B)) ──
        static readonly Color BgDark = Color.FromArgb(235, 16, 20, 28);
        static readonly Color Border = Color.FromArgb(180, 50, 65, 85);
        static readonly Color TextC = Color.FromArgb(255, 225, 230, 240);
        static Color Pick(int i) { return AppSettings.SingleColor ? AppSettings.Colors[5] : AppSettings.Colors[i]; }
        static Color TextDim { get { return AppSettings.Colors[4]; } }
        static Color Good { get { return Pick(0); } }
        static Color Accent { get { return Pick(1); } }
        static Color Warn { get { return Pick(2); } }
        static Color Crit { get { return Pick(3); } }
        static readonly Color BarBg = Color.FromArgb(130, 35, 42, 58);
        static readonly Color HeaderBg = Color.FromArgb(220, 28, 34, 48);
        static readonly Color CloseC = Color.FromArgb(255, 255, 75, 95);
        static readonly Color MinimizeC = Color.FromArgb(255, 255, 200, 50);
        static readonly Color MsgBg = Color.FromArgb(210, 0, 60, 40);

        // ── Barra superior (Modo Jogo) ──
        const int TopBarWidth = 740;
        const int TopBarHeight = 28;
        const int TopBarY = 0;
        const bool MinimizeToTop = true;

        Font fTitle = new Font("Segoe UI", 11, FontStyle.Bold);
        Font fSection = new Font("Segoe UI Semibold", 9.5f, FontStyle.Bold);
        Font fIcon = new Font("Segoe UI Symbol", 9.5f);
        Font fIconSm = new Font("Segoe UI Symbol", 8.5f);
        Font fNormal = new Font("Segoe UI", 8.5f);
        Font fSmall = new Font("Segoe UI", 7.5f);
        Font fMono = new Font("Consolas", 8);
        Font fMonoSm = new Font("Consolas", 7.5f);
        Font fCompact = new Font("Consolas", 9, FontStyle.Bold);
        Font fCompactLabel = new Font("Consolas", 8);

        StringFormat sfRight = new StringFormat();
        Dictionary<int, SolidBrush> brushes = new Dictionary<int, SolidBrush>();
        Dictionary<string, Pen> pens = new Dictionary<string, Pen>();

        Dictionary<string, bool> sections = new Dictionary<string, bool>();
        Dictionary<string, RectangleF> hit = new Dictionary<string, RectangleF>();

        Sampler mon = new Sampler();
        System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        NotifyIcon tray;
        ToolStripMenuItem trayGameMode;
        ToolStripMenuItem trayTopMost;

        bool compact;
        Point fullLoc;
        Size fullSize;
        bool hasFull;
        float contentHeight;
        float compactNeed = 740;
        int appliedH;
        SettingsForm dlg;
        ToolStripMenuItem trayGame;
        bool gameBusy;
        string toast = "";
        DateTime toastUntil = DateTime.MinValue;
        bool watchClean;
        DateTime cleanAsked = DateTime.MinValue;
        public string HotkeyStatus = "";
        string[] gameLines = new string[0];
        DateTime gameTime = DateTime.MinValue;
        float cx, cy = 5;

        public HudForm()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            DoubleBuffered = true;

            sfRight.Alignment = StringAlignment.Far;
            sfRight.FormatFlags = StringFormatFlags.NoWrap;
            foreach (string k in new string[] { "CPU", "RAM", "GPU", "Disk", "Network", "Temp", "Procs" }) sections[k] = true;

            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            Text = "PC Monitor HUD";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Location = new Point(wa.Width - 310, 60);
            Size = new Size(300, 720);
            MinimumSize = new Size(260, 200);
            TopMost = true;
            ShowInTaskbar = true;
            BackColor = Color.FromArgb(16, 20, 28);
            Icon = AppIcon.Get();

            BuildTray();
            ApplySettings();

            timer.Interval = 1000;
            timer.Tick += OnTick;
        }

        // Não rouba o foco do jogo ao ser clicado ou exibido
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x08000000;                       // WS_EX_NOACTIVATE
                if (compact && AppSettings.ClickThroughBar) cp.ExStyle |= 0x20 | 0x80000; // click-through
                return cp;
            }
        }

        public void ApplySettings()
        {
            Opacity = (compact ? AppSettings.OpacityBar : AppSettings.OpacityFull) / 100.0;
            foreach (SolidBrush b in brushes.Values) b.Dispose();
            brushes.Clear();
            foreach (Pen p in pens.Values) p.Dispose();
            pens.Clear();
            ApplyClickThrough();
            RegisterHotkeys();
            Invalidate();
        }

        void ApplyClickThrough()
        {
            if (!IsHandleCreated) return;
            try
            {
                int ex = Native.GetWindowLong(Handle, -20);
                if (compact && AppSettings.ClickThroughBar) ex |= 0x20 | 0x80000; else ex &= ~0x20;
                Native.SetWindowLong(Handle, -20, ex);
            }
            catch { }
        }

        public Sampler Mon { get { return mon; } }

        // ── Atalhos globais ──
        public void RegisterHotkeys()
        {
            if (!IsHandleCreated) return;
            List<string> bad = new List<string>();
            try
            {
                for (int i = 0; i < 4; i++)
                {
                    Native.UnregisterHotKey(Handle, i + 1);
                    if (AppSettings.HkKeys[i] != 0 &&
                        !Native.RegisterHotKey(Handle, i + 1, (uint)(AppSettings.HkMods[i] | 0x4000), (uint)AppSettings.HkKeys[i]))
                        bad.Add(HotkeyUtil.Describe(AppSettings.HkMods[i], AppSettings.HkKeys[i]));
                }
            }
            catch (Exception ex) { Log.Write("Atalhos: " + ex.Message); HotkeyStatus = "Atalhos indispon\u00EDveis neste sistema"; return; }
            HotkeyStatus = bad.Count == 0 ? "" : "N\u00E3o foi poss\u00EDvel usar (j\u00E1 em uso por outro programa): " + string.Join("; ", bad.ToArray());
        }

        void HandleHotkey(int id)
        {
            switch (id)
            {
                case 1: ToggleGame(); break;
                case 2: CleanRamToast(); break;
                case 3: ToggleVisible(); break;
                case 4: ToggleCompact(); break;
            }
        }

        public void ShowToast(string t)
        {
            if (InvokeRequired)
            {
                try { BeginInvoke(new MethodInvoker(delegate { ShowToast(t); })); } catch { }
                return;
            }
            toast = t; toastUntil = DateTime.Now.AddSeconds(4);
            Invalidate();
        }

        public void CleanRamToast()
        {
            cleanAsked = DateTime.Now; watchClean = true;
            mon.CleanRamAsync();
        }

        // ── Driver de sensores (PawnIO) ──
        void AskSensorDriver()
        {
            try
            {
                if (AppSettings.SensorPrompted || !AppSettings.UseSensors || PawnIo.Installed()) return;
                AppSettings.SensorPrompted = true;
                AppSettings.Save();
                DialogResult r = MessageBox.Show(
                    "Para mostrar a temperatura do processador (e controlar as ventoinhas da placa-m\u00E3e), o Windows exige um driver.\n\n" +
                    "O PC Monitor HUD j\u00E1 traz esse driver dentro dele (PawnIO, assinado, o mesmo usado por programas como o LibreHardwareMonitor). " +
                    "Instalar agora?\n\nVoc\u00EA pode desinstalar quando quiser em Configura\u00E7\u00F5es > Sensores. " +
                    "Se um jogo com anti-cheat reclamar do driver, desinstale-o por l\u00E1.",
                    "Instalar driver de sensores?", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (r == DialogResult.Yes) InstallSensorDriver();
            }
            catch (Exception ex) { Log.Write("AskSensorDriver: " + ex.Message); }
        }

        public void InstallSensorDriver()
        {
            ShowToast("Instalando driver de sensores...");
            ThreadPool.QueueUserWorkItem(delegate
            {
                string err = "";
                try { err = PawnIo.Install(); } catch (Exception ex) { err = ex.Message; }
                if (err.Length == 0) { mon.RestartSensors(); ShowToast("Driver instalado. Lendo sensores..."); }
                else ShowToast("Falha ao instalar o driver: " + err);
            });
        }

        public void UninstallSensorDriver()
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                string err = "";
                try { mon.StopSensors(); err = PawnIo.Uninstall(); } catch (Exception ex) { err = ex.Message; }
                ShowToast(err.Length == 0 ? "Driver desinstalado." : "Falha ao desinstalar: " + err);
            });
        }

        // MODO GAMER (liga/desliga) - roda em segundo plano para não travar a janela
        public void ToggleGame()
        {
            if (gameBusy) return;
            gameBusy = true;
            bool enable = !GameMode.On;
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<string> lines = new List<string>();
                try { lines = enable ? GameMode.Enable(mon) : GameMode.Disable(mon); }
                catch (Exception ex) { lines.Add("Erro (veja o PCMonitorHUD.log)"); Log.Write("GameMode: " + ex); }
                List<string> all = new List<string>();
                all.Add(enable ? "MODO GAMER LIGADO" : "Modo Gamer desligado");
                all.AddRange(lines);
                Log.Write(string.Join(" | ", all.ToArray()));
                gameLines = all.ToArray();
                gameTime = DateTime.Now;
                gameBusy = false;
                ShowToast(all[0]);
                try
                {
                    BeginInvoke(new MethodInvoker(delegate
                    {
                        trayGame.Text = GameMode.On ? "Modo Gamer: DESLIGAR \u2713" : "Modo Gamer: ligar";
                        try { tray.ShowBalloonTip(4000, "Modo Gamer", string.Join("\n", all.ToArray()), ToolTipIcon.Info); } catch { }
                        Invalidate();
                    }));
                }
                catch { }
            });
        }

        void OpenSettings()
        {
            if (dlg != null && !dlg.IsDisposed) { dlg.Activate(); return; }
            dlg = new SettingsForm(this);
            dlg.Show();
        }

        // ── Bandeja ──
        void BuildTray()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            ToolStripMenuItem cfg = new ToolStripMenuItem("Configura\u00E7\u00F5es (cores e transpar\u00EAncia)...");
            cfg.Click += delegate { OpenSettings(); };
            trayGame = new ToolStripMenuItem("Modo Gamer: ligar");
            trayGame.Click += delegate { ToggleGame(); };
            ToolStripMenuItem show = new ToolStripMenuItem("Exibir / Ocultar");
            show.Click += delegate { ToggleVisible(); };
            trayTopMost = new ToolStripMenuItem("Sempre no Topo \u2713");
            trayTopMost.Click += delegate
            {
                TopMost = !TopMost;
                trayTopMost.Text = TopMost ? "Sempre no Topo \u2713" : "Sempre no Topo";
            };
            trayGameMode = new ToolStripMenuItem("Modo Jogo (Barra Superior)");
            trayGameMode.Click += delegate { ToggleCompact(); };
            ToolStripMenuItem clean = new ToolStripMenuItem("Liberar Mem\u00F3ria RAM");
            clean.Click += delegate { CleanRamToast(); };
            ToolStripMenuItem exit = new ToolStripMenuItem("Sair");
            exit.Click += delegate { Close(); };
            menu.Items.Add(trayGame);
            menu.Items.Add(cfg);
            menu.Items.Add(show);
            menu.Items.Add(trayTopMost);
            menu.Items.Add(trayGameMode);
            menu.Items.Add(clean);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(exit);

            ContextMenuStrip = menu; // clique direito no próprio HUD também abre o menu
            tray = new NotifyIcon();
            tray.Text = "PC Monitor HUD";
            tray.Icon = AppIcon.Get();
            tray.ContextMenuStrip = menu;
            tray.Visible = true;
            tray.DoubleClick += delegate { ToggleVisible(); };
        }

        public void BringUp()
        {
            if (InvokeRequired) { BeginInvoke(new MethodInvoker(BringUp)); return; }
            if (!Visible) Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            if (!wa.IntersectsWith(Bounds)) Location = new Point(wa.Width - 310, 60); // estava fora da tela
            BringToFront();
            Activate();
        }

        void ToggleVisible()
        {
            if (Visible) Hide(); else { Show(); BringToFront(); }
        }

        void ToggleCompact()
        {
            compact = !compact;
            Rectangle screen = Screen.PrimaryScreen.WorkingArea;
            if (compact)
            {
                fullLoc = Location; fullSize = Size; hasFull = true;
                MinimumSize = new Size(200, TopBarHeight);
                SetBounds((screen.Width - TopBarWidth) / 2, TopBarY, TopBarWidth, TopBarHeight);
                trayGameMode.Text = "Modo Jogo (Barra Superior) \u2713";
            }
            else
            {
                MinimumSize = new Size(260, 200);
                if (hasFull) { Location = fullLoc; Size = fullSize; }
                else SetBounds(screen.Width - 310, 60, 300, 720);
                trayGameMode.Text = "Modo Jogo (Barra Superior)";
            }
            ApplySettings();
            if (!Visible) Show();
            BringToFront();
            Invalidate();
        }

        // ── Ciclo de vida ──
        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            try { mon.Start(); } catch (Exception ex) { Log.Write("mon.Start falhou: " + ex); }
            try { ApplySettings(); } catch (Exception ex) { Log.Write("ApplySettings falhou: " + ex.Message); }
            timer.Start();
            Log.Write("Janela aberta.");
            try { BeginInvoke(new MethodInvoker(AskSensorDriver)); } catch { }
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            mon.Enabled = Visible; // oculto = não coleta nada
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            Log.Write("Janela fechando. Motivo: " + e.CloseReason);
            try { if (GameMode.On) GameMode.Disable(mon); } catch { } // restaura energia e ventoinhas ao sair
            try { for (int i = 1; i <= 4; i++) Native.UnregisterHotKey(Handle, i); } catch { }
            timer.Stop();
            mon.Stop();
            tray.Visible = false;
            tray.Dispose();
            base.OnFormClosing(e);
        }

        void OnTick(object sender, EventArgs e)
        {
            if (watchClean && mon.CleanMsgTime > cleanAsked) { watchClean = false; ShowToast(mon.CleanMsg); }
            if (!Visible) return;
            // Reafirma "sempre por cima" (jogos podem tomar o topo da pilha de janelas)
            if (TopMost && IsHandleCreated) Native.SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 | 0x0040);
            Invalidate();
            if (compact)
            {
                int need = (int)compactNeed;
                if (need >= 200 && (need > Width || Width - need > 40))
                    SetBounds(Left + (Width - need) / 2, Top, need, TopBarHeight);
            }
            else
            {
                int maxH = Screen.PrimaryScreen.WorkingArea.Height - 40;
                int target = (int)Math.Min(contentHeight, maxH);
                if (target > 100 && Math.Abs(target - appliedH) > 1)
                {
                    appliedH = target;
                    Height = target;
                }
            }
        }

        // ── Redimensionar pelas bordas (nativo) ──
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == 0x0312) { HandleHotkey(m.WParam.ToInt32()); return; } // WM_HOTKEY
            if (m.Msg == 0x84 && !compact && m.Result.ToInt64() == 1)
            {
                long lp = m.LParam.ToInt64();
                Point pt = PointToClient(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)));
                const int E = 6;
                bool l = pt.X <= E, r = pt.X >= ClientSize.Width - E;
                bool t = pt.Y <= E, b = pt.Y >= ClientSize.Height - E;
                if (t && l) m.Result = (IntPtr)13;
                else if (t && r) m.Result = (IntPtr)14;
                else if (b && l) m.Result = (IntPtr)16;
                else if (b && r) m.Result = (IntPtr)17;
                else if (l) m.Result = (IntPtr)10;
                else if (r) m.Result = (IntPtr)11;
                else if (t) m.Result = (IntPtr)12;
                else if (b) m.Result = (IntPtr)15;
            }
        }

        // ── Cliques e arrastar ──
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;

            string hitKey = null;
            foreach (KeyValuePair<string, RectangleF> kv in hit)
            {
                if (kv.Value.Contains(e.X, e.Y)) { hitKey = kv.Key; break; }
            }
            if (hitKey != null)
            {
                switch (hitKey)
                {
                    case "_close": Close(); return;
                    case "_minimize": if (MinimizeToTop) ToggleCompact(); else Hide(); return;
                    case "_settings": OpenSettings(); return;
                    case "_game": ToggleGame(); return;
                    case "_ram_clean": CleanRamToast(); return;
                    case "_toggle_compact": ToggleCompact(); return;
                    default:
                        if (sections.ContainsKey(hitKey)) { sections[hitKey] = !sections[hitKey]; Invalidate(); }
                        return;
                }
            }
            Native.ReleaseCapture();
            Native.SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero); // arrasta pelo próprio Windows
        }

        // ── Helpers de desenho (com cache) ──
        SolidBrush B(Color c)
        {
            int k = c.ToArgb();
            SolidBrush b;
            if (!brushes.TryGetValue(k, out b)) { b = new SolidBrush(c); brushes[k] = b; }
            return b;
        }

        Pen P(Color c, int w)
        {
            string k = c.ToArgb() + "_" + w;
            Pen p;
            if (!pens.TryGetValue(k, out p)) { p = new Pen(c, w); pens[k] = p; }
            return p;
        }

        static string Speed(double b)
        {
            if (b < 1024) return string.Format("{0:N0} B/s", b);
            if (b < 1048576) return string.Format("{0:N1} KB/s", b / 1024);
            if (b < 1073741824) return string.Format("{0:N1} MB/s", b / 1048576);
            return string.Format("{0:N2} GB/s", b / 1073741824);
        }

        static Color BarColor(double pct)
        {
            if (pct < 50) return Good;
            if (pct < 75) return Accent;
            if (pct < 90) return Warn;
            return Crit;
        }

        static Color TempColor(double t)
        {
            if (t < 65) return Good;
            if (t < 80) return Warn;
            return Crit;
        }

        void RoundRect(Graphics g, RectangleF r, int radius, Color fill, Color border, int bw)
        {
            if (r.Width < 1 || r.Height < 1) return;
            float rad = Math.Min(radius, Math.Min(r.Width / 2, r.Height / 2));
            float d = rad * 2;
            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddArc(r.X, r.Y, d, d, 180, 90);
                path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
                path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
                path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
                path.CloseFigure();
                g.FillPath(B(fill), path);
                if (border.A != 0) g.DrawPath(P(border, bw), path);
            }
        }

        void RoundRect(Graphics g, RectangleF r, int radius, Color fill)
        {
            RoundRect(g, r, radius, fill, Color.Empty, 1);
        }

        void Bar(Graphics g, float x, float y, float w, float h, double pct, Color fg)
        {
            RoundRect(g, new RectangleF(x, y, w, h), 3, BarBg);
            float fillW = (float)Math.Max(1, w * Math.Min(pct, 100) / 100);
            if (fillW > 2) RoundRect(g, new RectangleF(x, y, fillW, h), 3, fg);
        }

        float SectionHeader(Graphics g, string title, string key, float y, float width, out bool expanded)
        {
            RectangleF hr = new RectangleF(6, y, width - 12, 22);
            RoundRect(g, hr, 4, HeaderBg, Border, 1);
            expanded = sections[key];
            string arrow = expanded ? "\u25BC" : "\u25B6";
            g.DrawString(arrow + "  " + title, fSection, B(Accent), hr.X + 6, hr.Y + 3);
            hit[key] = hr;
            return y + 26;
        }

        void Label(Graphics g, string text, float x, float y, Color c, Font f)
        {
            g.DrawString(text, f, B(c), x, y);
        }

        void LabelRight(Graphics g, string text, float rightX, float y, Color c, Font f)
        {
            g.DrawString(text, f, B(c), new RectangleF(0, y, rightX, 24), sfRight);
        }

        void Seg(Graphics g, string text, Font f, Color c, float gap, float dy)
        {
            g.DrawString(text, f, B(c), cx, cy + dy);
            cx += g.MeasureString(text, f).Width + gap;
        }

        // ── Pintura ──
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            if (compact) PaintCompact(g, ClientSize.Width, ClientSize.Height);
            else PaintFull(g, ClientSize.Width, ClientSize.Height);
        }

        void CSep(Graphics g, ref bool any)
        {
            if (any) Seg(g, "|", fCompact, Border, 6, 0);
            any = true;
        }

        void PaintCompact(Graphics g, float width, float height)
        {
            Sampler m = mon;
            RoundRect(g, new RectangleF(0, 0, width, height), 6, BgDark, Border, 1);
            hit.Clear();
            cx = 10; cy = 5;
            bool any = false;

            // Botão MODO GAMER
            bool gon = GameMode.On;
            RectangleF pill = new RectangleF(cx, 4, 52, 20);
            RoundRect(g, pill, 8, gon ? Color.FromArgb(220, 30, 130, 50) : BarBg, Border, 1);
            g.DrawString("GAMER", fCompactLabel, B(gon ? Color.White : TextDim), pill.X + 4, pill.Y + 3);
            hit["_game"] = pill;
            cx += 62;

            if (AppSettings.Bar(1))
            {
                CSep(g, ref any);
                Seg(g, "FPS", fCompactLabel, TextDim, 2, 1);
                Seg(g, m.Fps > 0 ? m.Fps.ToString() : "N/A", fCompact, Good, 6, 0);
            }

            if (AppSettings.Bar(2) || AppSettings.Bar(4) || AppSettings.Bar(8))
            {
                CSep(g, ref any);
                Seg(g, "GPU", fCompactLabel, TextDim, 2, 1);
                if (AppSettings.Bar(2))
                {
                    if (m.GpuUsage >= 0) Seg(g, m.GpuUsage + " %", fCompact, BarColor(m.GpuUsage), 6, 0);
                    else Seg(g, "-- %", fCompact, TextDim, 6, 0);
                }
                if (AppSettings.Bar(4))
                {
                    if (m.GpuTemp >= 0) Seg(g, m.GpuTemp + " \u00B0C", fCompact, TempColor(m.GpuTemp), 6, 0);
                    else Seg(g, "-- \u00B0C", fCompact, TextDim, 6, 0);
                }
                if (AppSettings.Bar(8) && m.GpuPower > 0) Seg(g, m.GpuPower + " W", fCompact, Good, 6, 0);
            }

            if (AppSettings.Bar(16) || AppSettings.Bar(32))
            {
                CSep(g, ref any);
                Seg(g, "CPU", fCompactLabel, TextDim, 2, 1);
                if (AppSettings.Bar(16)) Seg(g, string.Format("{0:N0} %", m.CpuTotal), fCompact, BarColor(m.CpuTotal), 6, 0);
                if (AppSettings.Bar(32))
                {
                    if (m.CpuTemp >= 0) Seg(g, m.CpuTemp + " \u00B0C", fCompact, TempColor(m.CpuTemp), 6, 0);
                    else Seg(g, "-- \u00B0C", fCompact, TextDim, 6, 0);
                }
            }

            if (AppSettings.Bar(64))
            {
                CSep(g, ref any);
                Seg(g, "RAM", fCompactLabel, TextDim, 2, 1);
                Seg(g, string.Format("{0:N0} %", m.RamPercent), fCompact, BarColor(m.RamPercent), 6, 0);
            }

            if (AppSettings.Bar(128))
            {
                CSep(g, ref any);
                Seg(g, "\u25BC " + Speed(m.NetDown), fCompactLabel, Good, 6, 1);
                Seg(g, "\u25B2 " + Speed(m.NetUp), fCompactLabel, Accent, 12, 1);
            }

            if (DateTime.Now < toastUntil)
            {
                CSep(g, ref any);
                Seg(g, toast, fCompact, Accent, 8, 0);
            }

            float x = cx;
            hit["_settings"] = new RectangleF(x + 2, 2, 22, 22);
            g.DrawString("\u2699", fIconSm, B(TextDim), x + 4, 5);
            x += 26;
            hit["_ram_clean"] = new RectangleF(x + 2, 2, 22, 22);
            g.DrawString("\u267B", fIconSm, B(Accent), x + 5, 5);
            x += 26;
            hit["_toggle_compact"] = new RectangleF(x, 2, 22, 22);
            g.DrawString("\u25A0", fIconSm, B(Good), x + 3, 5);
            x += 26;
            hit["_close"] = new RectangleF(x, 2, 22, 22);
            g.DrawString("\u2716", fIconSm, B(CloseC), x + 3, 5);
            compactNeed = x + 22 + 8;

            contentHeight = height;
        }

        void PaintFull(Graphics g, float width, float height)
        {
            Sampler m = mon;
            RoundRect(g, new RectangleF(0, 0, width, height), 10, BgDark, Border, 2);
            hit.Clear();

            float pad = 10, barH = 10, w = width - 2 * pad;
            float y = 6;
            bool exp;

            Label(g, "PC MONITOR", pad, y, Accent, fTitle);
            LabelRight(g, DateTime.Now.ToString("HH:mm:ss"), width - 134, y + 2, TextDim, fSmall);

            hit["_settings"] = new RectangleF(width - 122, y, 22, 22);
            g.DrawString("\u2699", fIcon, B(TextDim), width - 122, y + 2);

            hit["_ram_clean"] = new RectangleF(width - 98, y, 22, 22);
            g.DrawString("\u267B", fIcon, B(Accent), width - 98, y + 2);
            hit["_toggle_compact"] = new RectangleF(width - 74, y, 22, 22);
            g.DrawString("\u25AC", fIcon, B(Good), width - 74, y + 2);
            hit["_minimize"] = new RectangleF(width - 50, y, 22, 22);
            g.DrawString("\u2014", fIcon, B(MinimizeC), width - 50, y + 2);
            hit["_close"] = new RectangleF(width - 26, y, 22, 22);
            g.DrawString("\u2716", fIcon, B(CloseC), width - 26, y + 2);
            y += 30;

            // Botão MODO GAMER
            bool gon = GameMode.On;
            RectangleF gb = new RectangleF(6, y, width - 12, 24);
            RoundRect(g, gb, 6, gon ? Color.FromArgb(230, 30, 130, 50) : HeaderBg, gon ? Good : Border, 1);
            string gtxt = gameBusy ? "MODO GAMER: aguarde..." : (gon ? "MODO GAMER: LIGADO  (clique p/ desligar)" : "MODO GAMER: desligado  (clique p/ ligar)");
            g.DrawString(gtxt, fSection, B(gon ? Color.White : Accent), gb.X + 10, gb.Y + 4);
            hit["_game"] = gb;
            y += 30;

            if (gameLines.Length > 0 && (DateTime.Now - gameTime).TotalSeconds < 12)
            {
                float gh = 8 + 12 * gameLines.Length;
                RoundRect(g, new RectangleF(6, y, width - 12, gh), 4, MsgBg);
                for (int i = 0; i < gameLines.Length; i++)
                    Label(g, gameLines[i], pad + 6, y + 4 + 12 * i, i == 0 ? Good : TextC, fSmall);
                y += gh + 4;
            }

            if (DateTime.Now < toastUntil)
            {
                RoundRect(g, new RectangleF(6, y, width - 12, 20), 4, MsgBg);
                Label(g, toast, pad + 6, y + 3, Good, fSmall);
                y += 24;
            }

            if (m.CleanMsg.Length > 0 && (DateTime.Now - m.CleanMsgTime).TotalSeconds < 5)
            {
                RoundRect(g, new RectangleF(6, y, width - 12, 20), 4, MsgBg);
                Label(g, "\u2714  " + m.CleanMsg, pad + 6, y + 3, Good, fSmall);
                y += 24;
            }

            g.DrawLine(P(Border, 1), pad, y, width - pad, y);
            y += 6;

            Label(g, "TAXA DE QUADROS (FPS)", pad + 4, y, TextDim, fSmall);
            LabelRight(g, m.Fps > 0 ? m.Fps + " FPS" : "N/A", width - pad, y, Good, fMono);
            y += 18;
            if (m.Fps <= 0)
            {
                Label(g, m.FpsHint, pad + 4, y - 3, TextDim, fSmall);
                y += 12;
            }

            // CPU
            y = SectionHeader(g, "CPU", "CPU", y, width, out exp);
            if (exp)
            {
                double pct = m.CpuTotal; Color col = BarColor(pct);
                Label(g, "Uso Total", pad + 4, y, TextDim, fSmall);
                LabelRight(g, string.Format("{0:N1}%", pct), width - pad, y, col, fMono);
                y += 14;
                Bar(g, pad + 4, y, w - 8, barH, pct, col);
                y += barH + 6;

                double[] cores = m.CpuCores;
                int n = cores.Length;
                if (n > 0)
                {
                    int cols = Math.Min(8, n);
                    int rows = (int)Math.Ceiling(n / (double)cols);
                    float miniW = (w - 8 - (cols - 1) * 4) / cols;
                    float miniH = 6;
                    for (int r = 0; r < rows; r++)
                    {
                        for (int c = 0; c < cols; c++)
                        {
                            int idx = r * cols + c;
                            if (idx >= n) break;
                            Bar(g, pad + 4 + c * (miniW + 4), y, miniW, miniH, cores[idx], BarColor(cores[idx]));
                        }
                        y += miniH + 3;
                    }
                    Label(g, n + " n\u00FAcleos ativos", pad + 4, y, TextDim, fSmall);
                    y += 14;
                }
                y += 4;
            }

            // RAM
            y = SectionHeader(g, "MEM\u00D3RIA RAM", "RAM", y, width, out exp);
            if (exp)
            {
                double pct = m.RamPercent; Color col = BarColor(pct);
                Label(g, string.Format("{0:N1} GB / {1:N1} GB", m.RamUsedGB, m.RamTotalGB), pad + 4, y, TextC, fSmall);
                LabelRight(g, string.Format("{0:N1}%", pct), width - pad, y, col, fMono);
                y += 14;
                Bar(g, pad + 4, y, w - 8, barH, pct, col);
                y += barH + 10;
            }

            // GPU
            y = SectionHeader(g, "GPU (V\u00CDDEO)", "GPU", y, width, out exp);
            if (exp)
            {
                if (m.GpuName.Length > 0)
                {
                    string nm = m.GpuName.Length > 34 ? m.GpuName.Substring(0, 34) + "\u2026" : m.GpuName;
                    Label(g, nm, pad + 4, y, TextDim, fSmall);
                    y += 14;
                }
                if (m.GpuUsage >= 0)
                {
                    double pct = m.GpuUsage; Color col = BarColor(pct);
                    Label(g, "Uso", pad + 4, y, TextDim, fSmall);
                    LabelRight(g, m.GpuUsage + "%", width - pad, y, col, fMono);
                    y += 14;
                    Bar(g, pad + 4, y, w - 8, barH, pct, col);
                    y += barH + 6;
                }
                if (m.GpuTemp >= 0 || m.GpuPower > 0)
                {
                    string info = "";
                    if (m.GpuTemp >= 0) info += "Temp: " + m.GpuTemp + "\u00B0C   ";
                    if (m.GpuPower > 0) info += "Pot\u00EAncia: " + m.GpuPower + " W";
                    Label(g, info, pad + 4, y, Good, fSmall);
                    y += 16;
                }
                y += 4;
            }

            // Disco
            y = SectionHeader(g, "ARMAZENAMENTO", "Disk", y, width, out exp);
            if (exp)
            {
                foreach (DiskInfo d in m.Disks)
                {
                    Color col = BarColor(d.Pct);
                    Label(g, string.Format("{0}  {1:N0} GB / {2:N0} GB", d.Letter, d.UsedGB, d.TotalGB), pad + 4, y, TextC, fSmall);
                    LabelRight(g, string.Format("{0:N1}%", d.Pct), width - pad, y, col, fMono);
                    y += 14;
                    Bar(g, pad + 4, y, w - 8, barH - 2, d.Pct, col);
                    y += barH + 4;
                }
                y += 4;
            }

            // Rede
            y = SectionHeader(g, "REDE", "Network", y, width, out exp);
            if (exp)
            {
                Label(g, "\u25BC DOWNLOAD", pad + 4, y, Good, fSmall);
                LabelRight(g, Speed(m.NetDown), width - pad, y, Good, fMono);
                y += 16;
                Label(g, "\u25B2 UPLOAD", pad + 4, y, Accent, fSmall);
                LabelRight(g, Speed(m.NetUp), width - pad, y, Accent, fMono);
                y += 20;
            }

            // Temperaturas
            y = SectionHeader(g, "TEMPERATURAS", "Temp", y, width, out exp);
            if (exp)
            {
                if (m.CpuTemp >= 0)
                {
                    Color tcol = TempColor(m.CpuTemp);
                    Label(g, "CPU: " + m.CpuTemp + "\u00B0C", pad + 4, y, tcol, fNormal);
                    y += 18;
                    Bar(g, pad + 4, y, w - 8, barH - 2, Math.Min(100, m.CpuTemp), tcol);
                    y += barH + 6;
                }
                else
                {
                    Label(g, "CPU: " + (m.CpuTempHint.Length > 0 ? m.CpuTempHint : "lendo..."), pad + 4, y, TextDim, fSmall);
                    y += 16;
                }
                if (m.GpuTemp >= 0)
                {
                    Label(g, "GPU: " + m.GpuTemp + "\u00B0C", pad + 4, y, TempColor(m.GpuTemp), fNormal);
                    y += 18;
                }
                else if (m.GpuHint.Length > 0)
                {
                    Label(g, "GPU: " + m.GpuHint, pad + 4, y, TextDim, fSmall);
                    y += 16;
                }
                y += 4;
            }

            // Processos
            y = SectionHeader(g, "MAIORES PROCESSOS", "Procs", y, width, out exp);
            if (exp)
            {
                Label(g, "PROCESSO", pad + 4, y, TextDim, fSmall);
                LabelRight(g, "MEM\u00D3RIA (MB)", width - pad, y, TextDim, fSmall);
                y += 14;
                foreach (ProcInfo p in m.TopProcs)
                {
                    string nm = p.Name.Length > 22 ? p.Name.Substring(0, 22) + "\u2026" : p.Name;
                    Label(g, nm, pad + 4, y, TextC, fMonoSm);
                    LabelRight(g, string.Format("{0:N0}", p.MemMB), width - pad, y, Accent, fMonoSm);
                    y += 14;
                }
                y += 4;
            }

            contentHeight = y + 8;
        }
    }

    public class SettingsForm : Form
    {
        HudForm hud;
        string snapshot;
        bool saved;
        List<Action> refreshers = new List<Action>();
        Button[] colorBtns = new Button[6];

        public SettingsForm(HudForm owner)
        {
            hud = owner;
            snapshot = AppSettings.Serialize();
            Text = "PC Monitor HUD - Configura\u00E7\u00F5es";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;
            ShowInTaskbar = false;
            Font = new Font("Segoe UI", 9);
            ClientSize = new Size(490, 580);

            TabControl tabs = new TabControl();
            tabs.SetBounds(8, 8, 474, 520);
            TabPage tA = Page("Apar\u00EAncia"), tB = Page("Barra"), tG = Page("Modo Gamer"), tR = Page("Mem\u00F3ria"), tS = Page("Sensores"), tK = Page("Atalhos");
            tabs.TabPages.Add(tA); tabs.TabPages.Add(tB); tabs.TabPages.Add(tG); tabs.TabPages.Add(tR); tabs.TabPages.Add(tS); tabs.TabPages.Add(tK);
            Controls.Add(tabs);

            BuildAppearance(tA);
            BuildBar(tB);
            BuildGame(tG);
            BuildMem(tR);
            BuildSensors(tS);
            BuildHotkeys(tK);

            Button def = new Button(); def.Text = "Restaurar padr\u00E3o"; def.SetBounds(8, 540, 120, 30);
            def.Click += delegate { AppSettings.Defaults(); foreach (Action a in refreshers) a(); hud.ApplySettings(); };
            Button ok = new Button(); ok.Text = "Salvar"; ok.SetBounds(318, 540, 78, 30);
            ok.Click += delegate { AppSettings.Save(); saved = true; Close(); };
            Button cancel = new Button(); cancel.Text = "Cancelar"; cancel.SetBounds(404, 540, 78, 30);
            cancel.Click += delegate { Close(); };
            Controls.Add(def); Controls.Add(ok); Controls.Add(cancel);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (sensorTimer != null) { sensorTimer.Stop(); sensorTimer.Dispose(); }
            if (!saved) { AppSettings.Deserialize(snapshot); hud.ApplySettings(); } // cancelar = desfaz a pr\u00E9-visualiza\u00E7\u00E3o
            base.OnFormClosed(e);
        }

        // ── helpers ──
        static TabPage Page(string t) { TabPage p = new TabPage(t); p.UseVisualStyleBackColor = true; return p; }

        static Label Lbl(Control parent, string text, int x, int y, int w, int h)
        {
            Label l = new Label(); l.Text = text; l.SetBounds(x, y, w, h); parent.Controls.Add(l); return l;
        }

        CheckBox Chk(Control parent, string text, int x, int y, int w, int h, Func<bool> get, Action<bool> set, bool apply)
        {
            CheckBox cb = new CheckBox();
            cb.Text = text; cb.SetBounds(x, y, w, h); cb.Checked = get();
            cb.CheckedChanged += delegate { set(cb.Checked); if (apply) hud.ApplySettings(); };
            refreshers.Add(delegate { cb.Checked = get(); });
            parent.Controls.Add(cb);
            return cb;
        }

        NumericUpDown Num(Control parent, int x, int y, int w, int min, int max, Func<int> get, Action<int> set)
        {
            NumericUpDown n = new NumericUpDown();
            n.Minimum = min; n.Maximum = max; n.SetBounds(x, y, w, 24);
            n.Value = Math.Max(min, Math.Min(max, get()));
            n.ValueChanged += delegate { set((int)n.Value); };
            refreshers.Add(delegate { n.Value = Math.Max(min, Math.Min(max, get())); });
            parent.Controls.Add(n);
            return n;
        }

        void Track(Control parent, int y, Func<int> get, Action<int> set)
        {
            TrackBar t = new TrackBar();
            t.Minimum = 20; t.Maximum = 100; t.TickFrequency = 10; t.LargeChange = 10;
            t.Value = Math.Max(20, Math.Min(100, get()));
            t.SetBounds(8, y, 320, 40);
            parent.Controls.Add(t);
            Label v = Lbl(parent, t.Value + "%", 340, y + 6, 50, 20);
            t.Scroll += delegate { set(t.Value); v.Text = t.Value + "%"; hud.ApplySettings(); };
            refreshers.Add(delegate { t.Value = Math.Max(20, Math.Min(100, get())); v.Text = t.Value + "%"; });
        }

        void ColorBtn(Control parent, int idx, int x, int y)
        {
            Button b = new Button();
            b.SetBounds(x, y, 100, 24);
            b.Text = "Alterar...";
            b.FlatStyle = FlatStyle.Flat;
            Action paint = delegate
            {
                b.BackColor = Color.FromArgb(255, AppSettings.Colors[idx]);
                b.ForeColor = (b.BackColor.GetBrightness() > 0.5f) ? Color.Black : Color.White;
            };
            paint();
            int i = idx;
            b.Click += delegate
            {
                using (ColorDialog cd = new ColorDialog())
                {
                    cd.FullOpen = true;
                    cd.Color = Color.FromArgb(255, AppSettings.Colors[i]);
                    if (cd.ShowDialog(this) == DialogResult.OK)
                    {
                        AppSettings.Colors[i] = Color.FromArgb(255, cd.Color);
                        paint();
                        hud.ApplySettings();
                    }
                }
            };
            refreshers.Add(paint);
            parent.Controls.Add(b);
        }

        // ── Aba: Aparência ──
        void BuildAppearance(TabPage p)
        {
            int y = 8;
            Lbl(p, "Transpar\u00EAncia da janela completa", 8, y, 400, 20); y += 20;
            Track(p, y, delegate { return AppSettings.OpacityFull; }, delegate(int v) { AppSettings.OpacityFull = v; }); y += 44;
            Lbl(p, "Transpar\u00EAncia da barra superior (Modo Jogo)", 8, y, 400, 20); y += 20;
            Track(p, y, delegate { return AppSettings.OpacityBar; }, delegate(int v) { AppSettings.OpacityBar = v; }); y += 46;

            Chk(p, "Barra superior ignora cliques do mouse (n\u00E3o atrapalha o jogo). Use o \u00EDcone da bandeja para voltar ao normal.",
                8, y, 400, 40, delegate { return AppSettings.ClickThroughBar; }, delegate(bool v) { AppSettings.ClickThroughBar = v; }, true);
            y += 50;

            Lbl(p, "Cores dos n\u00FAmeros e barras", 8, y, 400, 20); y += 24;
            string[] names = new string[] { "Uso baixo", "Uso m\u00E9dio", "Uso alto (alerta)", "Uso cr\u00EDtico", "R\u00F3tulos (CPU, GPU, RAM...)" };
            for (int i = 0; i < 5; i++) { Lbl(p, names[i], 8, y + 3, 250, 20); ColorBtn(p, i, 290, y); y += 28; }
            Chk(p, "Usar uma \u00FAnica cor nos n\u00FAmeros", 8, y, 270, 24,
                delegate { return AppSettings.SingleColor; }, delegate(bool v) { AppSettings.SingleColor = v; }, true);
            ColorBtn(p, 5, 290, y);
        }

        // ── Aba: Barra superior ──
        void BuildBar(TabPage p)
        {
            Lbl(p, "Escolha o que aparece na barra superior (Modo Jogo):", 8, 10, 410, 20);
            string[] names = new string[] { "FPS", "GPU - uso (%)", "GPU - temperatura", "GPU - consumo (W)", "CPU - uso (%)", "CPU - temperatura", "Mem\u00F3ria RAM (%)", "Rede (download / upload)" };
            int y = 40;
            for (int i = 0; i < names.Length; i++)
            {
                int bit = 1 << i;
                Chk(p, names[i], 20, y, 380, 26,
                    delegate { return (AppSettings.BarMask & bit) != 0; },
                    delegate(bool v) { if (v) AppSettings.BarMask |= bit; else AppSettings.BarMask &= ~bit; }, true);
                y += 32;
            }
            Lbl(p, "A barra ajusta a largura sozinha conforme os itens escolhidos.", 8, y + 10, 410, 20);
        }

        // ── Aba: Modo Gamer ──
        void BuildGame(TabPage p)
        {
            Lbl(p, "Ao ligar o Modo Gamer (bot\u00E3o no HUD, bandeja ou atalho), o app faz:", 8, 10, 450, 20);
            int y = 36;
            Chk(p, "Plano Alto Desempenho + refrigera\u00E7\u00E3o ativa", 20, y, 430, 24,
                delegate { return AppSettings.GmPowerPlan; }, delegate(bool v) { AppSettings.GmPowerPlan = v; }, false); y += 30;
            Chk(p, "Ventoinhas da GPU em 100% (se o driver permitir)", 20, y, 430, 24,
                delegate { return AppSettings.GmGpuFans; }, delegate(bool v) { AppSettings.GmGpuFans = v; }, false); y += 30;
            Chk(p, "Ventoinhas da placa-m\u00E3e/CPU em 100% (precisa do driver de sensores)", 20, y, 440, 24,
                delegate { return AppSettings.GmBoardFans; }, delegate(bool v) { AppSettings.GmBoardFans = v; }, false); y += 30;
            Chk(p, "Limpar a mem\u00F3ria RAM", 20, y, 430, 24,
                delegate { return AppSettings.GmCleanRam; }, delegate(bool v) { AppSettings.GmCleanRam = v; }, false); y += 30;
            Chk(p, "Fechar os programas da lista (aba Mem\u00F3ria)", 20, y, 430, 24,
                delegate { return AppSettings.GmClosePrograms; }, delegate(bool v) { AppSettings.GmClosePrograms = v; }, false); y += 40;

            Label note = Lbl(p, "As ventoinhas da placa-m\u00E3e s\u00F3 respondem se o driver de sensores estiver instalado (aba Sensores) e se a sua placa for compat\u00EDvel. " +
                "Caso contr\u00E1rio, elas seguem a curva da BIOS.", 8, y, 450, 56);
            note.ForeColor = Color.FromArgb(160, 90, 0);
            y += 64;
            Lbl(p, "Ao desligar o Modo Gamer (ou fechar o app), o plano de energia anterior e as ventoinhas voltam ao autom\u00E1tico.", 8, y, 450, 44);
            y += 54;

            Button tg = new Button(); tg.Text = "Ligar / desligar o Modo Gamer agora"; tg.SetBounds(8, y, 250, 30);
            tg.Click += delegate { hud.ToggleGame(); };
            p.Controls.Add(tg);
        }

        // ── Aba: Sensores ──
        Label sensorStatus;
        System.Windows.Forms.Timer sensorTimer;

        void BuildSensors(TabPage p)
        {
            Lbl(p, "Temperatura do processador e ventoinhas da placa-m\u00E3e", 8, 10, 450, 20);
            Lbl(p, "O Windows s\u00F3 libera esses dados atrav\u00E9s de um driver. O programa j\u00E1 traz tudo dentro dele (componente LibreHardwareMonitor + driver PawnIO assinado). Basta instalar o driver uma vez.", 8, 34, 450, 62);
            Chk(p, "Usar leitura avan\u00E7ada de sensores", 20, 100, 420, 24,
                delegate { return AppSettings.UseSensors; },
                delegate(bool v) { AppSettings.UseSensors = v; if (v) hud.Mon.RestartSensors(); else hud.Mon.StopSensors(); }, false);

            sensorStatus = Lbl(p, hud.Mon.SensorStatus(), 8, 134, 450, 80);
            sensorStatus.BorderStyle = BorderStyle.FixedSingle;

            Button inst = new Button(); inst.Text = "Instalar driver de sensores"; inst.SetBounds(8, 226, 210, 30);
            inst.Click += delegate
            {
                if (MessageBox.Show(this, "Instalar o driver PawnIO agora?\n\nEle j\u00E1 est\u00E1 dentro do programa. Pode ser desinstalado aqui mesmo.",
                    "Driver de sensores", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                    hud.InstallSensorDriver();
            };
            Button un = new Button(); un.Text = "Desinstalar driver"; un.SetBounds(226, 226, 170, 30);
            un.Click += delegate
            {
                if (MessageBox.Show(this, "Desinstalar o driver PawnIO? A temperatura da CPU e o controle das ventoinhas da placa-m\u00E3e deixam de funcionar.",
                    "Driver de sensores", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                    hud.UninstallSensorDriver();
            };
            p.Controls.Add(inst); p.Controls.Add(un);

            Label warn = Lbl(p, "Aten\u00E7\u00E3o: alguns jogos com anti-cheat r\u00EDgido podem n\u00E3o abrir com drivers de sensores instalados. Se isso acontecer, clique em Desinstalar driver.", 8, 270, 450, 50);
            warn.ForeColor = Color.FromArgb(160, 90, 0);
            Lbl(p, "Cr\u00E9ditos: LibreHardwareMonitor (MPL 2.0) e PawnIO. Detalhes no arquivo LICENCAS.txt.", 8, 326, 450, 36);

            sensorTimer = new System.Windows.Forms.Timer();
            sensorTimer.Interval = 1000;
            sensorTimer.Tick += delegate { sensorStatus.Text = hud.Mon.SensorStatus(); };
            sensorTimer.Start();
        }

        // ── Aba: Atalhos ──
        Label hkStatus;

        void BuildHotkeys(TabPage p)
        {
            Lbl(p, "Atalhos de teclado (funcionam com o jogo aberto)", 8, 10, 450, 20);
            Lbl(p, "Clique na caixa e pressione a combina\u00E7\u00E3o (Ctrl, Alt ou Shift + uma tecla). Para apagar, use o bot\u00E3o Limpar.", 8, 32, 450, 38);
            string[] names = new string[] { "Ligar/desligar Modo Gamer", "Limpar mem\u00F3ria RAM", "Mostrar/ocultar o HUD", "Barra superior / janela completa" };
            int y = 84;
            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                Lbl(p, names[i], 8, y + 4, 220, 20);
                HotkeyBox hb = new HotkeyBox();
                hb.SetBounds(232, y, 170, 24);
                hb.SetKey(AppSettings.HkMods[i], AppSettings.HkKeys[i]);
                hb.Changed += delegate
                {
                    AppSettings.HkMods[idx] = hb.Mods; AppSettings.HkKeys[idx] = hb.Vk;
                    hud.RegisterHotkeys();
                    hkStatus.Text = hud.HotkeyStatus;
                };
                refreshers.Add(delegate { hb.SetKey(AppSettings.HkMods[idx], AppSettings.HkKeys[idx]); });
                p.Controls.Add(hb);

                Button clr = new Button(); clr.Text = "Limpar"; clr.SetBounds(410, y - 1, 52, 26);
                clr.Click += delegate { hb.SetKey(0, 0); AppSettings.HkMods[idx] = 0; AppSettings.HkKeys[idx] = 0; hud.RegisterHotkeys(); hkStatus.Text = hud.HotkeyStatus; };
                p.Controls.Add(clr);
                y += 40;
            }
            hkStatus = Lbl(p, hud.HotkeyStatus, 8, y + 6, 450, 44);
            hkStatus.ForeColor = Color.Firebrick;
            Lbl(p, "Dica: evite combina\u00E7\u00F5es que o jogo j\u00E1 usa. O atalho funciona mesmo com o HUD oculto.", 8, y + 56, 450, 36);
        }

        // ── Aba: Memória e programas ──
        void BuildMem(TabPage p)
        {
            Lbl(p, "Limpeza autom\u00E1tica da mem\u00F3ria RAM", 8, 10, 410, 20);
            Chk(p, "Limpar automaticamente quando a RAM passar de", 20, 36, 300, 24,
                delegate { return AppSettings.AutoRam; }, delegate(bool v) { AppSettings.AutoRam = v; }, false);
            Num(p, 326, 36, 56, 50, 95, delegate { return AppSettings.AutoRamLimit; }, delegate(int v) { AppSettings.AutoRamLimit = v; });
            Lbl(p, "%", 386, 40, 20, 20);
            Lbl(p, "Esperar no m\u00EDnimo", 20, 70, 130, 20);
            Num(p, 152, 67, 56, 1, 60, delegate { return AppSettings.AutoRamCooldown; }, delegate(int v) { AppSettings.AutoRamCooldown = v; });
            Lbl(p, "minuto(s) entre limpezas", 214, 70, 190, 20);
            Lbl(p, "A limpeza nunca mexe no programa em primeiro plano (o jogo). Liberar RAM \u00E9 tempor\u00E1rio: o Windows recarrega o que precisar.", 8, 98, 410, 44);

            Button now = new Button(); now.Text = "Limpar RAM agora"; now.SetBounds(8, 150, 150, 30);
            now.Click += delegate { hud.Mon.CleanRamAsync(); };
            p.Controls.Add(now);

            Lbl(p, "Fechar programas desnecess\u00E1rios", 8, 200, 410, 20);
            Lbl(p, "Escolha quais programas voc\u00EA quer fechar (navegador, chat, launchers...). Programas do Windows, antiv\u00EDrus e anti-cheat ficam protegidos.", 8, 224, 410, 62);
            Button prog = new Button(); prog.Text = "Escolher programas a fechar..."; prog.SetBounds(8, 294, 220, 30);
            prog.Click += delegate { using (ProgramsForm f = new ProgramsForm()) f.ShowDialog(this); };
            p.Controls.Add(prog);
        }
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  Janela: escolher / fechar programas
    // ══════════════════════════════════════════════════════════════════════════
    public class ProgramsForm : Form
    {
        ListView lv;
        CheckBox cbBg, cbForce;

        public ProgramsForm()
        {
            Text = "Programas para fechar";
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;
            ShowInTaskbar = false;
            Font = new Font("Segoe UI", 9);
            ClientSize = new Size(640, 520);
            MinimizeBox = false; MaximizeBox = false;
            FormBorderStyle = FormBorderStyle.FixedDialog;

            Label top = new Label();
            top.Text = "Marque os programas que voc\u00EA quer fechar. Janelas abertas recebem um pedido de fechamento (salve seu trabalho antes).";
            top.SetBounds(10, 8, 620, 36);
            Controls.Add(top);

            lv = new ListView();
            lv.View = View.Details; lv.CheckBoxes = true; lv.FullRowSelect = true; lv.GridLines = true;
            lv.Columns.Add("Programa", 150); lv.Columns.Add("Janela", 270); lv.Columns.Add("Qtd.", 45); lv.Columns.Add("Mem\u00F3ria (MB)", 110);
            lv.SetBounds(10, 48, 620, 340);
            Controls.Add(lv);

            cbBg = new CheckBox(); cbBg.Text = "Mostrar tamb\u00E9m programas em segundo plano (sem janela). Ser\u00E3o encerrados \u00E0 for\u00E7a."; cbBg.SetBounds(10, 394, 620, 22);
            cbBg.CheckedChanged += delegate { Reload(); };
            Controls.Add(cbBg);
            cbForce = new CheckBox(); cbForce.Text = "For\u00E7ar o fechamento dos que n\u00E3o responderem (pode perder dados n\u00E3o salvos)"; cbForce.SetBounds(10, 418, 620, 22);
            Controls.Add(cbForce);

            Button refresh = new Button(); refresh.Text = "Atualizar"; refresh.SetBounds(10, 456, 90, 30);
            refresh.Click += delegate { Reload(); };
            Button closeNow = new Button(); closeNow.Text = "Fechar selecionados agora"; closeNow.SetBounds(108, 456, 180, 30);
            closeNow.Click += delegate { CloseSelected(); };
            Button save = new Button(); save.Text = "Salvar sele\u00E7\u00E3o"; save.SetBounds(296, 456, 120, 30);
            save.Click += delegate { SaveSelection(); };
            Button close = new Button(); close.Text = "Fechar janela"; close.SetBounds(540, 456, 90, 30);
            close.Click += delegate { Close(); };
            Controls.Add(refresh); Controls.Add(closeNow); Controls.Add(save); Controls.Add(close);

            // se j\u00E1 h\u00E1 programas salvos sem janela, mostra o segundo plano
            Reload();
        }

        bool Saved(string name)
        {
            foreach (string s in AppSettings.CloseList) if (string.Equals(s, name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        void Reload()
        {
            Cursor = Cursors.WaitCursor;
            try
            {
                List<string> checkedNow = new List<string>();
                foreach (ListViewItem it in lv.Items) if (it.Checked) checkedNow.Add(it.Text);
                lv.BeginUpdate();
                lv.Items.Clear();
                List<ProgItem> items = ProgramTools.List(cbBg.Checked);
                Dictionary<string, bool> shown = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                foreach (ProgItem p in items)
                {
                    ListViewItem li = new ListViewItem(p.Name);
                    li.SubItems.Add(p.HasWindow ? p.Title : "(segundo plano)");
                    li.SubItems.Add(p.Count.ToString());
                    li.SubItems.Add(string.Format("{0:N0}", p.MemMB));
                    li.Checked = Saved(p.Name) || checkedNow.Contains(p.Name);
                    lv.Items.Add(li);
                    shown[p.Name] = true;
                }
                foreach (string s in AppSettings.CloseList)
                {
                    if (shown.ContainsKey(s)) continue;
                    ListViewItem li = new ListViewItem(s);
                    li.SubItems.Add("(n\u00E3o est\u00E1 aberto agora)");
                    li.SubItems.Add("0"); li.SubItems.Add("-");
                    li.Checked = true;
                    li.ForeColor = Color.Gray;
                    lv.Items.Add(li);
                }
                lv.EndUpdate();
            }
            finally { Cursor = Cursors.Default; }
        }

        List<string> Checked()
        {
            List<string> l = new List<string>();
            foreach (ListViewItem it in lv.Items) if (it.Checked) l.Add(it.Text);
            return l;
        }

        void SaveSelection()
        {
            AppSettings.CloseList = Checked();
            AppSettings.Save();
            MessageBox.Show(this, "Sele\u00E7\u00E3o salva (" + AppSettings.CloseList.Count + " programa(s)).\nEla ser\u00E1 usada pelo Modo Gamer se a op\u00E7\u00E3o estiver marcada.",
                "Programas", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        void CloseSelected()
        {
            List<string> names = Checked();
            if (names.Count == 0) { MessageBox.Show(this, "Nenhum programa marcado.", "Programas"); return; }
            if (MessageBox.Show(this, "Fechar " + names.Count + " programa(s) agora?\nDados n\u00E3o salvos podem ser perdidos.",
                "Confirmar", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            Cursor = Cursors.WaitCursor;
            string result;
            try { result = ProgramTools.CloseNames(names, cbForce.Checked, 0); }
            finally { Cursor = Cursors.Default; }
            Reload();
            MessageBox.Show(this, result, "Programas", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    static class Program
    {
        [STAThread]
        static void Main()
        {
            AppDomain.CurrentDomain.UnhandledException += delegate(object o, UnhandledExceptionEventArgs a)
            {
                Log.Write("ERRO NAO TRATADO: " + a.ExceptionObject);
                try { MessageBox.Show("O PC Monitor HUD encontrou um erro e precisa fechar.\n\nDetalhes salvos em PCMonitorHUD.log\n\n" + a.ExceptionObject, "PC Monitor HUD", MessageBoxButtons.OK, MessageBoxIcon.Error); } catch { }
            };

            bool created;
            Mutex mx = new Mutex(true, "Local\\PCMonitorHUD_Instance", out created);
            EventWaitHandle showEv = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\PCMonitorHUD_Show");

            if (!created)
            {
                // Já existe uma cópia aberta: pede para ela aparecer, em vez de fechar em silêncio.
                Log.Write("Segunda tentativa de abrir: pedindo para a janela existente aparecer.");
                try { showEv.Set(); } catch { }
                return;
            }

            try
            {
                Log.Write("Iniciando. Windows " + Environment.OSVersion.Version + ", .NET " + Environment.Version);
                try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
                AppSettings.Load();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.ThreadException += delegate(object o, System.Threading.ThreadExceptionEventArgs a)
                {
                    Log.Write("Erro na interface: " + a.Exception);
                };

                HudForm form = new HudForm();
                Thread waiter = new Thread(delegate()
                {
                    while (true)
                    {
                        showEv.WaitOne();
                        try { if (form.IsHandleCreated) form.BringUp(); } catch { }
                    }
                });
                waiter.IsBackground = true;
                waiter.Start();

                Application.Run(form);
                Log.Write("Encerrado normalmente.");
            }
            catch (Exception ex)
            {
                Log.Write("Falha ao iniciar: " + ex);
                MessageBox.Show("Erro ao iniciar:\n" + ex.Message + "\n\nDetalhes em PCMonitorHUD.log", "PC Monitor HUD", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally { GC.KeepAlive(mx); }
        }
    }
}
