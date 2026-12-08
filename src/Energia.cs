using System;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace PCMonitor
{
    // ══════════════════════════════════════════════════════════════════════════
    //  Plano de energia permanente "BMonitor HUD - Alta Performance" (liga/desliga com um clique)
    //  e agendamento de GPU por hardware. O plano do usuario nunca e alterado: criamos uma COPIA,
    //  guardamos qual plano estava ativo e, ao desligar, voltamos para ele e apagamos a copia.
    // ══════════════════════════════════════════════════════════════════════════
    public static class PerfPlan
    {
        const string Name = "BMonitor HUD - Alta Performance";
        const string HighPerf = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";
        const string Ultimate = "e9a42b02-d5df-448d-aa00-03f14749eb61";
        const string Balanced = "381b4222-f694-41f0-9685-ff5bb260df2e";
        static readonly Regex GuidRx = new Regex("[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");
        static readonly Regex FullRx = new Regex("^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$");

        static string File_() { return AppData.Combine("perf_plan.txt"); }

        static string Run(string args, out int exit)
        {
            exit = -1;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("powercfg", args);
                psi.UseShellExecute = false; psi.CreateNoWindow = true; psi.RedirectStandardOutput = true;
                using (Process p = Process.Start(psi))
                {
                    string o = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(8000);
                    exit = p.HasExited ? p.ExitCode : -1;
                    return o;
                }
            }
            catch { return ""; }
        }
        static string Run(string args) { int x; return Run(args, out x); }

        static string Guid1(string text) { Match m = GuidRx.Match(text ?? ""); return m.Success ? m.Value.ToLowerInvariant() : null; }
        static string Active() { return Guid1(Run("/getactivescheme")); }

        // le o arquivo: [0] = plano que estava ativo antes, [1] = o nosso
        static string[] Saved()
        {
            try
            {
                if (!File.Exists(File_())) return null;
                string[] l = File.ReadAllText(File_()).Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                if (l.Length < 2) return null;
                l[0] = l[0].Trim().ToLowerInvariant(); l[1] = l[1].Trim().ToLowerInvariant();
                return FullRx.IsMatch(l[0]) && FullRx.IsMatch(l[1]) ? l : null;
            }
            catch { return null; }
        }

        public static bool IsOn()
        {
            string[] s = Saved();
            return s != null && Active() == s[1];
        }

        // Piloto automatico: alterna entre o nosso plano (ja criado por TurnOn) e o anterior, sem recriar
        public static bool UseOurs(bool ours) { string[] s = Saved(); if (s == null) return false; int rc; Run("/setactive " + (ours ? s[1] : s[0]), out rc); return rc == 0; }
        public static bool ActiveIsHigh() { string a = Active(); return a == HighPerf || a == Ultimate; }

        public static bool SetSaver() { int rc; Run("/setactive a1841308-3541-4fab-bc81-f71556f20b4a", out rc); return rc == 0; }
        public static bool SetBalanced() { int rc; Run("/setactive " + Balanced, out rc); return rc == 0; }

        public static string TurnOn()
        {
            string active = Active();
            if (active == null) return Lang.T("Não consegui ler o plano de energia atual.");
            string[] old = Saved();
            if (old != null && active == old[1]) return null;   // ja esta ligado
            if (old != null) { Run("/delete " + old[1]); try { File.Delete(File_()); } catch { } }   // sobra de uma vez anterior

            // Desempenho Máximo existe no Windows 10/11 mesmo escondido; se não, usa o Alto Desempenho
            int ex; string ours = null;
            foreach (string src in new string[] { Ultimate, HighPerf })
            {
                ours = Guid1(Run("-duplicatescheme " + src, out ex));
                if (ours != null && ex == 0) break;
                ours = null;
            }
            if (ours == null) return Lang.T("Não foi possível criar o plano de alta performance neste PC.");

            Run("/changename " + ours + " \"" + Name + "\"");
            foreach (string a in new string[] { "/setacvalueindex", "/setdcvalueindex" })
            {
                Run(a + " " + ours + " SUB_PROCESSOR SYSCOOLPOL 1");        // ventoinha antes de reduzir o clock
                Run(a + " " + ours + " SUB_PROCESSOR PROCTHROTTLEMIN 100"); // processador sempre no máximo
                Run(a + " " + ours + " SUB_PROCESSOR PROCTHROTTLEMAX 100");
                Run(a + " " + ours + " SUB_PROCESSOR PERFBOOSTMODE 2");     // turbo agressivo
                Run(a + " " + ours + " SUB_PROCESSOR PERFEPP 0");            // preferência: desempenho
                Run(a + " " + ours + " SUB_PROCESSOR CPMINCORES 100");       // sem estacionar núcleos
                Run(a + " " + ours + " SUB_PROCESSOR CPMAXCORES 100");
                Run(a + " " + ours + " SUB_PCIEXPRESS ASPM 0");              // placa de vídeo sem economia no PCIe
                Run(a + " " + ours + " 19cbb8fa-5279-450e-9fac-8a3d5fedd0c1 12bbebe6-58d6-4636-95bb-3217ef867c1a 0"); // Wi-Fi sem economia de energia
                Run(a + " " + ours + " 2a737441-1930-4402-8d77-b2bebba308a3 48e6b7a6-50f5-4782-a5d4-53bb8f07e226 0"); // USB sem suspensão
            }
            int rc; Run("/setactive " + ours, out rc);
            if (rc != 0) { Run("/delete " + ours); return Lang.T("O Windows não aceitou trocar o plano de energia."); }
            try { Directory.CreateDirectory(Path.GetDirectoryName(File_())); File.WriteAllText(File_(), active + "\r\n" + ours); } catch { }
            Log.Write("Plano de alta performance ligado (anterior: " + active + ")");
            return null;
        }

        public static string TurnOff()
        {
            string[] s = Saved();
            if (s == null) return null;
            string cur = Active();
            // so volta ao plano antigo se ainda estivermos nele; se a pessoa trocou de plano, respeita a escolha
            if (cur == s[1])
            {
                int rc; Run("/setactive " + s[0], out rc);
                if (rc != 0) Run("/setactive " + Balanced);   // o plano antigo foi apagado
            }
            Run("/delete " + s[1]);
            try { File.Delete(File_()); } catch { }
            Log.Write("Plano de alta performance desligado");
            return null;
        }
    }

    public static class GpuScheduling
    {
        const string Key = @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers";

        // 2 = ligado, 1 = desligado, 0 = a placa/Windows nao oferece
        public static int State()
        {
            try
            {
                using (RegistryKey b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey k = b.OpenSubKey(Key))
                {
                    object v = k == null ? null : k.GetValue("HwSchMode");
                    int n = v == null ? 0 : Convert.ToInt32(v);
                    return n == 2 ? 2 : (n == 1 ? 1 : 0);
                }
            }
            catch { return 0; }
        }

        public static bool Set(bool on)
        {
            try
            {
                using (RegistryKey b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey k = b.OpenSubKey(Key, true))
                {
                    if (k == null) return false;
                    k.SetValue("HwSchMode", on ? 2 : 1, RegistryValueKind.DWord);
                }
                Log.Write("Agendamento de GPU por hardware: " + (on ? "ligado" : "desligado") + " (vale apos reiniciar)");
                return true;
            }
            catch (Exception ex) { Log.Write("HwSchMode: " + ex.Message); return false; }
        }
    }
}
