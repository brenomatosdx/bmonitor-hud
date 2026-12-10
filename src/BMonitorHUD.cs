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

[assembly: System.Reflection.AssemblyTitle("BMonitor HUD")]
[assembly: System.Reflection.AssemblyDescription("Monitor de desempenho do PC (CPU, GPU, RAM, rede, FPS) com overlay para jogos")]
[assembly: System.Reflection.AssemblyCompany("Breno Matos")]
[assembly: System.Reflection.AssemblyProduct("BMonitor HUD")]
[assembly: System.Reflection.AssemblyCopyright("Copyright (c) 2026 Breno Matos")]
[assembly: System.Reflection.AssemblyVersion("2.14.6.0")]
[assembly: System.Reflection.AssemblyFileVersion("2.14.6.0")]

namespace PCMonitor
{
    public class DiskInfo { public string Letter; public double Pct; public double UsedGB; public double TotalGB; }
    public class ProcInfo { public string Name; public double MemMB; }

    public static class Log
    {
        static readonly object sync = new object();
        static int writes;
        const int MaxBytes = 2 * 1024 * 1024, KeepBytes = 1024 * 1024;   // o registro nunca passa de ~2 MB: ao passar, fica so o ultimo 1 MB
        public static void Write(string msg)
        {
            string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + msg + "\r\n";
            lock (sync)
            {
                bool check = writes++ % 200 == 0;   // confere o tamanho ao abrir o programa e a cada 200 linhas
                foreach (string p in new string[] { Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "BMonitorHUD.log"), Path.Combine(Path.GetTempPath(), "BMonitorHUD.log") })
                    try { if (check) Trim(p); File.AppendAllText(p, line); return; } catch { }
            }
        }
        static void Trim(string p)
        {
            try
            {
                FileInfo fi = new FileInfo(p); if (!fi.Exists || fi.Length <= MaxBytes) return;
                byte[] all = File.ReadAllBytes(p); int from = all.Length - KeepBytes;
                while (from < all.Length && all[from] != (byte)'\n') from++;   // comeca numa linha inteira
                from++; if (from >= all.Length) return;
                byte[] keep = new byte[all.Length - from]; Buffer.BlockCopy(all, from, keep, 0, keep.Length);
                File.WriteAllBytes(p, keep);
            }
            catch { }
        }

        // Ultimas linhas do log (ele fica ao lado do programa, ou em Temp quando a pasta nao aceita gravacao)
        public static string Tail(int lines)
        {
            string[] cand = new string[] { Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "BMonitorHUD.log"), Path.Combine(Path.GetTempPath(), "BMonitorHUD.log") };
            foreach (string p in cand)
                try
                {
                    if (!File.Exists(p)) continue;
                    List<string> keep = new List<string>();
                    foreach (string l in File.ReadAllLines(p)) if (l.IndexOf("amostra de evento de rede", StringComparison.Ordinal) < 0) keep.Add(l);   // ruido tecnico do ping
                    int from = Math.Max(0, keep.Count - lines);
                    return string.Join("\r\n", keep.GetRange(from, keep.Count - from).ToArray());
                }
                catch { }
            return "";
        }
    }

    // Configurações salvas em BMonitorHUD.ini (mesma pasta do .exe)
    public static class AppSettings
    {
        public static int OpacityFull = 95;
        public static int OpacityBar = 85;
        public static int OpacityBarText = 100;   // opacidade dos numeros da barra compacta (a do fundo fica em OpacityBar)
        public static bool ClickThroughBar = false;   // obsoleto: a trava de posicao ja deixa a barra compacta sem cliques
        public static bool SingleColor = false;
        // 0 baixo, 1 médio, 2 alto, 3 crítico, 4 rótulos, 5 cor única
        public static Color[] Colors = new Color[7];   // 0 baixo, 1 medio, 2 alto, 3 critico, 4 rotulos, 5 cor unica, 6 fundo do HUD
        // Personalizacao do HUD completo
        public static int HideMask = 0;            // bits das secoes ocultas: 1 CPU, 2 RAM, 4 GPU, 8 Disco, 16 Rede, 32 Temperaturas, 64 Processos, 128 FPS
        public static bool ShowClock = true, Fahrenheit = false, ShowFpsStats = false;   // media e 1% low do FPS: so liga por comando (nao e salvo; ao abrir o programa comeca desligado)
        public static bool ShowTaskbar = false;    // false = o HUD fica so na bandeja (perto do relogio), sem botao na barra de tarefas
        public static string HudTitle = "BMONITOR";
        public static string SecretTheme = "";     // tema secreto ativo ("" = nenhum)
        public static int Zoom = 100;             // tamanho do HUD completo (80 a 150 %)
        public static int BarZoom = 100;          // tamanho da barra compacta (80 a 180 %)
        // Barra compacta: bits 1 FPS, 2 GPU uso, 4 GPU temp, 8 GPU W, 16 CPU uso, 32 CPU temp, 64 RAM, 128 Rede
        public static int BarMask = 2047;
        public static string PingHost = "1.1.1.1";   // servidor do ping geral (usado quando nao ha jogo)
        public static bool PingGame = true;          // mede o ping ate o servidor do jogo
        static int barVer;
        public static bool GmPowerPlan = true, GmGpuFans = true, GmCleanRam = false, GmClosePrograms = false;
        public static bool AutoRam = false;
        public static int AutoRamLimit = 85, AutoRamCooldown = 3;
        public static List<string> CloseList = new List<string>();
        public static bool UseSensors = true, SensorPrompted = false, GmBoardFans = true;
        public static bool AntiCheat = false;
        public static bool InstallDeclined = false;   // o usuario recusou instalar na primeira abertura (nao e zerado ao restaurar padrao)   // modo compativel com anti-cheat: sem driver, sem leitura de baixo nivel, sem prioridade alta (nao e zerado ao restaurar padrao)
        public static bool AutoUpdateCheck = true;
        public static bool GmAuto = false, GmPriority = false, GmServices = false, GmOsd = true;
        public static bool GmBackground = true;      // Modo Gamer: baixa a prioridade dos programas pesados em segundo plano
        public static List<string> ServiceList = new List<string>();
        // Posicao do HUD: travar (nao arrasta/redimensiona), lembrar o lugar e se estava na barra compacta
        public const int NoPos = int.MinValue;
        public static bool LockPos = false, LastCompact = false;
        public static string LastSeenVersion = "";   // ultima versao cujas novidades ja foram mostradas (nao e zerada ao restaurar padrao)
        public static int FullX = NoPos, FullY = NoPos, FullW = 300, BarCX = NoPos, BarY = NoPos;   // nomes de servicos de terceiros a parar no Modo Gamer                       // liga o Modo Gamer sozinho quando um jogo da lista abrir
        public static List<string> GameList = new List<string>(); // nomes de processo (sem .exe)
        public static int[] HkMods = new int[5], HkKeys = new int[5];   // Modo Gamer, Limpar RAM, Mostrar/ocultar, Barra/Janela, Media de FPS

        public static volatile int ProfBar = -1;       // barra do perfil do jogo em foco (-1 = usa a barra normal); nao e salvo
        public static bool Bar(int bit) { int m = ProfBar; if (m < 0) m = BarMask; return (m & bit) != 0; }
        // Alertas durante o jogo: bits 1 temperatura, 2 memoria (RAM/VRAM), 4 ping alto, 8 queda de FPS, 16 travadas
        public static bool Welcomed = false;           // o assistente da primeira abertura ja foi mostrado (nao e zerado ao restaurar padrao)
        public static string Language = "";            // "" = o idioma do Windows; "pt", "en" ou "es" (nao e zerado ao restaurar padrao)
        public static bool BatteryAlert = true;         // alerta quando o notebook joga na bateria
        public static bool PhoneOn = false;             // painel no celular (servidor local)
        public static bool RemoteOn = false;             // controlar o PC pelo celular (aparelhos pareados); desligado por padrao e ao restaurar o padrao
        public static string HookKey = "";              // chave do webhook (valores enviados por outros programas); nasce na primeira vez que o link e copiado
        public static string PhoneKey = "";             // chave secreta do painel (nao e zerada ao restaurar padrao)
        public static bool Streamer = false;            // modo streamer: esconde IP do servidor do jogo e o QR do painel
        public static string Hide(string s) { return Streamer && !string.IsNullOrEmpty(s) ? "•••••" : s; }
        public static bool WeeklyNotice = false;         // aviso semanal com o resumo da semana (opcional)
        public static string WeeklyLast = "";           // data do ultimo aviso semanal (yyyy-MM-dd; nao e zerada ao restaurar padrao)
        public static bool AlertsOn = true;
        public static int AlertMask = 31;
        public static List<GameProfile> Profiles = new List<GameProfile>();
        public static GameProfile FindProfile(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            foreach (GameProfile p in Profiles) if (p.Name == name) return p;
            return null;
        }
        static bool sawBarVer, sawWelcome;
        // ordem dos itens dentro de cada grupo da barra: GPU (U uso, T temperatura, W consumo) e CPU (U uso, W consumo, T temperatura)
        public static string GpuOrder = "UTW", CpuOrder = "UWT";
        public static string NormOrder(string v, string def)
        {
            if (v == null || v.Length != 3) return def;
            foreach (char c in def) if (v.IndexOf(c) < 0) return def;
            return v;
        }

        // "Valorant-Win64-Shipping.exe, cs2 | csgo" -> { "valorant-win64-shipping", "cs2", "csgo" }
        public static List<string> ParseGameList(string text)
        {
            List<string> l = new List<string>();
            foreach (string part in text.Split(new char[] { ',', '|', ';', '\n', '\r' }))
            {
                string n = part.Trim().ToLowerInvariant();
                if (n.EndsWith(".exe")) n = n.Substring(0, n.Length - 4);
                if (n.Length > 0 && !l.Contains(n)) l.Add(n);
            }
            return l;
        }

        static AppSettings() { Defaults(); }

        public static void Defaults()
        {
            OpacityFull = 95; OpacityBar = 85; OpacityBarText = 100; ClickThroughBar = false; SingleColor = false;
            Colors[0] = Color.FromArgb(255, 140, 255, 0);
            Colors[1] = Color.FromArgb(255, 0, 230, 255);
            Colors[2] = Color.FromArgb(255, 255, 170, 0);
            Colors[3] = Color.FromArgb(255, 255, 60, 80);
            Colors[4] = Color.FromArgb(180, 140, 155, 175);
            Colors[5] = Color.FromArgb(255, 255, 255, 255);
            Colors[6] = Color.FromArgb(235, 16, 20, 28);
            HideMask = 0; ShowClock = true; Fahrenheit = false; HudTitle = "BMONITOR"; Zoom = 100; BarZoom = 100; ShowTaskbar = false; ShowFpsStats = false;
            BarMask = 2047; GpuOrder = "UTW"; CpuOrder = "UWT"; PingHost = "1.1.1.1"; PingGame = true;
            GmPowerPlan = true; GmGpuFans = true; GmCleanRam = false; GmClosePrograms = false;
            AutoRam = false; AutoRamLimit = 85; AutoRamCooldown = 3;
            CloseList = new List<string>();
            GmAuto = false; GmPriority = false; GmServices = false; GmOsd = true; GmBackground = true;
            LockPos = false; LastCompact = false; FullX = NoPos; FullY = NoPos; FullW = 300; BarCX = NoPos; BarY = NoPos; GameList = new List<string>(); ServiceList = new List<string>();
            AlertsOn = true; AlertMask = 31; WeeklyNotice = false; BatteryAlert = true; PhoneOn = false; RemoteOn = false; Profiles = new List<GameProfile>();
            UseSensors = true; GmBoardFans = true;   // SensorPrompted não é resetado
            HkMods = new int[5]; HkKeys = new int[5]; HkMods[4] = 6; HkKeys[4] = 0x7B;   // Ctrl+Shift+F12 liga/desliga a media de FPS
        }

        public static string Serialize()
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            sb.AppendLine("OpacityFull=" + OpacityFull);
            sb.AppendLine("OpacityBar=" + OpacityBar);
            sb.AppendLine("OpacityBarText=" + OpacityBarText);
            sb.AppendLine("ClickThroughBar=" + (ClickThroughBar ? 1 : 0));
            sb.AppendLine("SingleColor=" + (SingleColor ? 1 : 0));
            for (int i = 0; i < Colors.Length; i++)
                sb.AppendLine("C" + i + "=" + string.Format("{0:X2}{1:X2}{2:X2}{3:X2}", Colors[i].A, Colors[i].R, Colors[i].G, Colors[i].B));
            sb.AppendLine("BarMask=" + BarMask);
            sb.AppendLine("BarVer=4");
            sb.AppendLine("PingHost=" + PingHost);
            sb.AppendLine("PingGame=" + (PingGame ? 1 : 0));
            sb.AppendLine("GpuOrder=" + GpuOrder);
            sb.AppendLine("CpuOrder=" + CpuOrder);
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
            sb.AppendLine("AntiCheat=" + (AntiCheat ? 1 : 0));
            sb.AppendLine("InstallDeclined=" + (InstallDeclined ? 1 : 0));
            sb.AppendLine("GmBoardFans=" + (GmBoardFans ? 1 : 0));
            sb.AppendLine("AutoUpdateCheck=" + (AutoUpdateCheck ? 1 : 0));
            sb.AppendLine("GmAuto=" + (GmAuto ? 1 : 0));
            sb.AppendLine("GmPriority=" + (GmPriority ? 1 : 0));
            sb.AppendLine("GmServices=" + (GmServices ? 1 : 0));
            sb.AppendLine("GmBackground=" + (GmBackground ? 1 : 0));
            sb.AppendLine("GmOsd=" + (GmOsd ? 1 : 0));
            sb.AppendLine("LockPos=" + (LockPos ? 1 : 0));
            sb.AppendLine("HideMask=" + HideMask);
            sb.AppendLine("ShowClock=" + (ShowClock ? 1 : 0));
            sb.AppendLine("Fahrenheit=" + (Fahrenheit ? 1 : 0));
            sb.AppendLine("ShowTaskbar=" + (ShowTaskbar ? 1 : 0));
            sb.AppendLine("HudTitle=" + HudTitle);
            sb.AppendLine("SecretTheme=" + SecretTheme);
            sb.AppendLine("Zoom=" + Zoom);
            sb.AppendLine("BarZoom=" + BarZoom);
            sb.AppendLine("LastSeen=" + LastSeenVersion);
            sb.AppendLine("LastCompact=" + (LastCompact ? 1 : 0));
            sb.AppendLine("FullPos=" + FullX + "," + FullY + "," + FullW);
            sb.AppendLine("BarPos=" + BarCX + "," + BarY);
            sb.AppendLine("ServiceList=" + string.Join("|", ServiceList.ToArray()));
            sb.AppendLine("GameList=" + string.Join("|", GameList.ToArray()));
            sb.AppendLine("Welcomed=" + (Welcomed ? 1 : 0));
            sb.AppendLine("Language=" + Language);
            sb.AppendLine("WeeklyNotice=" + (WeeklyNotice ? 1 : 0));
            sb.AppendLine("Streamer=" + (Streamer ? 1 : 0));
            sb.AppendLine("BatteryAlert=" + (BatteryAlert ? 1 : 0));
            sb.AppendLine("PhoneOn=" + (PhoneOn ? 1 : 0));
            sb.AppendLine("PhoneKey=" + PhoneKey);
            sb.AppendLine("HookKey=" + HookKey);
            sb.AppendLine("RemoteOn=" + (RemoteOn ? 1 : 0));
            sb.AppendLine("WeeklyLast=" + WeeklyLast);
            sb.AppendLine("AlertsOn=" + (AlertsOn ? 1 : 0));
            sb.AppendLine("AlertMask=" + AlertMask);
            foreach (GameProfile gp in Profiles) sb.AppendLine("Profile=" + gp.Serialize());
            for (int i = 0; i < 5; i++) sb.AppendLine("Hk" + i + "=" + HkMods[i] + "," + HkKeys[i]);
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
                    else if (k == "OpacityBar") OpacityBar = Math.Max(0, Math.Min(100, int.Parse(v)));
                    else if (k == "OpacityBarText") OpacityBarText = int.Parse(v) < 0 ? 100 : Math.Max(20, Math.Min(100, int.Parse(v)));
                    else if (k == "ClickThroughBar") { }   // obsoleto, ignorado
                    else if (k == "SingleColor") SingleColor = v == "1";
                    else if (k == "BarMask") BarMask = int.Parse(v) & 2047;
                    else if (k == "BarVer") { sawBarVer = true; int.TryParse(v.Trim(), out barVer); }
                    else if (k == "PingGame") PingGame = v == "1";
                    else if (k == "PingHost") { string h = v.Trim(); PingHost = (h.Length == 0 || h.Length > 64 || h.IndexOf(' ') >= 0) ? "1.1.1.1" : h; }
                    else if (k == "GpuOrder") GpuOrder = NormOrder(v.Trim(), "UTW");
                    else if (k == "CpuOrder") CpuOrder = NormOrder(v.Trim(), "UWT");
                    else if (k == "GmPowerPlan") GmPowerPlan = v == "1";
                    else if (k == "GmGpuFans") GmGpuFans = v == "1";
                    else if (k == "GmCleanRam") GmCleanRam = v == "1";
                    else if (k == "GmClosePrograms") GmClosePrograms = v == "1";
                    else if (k == "AutoRam") AutoRam = v == "1";
                    else if (k == "AutoRamLimit") AutoRamLimit = Math.Max(50, Math.Min(95, int.Parse(v)));
                    else if (k == "AutoRamCooldown") AutoRamCooldown = Math.Max(1, Math.Min(60, int.Parse(v)));
                    else if (k == "UseSensors") UseSensors = v == "1";
                    else if (k == "SensorPrompted") SensorPrompted = v == "1";
                    else if (k == "AntiCheat") AntiCheat = v == "1";
                    else if (k == "InstallDeclined") InstallDeclined = v == "1";
                    else if (k == "GmBoardFans") GmBoardFans = v == "1";
                    else if (k == "AutoUpdateCheck") AutoUpdateCheck = v == "1";
                    else if (k == "GmAuto") GmAuto = v == "1";
                    else if (k == "GmPriority") GmPriority = v == "1";
                    else if (k == "GmServices") GmServices = v == "1";
                    else if (k == "GmBackground") GmBackground = v == "1";
                    else if (k == "GmOsd") GmOsd = v == "1";
                    else if (k == "LockPos") LockPos = v == "1";
                    else if (k == "HideMask") HideMask = int.Parse(v) & 255;
                    else if (k == "ShowClock") ShowClock = v == "1";
                    else if (k == "Fahrenheit") Fahrenheit = v == "1";
                    else if (k == "ShowTaskbar") ShowTaskbar = v == "1";
                                        else if (k == "HudTitle") HudTitle = (v.Trim().Length == 0 || v.Trim() == "PC MONITOR") ? "BMONITOR" : (v.Trim().Length > 18 ? v.Trim().Substring(0, 18) : v.Trim());   // "PC MONITOR" era o padrao antigo
                    else if (k == "SecretTheme") SecretTheme = (v == "proprayer" || v == "fatality") ? v : "";
                    else if (k == "Zoom") Zoom = Math.Max(80, Math.Min(150, int.Parse(v)));
                    else if (k == "BarZoom") BarZoom = Math.Max(80, Math.Min(180, int.Parse(v)));
                    else if (k == "LastSeen") LastSeenVersion = v.Trim();
                    else if (k == "LastCompact") LastCompact = v == "1";
                    else if (k == "FullPos") { string[] q = v.Split(','); if (q.Length == 3) { FullX = int.Parse(q[0]); FullY = int.Parse(q[1]); FullW = Math.Max(260, Math.Min(2000, int.Parse(q[2]))); } }
                    else if (k == "BarPos") { string[] q = v.Split(','); if (q.Length == 2) { BarCX = int.Parse(q[0]); BarY = int.Parse(q[1]); } }
                    else if (k == "ServiceList") { List<string> sl = new List<string>(); foreach (string part in v.Split('|')) if (part.Trim().Length > 0) sl.Add(part.Trim()); ServiceList = sl; }
                    else if (k == "GameList") GameList = ParseGameList(v);
                    else if (k == "Welcomed") { Welcomed = v == "1"; sawWelcome = true; }
                    else if (k == "Language") Language = (v.Trim() == "pt" || v.Trim() == "en" || v.Trim() == "es") ? v.Trim() : "";
                    else if (k == "WeeklyNotice") WeeklyNotice = v == "1";
                    else if (k == "Streamer") Streamer = v == "1";
                    else if (k == "BatteryAlert") BatteryAlert = v == "1";
                    else if (k == "PhoneOn") PhoneOn = v == "1";
                    else if (k == "PhoneKey") PhoneKey = v.Trim();
                    else if (k == "HookKey") HookKey = v.Trim();
                    else if (k == "RemoteOn") RemoteOn = v == "1";
                    else if (k == "WeeklyLast") WeeklyLast = v.Trim();
                    else if (k == "AlertsOn") AlertsOn = v == "1";
                    else if (k == "AlertMask") AlertMask = int.Parse(v) & 31;
                    else if (k == "Profile") { GameProfile gp = GameProfile.Parse(v); if (gp != null && FindProfile(gp.Name) == null) Profiles.Add(gp); }
                    else if (k.Length == 3 && k.StartsWith("Hk"))
                    {
                        int i = k[2] - '0';
                        string[] pr = v.Split(',');
                        if (i >= 0 && i < 5 && pr.Length == 2) { HkMods[i] = int.Parse(pr[0]) & 7; HkKeys[i] = int.Parse(pr[1]); }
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
            if (barVer < 2) BarMask |= 256;   // arquivo de configuracao antigo: os itens novos (consumo da CPU e ping) entram ligados
            if (barVer < 3) BarMask |= 512;
            if (barVer < 4) BarMask |= 1024;   // item novo: gargalo
            if (!sawWelcome && sawBarVer) Welcomed = true;   // quem ja usava o programa nao ve o assistente
        }

        static string Dir1() { return AppDomain.CurrentDomain.BaseDirectory; }
        static string Dir2() { return AppData.Dir; }

        public static void Load()
        {
            foreach (string d in new string[] { Dir1(), Dir2() })
            {
                try
                {
                    string f = Path.Combine(d, "BMonitorHUD.ini");
                    if (File.Exists(f)) { Deserialize(File.ReadAllText(f)); return; }
                }
                catch { }
            }
        }

        public static void Save()
        {
            try { File.WriteAllText(Path.Combine(Dir1(), "BMonitorHUD.ini"), Serialize()); return; } catch { }
            try { Directory.CreateDirectory(Dir2()); File.WriteAllText(Path.Combine(Dir2(), "BMonitorHUD.ini"), Serialize()); } catch { }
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
        [StructLayout(LayoutKind.Sequential)] struct NvMem { public ulong total, free, used; }
        delegate int DGetMem(IntPtr dev, out NvMem m);
        delegate int DGetThrottle(IntPtr dev, out ulong reasons);
        DGetMem getMem; DGetThrottle getThr;
        public int MemUsedMB = -1, MemTotalMB = -1;     // memoria de video
        public bool ThermalLimit, PowerLimit;           // a placa esta reduzindo o clock por temperatura / limite de energia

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
            getMem = Fn<DGetMem>(h, "nvmlDeviceGetMemoryInfo");
            getThr = Fn<DGetThrottle>(h, "nvmlDeviceGetCurrentClocksEventReasons", "nvmlDeviceGetCurrentClocksThrottleReasons");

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
            if (getMem != null) { NvMem mm; if (getMem(d, out mm) == 0) { MemUsedMB = (int)(mm.used / 1048576UL); MemTotalMB = (int)(mm.total / 1048576UL); } }
            if (getThr != null) { ulong rs; if (getThr(d, out rs) == 0) { ThermalLimit = (rs & 0x60UL) != 0; PowerLimit = (rs & 0x84UL) != 0; } }
        }

        // Ventoinhas da(s) placa(s) de vídeo NVIDIA. Retorna texto curto com o resultado real.
        public string SetFans(int percent)
        {
            if (!Ok || setFan == null) return Lang.T("GPU: driver n\u00E3o oferece controle de ventoinha");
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
            if (ok > 0) return Lang.T("GPU: ventoinhas em ") + percent + "%";
            if (notSup > 0) return Lang.T("GPU: driver n\u00E3o permite controlar ventoinhas");
            return Lang.T("GPU: falha ao controlar ventoinhas (c\u00F3d. ") + lastErr + ")";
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
            "conhost", "dllhost", "backgroundtaskhost", "lockapp", "systemsettings", "bmonitorhud", "pcmonitorhud", "taskmgr",
            "nvcontainer", "nvdisplay.container", Lang.T("nvidia share"), "rtss", "msiafterburner",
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
            return string.Format(Lang.T("Programas: {0} fechado(s){1}"), closed, failed > 0 ? ", " + failed + Lang.T(" n\u00E3o fechou") : "");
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

        const string TempName = "BMonitor HUD - Modo Gamer";
        static string PrevFile() { return AppData.Combine("gm_prev.txt"); }
        static string ActiveScheme()
        {
            System.Text.RegularExpressions.Match m = GuidRx.Match(Powercfg("/getactivescheme"));
            return m.Success ? m.Value.ToLowerInvariant() : null;
        }

        // Cria uma CÓPIA temporária do Alto Desempenho e ativa; os planos do usuário nunca são alterados.
        static string PowerOn()
        {
            string active = ActiveScheme();
            if (active == null) return Lang.T("Energia: não consegui ler o plano atual");
            prevScheme = null; tempScheme = null;

            string source = (active == HighPerf || active == Ultimate) ? active : HighPerf;
            string o = Powercfg(Lang.T("-duplicatescheme ") + source);
            System.Text.RegularExpressions.Match n = GuidRx.Match(o);
            string target = null;
            if (n.Success && lastExit == 0)
            {
                tempScheme = n.Value.ToLowerInvariant();
                Powercfg(Lang.T("/changename ") + tempScheme + " \"" + TempName + "\"");
                Powercfg(Lang.T("/setactive ") + tempScheme);
                if (lastExit == 0) target = tempScheme;
            }
            if (target == null)
            {
                if (tempScheme != null) Powercfg(Lang.T("/delete ") + tempScheme);
                tempScheme = null;
                return Lang.T("Energia: não foi possível ativar Alto Desempenho");
            }
            prevScheme = active;
            // Se o app fechar de forma inesperada, o próximo início restaura o plano anterior (RecoverPower).
            try { Directory.CreateDirectory(Path.GetDirectoryName(PrevFile())); File.WriteAllText(PrevFile(), active + "\r\n" + tempScheme); } catch { }

            foreach (string a in new string[] { "/setacvalueindex", "/setdcvalueindex" })
            {
                Powercfg(a + " " + target + Lang.T(" SUB_PROCESSOR SYSCOOLPOL 1"));        // refrigeração ATIVA (ventoinha antes de reduzir clock)
                Powercfg(a + " " + target + Lang.T(" SUB_PROCESSOR PROCTHROTTLEMIN 100")); // processador sempre em 100%
                Powercfg(a + " " + target + Lang.T(" SUB_VIDEO VIDEOIDLE 0"));             // tela nunca desliga durante a partida
                Powercfg(a + " " + target + Lang.T(" SUB_SLEEP STANDBYIDLE 0"));           // PC nunca suspende
                Powercfg(a + " " + target + Lang.T(" SUB_PCIEXPRESS ASPM 0"));
                Powercfg(a + " " + target + Lang.T(" SUB_PROCESSOR PROCTHROTTLEMAX 100"));  // estado m\u00E1ximo do processador 100%
                Powercfg(a + " " + target + Lang.T(" SUB_PROCESSOR PERFBOOSTMODE 2"));      // turbo agressivo
                Powercfg(a + " " + target + Lang.T(" SUB_PROCESSOR PERFEPP 0"));            // prefer\u00EAncia de energia/desempenho: desempenho m\u00E1ximo
                Powercfg(a + " " + target + Lang.T(" SUB_PROCESSOR CPMINCORES 100"));       // sem "estacionar" n\u00FAcleos
                Powercfg(a + " " + target + Lang.T(" SUB_PROCESSOR CPMAXCORES 100"));             // placa de vídeo sem economia de energia no PCIe
                Powercfg(a + " " + target + Lang.T(" 2a737441-1930-4402-8d77-b2bebba308a3 48e6b7a6-50f5-4782-a5d4-53bb8f07e226 0")); // USB sem suspensão (mouse/teclado/headset)
            }
            Powercfg(Lang.T("/setactive ") + target);
            return Lang.T("Energia: Alto Desempenho temporário (CPU 100%, refrigeração ativa, tela e PC não desligam)");
        }

        static string PowerOff()
        {
            if (prevScheme == null) return Lang.T("Energia: plano mantido");
            Powercfg(Lang.T("/setactive ") + prevScheme);
            if (tempScheme != null) Powercfg(Lang.T("/delete ") + tempScheme);
            prevScheme = null; tempScheme = null;
            try { File.Delete(PrevFile()); } catch { }
            return Lang.T("Energia: plano anterior restaurado");
        }

        // Chamado ao abrir o app: se o Modo Gamer ficou ligado quando o programa fechou de repente, desfaz.
        public static void RecoverPower()
        {
            try
            {
                string f = PrevFile();
                if (!File.Exists(f)) return;
                string[] l = File.ReadAllText(f).Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                File.Delete(f);
                if (l.Length < 2) return;
                string prev = l[0].Trim().ToLowerInvariant(), tmp = l[1].Trim().ToLowerInvariant();
                System.Text.RegularExpressions.Regex full = new System.Text.RegularExpressions.Regex("^" + GuidRx.ToString() + "$");
                if (!full.IsMatch(prev) || !full.IsMatch(tmp)) return;
                if (ActiveScheme() == tmp) Powercfg(Lang.T("/setactive ") + prev);
                Powercfg(Lang.T("/delete ") + tmp);
                Log.Write("Modo Gamer: plano de energia anterior restaurado após encerramento inesperado.");
            }
            catch (Exception ex) { Log.Write("RecoverPower: " + ex.Message); }
        }

        // Prioridade ALTA (nunca tempo real) para os jogos da lista enquanto o Modo Gamer estiver ligado; volta ao normal ao desligar.
        static readonly List<int> boosted = new List<int>();
        public static void BoostGames()
        {
            foreach (string n in AppSettings.GameList)
            {
                Process[] ps;
                try { ps = Process.GetProcessesByName(n); } catch { continue; }
                foreach (Process p in ps)
                {
                    try
                    {
                        if (!boosted.Contains(p.Id) && (p.PriorityClass == ProcessPriorityClass.Normal || p.PriorityClass == ProcessPriorityClass.AboveNormal))
                        { p.PriorityClass = ProcessPriorityClass.High; boosted.Add(p.Id); Log.Write("Prioridade alta: " + n); }
                    }
                    catch { }
                    finally { p.Dispose(); }
                }
            }
        }

        public static void UnboostGames()
        {
            foreach (int id in boosted)
            {
                try { using (Process p = Process.GetProcessById(id)) p.PriorityClass = ProcessPriorityClass.Normal; } catch { }
            }
            boosted.Clear();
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
                try { mon.CleanRamAsync(); lines.Add(Lang.T("RAM: limpeza iniciada")); } catch { }
            }
            if (AppSettings.GmClosePrograms && AppSettings.CloseList.Count > 0)
            {
                try { lines.Add(ProgramTools.CloseNames(AppSettings.CloseList, false, 0)); } catch (Exception ex) { Log.Write("Programas: " + ex); lines.Add("Programas: erro ao fechar"); }
            }
            if (AppSettings.GmServices && AppSettings.ServiceList.Count > 0)
            {
                try { lines.Add(ServiceTools.StopSelected()); } catch (Exception ex) { Log.Write("Servicos: " + ex); lines.Add("Servi\u00E7os: erro ao parar"); }
            }
            if (AppSettings.GmBackground)
            {
                try { lines.Add(BackgroundTools.Lower(ProgramTools.ForegroundPid())); } catch (Exception ex) { Log.Write("Segundo plano: " + ex.Message); }
            }
            On = true;
            return lines;
        }

        public static List<string> Disable(Sampler mon)
        {
            List<string> lines = new List<string>();
            try { lines.Add(PowerOff()); } catch { }
            try { UnboostGames(); } catch { }
            try { BackgroundTools.Restore(); } catch { }
            try { string sr = ServiceTools.StartStopped(); if (sr != null) lines.Add(sr); } catch { }
            try { mon.RestoreGpuFans(); } catch { }
            try { mon.RestoreBoardFans(); lines.Add(Lang.T("Ventoinhas: modo autom\u00E1tico")); } catch { }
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
                if (!p.WaitForExit(180000)) result = Lang.T("tempo esgotado");
                else if (p.ExitCode != 0) result = Lang.T("c\u00F3digo de sa\u00EDda ") + p.ExitCode;
            }
            return result;
        }

        public static string Install()
        {
            string r = Run(Lang.T("-install -silent"));
            Log.Write("PawnIO install: " + (r.Length == 0 ? "ok" : r));
            return r;
        }

        public static string Uninstall()
        {
            string r = Run(Lang.T("-uninstall -silent"));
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

        PdhArray pdhEng;   // quando o PerformanceCounter do .NET nao funciona neste PC, usa a PDH direto

        int ReadPdh()
        {
            Dictionary<string, double> sum = new Dictionary<string, double>();
            foreach (KeyValuePair<string, double> kv in pdhEng.Read())
            {
                int a = kv.Key.IndexOf("_luid_", StringComparison.Ordinal), b = kv.Key.IndexOf("_phys_", StringComparison.Ordinal);
                string k = a >= 0 && b > a ? kv.Key.Substring(a, b - a) : "x"; double c; sum.TryGetValue(k, out c); sum[k] = c + kv.Value;
            }
            double max = -1; foreach (double v in sum.Values) if (v > max) max = v;
            return max < 0 ? -1 : (int)Math.Round(Math.Min(100, max));
        }

        public int Read()
        {
            if (failed) return -1;
            if (pdhEng != null) { try { return ReadPdh(); } catch { failed = true; return -1; } }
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
                Log.Write("GPU Engine (PerformanceCounter) indispon\u00EDvel: " + ex.Message + " - tentando a PDH");
                try { pdhEng = new PdhArray(@"\GPU Engine(*engtype_3D)\Utilization Percentage"); }
                catch (Exception ex2) { failed = true; Log.Write("GPU Engine (PDH) indispon\u00EDvel: " + ex2.Message); }
                return -1;
            }
        }

        void Refresh()
        {
            lastList = DateTime.Now;
            PerformanceCounterCategory cat = new PerformanceCounterCategory(Lang.T("GPU Engine"));
            string[] inst = cat.GetInstanceNames();
            List<PerformanceCounter> l = new List<PerformanceCounter>();
            List<string> k = new List<string>();
            foreach (string n in inst)
            {
                if (l.Count >= 250) break;
                if (n.IndexOf("engtype_3D", StringComparison.OrdinalIgnoreCase) < 0) continue;
                int a = n.IndexOf("_luid_", StringComparison.Ordinal), b = n.IndexOf("_phys_", StringComparison.Ordinal);
                k.Add(a >= 0 && b > a ? n.Substring(a, b - a) : "x");
                l.Add(new PerformanceCounter(Lang.T("GPU Engine"), Lang.T("Utilization Percentage"), n, true));
            }
            foreach (PerformanceCounter old in ctr) { try { old.Dispose(); } catch { } }
            ctr = l.ToArray(); keys = k.ToArray();
        }
    }

    public class HwMon
    {
        LibreHardwareMonitor.Hardware.Computer pc;
        public bool Ok;
        public int CpuTemp = -1, GpuTemp = -1, GpuLoad = -1, CpuPower = -1;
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
            CpuTemp = -1; GpuTemp = -1; GpuLoad = -1; CpuPower = -1; ControlCount = 0;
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

        class GpuCand { public string Name; public int Temp = -1, Load = -1, Power = -1, MemUsed = -1, MemTotal = -1, Hot = -1, PowerRank; public bool Integrated; }
        public int GpuPower = -1, GpuMemUsedMB = -1, GpuMemTotalMB = -1, GpuHot = -1;   // AMD / Intel (a NVIDIA vem do NVML)

        // Pontuacao do sensor de consumo da GPU: o consumo do cartao inteiro vale mais que o do nucleo
        static int PowerRank(string n)
        {
            n = n.ToLowerInvariant();
            if (n.Contains("total board") || n.Contains("board power")) return 4;
            if (n.Contains("package")) return 3;
            if (n.Contains("gpu core") || n.Equals("gpu") || n.Contains("core")) return 2;
            return n.Contains("soc") || n.Contains("memory") ? 0 : 1;
        }

        // Memoria de video dedicada em MB: "GPU Memory Used/Total" (AMD, NVIDIA) ou "D3D Dedicated Memory Used/Total" (Intel). Compartilhada nao conta.
        public static bool IsVramSensor(string name, out bool used)
        {
            string n = name.ToLowerInvariant(); used = n.Contains("used");
            if (n.Contains("shared") || n.Contains("free")) return false;
            if (!n.Contains("memory")) return false;
            if (!(n.Contains("used") || n.Contains("total"))) return false;
            return n.StartsWith("gpu memory") || n.Contains("dedicated");
        }

        public void Poll()
        {
            if (!Ok || pc == null) return;
            int pkg = -1, tctl = -1, coreMax = -1, anyCpu = -1, pkgW = -1, coreW = -1;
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
                            else if (gc != null && n.IndexOf("Hot Spot", StringComparison.OrdinalIgnoreCase) >= 0) gc.Hot = t;
                            else if (gc != null && (n.IndexOf("Core", StringComparison.OrdinalIgnoreCase) >= 0 || gc.Temp < 0)) gc.Temp = t;
                        }
                        else if (gc != null && s.SensorType == LibreHardwareMonitor.Hardware.SensorType.Power)
                        {
                            int rk = PowerRank(n);
                            if (v >= 0.5f && v <= 1000 && rk >= gc.PowerRank) { gc.PowerRank = rk; gc.Power = (int)Math.Round(v); }
                        }
                        else if (gc != null && s.SensorType == LibreHardwareMonitor.Hardware.SensorType.SmallData)
                        {
                            bool isUsed;
                            if (IsVramSensor(n, out isUsed)) { if (isUsed) gc.MemUsed = (int)Math.Round(v); else gc.MemTotal = (int)Math.Round(v); }
                        }
                        else if (cpu && s.SensorType == LibreHardwareMonitor.Hardware.SensorType.Power)
                        {
                            if (v < 0.5f || v > 1000) continue;
                            if (n.IndexOf("Package", StringComparison.OrdinalIgnoreCase) >= 0) pkgW = (int)Math.Round(v);
                            else if (n.Equals("CPU Cores", StringComparison.OrdinalIgnoreCase)) coreW = (int)Math.Round(v);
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
            CpuPower = pkgW >= 0 ? pkgW : coreW;

            // várias GPUs (ex.: Radeon dedicada + gráficos integrados): escolhe a dedicada / mais ativa
            GpuCand best = null; int bestScore = -1;
            foreach (GpuCand g in gpus)
            {
                int score = (g.Integrated ? 0 : 1000) + (g.Load > 0 ? g.Load : 0) + (g.Temp >= 0 ? 1 : 0);
                if (score > bestScore) { bestScore = score; best = g; }
            }
            if (best != null) { GpuTemp = best.Temp; GpuLoad = best.Load; GpuName = best.Name; GpuPower = best.Power; GpuMemUsedMB = best.MemUsed; GpuMemTotalMB = best.MemTotal; GpuHot = best.Hot; }
            else { GpuTemp = -1; GpuLoad = -1; GpuPower = -1; GpuMemUsedMB = -1; GpuMemTotalMB = -1; GpuHot = -1; }
        }

        // Coloca TODOS os controles de ventoinha encontrados (placa-mãe, GPU...) na porcentagem pedida
        public string SetFans(int percent)
        {
            if (!Ok || pc == null) return Lang.T("Ventoinhas: sensores desativados");
            int n = 0, fail = 0;
            foreach (LibreHardwareMonitor.Hardware.IHardware top in pc.Hardware)
                Walk(top, delegate(LibreHardwareMonitor.Hardware.IHardware hw)
                {
                    foreach (LibreHardwareMonitor.Hardware.ISensor s in hw.Sensors)
                    {
                        if (s.SensorType != LibreHardwareMonitor.Hardware.SensorType.Control || s.Control == null) continue;
                        try { s.Control.SetSoftware(percent); if (!touched.Contains(s.Control)) touched.Add(s.Control); n++; }
                        catch { fail++; }
                    }
                });
            if (n > 0) return Lang.T("Ventoinhas: ") + n + Lang.T(" controle(s) em ") + percent + "%";
            if (fail > 0) return Lang.T("Ventoinhas: falha ao controlar");
            return Lang.T("Ventoinhas: nenhum controle compat\u00EDvel");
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

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern uint ExtractIconEx(string file, int index, IntPtr[] large, IntPtr[] small, uint count);
        [DllImport("user32.dll")] static extern IntPtr CopyIcon(IntPtr h);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
        static Icon small;

        // Icone no tamanho pequeno do sistema (bandeja: 16 px em 100%), escolhido direto do arquivo para ficar nitido.
        public static Icon GetSmall()
        {
            if (small != null) return small;
            try
            {
                IntPtr[] l = new IntPtr[1], s = new IntPtr[1];
                if (ExtractIconEx(Application.ExecutablePath, 0, l, s, 1) > 0 && s[0] != IntPtr.Zero)
                {
                    small = Icon.FromHandle(CopyIcon(s[0]));
                    DestroyIcon(s[0]); if (l[0] != IntPtr.Zero) DestroyIcon(l[0]);
                }
            }
            catch { }
            if (small == null) small = Get();
            return small;
        }
    }

    static class Native
    {
        [DllImport("user32.dll")] public static extern bool ReleaseCapture();
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int x, y; }
        [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int cx, cy; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
        [DllImport("user32.dll", SetLastError = true)] public static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, IntPtr pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr hDC);
        [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObj);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr hObj);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr hDC);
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
        public volatile string Status = Lang.T("iniciando...");
        public volatile bool Running;

        const string SessionName = "BMonitorHUD_FPS";
        static readonly Guid DxgiGuid = new Guid("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9");
        static readonly Guid D3D9Guid = new Guid("783ACA0A-790E-4D7F-8451-AA850511C6B9");
        static readonly long DxgiA, DxgiB, D3d9A, D3d9B;
        static readonly Guid NetGuid = new Guid("7DD42A49-5329-4832-8DFD-43D979153A88");   // Microsoft-Windows-Kernel-Network (para achar o servidor do jogo)
        static readonly long NetA, NetB;

        static EtwFps()
        {
            byte[] d = DxgiGuid.ToByteArray();
            DxgiA = BitConverter.ToInt64(d, 0); DxgiB = BitConverter.ToInt64(d, 8);
            d = D3D9Guid.ToByteArray();
            D3d9A = BitConverter.ToInt64(d, 0); D3d9B = BitConverter.ToInt64(d, 8);
            d = NetGuid.ToByteArray();
            NetA = BitConverter.ToInt64(d, 0); NetB = BitConverter.ToInt64(d, 8);
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate void EventRecordCb(IntPtr rec);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern uint StartTrace(out ulong handle, string name, IntPtr props);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern uint ControlTrace(ulong handle, string name, IntPtr props, uint code);
        [DllImport("advapi32.dll")] static extern uint EnableTraceEx2(ulong handle, ref Guid provider, uint control, byte level, ulong matchAny, ulong matchAll, uint timeout, IntPtr parameters);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern ulong OpenTrace(IntPtr logfile);
        [DllImport("advapi32.dll")] static extern uint ProcessTrace(ulong[] handles, uint count, IntPtr start, IntPtr end);
        [DllImport("advapi32.dll")] static extern uint CloseTrace(ulong handle);

        // Para onde cada processo envia pacotes (so enderecos publicos, IPv4): o servidor do jogo e o destino com mais envios recentes
        class Peer { public double Udp, Tcp; public long Last; }
        readonly Dictionary<int, Dictionary<uint, Peer>> peers = new Dictionary<int, Dictionary<uint, Peer>>();
        readonly Dictionary<int, uint> curServer = new Dictionary<int, uint>();   // servidor atual de cada processo (para a histerese)
        bool netOn, netTried;
        public int NetEvents;     // eventos de envio de rede recebidos (diagnostico)
        int netSamples;

        public void SetNet(bool on)
        {
            if (on == netOn || session == 0 || !Running) return;
            if (on && netTried) { }
            Guid g = NetGuid;
            uint r = EnableTraceEx2(session, ref g, on ? 1u : 0u, 5, ulong.MaxValue, 0, 0, IntPtr.Zero);
            if (r == 0) { netOn = on; if (!on) lock (lk) peers.Clear(); }
            else if (!netTried) Log.Write("ETW rede: erro " + r);
            netTried = true;
        }

        static bool IsPublic(byte[] a)
        {
            if (a[0] == 0 || a[0] == 10 || a[0] == 127 || a[0] >= 224) return false;
            if (a[0] == 169 && a[1] == 254) return false;
            if (a[0] == 172 && a[1] >= 16 && a[1] <= 31) return false;
            if (a[0] == 192 && a[1] == 168) return false;
            if (a[0] == 100 && a[1] >= 64 && a[1] <= 127) return false;
            return true;
        }

        // payload dos eventos de envio (IPv4): PID @0, tamanho @4, endereco de destino @8, endereco de origem @12, porta de destino @16
        void OnNetSend(IntPtr rec, bool udp)
        {
            IntPtr ud = Marshal.ReadIntPtr(rec, 96);
            int len = Marshal.ReadInt16(rec, 86) & 0xFFFF;
            if (ud == IntPtr.Zero || len < 20) return;
            NetEvents++;
            if (netSamples < 4)   // guarda algumas amostras no log para conferir o formato dos dados
            {
                netSamples++;
                byte[] raw = new byte[Math.Min(len, 28)];
                for (int i = 0; i < raw.Length; i++) raw[i] = Marshal.ReadByte(ud, i);
                Log.Write("Ping: amostra de evento de rede (" + (udp ? "UDP" : "TCP") + ", " + len + " bytes): " + BitConverter.ToString(raw));
            }
            int pid = Marshal.ReadInt32(ud, 0);
            byte[] ad = new byte[4];
            for (int i = 0; i < 4; i++) ad[i] = Marshal.ReadByte(ud, 8 + i);
            if (!IsPublic(ad)) return;
            uint key = BitConverter.ToUInt32(ad, 0);
            long now = Stopwatch.GetTimestamp();
            lock (lk)
            {
                Dictionary<uint, Peer> d;
                if (!peers.TryGetValue(pid, out d)) { d = new Dictionary<uint, Peer>(); peers[pid] = d; }
                Peer p;
                if (!d.TryGetValue(key, out p)) { p = new Peer(); p.Last = now; d[key] = p; }
                double k = Math.Exp(-((now - p.Last) / (double)freq) / 10.0);   // contagem com esquecimento (10 s)
                p.Udp *= k; p.Tcp *= k;
                if (udp) p.Udp += 1; else p.Tcp += 1;
                p.Last = now;
            }
        }

        // Servidor do jogo = destino mais ativo agora (UDP pesa mais que TCP). false = ainda sem trafego suficiente.
        public bool GetServer(int pid, out string ip)
        {
            ip = "";
            lock (lk)
            {
                Dictionary<uint, Peer> d;
                if (!peers.TryGetValue(pid, out d)) return false;
                long now = Stopwatch.GetTimestamp();
                double best = 0; uint bestKey = 0;
                foreach (KeyValuePair<uint, Peer> kv in d)
                {
                    double dt = (now - kv.Value.Last) / (double)freq;
                    if (dt > 15) continue;
                    double score = (kv.Value.Udp * 3 + kv.Value.Tcp) * Math.Exp(-dt / 10.0);
                    if (score > best) { best = score; bestKey = kv.Key; }
                }
                if (best < 6) return false;
                // histerese: so troca de servidor quando o atual parou de enviar ou outro passou a ter o dobro da atividade (evita ficar alternando)
                uint cur; Peer cp;
                if (curServer.TryGetValue(pid, out cur) && cur != bestKey && d.TryGetValue(cur, out cp))
                {
                    double dtc = (now - cp.Last) / (double)freq;
                    double cs = (cp.Udp * 3 + cp.Tcp) * Math.Exp(-dtc / 10.0);
                    if (dtc <= 8 && cs * 2 >= best) bestKey = cur;
                }
                curServer[pid] = bestKey;
                ip = new System.Net.IPAddress(BitConverter.GetBytes(bestKey)).ToString();
                return true;
            }
        }

        EventRecordCb cb;
        Thread th;
        ulong session;
        volatile bool stop;
        readonly object lk = new object();
        readonly Dictionary<int, Queue<long>> frames = new Dictionary<int, Queue<long>>();
        readonly Dictionary<int, long> lastTs = new Dictionary<int, long>();   // instante do ultimo quadro de cada processo
        public static long StatsFrom;                                                   // instante em que a media foi ligada
        public const int WindowSec = 300;                                       // janela da media e do 1% low: 5 minutos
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
                if (IntPtr.Size != 8) { Status = Lang.T("requer Windows 64 bits"); return; }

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
                    Status = err == 5 ? Lang.T("execute como Administrador") : Lang.T("erro ETW ") + err;
                    Log.Write("ETW StartTrace erro " + err);
                    return;
                }

                Guid g1 = DxgiGuid, g2 = D3D9Guid;
                uint e1 = EnableTraceEx2(session, ref g1, 1, 5, ulong.MaxValue, 0, 0, IntPtr.Zero);
                uint e2 = EnableTraceEx2(session, ref g2, 1, 5, ulong.MaxValue, 0, 0, IntPtr.Zero);
                if (e1 != 0 && e2 != 0)
                {
                    Status = Lang.T("falha ao ativar eventos (") + e1 + ")";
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
                    Status = Lang.T("falha ao abrir o trace");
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
                if (!stop) Status = Lang.T("encerrado");
            }
            catch (Exception ex)
            {
                Running = false;
                Status = Lang.T("indispon\u00EDvel");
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
                if (a == NetA && b == NetB) { if (id == 42 || id == 10) OnNetSend(rec, id == 42); return; }   // envio UDP / TCP IPv4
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
                    // travada (stutter): quadro que demorou 2,5x a media recente e mais de 45 ms
                    long prev;
                    if (lastTs.TryGetValue(pid, out prev) && ts > prev)
                    {
                        double dtMs = (ts - prev) * 1000.0 / freq;
                        double ema;
                        if (!emaMs.TryGetValue(pid, out ema)) ema = dtMs;
                        if (dtMs < 1000)
                        {
                            if (dtMs > 45 && dtMs > ema * 2.5) { stutN++; stutPid = pid; if (dtMs > stutWorst) stutWorst = dtMs; }
                            else ema = ema * 0.95 + dtMs * 0.05;
                            emaMs[pid] = ema;
                        }
                    }
                    q.Enqueue(ts);
                    while (q.Count > 0 && q.Peek() < ts - WindowSec * freq) q.Dequeue();   // janela de 5 min (media e 1% low)
                    lastTs[pid] = ts;
                }
            }
            catch { }
        }

        readonly Dictionary<int, double> emaMs = new Dictionary<int, double>();
        int stutN, stutPid; double stutWorst;
        // travadas desde a ultima chamada (o Sampler chama 1x por segundo); devolve 0 se for de outro processo
        public int TakeStutters(int pid, out int worstMs)
        {
            lock (lk)
            {
                int n = stutPid == pid ? stutN : 0; worstMs = n > 0 ? (int)stutWorst : 0;
                stutN = 0; stutWorst = 0;
                return n;
            }
        }

        // Tempo medio entre quadros e desvio padrao no ultimo segundo (quadros muito regulares = FPS limitado por V-Sync ou limitador)
        public bool GetFrameVar(int pid, out double avgMs, out double sdMs)
        {
            avgMs = 0; sdMs = 0;
            lock (lk)
            {
                Queue<long> q;
                if (!frames.TryGetValue(pid, out q) || q.Count < 12) return false;
                long[] arr = q.ToArray(); int n = arr.Length;
                if (Stopwatch.GetTimestamp() - arr[n - 1] > freq * 3 / 2) return false;
                long limit = arr[n - 1] - freq; int s = n - 1;
                while (s > 0 && arr[s - 1] >= limit) s--;
                int m = n - s - 1; if (m < 8) return false;
                double sum = 0, sq = 0;
                for (int i = s + 1; i < n; i++) { double d = (arr[i] - arr[i - 1]) * 1000.0 / freq; sum += d; sq += d * d; }
                avgMs = sum / m; double var = sq / m - avgMs * avgMs; sdMs = var > 0 ? Math.Sqrt(var) : 0;
                return true;
            }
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

        // Media e 1% low dentro da janela de 5 min (ou do tempo medido ate agora, se for menos):
        // media = quadros / tempo; 1% low = FPS medio dos 1% quadros mais lentos. 'seconds' = quanto tempo ja foi contado.
        public bool GetStats(int pid, out int avg, out int low1, out double seconds)
        {
            avg = -1; low1 = -1; seconds = 0;
            lock (lk)
            {
                Queue<long> q;
                if (!frames.TryGetValue(pid, out q) || q.Count < 60) return false;
                long[] arr = q.ToArray();
                int n = arr.Length;
                if (Stopwatch.GetTimestamp() - arr[n - 1] > freq * 3 / 2) return false;   // parou de apresentar quadros
                long minTs = Math.Max(arr[n - 1] - (long)WindowSec * freq, StatsFrom);   // so conta a partir de quando a media foi ligada
                int s = 0; while (s < n - 1 && arr[s] < minTs) s++;                         // so o que esta dentro da janela
                int m = n - s;
                if (m < 60) return false;
                double span = (arr[n - 1] - arr[s]) / (double)freq;
                seconds = Math.Min(span, WindowSec);
                if (span < 3) return false;                                              // pouco tempo medido
                avg = (int)Math.Round((m - 1) / span);
                double[] dt = new double[m - 1];
                for (int i = s + 1; i < n; i++) dt[i - s - 1] = (arr[i] - arr[i - 1]) * 1000.0 / freq;
                Array.Sort(dt);
                int k = Math.Max(1, (int)Math.Ceiling((m - 1) * 0.01));
                double sum = 0;
                for (int j = 0; j < k; j++) sum += dt[dt.Length - 1 - j];
                if (sum > 0) low1 = (int)Math.Round(1000.0 / (sum / k));
                return true;
            }
        }
        // Media e 1% low entre dois instantes (Stopwatch) dentro da janela de 5 min; null se houver poucos quadros
        public int[] GetRange(int pid, long from, long to)
        {
            lock (lk)
            {
                Queue<long> q;
                if (!frames.TryGetValue(pid, out q) || q.Count < 60) return null;
                long[] arr = q.ToArray();
                int s = 0; while (s < arr.Length && arr[s] < from) s++;
                int e = arr.Length - 1; while (e > s && arr[e] > to) e--;
                int m = e - s + 1;
                if (m < 60) return null;
                double span = (arr[e] - arr[s]) / (double)freq;
                if (span < 10) return null;
                double[] dt = new double[m - 1];
                for (int i = s + 1; i <= e; i++) dt[i - s - 1] = (arr[i] - arr[i - 1]) * 1000.0 / freq;
                Array.Sort(dt);
                int k = Math.Max(1, (int)Math.Ceiling(dt.Length * 0.01));
                double sum = 0; for (int j = 0; j < k; j++) sum += dt[dt.Length - 1 - j];
                return new int[] { (int)Math.Round((m - 1) / span), sum > 0 ? (int)Math.Round(1000.0 / (sum / k)) : 0 };
            }
        }

        public void Prune()
        {
            lock (lk)
            {
                long now = Stopwatch.GetTimestamp();
                List<int> dead = new List<int>();
                foreach (KeyValuePair<int, Queue<long>> kv in frames)
                {
                    long lt;
                    if (kv.Value.Count == 0 || !lastTs.TryGetValue(kv.Key, out lt) || now - lt > freq * 10) dead.Add(kv.Key);   // 10 s sem quadros: a contagem recomeca
                }
                foreach (int k in dead) { frames.Remove(k); lastTs.Remove(k); emaMs.Remove(k); }
                List<int> oldPeers = new List<int>();
                foreach (KeyValuePair<int, Dictionary<uint, Peer>> pk in peers)
                {
                    List<uint> gone = new List<uint>();
                    foreach (KeyValuePair<uint, Peer> e in pk.Value) if ((now - e.Value.Last) / (double)freq > 60) gone.Add(e.Key);
                    foreach (uint u in gone) pk.Value.Remove(u);
                    if (pk.Value.Count == 0) oldPeers.Add(pk.Key);
                }
                foreach (int pk2 in oldPeers) peers.Remove(pk2);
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
        public int GpuMemUsedMB = -1, GpuMemTotalMB = -1;   // VRAM (NVIDIA)
        public bool GpuThermalLimit, GpuPowerLimit;
        public double RamUsedGB, RamTotalGB, RamPercent;
        public int GpuUsage = -1, GpuTemp = -1, GpuPower = -1;
        public string GpuName = "";
        public DiskInfo[] Disks = new DiskInfo[0];
        public double NetDown, NetUp;
        public int GamePid;                         // processo do jogo em foco (com FPS); 0 = nenhum
        public string GameName = "";                // nome do processo do jogo (minusculo, sem .exe)
        public string GpuMemSource = "";             // de onde vem a leitura de VRAM
        public double FrameAvgMs, FrameSdMs;         // tempo medio dos quadros no ultimo segundo e a variacao (desvio padrao), em ms
        public int StutterSec, StutterWorstMs;      // travadas no ultimo segundo e a pior (ms)
        public string PingTarget = "";              // endereco medido agora
        public string PingNote = "";                // por que o ping do jogo nao esta ativo (diagnostico exibido no HUD)
        public bool PingIsGame, PingBlocked;        // medindo o servidor do jogo? / o servidor do jogo nao responde a ping
        readonly Dictionary<int, string> pidNames = new Dictionary<int, string>();
        public int PingMs = -1, PingAvg = -1, PingJitter = 0, PingLoss = 0;   // ping: ultimo, media, variacao (jitter) e perda (%) das ultimas 30 medicoes
        readonly Queue<int> pingHist = new Queue<int>();
        public int CpuTemp = -1, CpuPower = -1;
        public ProcInfo[] TopProcs = new ProcInfo[0];
        public int Fps = -1, FpsAvg = -1, FpsLow1 = -1;   // FPS atual, media e 1% low (janela de 5 min)
        public double FpsSeconds;                       // quanto tempo ja foi contado (ate 300 s)
        public string FpsHint = "";
        public string CleanMsg = "";
        public DateTime CleanMsgTime = DateTime.MinValue;

        volatile bool stop;
        volatile bool cleaning;
        Thread thread;
        Process nv;
        EtwFps etw = new EtwFps();
        public int[] FrameRange(int pid, long from, long to) { return etw.GetRange(pid, from, to); }   // piloto automatico
        Nvml nvml = new Nvml();
        HwMon hw = new HwMon();
        GpuEngineUsage gpuEng = new GpuEngineUsage();
        GpuMemory gpuMem = new GpuMemory();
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
            GpuHint = (nvml.Ok || nv != null || hw.Ok) ? "" : Lang.T("sensores de GPU indispon\u00EDveis (veja o log)");
            Thread pt = new Thread(PingLoop); pt.IsBackground = true; pt.Start();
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
                    try { GameAnalyzer.Tick(this); } catch { }
                    try { AutoRules.Tick(this); } catch { }
                    if (tick % 5 == 0) { try { ReadProcs(); } catch { } }
                    if (tick % 10 == 0) { try { ReadDisks(); } catch { } }
                    if (tick % 5 == 2) { try { ReadCpuTemp(); } catch { } }
                    if (tick == 3 && GpuName.Length == 0) { try { FallbackGpuName(); } catch { } }
                    tick++;
                }
                else if (AppSettings.AutoRam)
                {
                    // HUD oculto: nao coleta o resto, mas a limpeza automatica de RAM continua valendo
                    try { ReadRam(); } catch { }
                    try { CheckAutoRam(); } catch { }
                }
                Thread.Sleep(1000);
            }
        }

        // Ping continuo (ICMP) em outra thread, para uma resposta lenta nao travar as demais leituras.
        // Com um jogo em foco mede ate o servidor do jogo (achado pelo trafego de rede do processo); sem jogo, ate o servidor geral das configuracoes.
        void PingLoop()
        {
            System.Net.NetworkInformation.Ping pinger = new System.Net.NetworkInformation.Ping();
            string lastGameIp = ""; int gameFails = 0, noSrv = 0;
            while (!stop)
            {
                try
                {
                    bool want = Enabled && AppSettings.Bar(512);
                    etw.SetNet(want && AppSettings.PingGame);
                    if (want)
                    {
                        string host = AppSettings.PingHost, ip = ""; bool game = false;
                        bool found = AppSettings.PingGame && GamePid != 0 && etw.GetServer(GamePid, out ip);
                        if (!AppSettings.PingGame) PingNote = "";
                        else if (GamePid == 0) { PingNote = Lang.T("sem jogo em foco: mostrando o ping geral"); noSrv = 0; }
                        else if (!found) { PingNote = "jogo em foco (pid " + GamePid + "), aguardando o trafego de rede... eventos: " + etw.NetEvents; if (++noSrv == 20) Log.Write("Ping: jogo em foco (pid " + GamePid + ") sem servidor detectado; eventos de rede recebidos: " + etw.NetEvents); }
                        else { PingNote = ""; noSrv = 0; }
                        if (found)
                        {
                            if (ip != lastGameIp) { lastGameIp = ip; gameFails = 0; PingBlocked = false; Log.Write("Ping: servidor do jogo detectado: " + ip); }   // servidor novo (outra partida): recomeca
                            if (gameFails < 5) { host = ip; game = true; } else PingBlocked = true;      // 5 falhas seguidas: o servidor nao responde a ping, usa o geral
                        }
                        else if (GamePid == 0) { lastGameIp = ""; gameFails = 0; PingBlocked = false; }
                        if (game != PingIsGame || host != PingTarget) { lock (pingHist) pingHist.Clear(); }
                        PingTarget = host; PingIsGame = game;

                        int ms = -1;
                        try { PingReply r = pinger.Send(host, 1500); if (r.Status == IPStatus.Success) ms = (int)Math.Max(1, r.RoundtripTime); } catch { }
                        if (game) { if (ms < 0) gameFails++; else gameFails = 0; }

                        int[] h; lock (pingHist) { pingHist.Enqueue(ms); while (pingHist.Count > 30) pingHist.Dequeue(); h = pingHist.ToArray(); }
                        int ok = 0, sum = 0, last = -1; double jit = 0; int jn = 0;
                        foreach (int v in h) { if (v < 0) continue; ok++; sum += v; if (last >= 0) { jit += Math.Abs(v - last); jn++; } last = v; }
                        PingAvg = ok > 0 ? sum / ok : -1;
                        PingJitter = jn > 0 ? (int)Math.Round(jit / jn) : 0;
                        PingLoss = (int)Math.Round((h.Length - ok) * 100.0 / h.Length);
                        PingMs = ms;
                    }
                    else { PingMs = -1; PingAvg = -1; PingJitter = 0; PingLoss = 0; PingIsGame = false; PingBlocked = false; PingTarget = ""; lock (pingHist) pingHist.Clear(); }
                }
                catch { }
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
                GpuMemUsedMB = nvml.MemUsedMB; GpuMemTotalMB = nvml.MemTotalMB; GpuMemSource = "NVML"; GpuThermalLimit = nvml.ThermalLimit; GpuPowerLimit = nvml.PowerLimit;
                if (nvml.Name.Length > 0) GpuName = nvml.Name;
                return;
            }
            // sem NVIDIA: se os sensores ainda não deram o uso da GPU, tenta os contadores do Windows
            if (GpuUsage < 0)
            {
                int u = gpuEng.Read();
                if (u >= 0) GpuUsage = u;
            }
            // memoria de video: se os sensores nao deram, usa os contadores do Windows (funciona em AMD, Intel e NVIDIA)
            if (GpuMemTotalMB <= 0 || GpuMemUsedMB < 0)
            {
                int used, total;
                if (gpuMem.Read(out used, out total)) { GpuMemUsedMB = used; GpuMemTotalMB = total; GpuMemSource = Lang.T("contadores do Windows"); }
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
            if (!nvml.Ok) return Lang.T("GPU: driver NVIDIA (NVML) n\u00E3o encontrado");
            return nvml.SetFans(pct);
        }

        public void RestoreGpuFans() { nvml.RestoreFans(); }

        void StartNvidia()
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(FindSmi(),
                    Lang.T("--query-gpu=utilization.gpu,temperature.gpu,power.draw,name --format=csv,noheader,nounits -lms 1500"));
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
                if (AppSettings.AntiCheat) { hw.Close(); return; }   // modo anti-cheat: nenhuma leitura de baixo nivel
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

        public void StopSensors() { lock (hwLock) { try { hw.RestoreFans(); } catch { } hw.Close(); } }

        static bool IsAdmin() { try { return new System.Security.Principal.WindowsPrincipal(System.Security.Principal.WindowsIdentity.GetCurrent()).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator); } catch { return false; } }

        // Estado de cada fonte de dados do programa: {nome, ok|aviso|info, detalhe}
        public List<string[]> HealthReport()
        {
            List<string[]> r = new List<string[]>();
            Action<string, string, string> add = delegate(string n, string st, string d) { r.Add(new string[] { n, st, d }); };
            add("CPU", "ok", string.Format(Lang.T("uso {0}% em {1} n\u00FAcleos l\u00F3gicos"), (int)CpuTotal, CpuCores.Length));
            if (CpuTemp >= 0) add(Lang.T("Temperatura da CPU"), "ok", CpuTemp + " \u00B0C"); else add(Lang.T("Temperatura da CPU"), AppSettings.AntiCheat ? "info" : "aviso", CpuTempHint.Length > 0 ? CpuTempHint : Lang.T("sem leitura"));
            if (hw.Ok) add(Lang.T("Sensores avan\u00E7ados"), "ok", hw.FullMode ? Lang.T("ativos (CPU + placa-m\u00E3e + GPU)") : Lang.T("ativos (s\u00F3 GPU)"));
            else if (AppSettings.AntiCheat) add(Lang.T("Sensores avan\u00E7ados"), "info", Lang.T("modo anti-cheat ativo (sem leitura da CPU)"));
            else if (!AppSettings.UseSensors) add(Lang.T("Sensores avan\u00E7ados"), "info", Lang.T("sensores desligados (Configura\u00E7\u00F5es > Sensores)"));
            else add(Lang.T("Sensores avan\u00E7ados"), "aviso", hw.Error.Length > 0 ? hw.Error : Lang.T("n\u00E3o iniciaram"));
            add(Lang.T("Driver de sensores (PawnIO)"), PawnIo.Installed() ? "ok" : "info", PawnIo.Installed() ? Lang.T("instalado") : Lang.T("n\u00E3o instalado (a temperatura da CPU precisa dele)"));
            string gsrc = nvml.Ok ? "NVML (NVIDIA)" : (hw.Ok && hw.GpuLoad >= 0 ? "LibreHardwareMonitor" : Lang.T("contadores do Windows"));
            add("GPU", GpuUsage >= 0 ? "ok" : "aviso", (GpuName.Length > 0 ? GpuName : Lang.T("n\u00E3o detectada")) + (GpuUsage >= 0 ? " \u00B7 " + GpuUsage + "% \u00B7 " + gsrc : " \u00B7 " + Lang.T("sem leitura de uso")));
            if (GpuTemp >= 0) add(Lang.T("Temperatura da GPU"), "ok", GpuTemp + " \u00B0C"); else add(Lang.T("Temperatura da GPU"), "aviso", GpuHint.Length > 0 ? GpuHint : Lang.T("sem leitura"));
            add(Lang.T("Consumo da GPU"), GpuPower > 0 ? "ok" : "info", GpuPower > 0 ? GpuPower + " W" : Lang.T("indispon\u00EDvel nesta placa"));
            if (GpuMemTotalMB >= 1024 && GpuMemUsedMB >= 0) add("VRAM", "ok", string.Format("{0:0.0} / {1:0.0} GB \u00B7 {2}", GpuMemUsedMB / 1024.0, GpuMemTotalMB / 1024.0, GpuMemSource));
            else add("VRAM", "info", GpuMemTotalMB > 0 && GpuMemTotalMB < 1024 ? Lang.T("placa com pouca mem\u00F3ria dedicada (gr\u00E1ficos integrados): n\u00E3o entra no diagn\u00F3stico") : Lang.T("sem leitura"));
            add("RAM", "ok", string.Format("{0:0.0} / {1:0.0} GB", RamUsedGB, RamTotalGB));
            bool admin = IsAdmin();
            if (etw.Running) add(Lang.T("FPS (eventos do Windows)"), "ok", Lang.T("ativo") + (Fps > 0 ? " \u00B7 " + Fps + " FPS" : ""));
            else add(Lang.T("FPS (eventos do Windows)"), "aviso", etw.Status + (admin ? "" : " \u00B7 " + Lang.T("execute como Administrador")));
            if (PingMs >= 0) add("Ping", "ok", PingMs + " ms \u00B7 " + AppSettings.Hide(PingTarget) + (PingIsGame ? " (" + Lang.T("servidor do jogo") + ")" : "")); else add("Ping", "aviso", Lang.T("sem resposta de ") + AppSettings.Hide(PingTarget));
            add(Lang.T("Programa"), "info", "v" + Updater.VersionText + " \u00B7 " + (admin ? Lang.T("como Administrador") : Lang.T("sem privil\u00E9gios de administrador")) + " \u00B7 " + Lang.Code);
            return r;
        }

        void PollSensors()
        {
            lock (hwLock)
            {
                if (!hw.Ok) { CpuPower = -1; return; }
                hw.Poll();
                CpuPower = hw.CpuPower;
                if (hw.CpuTemp >= 0) { CpuTemp = hw.CpuTemp; CpuTempHint = ""; }
                if (!nvml.Ok)
                {
                    if (hw.GpuName.Length > 0) GpuName = hw.GpuName;
                    if (hw.GpuLoad >= 0) GpuUsage = hw.GpuLoad;
                    if (hw.GpuTemp >= 0) { GpuTemp = hw.GpuTemp; GpuHint = ""; }
                    else GpuHint = Lang.T("sem leitura de temperatura nesta GPU");
                    GpuPower = hw.GpuPower;
                    GpuMemUsedMB = hw.GpuMemUsedMB; GpuMemTotalMB = hw.GpuMemTotalMB; if (hw.GpuMemTotalMB > 0) GpuMemSource = "LibreHardwareMonitor";
                    GpuThermalLimit = hw.GpuHot >= 100;   // AMD: ponto quente (hot spot) a 100 °C ou mais = a placa esta reduzindo o clock por calor
                }
            }
        }

        public string SetBoardFans(int pct)
        {
            lock (hwLock)
            {
                if (AppSettings.AntiCheat) return Lang.T("Ventoinhas: modo anti-cheat ativo");
                if (!hw.Ok) return PawnIo.Installed() ? Lang.T("Ventoinhas: sensores desativados") : Lang.T("Ventoinhas: driver de sensores ausente");
                return hw.SetFans(pct);
            }
        }

        public void RestoreBoardFans() { lock (hwLock) hw.RestoreFans(); }
        string ComputeTempHint()
        {
            if (AppSettings.AntiCheat) return Lang.T("modo anti-cheat ativo (sem leitura da CPU)");
            if (!AppSettings.UseSensors) return Lang.T("sensores desligados (Configura\u00E7\u00F5es > Sensores)");
            if (!PawnIo.Installed()) return Lang.T("driver n\u00E3o instalado (Configura\u00E7\u00F5es > Sensores)");
            if (!hw.Ok) return Lang.T("falha ao abrir sensores (veja o log)");
            return Lang.T("sem leitura nesta CPU");
        }

        public string SensorStatus()
        {
            bool inst = PawnIo.Installed();
            string t = CpuTemp >= 0 ? CpuTemp + " \u00B0C" : Lang.T("sem leitura");
            return (AppSettings.AntiCheat ? Lang.T("MODO ANTI-CHEAT ATIVO: sem driver e sem leitura avan\u00E7ada\n") : "") + Lang.T("Driver PawnIO: ") + (inst ? Lang.T("instalado") : Lang.T("N\u00C3O instalado")) +
                   Lang.T("\nSensores: ") + (hw.Ok ? (hw.FullMode ? Lang.T("ativos (CPU + placa-m\u00E3e + GPU)") : Lang.T("ativos (s\u00F3 GPU)")) : Lang.T("inativos")) +
                   "\nGPU: " + (GpuName.Length > 0 ? GpuName : Lang.T("n\u00E3o detectada")) + (GpuTemp >= 0 ? "  " + GpuTemp + " \u00B0C" : "") +
                   Lang.T("\nTemperatura da CPU: ") + t +
                   Lang.T("\nControles de ventoinha encontrados: ") + hw.ControlCount;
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
            FpsAvg = -1; FpsLow1 = -1; FpsSeconds = 0;
            if (etw.Running)
            {
                uint pid;
                GetWindowThreadProcessId(GetForegroundWindow(), out pid);
                int p = (int)pid;
                if (p == 0 || p == ownPid) p = lastFg; else lastFg = p; // nosso HUD/configurações em foco: mantém o último app
                if (p != 0) fps = etw.GetFps(p);
                int gp = 0;
                if (p != 0 && fps > 0)
                {
                    string nm;
                    if (!pidNames.TryGetValue(p, out nm)) { try { using (Process pr = Process.GetProcessById(p)) nm = pr.ProcessName.ToLowerInvariant(); } catch { nm = ""; } pidNames[p] = nm; if (pidNames.Count > 200) pidNames.Clear(); }
                    // jogo = o que esta na lista, ou qualquer programa em foco que desenhe 20+ quadros/s e nao seja navegador, player, chat etc. (lista GameScanner.NotGames)
                    if (nm.Length > 0 && (AppSettings.GameList.Contains(nm) || (fps >= 20 && !ProgramTools.IsProtected(nm) && Array.IndexOf(GameScanner.NotGames, nm) < 0))) gp = p;
                }
                GamePid = gp;
                StutterSec = 0; StutterWorstMs = 0; FrameAvgMs = 0; FrameSdMs = 0;
                if (gp != 0) etw.GetFrameVar(gp, out FrameAvgMs, out FrameSdMs);
                if (gp != 0) { int w; StutterSec = etw.TakeStutters(gp, out w); StutterWorstMs = w; string gn; GameName = pidNames.TryGetValue(gp, out gn) ? gn : ""; } else GameName = "";
                if (p != 0 && fps > 0 && AppSettings.ShowFpsStats) { int a, l; double sec; if (etw.GetStats(p, out a, out l, out sec)) { FpsAvg = a; FpsLow1 = l; FpsSeconds = sec; } }
                etw.Prune();
            }
            if (fps <= 0)
            {
                try { int r = ReadRtss(); if (r > 0) fps = r; } catch { }
            }
            if (fps > 0) FpsHint = "";
            else if (etw.Running) FpsHint = Lang.T("Abra um jogo (DirectX) para ver o FPS");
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
                    CleanMsg = (auto ? "Auto: " : "") + string.Format(Lang.T("RAM liberada: {0:N0} MB ({1} proc.)"), freed, cleaned);
                }
                catch { CleanMsg = Lang.T("Memoria otimizada!"); }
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
        static Color BgDark { get { Color c = AppSettings.Colors[6]; return (c.R == 16 && c.G == 20 && c.B == 28) ? Color.FromArgb(c.A, 11, 13, 15) : c; } }   // o azulado antigo vira o grafite do estilo Cockpit
        static readonly Color Border = Color.FromArgb(150, 62, 68, 74);   // hairline neutra
        static readonly Color GameRed = Color.FromArgb(255, 163, 230, 53);      // Modo Gamer ligado: contorno no acento (lima)
        static readonly Color GameRedFill = Color.FromArgb(235, 30, 40, 16);
        static readonly Color TextC = Color.FromArgb(255, 225, 230, 240);
        static Color Pick(int i) { return AppSettings.SingleColor ? AppSettings.Colors[5] : AppSettings.Colors[i]; }
        static Color TextDim { get { Color c = AppSettings.Colors[4]; return (c.R == 140 && c.G == 155 && c.B == 175) ? Color.FromArgb(255, 139, 146, 153) : c; } }   // o cinza azulado antigo vira o cinza neutro do estilo Cockpit
        static Color Good { get { return Pick(0); } }
        static Color Accent { get { return Pick(1); } }
        static Color Warn { get { return Pick(2); } }
        static Color Crit { get { return Pick(3); } }
        static readonly Color BarBg = Color.FromArgb(200, 35, 40, 45);
        static readonly Color HeaderBg = Color.FromArgb(220, 22, 25, 29);
        static readonly Color CloseC = Color.FromArgb(255, 160, 167, 175);
        static readonly Color MinimizeC = Color.FromArgb(255, 160, 167, 175);
        static readonly Color MsgBg = Color.FromArgb(210, 24, 28, 32);

        // ── Barra compacta ──
        const int TopBarWidth = 740;
        const int TopBarHeight = 26;   // estilo Cockpit: barra mais alta, com celulas (em 100%)
        static float BZ { get { return AppSettings.BarZoom / 100f; } }          // tamanho da barra compacta escolhido nos Ajustes
        static int BarH { get { return (int)Math.Round(TopBarHeight * BZ); } }
        const int TopBarY = 0;
        const bool MinimizeToTop = true;

        List<float> fpsHist = new List<float>(), tmpHist = new List<float>(), ftHist = new List<float>(), stkHist = new List<float>(); DateTime histT = DateTime.MinValue;
        static void PushHist(List<float> l, float v) { l.Add(v); if (l.Count > 60) l.RemoveAt(0); }
        Font fTitle = Fonts.SansSemi(10f);
        Font fSection = Fonts.SansSemi(8.75f);
        Font fIcon = new Font(Lang.T("Segoe UI Symbol"), 9.5f);
        Font fIconSm = new Font(Lang.T("Segoe UI Symbol"), 8.5f);
        Font fNormal = Fonts.Sans(8.25f);
        Font fSmall = Fonts.Sans(7.25f);
        Font fMono = Fonts.MonoSemi(8.5f);
        Font fBig = Fonts.MonoSemi(22f);
        Font fMid = Fonts.MonoSemi(13f);   // FPS em destaque no estilo Cockpit   // numeros principais: maiores e de largura fixa
        Font fMonoSm = Fonts.Mono(7.25f);
        Font fCompact = Fonts.MonoSemi(11.5f);
        Font fCompactLabel = Fonts.Mono(8.25f);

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
        bool compactReset = true;
        DateTime shrinkSince = DateTime.MinValue;
        string askedVersion = "";
        System.Windows.Forms.Timer updTimer;
        int appliedH, appliedZoom = 100;
        SettingsForm dlg;
        ToolStripMenuItem trayGame;
        ToolStripMenuItem trayLock, trayFps;
        ToolStripMenuItem trayUpdate, trayAutoUpdate;
        UpdateInfo pendingUpdate;
        bool updBusy;
        System.Windows.Forms.Timer autoGameTimer;
        bool autoOwned, autoSuppressed;   // Modo Gamer ligado pela detecção automática / desligado à mão com o jogo aberto
        bool gameBusy;
        DateTime lastStatsAt = DateTime.MinValue;   // ultima vez que havia media de FPS (para avisar quando a contagem recomeca)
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
            foreach (string k in new string[] { "CPU", "RAM", "GPU", "Disk", "Network", "Temp", "Procs", "Diag" }) sections[k] = true;

            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            Text = Lang.T("BMonitor HUD");
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Location = new Point(wa.Width - 310, 60);
            Size = new Size(300, 720);
            MinimumSize = new Size(260, 200);
            if (AppSettings.FullX != AppSettings.NoPos && AppSettings.FullY != AppSettings.NoPos)
            {
                Rectangle sr = new Rectangle(AppSettings.FullX, AppSettings.FullY, AppSettings.FullW, 300);
                if (OnAnyScreen(sr)) { Location = sr.Location; Size = new Size(sr.Width, 720); }
            }
            TopMost = true;
            ShowInTaskbar = AppSettings.ShowTaskbar;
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
                if (!AppSettings.ShowTaskbar) cp.ExStyle |= 0x80;   // WS_EX_TOOLWINDOW: so na bandeja, sem botao na barra de tarefas nem no Alt+Tab
                if (compact && AppSettings.LockPos) cp.ExStyle |= 0x20 | 0x80000; // click-through (tambem com a posicao travada)
                if (WantPerPixel()) cp.ExStyle |= 0x80000;   // janela em camadas: fundo e numeros da barra com transparencias diferentes
                return cp;
            }
        }

        static bool OnAnyScreen(Rectangle r)
        {
            foreach (Screen s in Screen.AllScreens)
            {
                Rectangle i = Rectangle.Intersect(s.WorkingArea, r);
                if (i.Width >= 60 && i.Height >= 20) return true;
            }
            return false;
        }

        // Depois de uma atualizacao: mostra uma vez as novidades da versao (arquivo NOVIDADES.txt que vem no pacote).
        void ShowWhatsNew()
        {
            try
            {
                string cur = Updater.VersionText;
                if (AppSettings.LastSeenVersion == cur) return;
                AppSettings.LastSeenVersion = cur;
                AppSettings.Save();
                string file = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "NOVIDADES.txt");
                if (!File.Exists(file)) return;
                List<string> lines = new List<string>();
                foreach (string ln in File.ReadAllLines(file)) { string s = ln.Trim(); if (s.Length > 0) lines.Add(s); }
                if (lines.Count > 0) UpdateDialog.ShowNews(lines.ToArray(), cur);
            }
            catch (Exception ex) { Log.Write("Novidades: " + ex.Message); }
        }

        // Guarda onde o HUD foi deixado (cada modo tem o seu lugar) e qual modo estava ativo.
        void SavePosition()
        {
            try
            {
                if (!Visible || WindowState != FormWindowState.Normal) return;
                if (compact) { AppSettings.BarCX = Left + Width / 2; AppSettings.BarY = Top; }
                else { AppSettings.FullX = Left; AppSettings.FullY = Top; AppSettings.FullW = Width; }
                AppSettings.LastCompact = compact;
                AppSettings.Save();
            }
            catch { }
        }

        const string LockHint = "Barra travada e sem cliques \u00B7 para destravar: \u00EDcone da bandeja > Posi\u00E7\u00E3o travada";
        public void SyncLockMenu()
        {
            if (trayLock != null) trayLock.Text = AppSettings.LockPos ? Lang.T("Posi\u00E7\u00E3o travada \u2713") : Lang.T("Travar posi\u00E7\u00E3o");
        }

        // Chamado quando a trava muda (menu ou Configuracoes): ao travar, grava o lugar atual.
        public void OnLockChanged()
        {
            if (AppSettings.LockPos) SavePosition();
            SyncLockMenu();
            ApplyClickThrough();
            ShowToast(AppSettings.LockPos ? LockHint : Lang.T("Posição liberada"));
        }

        // Botoes do painel no celular: roda na janela principal (o servidor atende em outra thread)
        bool PhoneAction(string a)
        {
            try
            {
                BeginInvoke(new MethodInvoker(delegate
                {
                    try { if (a == "game") ToggleGame(); else if (a == "clean") CleanRamToast(); else if (a == "compact") ToggleCompact(); } catch (Exception ex) { Log.Write("Painel no celular: " + ex.Message); }
                }));
                return true;
            }
            catch { return false; }
        }

        bool remoteLoaded, obsLoaded;

        // Ajustes feitos pelo celular (aparelho pareado): rodam na janela principal e ja ficam salvos
        bool RemoteSetting(string set, string a, string b)
        {
            bool ok = false;
            try { Invoke(new MethodInvoker(delegate { ok = RemoteSettingUi(set, a, b); })); } catch (Exception ex) { Log.Write("Ajuste remoto: " + ex.Message); }
            return ok;
        }
        bool RemoteSettingUi(string set, string a, string b)
        {
            int i;
            if (set == "preset")
            {
                if (!int.TryParse(a, out i) || i < 0 || i >= SettingsForm.PresetRgb.Length) return false;
                int[] c = SettingsForm.PresetRgb[i];
                for (int k = 0; k < 5; k++) AppSettings.Colors[k] = Color.FromArgb(k == 4 ? 180 : 255, c[k * 3], c[k * 3 + 1], c[k * 3 + 2]);
                AppSettings.Colors[6] = Color.FromArgb(235, c[15], c[16], c[17]); AppSettings.SingleColor = false;
            }
            else if (set == "color")
            {
                int rgb; if (!int.TryParse(a, out i) || i < 0 || i > 6 || i == 5 || b == null || b.Length != 7 || b[0] != '#' || !int.TryParse(b.Substring(1), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out rgb)) return false;
                AppSettings.Colors[i] = Color.FromArgb(i == 4 ? 180 : (i == 6 ? 235 : 255), (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255); AppSettings.SingleColor = false;
            }
            else if (set == "tg")
            {
                bool on = b == "1";
                if (a == "stream") AppSettings.Streamer = on; else if (a == "f") AppSettings.Fahrenheit = on; else if (a == "clock") AppSettings.ShowClock = on; else if (a == "fps") AppSettings.ShowFpsStats = on; else return false;
            }
            else if (set == "title") { string tt = (b ?? "").Trim(); if (tt.Length > 18) tt = tt.Substring(0, 18); AppSettings.HudTitle = tt.Length == 0 ? "BMONITOR" : tt; }
            else return false;
            ApplySettings(); AppSettings.Save(); return true;
        }

        // Servidor do painel no celular acompanha a configuracao (liga, desliga e reflete o Cancelar)
        public void SyncPhone()
        {
            try
            {
                if (AppSettings.PhoneOn && AppSettings.PhoneKey.Length == 0) AppSettings.PhoneKey = Guid.NewGuid().ToString("N").Substring(0, 8);
                PhoneServer.OnAction = PhoneAction;
                if (!remoteLoaded) { RemoteControl.Load(); remoteLoaded = true; }
                RemoteControl.OnSetting = RemoteSetting;
                if (!obsLoaded) { obsLoaded = true; ObsConfig.Load(); ObsClient.WatchedInputs = Desk.WatchedMics; ObsClient.OnFirstConnect = Desk.SeedStream; } if (ObsConfig.Enabled) ObsClient.Start();
                RemoteControl.Notify = delegate(string t, string x) { try { BeginInvoke(new MethodInvoker(delegate { try { tray.ShowBalloonTip(10000, t, x, ToolTipIcon.Warning); } catch { } })); } catch { } };
                if (AppSettings.PhoneOn && !PhoneServer.Running) PhoneServer.Start(mon);
                else if (!AppSettings.PhoneOn && PhoneServer.Running) PhoneServer.Stop();
            }
            catch (Exception ex) { Log.Write("Painel no celular: " + ex.Message); }
        }

        public void ApplySettings()
        {
            SyncPhone();
            // botao na barra de tarefas ligado/desligado (o Windows recria a janela, entao os recursos que dependem dela sao reaplicados abaixo)
            if (IsHandleCreated && ShowInTaskbar != AppSettings.ShowTaskbar) ShowInTaskbar = AppSettings.ShowTaskbar;
            SyncLockMenu();
            bool pp = WantPerPixel();
            if (pp != ppActive) { ppActive = pp; if (IsHandleCreated) { Opacity = 1.0; RecreateHandle(); } }
            Opacity = pp ? 1.0 : (compact ? AppSettings.OpacityBar : AppSettings.OpacityFull) / 100.0;
            foreach (SolidBrush b in brushes.Values) b.Dispose();
            brushes.Clear();
            foreach (Pen p in pens.Values) p.Dispose();
            pens.Clear();
            ApplyClickThrough();
            RegisterHotkeys();
            compactReset = true;
            if (!compact && AppSettings.Zoom != appliedZoom)
            {
                appliedZoom = AppSettings.Zoom;
                Width = Math.Max(MinimumSize.Width, (int)(300 * AppSettings.Zoom / 100f));
                appliedH = 0;
            }
            Invalidate();
        }

        void ApplyClickThrough()
        {
            if (!IsHandleCreated) return;
            try
            {
                int ex = Native.GetWindowLong(Handle, -20);
                if (compact && AppSettings.LockPos) ex |= 0x20 | 0x80000; else ex &= ~0x20;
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
                for (int i = 0; i < 5; i++)
                {
                    Native.UnregisterHotKey(Handle, i + 1);
                    if (AppSettings.HkKeys[i] != 0 &&
                        !Native.RegisterHotKey(Handle, i + 1, (uint)(AppSettings.HkMods[i] | 0x4000), (uint)AppSettings.HkKeys[i]))
                        bad.Add(HotkeyUtil.Describe(AppSettings.HkMods[i], AppSettings.HkKeys[i]));
                }
            }
            catch (Exception ex) { Log.Write("Atalhos: " + ex.Message); HotkeyStatus = "Atalhos indispon\u00EDveis neste sistema"; return; }
            HotkeyStatus = bad.Count == 0 ? "" : Lang.T("N\u00E3o foi poss\u00EDvel usar (j\u00E1 em uso por outro programa): ") + string.Join("; ", bad.ToArray());
        }

        void HandleHotkey(int id)
        {
            switch (id)
            {
                case 1: ToggleGame(); break;
                case 2: CleanRamToast(); break;
                case 3: ToggleVisible(); break;
                case 4: ToggleCompact(); break;
                case 5: SetFpsStats(!AppSettings.ShowFpsStats); break;
            }
        }

        // Media e 1% low do FPS: so ligam por comando (atalho, bandeja ou configuracoes) e contam a partir do momento em que ligam
        public void OpenReports() { try { new ReportForm().Show(); } catch (Exception ex) { Log.Write("Relatorios: " + ex.Message); } }
        // Aviso semanal: so se estiver ligado, sem jogo rodando, passados 7 dias do ultimo e com partidas no periodo
        void CheckWeekly()
        {
            try
            {
                if (!AppSettings.WeeklyNotice || GameAnalyzer.Active || GameMode.On) return;
                DateTime last;
                if (DateTime.TryParseExact(AppSettings.WeeklyLast, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out last) && (DateTime.Today - last).TotalDays < 7) return;
                WeekData w = WeekData.Build(SessionStore.Load(), 7, DateTime.Now);
                if (w.Matches == 0) return;
                AppSettings.WeeklyLast = DateTime.Today.ToString("yyyy-MM-dd"); AppSettings.Save();
                balloonKind = "weekly";
                string body = string.Format(Lang.T("{0} partida(s), FPS m\u00E9dio {1}. Clique para ver o resumo da semana."), w.Matches, (int)w.AvgFps);
                tray.ShowBalloonTip(15000, Lang.T("Resumo da semana"), body, ToolTipIcon.Info);
            }
            catch (Exception ex) { Log.Write("Resumo semanal: " + ex.Message); }
        }
        public void OpenTrend() { try { new TrendForm().Show(); } catch (Exception ex) { Log.Write("Tendencia: " + ex.Message); } }
        public void OpenSelfCheck() { try { new SelfCheckForm(mon).Show(); } catch (Exception ex) { Log.Write("Estado: " + ex.Message); } }
        public void OpenWeekly() { try { new WeeklyForm().Show(); } catch (Exception ex) { Log.Write("Resumo: " + ex.Message); } }
        public void OpenQuickFix() { try { new QuickFixForm().Show(); } catch (Exception ex) { Log.Write("Correcoes: " + ex.Message); } }
        public void OpenNetDoctor() { try { new NetDoctorForm(mon).Show(); } catch (Exception ex) { Log.Write("Rede: " + ex.Message); } }
        public void OpenBenchmark() { try { new BenchmarkForm(mon, SetFpsStats).Show(); } catch (Exception ex) { Log.Write("Benchmark: " + ex.Message); } }
        public void OpenStability() { try { new StabilityForm(mon).Show(); } catch (Exception ex) { Log.Write("Estabilidade: " + ex.Message); } }
        // Assistente da primeira abertura (ou quando o usuario pede de novo nas Configuracoes)
        public void ShowWelcome()
        {
            try
            {
                using (WelcomeForm w = new WelcomeForm()) { if (w.ShowDialog() == DialogResult.OK && w.Applied) ApplySettings(); }
            }
            catch (Exception ex) { Log.Write("Assistente: " + ex.Message); }
            AppSettings.Welcomed = true; AppSettings.Save();
        }
        public void OpenHealth() { try { new HealthForm().Show(); } catch (Exception ex) { Log.Write("Checagem: " + ex.Message); } }

        string balloonKind = "";
        void ShowSessionBalloon(SessionInfo s)
        {
            balloonKind = "report";
            string lim = s.Main == Limit.None ? "equilibrado" : Lang.T("limitou: ") + LimitText.Short(s.Main) + " (" + (int)s.Pct[(int)s.Main] + Lang.T("% do tempo)");
            try { tray.ShowBalloonTip(15000, Lang.T("Partida registrada: ") + s.Name, (s.Seconds / 60) + " min \u00B7 FPS m\u00E9dio " + s.AvgFps + " \u00B7 " + lim + (Detective.LastSummary.Length > 0 ? " \u00B7 " + Detective.LastSummary : "") + (AutoPilot.LastSummary.Length > 0 ? " \u00B7 " + AutoPilot.LastSummary : "") + Lang.T(". Clique para ver o relat\u00F3rio."), ToolTipIcon.Info); } catch { }
        }

        public void SetFpsStats(bool on)
        {
            if (InvokeRequired) { try { BeginInvoke(new MethodInvoker(delegate { SetFpsStats(on); })); } catch { } return; }
            AppSettings.ShowFpsStats = on;
            if (on) EtwFps.StatsFrom = Stopwatch.GetTimestamp();
            mon.FpsAvg = 0; mon.FpsLow1 = 0; mon.FpsSeconds = 0;
            lastStatsAt = DateTime.Now;
            if (trayFps != null) trayFps.Checked = on;
            ShowToast(on ? Lang.T("M\u00E9dia e 1% low LIGADOS: contando a partir de agora (janela de 5 min)") : Lang.T("M\u00E9dia e 1% low desligados"));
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
                if (AppSettings.SensorPrompted || AppSettings.AntiCheat || !AppSettings.UseSensors || PawnIo.Installed()) return;
                AppSettings.SensorPrompted = true;
                AppSettings.Save();
                DialogResult r = MessageBox.Show(
                    Lang.T("Para mostrar a temperatura do processador (e controlar as ventoinhas da placa-m\u00E3e), o Windows exige um driver.\n\n") +
                    Lang.T("O BMonitor HUD j\u00E1 traz esse driver dentro dele (PawnIO, assinado, o mesmo usado por programas como o LibreHardwareMonitor). ") +
                    Lang.T("Instalar agora?\n\nVoc\u00EA pode desinstalar quando quiser em Configura\u00E7\u00F5es > Sensores. ") +
                    Lang.T("Se um jogo com anti-cheat reclamar do driver, desinstale-o por l\u00E1."),
                    Lang.T("Instalar driver de sensores?"), MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (r == DialogResult.Yes) InstallSensorDriver();
            }
            catch (Exception ex) { Log.Write("AskSensorDriver: " + ex.Message); }
        }

        public void InstallSensorDriver()
        {
            ShowToast(Lang.T("Instalando driver de sensores..."));
            ThreadPool.QueueUserWorkItem(delegate
            {
                string err = "";
                try { err = PawnIo.Install(); } catch (Exception ex) { err = ex.Message; }
                if (err.Length == 0) { mon.RestartSensors(); ShowToast(Lang.T("Driver instalado. Lendo sensores...")); }
                else ShowToast(Lang.T("Falha ao instalar o driver: ") + err);
            });
        }

        // Modo compativel com anti-cheat: desinstala o driver e para qualquer leitura de baixo nivel (ou reverte).
        public void SetAntiCheatMode(bool on)
        {
            if (on)
            {
                ShowToast(Lang.T("Ativando modo anti-cheat..."));
                ThreadPool.QueueUserWorkItem(delegate
                {
                    string err = "";
                    try { mon.StopSensors(); if (PawnIo.Installed()) err = PawnIo.Uninstall(); }
                    catch (Exception ex) { err = ex.Message; }
                    Log.Write("Modo anti-cheat ligado. Erro: " + (err.Length == 0 ? "nenhum" : err));
                    ShowToast(err.Length == 0 ? Lang.T("Modo anti-cheat ativo: driver removido.") : Lang.T("Modo anti-cheat ativo, mas o driver n\u00E3o saiu: ") + err);
                });
            }
            else
            {
                Log.Write("Modo anti-cheat desligado.");
                if (PawnIo.Installed()) mon.RestartSensors(); else InstallSensorDriver();
            }
        }

        public void UninstallSensorDriver()
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                string err = "";
                try { mon.StopSensors(); err = PawnIo.Uninstall(); } catch (Exception ex) { err = ex.Message; }
                ShowToast(err.Length == 0 ? Lang.T("Driver desinstalado.") : Lang.T("Falha ao desinstalar: ") + err);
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
                catch (Exception ex) { lines.Add("Erro (veja o BMonitorHUD.log)"); Log.Write("GameMode: " + ex); }
                List<string> all = new List<string>();
                all.Add(enable ? Lang.T("MODO GAMER LIGADO") : Lang.T("Modo Gamer desligado"));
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
                        trayGame.Text = GameMode.On ? Lang.T("Modo Gamer: DESLIGAR \u2713") : Lang.T("Modo Gamer: ligar");
                        if (AppSettings.GmOsd && enable == GameMode.On) { try { GameOsd.ShowMessage(GameMode.On, GameOsd.Summary(GameMode.On)); } catch (Exception ox) { Log.Write("OSD: " + ox.Message); } }
                        else { try { tray.ShowBalloonTip(4000, Lang.T("Modo Gamer"), string.Join("\n", all.ToArray()), ToolTipIcon.Info); } catch { } }
                        Invalidate();
                    }));
                }
                catch { }
            });
        }

        // Liga o Modo Gamer quando um programa da lista de jogos abre e desliga quando todos fecham.
        // Se o usuário desligar à mão com o jogo aberto, respeita até o jogo fechar.
        // perfil de desempenho por jogo: aplica quando o jogo abre e devolve o perfil anterior quando fecha
        string perfGame; int perfPrev = 1; bool perfBusy;
        static bool Running(string name)
        {
            try { Process[] ps = Process.GetProcessesByName(name); bool r = ps.Length > 0; foreach (Process q in ps) q.Dispose(); return r; } catch { return false; }
        }
        void PerfTick()
        {
            if (perfBusy || Mon == null) return;
            if (perfGame != null)
            {
                if (Running(perfGame)) return;
                string g = perfGame; int back = perfPrev; perfGame = null; perfBusy = true;
                ThreadPool.QueueUserWorkItem(delegate
                {
                    try { Boost.Quiet = true; Boost.SetProfile(back, Mon); Boost.Say(string.Format(Lang.T("{0} fechou: perfil de desempenho voltou ao anterior."), g)); }
                    catch (Exception ex) { Log.Write("Perfil por jogo: " + ex.Message); }
                    finally { Boost.Quiet = false; perfBusy = false; }
                });
                return;
            }
            foreach (GameProfile gp in AppSettings.Profiles)
            {
                if (gp.Perf < 0 || !Running(gp.Name)) continue;
                int cur; if (!int.TryParse(Prefs.Get("perfil", "1"), out cur)) cur = 1;
                perfGame = gp.Name; perfPrev = cur;
                if (cur == gp.Perf) return;
                int want = gp.Perf; string name = gp.Name; perfBusy = true;
                ThreadPool.QueueUserWorkItem(delegate
                {
                    try { Boost.Quiet = true; Boost.SetProfile(want, Mon); Boost.Say(string.Format(Lang.T("{0} aberto: perfil de desempenho aplicado."), name)); }
                    catch (Exception ex) { Log.Write("Perfil por jogo: " + ex.Message); }
                    finally { Boost.Quiet = false; perfBusy = false; }
                });
                return;
            }
        }

        void AutoGameTick(object sender, EventArgs e)
        {
            PerfTick();
            if (GameMode.On && AppSettings.GmPriority && !AppSettings.AntiCheat && AppSettings.GameList.Count > 0) GameMode.BoostGames();
            if (!AppSettings.GmAuto || gameBusy || AppSettings.GameList.Count == 0) return;
            bool running = false;
            foreach (string n in AppSettings.GameList)
            {
                GameProfile gpf = AppSettings.FindProfile(n);
                if (gpf != null && !gpf.GmAuto) continue;   // perfil deste jogo: nao ligar o Modo Gamer sozinho
                try
                {
                    Process[] ps = Process.GetProcessesByName(n);
                    if (ps.Length > 0) running = true;
                    foreach (Process p in ps) p.Dispose();
                }
                catch { }
                if (running) break;
            }
            if (running)
            {
                if (autoOwned && !GameMode.On) { autoSuppressed = true; autoOwned = false; }
                else if (!GameMode.On && !autoSuppressed)
                {
                    autoOwned = true;
                    Log.Write("Jogo detectado: ligando o Modo Gamer automaticamente.");
                    ToggleGame();
                }
            }
            else
            {
                autoSuppressed = false;
                if (autoOwned && GameMode.On) { Log.Write("Jogo fechado: desligando o Modo Gamer."); ToggleGame(); }
                autoOwned = false;
            }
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
            ContextMenuStrip menu = new ContextMenuStrip(); Theme.StyleMenu(menu);
            ToolStripMenuItem cfg = new ToolStripMenuItem(Lang.T("Configura\u00E7\u00F5es..."));
            cfg.Click += delegate { OpenSettings(); };
            trayGame = new ToolStripMenuItem(Lang.T("Modo Gamer: ligar"));
            trayGame.Click += delegate { ToggleGame(); };
            ToolStripMenuItem show = new ToolStripMenuItem(Lang.T("Exibir / Ocultar"));
            show.Click += delegate { ToggleVisible(); };
            trayTopMost = new ToolStripMenuItem(Lang.T("Sempre no Topo \u2713"));
            trayTopMost.Click += delegate
            {
                TopMost = !TopMost;
                trayTopMost.Text = TopMost ? Lang.T("Sempre no Topo \u2713") : Lang.T("Sempre no Topo");
            };
            trayLock = new ToolStripMenuItem(Lang.T("Travar posi\u00E7\u00E3o"));
            trayLock.Click += delegate
            {
                AppSettings.LockPos = !AppSettings.LockPos;
                OnLockChanged();
                AppSettings.Save();
                
            };
            trayGameMode = new ToolStripMenuItem(Lang.T("Barra compacta"));
            trayGameMode.Click += delegate { ToggleCompact(); };
            ToolStripMenuItem clean = new ToolStripMenuItem(Lang.T("Liberar Mem\u00F3ria RAM"));
            clean.Click += delegate { CleanRamToast(); };
            trayUpdate = new ToolStripMenuItem(Lang.T("Verificar atualizações..."));
            trayUpdate.Click += delegate { if (pendingUpdate != null) ConfirmAndInstall(pendingUpdate); else CheckUpdates(true); };
            trayAutoUpdate = new ToolStripMenuItem(Lang.T("Verificar atualizações ao iniciar"));
            trayAutoUpdate.Checked = AppSettings.AutoUpdateCheck;
            trayAutoUpdate.Click += delegate
            {
                AppSettings.AutoUpdateCheck = !AppSettings.AutoUpdateCheck;
                trayAutoUpdate.Checked = AppSettings.AutoUpdateCheck;
                AppSettings.Save();
            };
            ToolStripMenuItem exit = new ToolStripMenuItem(Lang.T("Sair"));
            exit.Click += delegate { Close(); };
            ToolStripMenuItem verItem = new ToolStripMenuItem(Lang.T("BMonitor HUD  v") + Updater.VersionText);
            verItem.Enabled = false;
            menu.Items.Add(verItem);
            ToolStripMenuItem credItem = new ToolStripMenuItem(Lang.T("Criado por Breno Matos"));
            credItem.Enabled = false;
            menu.Items.Add(credItem);
            menu.Items.Add(new ToolStripSeparator());

            // nivel principal: so o que se usa o tempo todo
            menu.Items.Add(trayGame);
            menu.Items.Add(trayGameMode);
            ToolStripMenuItem trayStream = new ToolStripMenuItem(Lang.T("Modo streamer"));
            trayStream.Click += delegate { AppSettings.Streamer = !AppSettings.Streamer; AppSettings.Save(); ApplySettings(); };
            menu.Opening += delegate { trayStream.Checked = AppSettings.Streamer; };
            menu.Items.Add(trayStream);
            menu.Items.Add(show);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(cfg);
            ToolStripMenuItem pal = new ToolStripMenuItem(Lang.T("Buscar comando...")); pal.ShortcutKeyDisplayString = "Ctrl+K";
            pal.Click += delegate { OpenSettings(); try { SettingsForm d = dlg; d.BeginInvoke(new MethodInvoker(delegate { d.OpenPalette(); })); } catch { } };
            menu.Items.Add(pal);

            // Ferramentas: analisar, testar, melhorar e acoes rapidas
            trayFps = new ToolStripMenuItem(Lang.T("Média e 1% low do FPS"));
            trayFps.Click += delegate { SetFpsStats(!AppSettings.ShowFpsStats); };
            Func<string, Action, ToolStripMenuItem> tool = delegate(string text, Action act)
            {
                ToolStripMenuItem it = new ToolStripMenuItem(text);
                it.Click += delegate { act(); };
                return it;
            };
            ToolStripMenuItem tools = new ToolStripMenuItem(Lang.T("Ferramentas"));
            tools.DropDownItems.Add(tool(Lang.T("Relatórios das partidas..."), OpenReports));
            tools.DropDownItems.Add(tool(Lang.T("Resumo do período..."), OpenWeekly));
            tools.DropDownItems.Add(tool(Lang.T("Tendência por jogo..."), OpenTrend));
            tools.DropDownItems.Add(tool(Lang.T("Diagnóstico de rede..."), OpenNetDoctor));
            tools.DropDownItems.Add(tool(Lang.T("Estado do programa..."), OpenSelfCheck));
            tools.DropDownItems.Add(new ToolStripSeparator());
            tools.DropDownItems.Add(tool(Lang.T("Modo benchmark..."), OpenBenchmark));
            tools.DropDownItems.Add(tool(Lang.T("Teste de estabilidade..."), OpenStability));
            tools.DropDownItems.Add(new ToolStripSeparator());
            tools.DropDownItems.Add(tool(Lang.T("Correções rápidas..."), OpenQuickFix));
            tools.DropDownItems.Add(tool(Lang.T("Checagem de saúde para jogos..."), OpenHealth));
            tools.DropDownItems.Add(new ToolStripSeparator());
            tools.DropDownItems.Add(trayFps);
            tools.DropDownItems.Add(clean);
            menu.Items.Add(tools);

            // Janela: comportamento do HUD
            ToolStripMenuItem win = new ToolStripMenuItem(Lang.T("Janela"));
            win.DropDownItems.Add(trayTopMost);
            win.DropDownItems.Add(trayLock);
            menu.Items.Add(win);

            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(trayUpdate);   // fica no primeiro nivel: mostra "Instalar atualizacao" quando ha versao nova
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(exit);

            ContextMenuStrip = menu; // clique direito no próprio HUD também abre o menu
            tray = new NotifyIcon();
            tray.Text = Lang.T("BMonitor HUD v") + Updater.VersionText;
            tray.Icon = AppIcon.GetSmall();
            tray.ContextMenuStrip = menu;
            tray.Visible = true;
            tray.DoubleClick += delegate { ToggleVisible(); };
            tray.BalloonTipClicked += delegate { if (balloonKind == "report") OpenReports(); else if (balloonKind == "health") OpenHealth(); else if (balloonKind == "weekly") OpenWeekly(); else if (pendingUpdate != null) ConfirmAndInstall(pendingUpdate); };
        }

        // Atualizacao encontrada: selo laranja no icone da bandeja, dica com a versao e notificacao do Windows
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
        Icon badgedIcon;
        void ShowUpdateBadge(UpdateInfo info, bool notify)
        {
            try
            {
                if (badgedIcon == null)
                {
                    using (Bitmap bmp = new Bitmap(32, 32, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                    {
                        using (Graphics g = Graphics.FromImage(bmp))
                        {
                            g.SmoothingMode = SmoothingMode.AntiAlias;
                            g.DrawIcon(AppIcon.GetSmall(), new Rectangle(0, 0, 32, 32));
                            using (Brush ring = new SolidBrush(Color.FromArgb(14, 18, 24))) g.FillEllipse(ring, 15, 15, 17, 17);
                            using (Brush dot = new SolidBrush(Color.FromArgb(255, 140, 0))) g.FillEllipse(dot, 17.5f, 17.5f, 12, 12);
                        }
                        IntPtr h = bmp.GetHicon();
                        badgedIcon = (Icon)Icon.FromHandle(h).Clone();
                        DestroyIcon(h);
                    }
                }
                tray.Icon = badgedIcon;
            }
            catch (Exception ex) { Log.Write("Selo da bandeja: " + ex.Message); }
            string tip = Lang.T("BMonitor HUD – atualização ") + info.Version + Lang.T(" disponível");
            tray.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;
            if (notify && !GameMode.On)
            {
                balloonKind = "update";
                try { tray.ShowBalloonTip(15000, Lang.T("Atualização disponível"), Lang.T("BMonitor HUD ") + info.Version + Lang.T(" está pronto. Clique aqui para ver as novidades e instalar."), ToolTipIcon.Info); }
                catch { }
            }
        }

        // ── Atualização automática (GitHub Releases + SHA-256) ──
        // manual = o usuário pediu pelo menu (mostra o resultado); automático = só avisa por toast se houver versão nova.
        public void SyncAutoUpdateMenu() { if (trayAutoUpdate != null) trayAutoUpdate.Checked = AppSettings.AutoUpdateCheck; }

        public void CheckUpdates(bool manual)
        {
            if (updBusy) return;
            if (!Updater.Configured)
            {
                if (manual) MessageBox.Show(this, Lang.T("A atualiza\u00E7\u00E3o autom\u00E1tica n\u00E3o est\u00E1 configurada nesta compila\u00E7\u00E3o (reposit\u00F3rio do GitHub n\u00E3o definido)."), Lang.T("Atualiza\u00E7\u00F5es"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            updBusy = true;
            Thread t = new Thread(delegate()
            {
                UpdateInfo info = null; string err = null;
                try { info = Updater.Check(); }
                catch (Exception ex) { err = ex.Message; Log.Write("Verificacao de atualizacao falhou: " + ex.Message); }
                try { BeginInvoke(new MethodInvoker(delegate { OnUpdateChecked(info, err, manual); })); }
                catch { updBusy = false; }
            });
            t.IsBackground = true;
            t.Start();
        }

        void OnUpdateChecked(UpdateInfo info, string err, bool manual)
        {
            updBusy = false;
            if (err != null)
            {
                if (manual) MessageBox.Show(this, Lang.T("N\u00E3o foi poss\u00EDvel verificar atualiza\u00E7\u00F5es:\n") + err, Lang.T("Atualiza\u00E7\u00F5es"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                else if (AppSettings.AutoUpdateCheck) ScheduleUpdateCheck(3600);   // falhou (sem internet?): tenta de novo em 1 hora
                return;
            }
            if (info == null)
            {
                if (manual) MessageBox.Show(this, Lang.T("Voc\u00EA j\u00E1 est\u00E1 na vers\u00E3o mais recente (") + Updater.Current + ").", Lang.T("Atualiza\u00E7\u00F5es"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                else if (AppSettings.AutoUpdateCheck) ScheduleUpdateCheck(3600);   // com o programa sempre aberto, verifica de novo de hora em hora
                return;
            }
            pendingUpdate = info;
            trayUpdate.Text = Lang.T("Instalar atualiza\u00E7\u00E3o ") + info.Version + "...";
            Invalidate();
            ShowUpdateBadge(info, !manual);
            if (manual) ConfirmAndInstall(info);
            else
            {
                ShowToast(Lang.T("Nova vers\u00E3o ") + info.Version + Lang.T(" dispon\u00EDvel"));
                // avisa uma vez por versao com a janela de novidades; durante o Modo Gamer so o icone fica na barra, sem interromper o jogo
                if (askedVersion != info.Version.ToString() && !GameMode.On)
                {
                    askedVersion = info.Version.ToString();
                    BeginInvoke(new MethodInvoker(delegate { ConfirmAndInstall(info); }));
                }
            }
        }

        void ScheduleUpdateCheck(int seconds)
        {
            if (updTimer == null) { updTimer = new System.Windows.Forms.Timer(); updTimer.Tick += delegate { updTimer.Stop(); if (AppSettings.AutoUpdateCheck) CheckUpdates(false); }; }
            updTimer.Stop(); updTimer.Interval = seconds * 1000; updTimer.Start();
        }

        void ConfirmAndInstall(UpdateInfo info)
        {
            if (updBusy) return;
            if (!UpdateDialog.AskUpdate(this, info)) return;
            updBusy = true;
            Cursor = Cursors.WaitCursor;
            trayUpdate.Text = Lang.T("Baixando atualiza\u00E7\u00E3o...");
            Thread t = new Thread(delegate()
            {
                string stage = null, err = null;
                try { stage = Updater.DownloadAndVerify(info, null); }
                catch (Exception ex) { err = ex.Message; Log.Write("Download da atualizacao falhou: " + ex.Message); }
                try { BeginInvoke(new MethodInvoker(delegate { OnUpdateDownloaded(info, stage, err); })); }
                catch { updBusy = false; }
            });
            t.IsBackground = true;
            t.Start();
        }

        void OnUpdateDownloaded(UpdateInfo info, string stage, string err)
        {
            Cursor = Cursors.Default;
            if (err != null)
            {
                updBusy = false;
                trayUpdate.Text = Lang.T("Instalar atualiza\u00E7\u00E3o ") + info.Version + "...";
                MessageBox.Show(this, Lang.T("A atualiza\u00E7\u00E3o n\u00E3o foi instalada:\n") + err, Lang.T("Atualiza\u00E7\u00E3o"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            try { Updater.StartInstaller(stage); }
            catch (Exception ex)
            {
                updBusy = false;
                Log.Write("Falha ao iniciar instalador: " + ex);
                MessageBox.Show(this, Lang.T("N\u00E3o foi poss\u00EDvel iniciar a instala\u00E7\u00E3o:\n") + ex.Message, Lang.T("Atualiza\u00E7\u00E3o"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            Close(); // o instalador espera este processo terminar, copia os arquivos e reabre o programa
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

        public void ToggleVisible()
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
                MinimumSize = new Size(200, BarH);
                int bx = (screen.Width - TopBarWidth) / 2, by = TopBarY;
                if (AppSettings.BarCX != AppSettings.NoPos && AppSettings.BarY != AppSettings.NoPos)
                {
                    Rectangle br = new Rectangle(AppSettings.BarCX - TopBarWidth / 2, AppSettings.BarY, TopBarWidth, BarH);
                    if (OnAnyScreen(br)) { bx = br.X; by = br.Y; }
                }
                SetBounds(bx, by, (int)(TopBarWidth * BZ), BarH);
                trayGameMode.Text = Lang.T("Barra compacta \u2713");
            }
            else
            {
                MinimumSize = new Size(260, 200);
                if (hasFull) { Location = fullLoc; Size = fullSize; }
                else SetBounds(screen.Width - 310, 60, 300, 720);
                trayGameMode.Text = Lang.T("Barra compacta");
            }
            ApplySettings();
            AppSettings.LastCompact = compact; AppSettings.Save();   // lembra o modo para o proximo inicio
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
            autoGameTimer = new System.Windows.Forms.Timer();
            autoGameTimer.Interval = 3000;
            autoGameTimer.Tick += AutoGameTick;
            autoGameTimer.Start();
            GameAnalyzer.SessionEnded += delegate(SessionInfo si) { try { BeginInvoke(new MethodInvoker(delegate { ShowSessionBalloon(si); })); } catch { } };
            GameAnalyzer.Alert += delegate(int kind, string msg) { try { BeginInvoke(new MethodInvoker(delegate { AlertToast.Show(msg); })); } catch { } };
            Boost.Notice += delegate(string s) { try { BeginInvoke(new MethodInvoker(delegate { AlertToast.Show(s); })); } catch { } };
            Changes.GetMon = delegate { return Mon; };
            Routines.Start();
            // numero (temperatura da GPU) no icone da bandeja
            bool trayNum = false;
            System.Windows.Forms.Timer trayTm = new System.Windows.Forms.Timer(); trayTm.Interval = 3000;
            trayTm.Tick += delegate
            {
                try
                {
                    if (Prefs.On("tray_num") && Mon != null && Mon.GpuTemp > 0 && badgedIcon == null)
                    {
                        Icon old = tray.Icon; tray.Icon = TrayNumber.Make(Mon.GpuTemp); trayNum = true;
                        if (old != null && old != AppIcon.GetSmall()) { try { old.Dispose(); } catch { } }
                    }
                    else if (trayNum && badgedIcon == null) { tray.Icon = AppIcon.GetSmall(); trayNum = false; }
                }
                catch { }
            };
            trayTm.Start();
            Gains.Init();
            // jogos instalados: entram sozinhos na lista quando a opcao esta ligada
            ThreadPool.QueueUserWorkItem(delegate
            {
                Thread.Sleep(60000);
                try
                {
                    if (!Prefs.On("auto_jogos")) return;
                    List<string> copy = new List<string>(AppSettings.GameList); List<string> nm; int n = GameScanner.AutoAdd(copy, out nm);
                    if (n == 0) return;
                    BeginInvoke(new MethodInvoker(delegate
                    {
                        foreach (string s in copy) if (!AppSettings.GameList.Contains(s)) AppSettings.GameList.Add(s);
                        AppSettings.Save();
                        Boost.Say(string.Format(Lang.T("{0} jogo(s) novo(s) adicionado(s) à lista: {1}"), n, string.Join(", ", nm.GetRange(0, Math.Min(3, nm.Count)).ToArray()) + (nm.Count > 3 ? "..." : "")));
                    }));
                }
                catch { }
            });
            // aviso unico: tela abaixo da taxa maxima ou memoria abaixo da velocidade de fabrica
            ThreadPool.QueueUserWorkItem(delegate
            {
                Thread.Sleep(25000);
                try
                {
                    List<DisplayIssue> hz = DisplayCheck.Find(); string key = "";
                    foreach (DisplayIssue d in hz) key += d.Device + d.CurHz + ";";
                    if (hz.Count > 0 && Prefs.Get("aviso_hz", "") != key) { Prefs.Set("aviso_hz", key); Boost.Say(DisplayCheck.Describe(hz[0]) + " " + Lang.T("Corrija em Configurações > Início.")); }
                    if (RamCheck.Slow && !Prefs.On("aviso_ram")) { Prefs.Set("aviso_ram", true); Thread.Sleep(9000); Boost.Say(RamCheck.Describe()); }
                    string dv; int days = HwChecks.DriverAgeDays(out dv);
                    if (days > 200 && dv.Length > 0 && Prefs.Get("aviso_driver", "") != dv) { Prefs.Set("aviso_driver", dv); Thread.Sleep(9000); Boost.Say(string.Format(Lang.T("O driver da placa de vídeo tem {0} meses. Atualizar costuma dar mais FPS e corrigir travamentos. Veja em Checagem de saúde."), days / 30)); }
                }
                catch { }
            });
            // aviso de saude (temperatura em repouso / disco): 3 min apos iniciar e depois de 12 em 12 horas, no maximo 1 vez por semana
            System.Windows.Forms.Timer healthTimer = new System.Windows.Forms.Timer(); healthTimer.Interval = 3 * 60 * 1000;
            healthTimer.Tick += delegate
            {
                healthTimer.Interval = 12 * 3600 * 1000;
                if (GameAnalyzer.Active || GameMode.On) return;
                string w = HealthTrend.NoticeDue();
                if (w != null) { balloonKind = "health"; try { tray.ShowBalloonTip(15000, Lang.T("Saúde do PC"), w + Lang.T(" Clique para ver a checagem."), ToolTipIcon.Warning); } catch { } }
            };
            healthTimer.Start();
            // resumo semanal (opcional): 6 min apos iniciar e depois de 6 em 6 horas, no maximo 1 aviso a cada 7 dias
            System.Windows.Forms.Timer weekTimer = new System.Windows.Forms.Timer(); weekTimer.Interval = 6 * 60 * 1000;
            weekTimer.Tick += delegate { weekTimer.Interval = 6 * 3600 * 1000; CheckWeekly(); };
            weekTimer.Start();
            if (!AppSettings.Welcomed)
            {
                System.Windows.Forms.Timer welTimer = new System.Windows.Forms.Timer(); welTimer.Interval = 7000;
                welTimer.Tick += delegate { welTimer.Stop(); welTimer.Dispose(); if (!GameAnalyzer.Active) ShowWelcome(); };
                welTimer.Start();
            }
            Log.Write("Janela aberta.");
            try { BeginInvoke(new MethodInvoker(AskSensorDriver)); } catch { }
            if (AppSettings.AutoUpdateCheck) ScheduleUpdateCheck(60);   // primeira verificacao 1 min apos iniciar, depois de hora em hora
            if (AppSettings.LastCompact) try { BeginInvoke(new MethodInvoker(ToggleCompact)); } catch { }
            System.Windows.Forms.Timer newsTimer = new System.Windows.Forms.Timer(); newsTimer.Interval = 4000;
            newsTimer.Tick += delegate { newsTimer.Stop(); newsTimer.Dispose(); ShowWhatsNew(); };
            newsTimer.Start();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            mon.Enabled = Visible; // oculto = não coleta nada
            if (ppActive && compact && Visible) RenderLayered();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            Log.Write("Janela fechando. Motivo: " + e.CloseReason);
            try { PhoneServer.Stop(); } catch { }
            try { ObsClient.Stop(); } catch { }
            try { if (GameMode.On) GameMode.Disable(mon); } catch { } // restaura energia e ventoinhas ao sair
            try { for (int i = 1; i <= 4; i++) Native.UnregisterHotKey(Handle, i); } catch { }
            GameAnalyzer.Flush();   // grava a partida em andamento
            timer.Stop();
            if (autoGameTimer != null) autoGameTimer.Stop();
            mon.Stop();
            tray.Visible = false;
            tray.Dispose();
            base.OnFormClosing(e);
        }

        void OnTick(object sender, EventArgs e)
        {
            if (watchClean && mon.CleanMsgTime > cleanAsked) { watchClean = false; ShowToast(mon.CleanMsg); }
            // Aviso explicito: a media e o 1% low contam a partir do momento em que a medicao comeca (janela de 5 min)
            if (AppSettings.ShowFpsStats && mon.FpsAvg > 0)
            {
                if ((DateTime.Now - lastStatsAt).TotalSeconds > 12) ShowToast(Lang.T("M\u00E9dia e 1% low: contagem iniciada agora (janela de 5 min)"));
                lastStatsAt = DateTime.Now;
            }
            if (!Visible) return;
            // Reafirma "sempre por cima" (jogos podem tomar o topo da pilha de janelas)
            if (TopMost && IsHandleCreated) Native.SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 | 0x0040);
            Invalidate();
            if (compact)
            {
                // largura estavel: so cresce (com folga), para os icones da direita nao ficarem se mexendo; encolhe so ao mudar configuracoes
                // as larguras dos numeros sao reservadas (SegS), entao a barra quase nao muda; cresce na hora e so encolhe se sobrar espaco por alguns segundos
                int need = (int)Math.Ceiling(compactNeed * BZ) + 4;
                if (need >= 200)
                {
                    bool grow = need > Width, shrink = Width - need > 14;
                    if (!shrink) shrinkSince = DateTime.MinValue;
                    else if (shrinkSince == DateTime.MinValue) shrinkSince = DateTime.Now;
                    if (Height != BarH) { MinimumSize = new Size(200, BarH); grow = true; }   // mudou o tamanho da barra nos Ajustes
                    if (grow || compactReset && need != Width || shrink && (DateTime.Now - shrinkSince).TotalSeconds > 4)
                    {
                        SetBounds(Left + (Width - need) / 2, Top, need, BarH);
                        shrinkSince = DateTime.MinValue;
                    }
                }
                compactReset = false;
            }
            else
            {
                int maxH = Screen.PrimaryScreen.WorkingArea.Height - 40;
                int target = (int)Math.Min(contentHeight * AppSettings.Zoom / 100f, maxH);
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
            if (m.Msg == 0x232) { SavePosition(); return; }   // WM_EXITSIZEMOVE: terminou de mover/redimensionar
            if (m.Msg == 0x84 && !compact && !AppSettings.LockPos && m.Result.ToInt64() == 1)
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
                float zx = compact ? BZ : AppSettings.Zoom / 100f;
                if (kv.Value.Contains(e.X / zx, e.Y / zx)) { hitKey = kv.Key; break; }
            }
            if (hitKey != null)
            {
                switch (hitKey)
                {
                    case "_close": Close(); return;
                    case "_minimize": if (MinimizeToTop) ToggleCompact(); else Hide(); return;
                    case "_settings": OpenSettings(); return;
                    case "_update": if (pendingUpdate != null) ConfirmAndInstall(pendingUpdate); return;
                    case "_game": ToggleGame(); return;
                    case "_ram_clean": CleanRamToast(); return;
                    case "_toggle_compact": ToggleCompact(); return;
                    default:
                        if (sections.ContainsKey(hitKey)) { sections[hitKey] = !sections[hitKey]; Invalidate(); }
                        return;
                }
            }
            if (AppSettings.LockPos) return;   // posicao travada: nao arrasta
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

        // Velocidade de rede em BITS por segundo (padrão de provedores e testes de velocidade; base 1000).
        static string Speed(double bytesPerSec)
        {
            double bits = bytesPerSec * 8;
            if (bits < 1000) return string.Format("{0:N0} b/s", bits);
            if (bits < 1000000) return string.Format("{0:N1} Kb/s", bits / 1000);
            if (bits < 1000000000) return string.Format("{0:N1} Mb/s", bits / 1000000);
            return string.Format("{0:N2} Gb/s", bits / 1000000000);
        }

        // Temperatura no formato escolhido (o valor interno e sempre Celsius)
        static string Deg(double celsius)
        {
            if (AppSettings.Fahrenheit) return Math.Round(celsius * 9 / 5 + 32) + " \u00B0F";
            return Math.Round(celsius) + " \u00B0C";
        }

        const int FpsWindowShown = EtwFps.WindowSec;
        static string Mmss(double sec) { int s = (int)sec; return (s / 60) + ":" + (s % 60).ToString("00"); }

        // 1% low: verde perto da media; amarelo/vermelho quando as quedas sao grandes (engasgos)
        // Estilo Cockpit: numeros neutros; a cor so aparece quando algo passa do limite
        static Color LowColor(int avg, int low)
        {
            if (avg <= 0 || low <= 0) return TextDim;
            if (low < avg * 0.5) return Crit;
            if (low < avg * 0.75) return Warn;
            return TextC;
        }

        static Color BarColor(double pct)
        {
            if (pct < 85) return TextC;
            if (pct < 95) return Warn;
            return Crit;
        }
        static Color MeterColor(double pct) { return pct < 85 ? Color.FromArgb(255, 201, 205, 209) : BarColor(pct); }   // barra fina de uso

        static Color TempColor(double t)
        {
            if (t < 75) return TextC;
            if (t < 85) return Warn;
            return Crit;
        }

        // Cartoes do estilo Cockpit: cada secao fica num cartao. Como a altura so e conhecida depois de desenhar,
        // o fundo usa as posicoes do quadro anterior (e redesenha na hora se mudaram, ao abrir ou fechar uma secao)
        static readonly Color CardFill = Color.FromArgb(235, 18, 21, 24), CardLine = Color.FromArgb(160, 38, 43, 48);
        List<RectangleF> cardsPrev = new List<RectangleF>(), cardsCur = new List<RectangleF>();
        float cardStart = -1, cardW;
        void CardEnd(float y) { if (cardStart >= 0) { cardsCur.Add(new RectangleF(6, cardStart, cardW - 12, Math.Max(24, y - cardStart))); cardStart = -1; } }
        float CardBegin(float y) { CardEnd(y); y += cardsCur.Count > 0 ? 6 : 0; cardStart = y; return y; }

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
            if (fg == TextC) fg = MeterColor(0);   // uso normal: barra cinza clara
            RoundRect(g, new RectangleF(x, y, w, h), Math.Min(3, (int)(h / 2)), BarBg);
            float fillW = (float)Math.Max(1, w * Math.Min(pct, 100) / 100);
            if (fillW > 2) RoundRect(g, new RectangleF(x, y, fillW, h), Math.Min(3, (int)(h / 2)), fg);
        }

        float SectionHeader(Graphics g, string title, string key, float y, float width, out bool expanded)
        {
            int bit = key == "CPU" ? 1 : key == "RAM" ? 2 : key == "GPU" ? 4 : key == "Disk" ? 8 : key == "Network" ? 16 : key == "Temp" ? 32 : key == "Diag" ? 0 : 64;
            if ((AppSettings.HideMask & bit) != 0) { expanded = false; return y; }   // secao escondida nas configuracoes
            y = CardBegin(y);
            RectangleF hr = new RectangleF(6, y + 2, width - 12, 22);
            expanded = sections[key];
            // seta desenhada (aberta aponta para baixo, fechada para a direita)
            float ax = hr.X + 12, ay = hr.Y + hr.Height / 2;
            PointF[] chev = expanded ? new PointF[] { new PointF(ax - 3.5f, ay - 1.8f), new PointF(ax, ay + 1.8f), new PointF(ax + 3.5f, ay - 1.8f) }
                                     : new PointF[] { new PointF(ax - 1.8f, ay - 3.5f), new PointF(ax + 1.8f, ay), new PointF(ax - 1.8f, ay + 3.5f) };
            using (Pen cp = new Pen(TextDim, 1.5f)) { cp.StartCap = LineCap.Round; cp.EndCap = LineCap.Round; cp.LineJoin = LineJoin.Round; g.DrawLines(cp, chev); }
            g.DrawString(title, fSection, B(TextC), hr.X + 22, hr.Y + 3);
            hit[key] = hr;
            return y + (expanded ? 30 : 26);
        }


        // ── Pecas do estilo Cockpit ──
        void Keycap(Graphics g, string text, float rightX, float y)
        {
            float tw = g.MeasureString(text, fMonoSm).Width;
            RectangleF r = new RectangleF(rightX - tw - 6, y, tw + 6, 15);
            RoundRect(g, r, 4, Color.FromArgb(0, 0, 0, 0), Border, 1);
            g.DrawLine(P(Border, 1), r.X + 3, r.Bottom, r.Right - 3, r.Bottom);   // borda de baixo mais grossa, como uma tecla
            g.DrawString(text, fMonoSm, B(TextDim), r.X + 3, r.Y + 1);
        }

        float Pair(Graphics g, string label, string val, float x, float y, Color c)
        {
            g.DrawString(label, fSmall, B(TextDim), x, y + 1);
            x += g.MeasureString(label, fSmall).Width;
            g.DrawString(val, fMono, B(c), x, y);
            return x + g.MeasureString(val, fMono).Width + 10;
        }

        static int hzC = -1; static DateTime hzT = DateTime.MinValue;
        static int ScreenHz()
        {
            if ((DateTime.Now - hzT).TotalSeconds > 30) { hzT = DateTime.Now; try { hzC = GfxTuner.ScreenHz(); } catch { hzC = 0; } }
            return hzC;
        }

        static string TempNum(double c) { return Math.Round(AppSettings.Fahrenheit ? c * 9 / 5 + 32 : c).ToString(); }
        static string TempUnit { get { return AppSettings.Fahrenheit ? "\u00B0F" : "\u00B0C"; } }

        // Cartao pequeno: numero grande, valor a direita, barra fina de uso e uma linha de detalhe
        void MiniCard(Graphics g, Sampler m, int kind, RectangleF r)
        {
            float ix = r.X + 10, iw = r.Width - 20, ty = r.Y + 9;
            string title, big = "--", unit = "", right = "", sub = "";
            Color bc = TextC; double meter = -1; Color mc = MeterColor(0);
            if (kind == 0)
            {
                title = Lang.T("Placa de v\u00EDdeo");
                if (m.GpuTemp >= 0) { big = TempNum(m.GpuTemp); unit = TempUnit; bc = TempColor(m.GpuTemp); if (m.GpuUsage >= 0) right = m.GpuUsage + "%"; }
                else if (m.GpuUsage >= 0) { big = m.GpuUsage.ToString(); unit = "%"; bc = BarColor(m.GpuUsage); }
                if (m.GpuUsage >= 0) { meter = m.GpuUsage; mc = GameAnalyzer.Active && GameAnalyzer.Current == Limit.Gpu ? Good : MeterColor(m.GpuUsage); }
                if (m.GpuMemTotalMB >= 1024 && m.GpuMemUsedMB >= 0) sub = "VRAM " + (m.GpuMemUsedMB / 1024.0).ToString("0.0") + Lang.T(" de ") + (m.GpuMemTotalMB / 1024.0).ToString("0") + " GB";
                if (m.GpuPower > 0) sub += (sub.Length > 0 ? "\n" : "") + m.GpuPower + " W";
            }
            else if (kind == 1)
            {
                title = Lang.T("Processador");
                if (m.CpuTemp >= 0) { big = TempNum(m.CpuTemp); unit = TempUnit; bc = TempColor(m.CpuTemp); right = string.Format("{0:N0}%", m.CpuTotal); }
                else { big = string.Format("{0:N0}", m.CpuTotal); unit = "%"; bc = BarColor(m.CpuTotal); }
                meter = m.CpuTotal; mc = GameAnalyzer.Active && GameAnalyzer.Current == Limit.Cpu ? Good : MeterColor(m.CpuTotal);
                int n = m.CpuCores != null ? m.CpuCores.Length : 0;
                if (n > 0) sub = n + Lang.T(" n\u00FAcleos ativos");
                if (m.CpuPower > 0) sub += (sub.Length > 0 ? "\n" : "") + m.CpuPower + " W";
            }
            else if (kind == 2)
            {
                title = Lang.T("Mem\u00F3ria");
                big = string.Format("{0:N0}", m.RamPercent); unit = "%"; bc = BarColor(m.RamPercent);
                right = string.Format("{0:N0}", m.RamUsedGB) + Lang.T(" de ") + string.Format("{0:N0} GB", m.RamTotalGB);
                meter = m.RamPercent; mc = MeterColor(m.RamPercent);
            }
            else
            {
                title = m.PingIsGame ? Lang.T("Ping do jogo") : "Ping";
                big = m.PingMs >= 0 ? m.PingMs.ToString() : "--"; unit = "ms"; bc = m.PingMs < 0 ? TextDim : (m.PingMs < 80 ? TextC : PingColor(m.PingMs));   // neutro ate 80 ms, como na barra
                if (m.PingAvg >= 0) right = Lang.T("perda ") + m.PingLoss + "%";
                sub = (m.PingAvg >= 0 ? "jitter " + m.PingJitter + " ms\n" : "") + "\u2193 " + Speed(m.NetDown) + "\n\u2191 " + Speed(m.NetUp);
            }
            g.DrawString(title, fNormal, B(TextDim), ix, ty);
            float vy = ty + 17;
            g.DrawString(big, fMid, B(bc == TextC ? TextC : bc), ix - 2, vy);
            float bw = g.MeasureString(big, fMid).Width;
            g.DrawString(unit, fSmall, B(TextDim), ix - 4 + bw, vy + 7);
            if (right.Length > 0) g.DrawString(right, fMonoSm, B(TextDim), new RectangleF(r.X, vy + 6, r.Right - 10 - r.X, 14), sfRight);
            float sy = vy + 26;
            if (meter >= 0) { Bar(g, ix, sy, iw, 4, meter, mc); sy += 10; }
            if (sub.Length > 0) g.DrawString(sub, fMonoSm, B(TextDim), new RectangleF(ix, sy, iw, r.Bottom - sy - 4));
        }

        void Label(Graphics g, string text, float x, float y, Color c, Font f)
        {
            g.DrawString(text, f, B(c), x, y);
        }

        void LabelRight(Graphics g, string text, float rightX, float y, Color c, Font f)
        {
            g.DrawString(text, f, B(c), new RectangleF(0, y, rightX, 24), sfRight);
        }

        // Texto da barra compacta medido e desenhado "justo" (sem a folga automatica do GDI+), para a barra ficar mais estreita
        static readonly StringFormat sfTight = StringFormat.GenericTypographic;
        void Seg(Graphics g, string text, Font f, Color c, float gap, float dy)
        {
            g.DrawString(text, f, B(c), cx, cy + dy, sfTight);
            cx += g.MeasureString(text, f, 0, sfTight).Width + TightGap(gap);
        }
        static float TightGap(float gap) { return gap <= 2 ? 3 : (gap >= 12 ? gap : gap + 1); }

        // Igual ao Seg, mas reserva a largura do maior valor possivel (sample): a barra nao muda de tamanho quando os numeros mudam.
        void SegS(Graphics g, string text, string sample, Font f, Color c, float gap, float dy)
        {
            g.DrawString(text, f, B(c), cx, cy + dy, sfTight);
            cx += Math.Max(g.MeasureString(text, f, 0, sfTight).Width, g.MeasureString(sample, f, 0, sfTight).Width) + TightGap(gap);
        }

        // Icones desenhados (traco fino, mesmo estilo), em uma caixa de 14 x 14 px
        void DrawIcon(Graphics g, string kind, float x, float y, Color c)
        {
            using (Pen p = new Pen(c, 1.6f))
            using (Brush b = new SolidBrush(c))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                switch (kind)
                {
                    case "bolt":
                        g.FillPolygon(b, new PointF[] { new PointF(x + 8.5f, y), new PointF(x + 2, y + 8), new PointF(x + 6.5f, y + 8), new PointF(x + 5, y + 14), new PointF(x + 12, y + 5.5f), new PointF(x + 7.5f, y + 5.5f) });
                        break;
                    case "panel":   // abrir o HUD completo
                        g.DrawRectangle(p, x + 1, y + 1.5f, 12, 11);
                        g.FillRectangle(b, x + 1, y + 1.5f, 12, 3.5f);
                        break;
                    case "bar":     // recolher para a barra
                        g.DrawRectangle(p, x + 1, y + 4.5f, 12, 5);
                        break;
                    case "close":
                        g.DrawLine(p, x + 2, y + 2, x + 12, y + 12); g.DrawLine(p, x + 12, y + 2, x + 2, y + 12);
                        break;
                    case "up":
                        g.DrawLine(p, x + 7, y + 12.5f, x + 7, y + 2); g.DrawLine(p, x + 2.5f, y + 6.5f, x + 7, y + 2); g.DrawLine(p, x + 11.5f, y + 6.5f, x + 7, y + 2);
                        break;
                    case "gear":
                        g.DrawEllipse(p, x + 4, y + 4, 6, 6);
                        using (Pen tp = new Pen(c, 2.2f))
                            for (int k = 0; k < 8; k++)
                            {
                                double a = k * Math.PI / 4;
                                g.DrawLine(tp, x + 7 + (float)Math.Cos(a) * 4.6f, y + 7 + (float)Math.Sin(a) * 4.6f, x + 7 + (float)Math.Cos(a) * 6.4f, y + 7 + (float)Math.Sin(a) * 6.4f);
                            }
                        break;
                }
            }
        }

        // ── Pintura ──
        bool ppActive, inRender;
        static bool WantPerPixelOn(bool c) { return c; }
        bool WantPerPixel() { return WantPerPixelOn(compact); }
        protected override void OnInvalidated(InvalidateEventArgs e) { base.OnInvalidated(e); if (ppActive && compact) RenderLayered(); }
        protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); if (ppActive && compact) RenderLayered(); }

        // Barra compacta com dois niveis de transparencia: o fundo e os numeros. Desenha a barra num bitmap e entrega ao Windows com alfa por pixel.
        void RenderLayered()
        {
            if (inRender || !IsHandleCreated || !compact) return;
            int w = Width, h = Height; if (w < 4 || h < 4) return;
            inRender = true;
            IntPtr scr = IntPtr.Zero, mem = IntPtr.Zero, hb = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                using (Bitmap full = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                using (Bitmap bg = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                {
                    // A barra e desenhada duas vezes, sobre fundo preto e sobre fundo branco: a diferenca entre as duas diz, em cada pixel, quanto e letra
                    // (cobertura) e qual e a cor pura da letra. Assim o contorno das letras fica nitido, sem manchar com a cor do fundo.
                    Color keep = AppSettings.Colors[6], cb = BgDark;   // cb: cor de fundo ja no grafite do estilo Cockpit
                    try
                    {
                        AppSettings.Colors[6] = Color.Black;
                        using (Graphics g = Graphics.FromImage(full)) { g.Clear(Color.Transparent); g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit; g.ScaleTransform(BZ, BZ); PaintCompact(g, w / BZ, h / BZ); }
                        AppSettings.Colors[6] = Color.White;
                        using (Graphics g2 = Graphics.FromImage(bg)) { g2.Clear(Color.Transparent); g2.SmoothingMode = SmoothingMode.AntiAlias; g2.TextRenderingHint = TextRenderingHint.AntiAliasGridFit; g2.ScaleTransform(BZ, BZ); PaintCompact(g2, w / BZ, h / BZ); }
                    }
                    finally { AppSettings.Colors[6] = keep; }
                    Rectangle r = new Rectangle(0, 0, w, h);
                    System.Drawing.Imaging.BitmapData fd = full.LockBits(r, System.Drawing.Imaging.ImageLockMode.ReadWrite, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                    System.Drawing.Imaging.BitmapData bd = bg.LockBits(r, System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                    int n = w * h; int[] fp = new int[n], bp = new int[n];
                    Marshal.Copy(fd.Scan0, fp, 0, n); Marshal.Copy(bd.Scan0, bp, 0, n);
                    int ba = AppSettings.OpacityBar * 255 / 100, ta = AppSettings.OpacityBarText * 255 / 100;
                    int bgR = cb.R, bgG = cb.G, bgB = cb.B;
                    for (int i = 0; i < n; i++)
                    {
                        int f = fp[i], a = (f >> 24) & 255; if (a == 0) continue;
                        int b = bp[i];
                        int fr = (f >> 16) & 255, fg = (f >> 8) & 255, fb = f & 255, wr = (b >> 16) & 255, wg = (b >> 8) & 255, wb = b & 255;
                        int dd = Math.Max(wr - fr, Math.Max(wg - fg, wb - fb));   // 0 = so letra/desenho, 255 = so fundo
                        int k = 255 - Math.Max(0, Math.Min(255, dd));              // cobertura: 0 = fundo da barra, 255 = letra
                        // fundo (opacidade ba) com a letra por cima (opacidade ta x cobertura): composicao exata, com a cor ja multiplicada pelo alfa
                        int tR, tG, tB;
                        if (k < 6) { tR = bgR; tG = bgG; tB = bgB; } else { tR = Math.Min(255, fr * 255 / k); tG = Math.Min(255, fg * 255 / k); tB = Math.Min(255, fb * 255 / k); }
                        int at = k * ta / 255;                                   // alfa da letra neste pixel (0..255)
                        int aOut = ba + at - ba * at / 255;                      // alfa final
                        int rgb;
                        if (aOut <= 0) rgb = 0;
                        else
                        {
                            int wB = ba * (255 - at) / 255;                      // peso do fundo
                            int pr = bgR * wB + tR * at, pg = bgG * wB + tG * at, pb = bgB * wB + tB * at;
                            rgb = (Math.Min(255, pr / aOut) << 16) | (Math.Min(255, pg / aOut) << 8) | Math.Min(255, pb / aOut);
                        }
                        int al = aOut * a / 255;
                        {
                            // a linha fina da borda faz parte do fundo da barra: acompanha a transparencia do fundo (em 0% some junto)
                            int px = i % w, py = i / w, ex = Math.Min(px, w - 1 - px), ey = Math.Min(py, h - 1 - py);
                            // borda de 1 px, cinza grafite e opaca como a do fundo (nos cantos arredondados vale a linha desenhada)
                            if (Math.Min(ex, ey) == 0 && !(ex < 10 && ey < 10)) { rgb = (24 << 16) | (27 << 8) | 30; al = ba * a / 255; k = 255; }   // borda quase no tom do fundo: some sobre qualquer papel de parede, como na previa
                        }
                        if (false && k < 255 && ba > 0)   // estilo Cockpit: fundo liso, sem o brilho de vidro antigo
                        {
                            // vidro: brilho suave no alto da barra, linha clara fina na borda de cima e leve escurecimento embaixo
                            int y = i / w, half = Math.Max(1, h / 2), hl = y < half ? 46 * (half - y) / half : 0;
                            if (y <= 1) hl += 70;
                            int kk = 255 - k;
                            int wt = hl * kk / 255;
                            if (wt > 0)
                            {
                                int rr = (rgb >> 16) & 255, gg = (rgb >> 8) & 255, bb = rgb & 255;
                                rr += (255 - rr) * wt / 255; gg += (255 - gg) * wt / 255; bb += (255 - bb) * wt / 255;
                                rgb = (rr << 16) | (gg << 8) | bb;
                                al = Math.Min(255, al + wt * a / 255);
                            }
                        }
                        if (al < 1) al = 1;   // alfa 0 deixaria o clique passar direto pela barra (nao daria para arrastar); 1 e invisivel mas recebe o mouse
                        fp[i] = (al << 24) | rgb;
                    }
                    Marshal.Copy(fp, 0, fd.Scan0, n); full.UnlockBits(fd); bg.UnlockBits(bd);
                    scr = Native.GetDC(IntPtr.Zero); mem = Native.CreateCompatibleDC(scr);
                    hb = full.GetHbitmap(Color.FromArgb(0)); old = Native.SelectObject(mem, hb);
                    Native.SIZE sz = new Native.SIZE(); sz.cx = w; sz.cy = h;
                    Native.POINT src = new Native.POINT();
                    Native.BLENDFUNCTION bf = new Native.BLENDFUNCTION(); bf.BlendOp = 0; bf.BlendFlags = 0; bf.SourceConstantAlpha = 255; bf.AlphaFormat = 1;
                    Native.UpdateLayeredWindow(Handle, scr, IntPtr.Zero, ref sz, mem, ref src, 0, ref bf, 2);
                }
            }
            catch { }
            finally
            {
                if (mem != IntPtr.Zero && old != IntPtr.Zero) Native.SelectObject(mem, old);
                if (hb != IntPtr.Zero) Native.DeleteObject(hb);
                if (mem != IntPtr.Zero) Native.DeleteDC(mem);
                if (scr != IntPtr.Zero) Native.ReleaseDC(IntPtr.Zero, scr);
                inRender = false;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (ppActive && compact) return;   // nesse modo a janela e desenhada por RenderLayered
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            if (compact) { g.ScaleTransform(BZ, BZ); PaintCompact(g, ClientSize.Width / BZ, ClientSize.Height / BZ); }
            else
            {
                float z = AppSettings.Zoom / 100f;
                g.ScaleTransform(z, z);
                PaintFull(g, ClientSize.Width / z, ClientSize.Height / z);
            }
        }

        Color PingColor(int ms)
        {
            if (ms < 0) return TextDim;
            if (ms < 40) return Good;
            if (ms < 80) return Accent;
            if (ms < 130) return Warn;
            return Crit;
        }

        void CSep(Graphics g, ref bool any)
        {
            if (any) { cx += 2; g.DrawLine(P(Border, 1), cx, 0, cx, TopBarHeight); cx += 11; }   // divisoria de altura inteira entre as celulas
            any = true;
        }

        // ── Celulas da barra compacta (estilo Cockpit) ──
        float CW(string t, Font f) { return t.Length == 0 ? 0 : g0W(t, f); }
        Graphics mg;
        float g0W(string t, Font f) { return mg.MeasureString(t, f, 0, sfTight).Width; }
        float LblDy { get { return (float)Math.Round((fCompact.GetHeight() - fCompactLabel.GetHeight()) * 0.78f); } }   // rotulo pequeno na mesma linha de base do numero
        void CCell(Graphics g, ref bool any)
        {
            if (any) { cx = (float)Math.Round(cx + 6) + 0.5f; g.DrawLine(P(CellLine, 1), cx, 0, cx, TopBarHeight); cx += 11.5f; }   // linha no centro do pixel: nitida   // 12 px de cada lado (6 ja vem do ultimo valor)
            any = true;
        }
        void CLbl(Graphics g, string t) { mg = g; g.DrawString(t, fCompactLabel, B(TextDim), (float)Math.Round(cx), cy + LblDy, sfTight); cx += CW(t, fCompactLabel) + 6; }
        void CVal(Graphics g, string t, string sample, Color c) { mg = g; g.DrawString(t, fCompact, B(c), (float)Math.Round(cx), cy, sfTight); cx += Math.Max(CW(t, fCompact), CW(sample, fCompact)) + 6; }
        void CSuf(Graphics g, string t, string sample, Color c) { mg = g; g.DrawString(t, fCompactLabel, B(c), (float)Math.Round(cx), cy + LblDy, sfTight); cx += Math.Max(CW(t, fCompactLabel), CW(sample, fCompactLabel)) + 6; }
        // Primeiro valor da celula em destaque; os seguintes pequenos (com cor so quando passam do limite)
        void CPart(Graphics g, string t, string sample, Color c, ref bool first)
        {
            if (first) { CVal(g, t, sample, c); first = false; }
            else CSuf(g, t, sample, c == TextC ? TextDim : c);
        }
        static readonly Color CellLine = Color.FromArgb(255, 32, 36, 40);

        void PaintCompact(Graphics g, float width, float height)
        {
            Sampler m = mon;
            RoundRect(g, new RectangleF(0, 0, width, height), 10, BgDark, Color.FromArgb(255, 24, 27, 30), 1);
            SecretThemes.PaintWatermark(g, width, height, true);
            hit.Clear();
            cx = 10; cy = (float)Math.Round((height - fCompact.GetHeight()) / 2f);
            bool any = false;
            bool tst = DateTime.Now < toastUntil;   // com aviso na tela, ele ocupa o lugar dos numeros (a barra nao muda de tamanho)
            float iconsW = 4 * 24 + (pendingUpdate != null ? 24 : 0);
            g.SetClip(new RectangleF(0, 0, Math.Max(0, width - iconsW - 4), height));

            // Botao MODO GAMER
            bool gon = GameMode.On;
            float gw = g.MeasureString("GAMER", fCompactLabel).Width - 4;   // a pilula acompanha o tamanho do texto
            RectangleF pill = new RectangleF(cx, (TopBarHeight - 15) / 2f, gw + 12, 15);
            RoundRect(g, pill, 7, gon ? GameRedFill : Color.FromArgb(0, 0, 0, 0), gon ? GameRed : Border, 1);
            g.DrawString("GAMER", fCompactLabel, B(gon ? GameRed : TextDim), pill.X + 4, pill.Y + 1);
            hit["_game"] = pill;
            cx += pill.Width + 2;
            any = true;
            if (!tst && AppSettings.SecretTheme == "proprayer") cx += SecretThemes.PaintMascot(g, cx + 4, 6) + 6;

            // Estilo Cockpit: cada dado numa celula (rotulo apagado, numero em destaque e complemento pequeno)
            if (!tst && AppSettings.Bar(1))
            {
                CCell(g, ref any);
                CLbl(g, "FPS");
                CVal(g, m.Fps > 0 ? m.Fps.ToString() : "--", "000", m.Fps > 0 ? Good : TextDim);
                int hz = ScreenHz();
                if (m.Fps > 0 && hz > 0) CSuf(g, "/" + hz, "", TextDim);
                if (AppSettings.ShowFpsStats && m.Fps > 0)
                {
                    CCell(g, ref any);
                    CLbl(g, "1%");
                    CVal(g, m.FpsLow1 > 0 ? m.FpsLow1.ToString() : "--", "000", m.FpsLow1 > 0 ? LowColor(m.FpsAvg, m.FpsLow1) : TextDim);
                }
            }

            if (!tst && (AppSettings.Bar(2) || AppSettings.Bar(4) || AppSettings.Bar(8)))
            {
                CCell(g, ref any);
                CLbl(g, "GPU");
                bool first = true;
                foreach (char oc in AppSettings.GpuOrder)
                {
                    if (oc == 'T' && AppSettings.Bar(4)) CPart(g, m.GpuTemp >= 0 ? TempNum(m.GpuTemp) + "\u00B0" : "--\u00B0", "00\u00B0", m.GpuTemp >= 0 ? TempColor(m.GpuTemp) : TextDim, ref first);
                    else if (oc == 'U' && AppSettings.Bar(2)) CPart(g, m.GpuUsage >= 0 ? m.GpuUsage + "%" : "--%", "00%", m.GpuUsage >= 0 ? BarColor(m.GpuUsage) : TextDim, ref first);
                    else if (oc == 'W' && AppSettings.Bar(8) && m.GpuPower > 0) CPart(g, m.GpuPower + " W", "", TextC, ref first);
                }
            }

            if (!tst && (AppSettings.Bar(16) || AppSettings.Bar(32) || AppSettings.Bar(256)))
            {
                CCell(g, ref any);
                CLbl(g, "CPU");
                bool first = true;
                foreach (char oc in AppSettings.CpuOrder)
                {
                    if (oc == 'T' && AppSettings.Bar(32)) CPart(g, m.CpuTemp >= 0 ? TempNum(m.CpuTemp) + "\u00B0" : "--\u00B0", "00\u00B0", m.CpuTemp >= 0 ? TempColor(m.CpuTemp) : TextDim, ref first);
                    else if (oc == 'U' && AppSettings.Bar(16)) CPart(g, string.Format("{0:N0}%", m.CpuTotal), "00%", BarColor(m.CpuTotal), ref first);
                    else if (oc == 'W' && AppSettings.Bar(256) && m.CpuPower > 0) CPart(g, m.CpuPower + " W", "", TextC, ref first);
                }
            }

            if (!tst && AppSettings.Bar(64))
            {
                CCell(g, ref any);
                CLbl(g, "RAM");
                CVal(g, string.Format("{0:N0}%", m.RamPercent), "00%", BarColor(m.RamPercent));
            }

            if (!tst && AppSettings.Bar(1024) && GameAnalyzer.Active)
            {
                CCell(g, ref any);
                Limit lim = GameAnalyzer.Current;
                CLbl(g, Lang.T("Limite"));
                CVal(g, LimitText.Short(lim), "VRAM", (lim == Limit.None || lim == Limit.Cap) ? TextC : (lim == Limit.Temp ? Crit : Warn));
            }

            if (!tst && AppSettings.Bar(512))
            {
                CCell(g, ref any);
                CLbl(g, "Ping");
                CVal(g, m.PingMs >= 0 ? m.PingMs.ToString() : "--", "00", m.PingMs < 0 ? TextDim : (m.PingMs < 80 ? TextC : PingColor(m.PingMs)));
                CSuf(g, "ms", "", TextDim);
                if (m.PingLoss >= 5) CSuf(g, Lang.T("perda ") + m.PingLoss + "%", "", Crit);
            }

            if (!tst && AppSettings.Bar(128))
            {
                CCell(g, ref any);
                Glyph.Draw(g, "arrow-down", cx, (TopBarHeight - 10) / 2f, 10, TextDim); cx += 12;
                CSuf(g, Speed(m.NetDown), "000,0 Mb/s", TextC);
                Glyph.Draw(g, "arrow-up", cx + 2, (TopBarHeight - 10) / 2f, 10, TextDim); cx += 14;
                CSuf(g, Speed(m.NetUp), "000,0 Mb/s", TextC);
            }

            if (!tst) compactNeed = cx + 12 + iconsW + 4;   // largura que os numeros pedem (o aviso nao conta)
            else { CCell(g, ref any); CSuf(g, toast, "", TextC); }
            g.ResetClip();

            // Icones fixos no canto direito (nao se mexem quando os numeros mudam de tamanho)
            float x = width - 4 * 24 - 4;
            if (pendingUpdate != null)
            {
                x -= 24;
                hit["_update"] = new RectangleF(x, 0, 22, height);
                DrawIcon(g, "up", x + 4, (height - 14) / 2f, Warn);
                x += 24;
            }
            hit["_settings"] = new RectangleF(x, 0, 22, height);
            DrawIcon(g, "gear", x + 4, (height - 14) / 2f, TextDim);
            x += 24;
            hit["_ram_clean"] = new RectangleF(x, 0, 22, height);
            DrawIcon(g, "bolt", x + 4, (height - 14) / 2f, TextDim);
            x += 24;
            hit["_toggle_compact"] = new RectangleF(x, 0, 22, height);
            DrawIcon(g, "panel", x + 4, (height - 14) / 2f, TextDim);
            x += 24;
            hit["_close"] = new RectangleF(x, 0, 22, height);
            DrawIcon(g, "close", x + 4, (height - 14) / 2f, TextDim);

            contentHeight = height;
        }

        void PaintFull(Graphics g, float width, float height)
        {
            Sampler m = mon;
            RoundRect(g, new RectangleF(0, 0, width, height), 12, BgDark, Border, 1);
            SecretThemes.PaintWatermark(g, width, height, false);
            hit.Clear();
            foreach (RectangleF cr in cardsPrev) RoundRect(g, cr, 10, CardFill, CardLine, 1);
            cardsCur.Clear(); cardStart = -1; cardW = width;

            float pad = 14, barH = 4, w = width - 2 * pad;   // margem interna dos cartoes
            if ((DateTime.Now - histT).TotalMilliseconds >= 950) { histT = DateTime.Now; PushHist(fpsHist, m.Fps > 0 ? m.Fps : 0); PushHist(tmpHist, m.CpuTemp >= 0 ? (float)m.CpuTemp : -1); PushHist(ftHist, m.Fps > 0 ? (float)m.FrameAvgMs : 0); PushHist(stkHist, m.Fps > 0 ? m.StutterSec : 0); }
            float y = 6;
            bool exp;

            g.FillEllipse(B(Good), pad, y + 7, 7, 7);
            Label(g, AppSettings.HudTitle, pad + 12, y + 1, TextC, fTitle);
            if (AppSettings.ShowClock) LabelRight(g, DateTime.Now.ToString("HH:mm:ss"), width - (pendingUpdate != null ? 134 : 110), y + 2, TextDim, fSmall);

            if (pendingUpdate != null)
            {
                hit["_update"] = new RectangleF(width - 122, y, 22, 22);
                DrawIcon(g, "up", width - 118, y + 4, Warn);
            }
            hit["_settings"] = new RectangleF(width - 98, y, 22, 22);
            DrawIcon(g, "gear", width - 94, y + 4, TextDim);
            hit["_ram_clean"] = new RectangleF(width - 74, y, 22, 22);
            DrawIcon(g, "bolt", width - 70, y + 4, TextDim);
            hit["_toggle_compact"] = new RectangleF(width - 50, y, 22, 22);
            DrawIcon(g, "bar", width - 46, y + 4, TextDim);
            hit["_close"] = new RectangleF(width - 26, y, 22, 22);
            DrawIcon(g, "close", width - 22, y + 4, TextDim);
            y += 30;

            // ── Modo Gamer: bolinha de status e o atalho desenhado como tecla ──
            bool gon = GameMode.On;
            RectangleF gb = new RectangleF(6, y, width - 12, 26);
            RoundRect(g, gb, 8, gon ? GameRedFill : CardFill, gon ? GameRed : CardLine, 1);
            g.FillEllipse(B(gon ? GameRed : TextDim), gb.X + 10, gb.Y + 10, 6, 6);
            string gst = gameBusy ? Lang.T("aguarde") : (gon ? Lang.T("ligado") : Lang.T("desligado"));
            g.DrawString(Lang.T("Modo Gamer") + "  \u00B7  " + gst, fNormal, B(gon ? TextC : TextDim), gb.X + 22, gb.Y + 6);
            string hk = ""; try { hk = HotkeyUtil.Describe(AppSettings.HkMods[0], AppSettings.HkKeys[0]); } catch { }
            if (hk.Length > 0 && hk.IndexOf("(") < 0 && hk.IndexOf(Lang.T("nenhum")) < 0) Keycap(g, hk, gb.Right - 8, gb.Y + 5);   // sem atalho: nao desenha a tecla
            hit["_game"] = gb;
            y += 32;

            if (gameLines.Length > 0 && (DateTime.Now - gameTime).TotalSeconds < 12)
            {
                float gh = 8 + 12 * gameLines.Length;
                RoundRect(g, new RectangleF(6, y, width - 12, gh), 4, MsgBg);
                for (int i = 0; i < gameLines.Length; i++)
                    Label(g, gameLines[i], pad + 6, y + 4 + 12 * i, i == 0 ? TextC : TextDim, fSmall);
                y += gh + 4;
            }

            if (DateTime.Now < toastUntil)
            {
                RoundRect(g, new RectangleF(6, y, width - 12, 20), 4, MsgBg);
                Label(g, toast, pad + 6, y + 3, TextC, fSmall);
                y += 24;
            }

            if (m.CleanMsg.Length > 0 && (DateTime.Now - m.CleanMsgTime).TotalSeconds < 5)
            {
                RoundRect(g, new RectangleF(6, y, width - 12, 20), 4, MsgBg);
                Label(g, m.CleanMsg, pad + 6, y + 3, TextC, fSmall);
                y += 24;
            }

            // ── Cartao do FPS: numero grande, media, 1% low, tempo de quadro e grafico ──
            if ((AppSettings.HideMask & 128) == 0)
            {
                bool fstat = m.Fps > 0 && AppSettings.ShowFpsStats;
                string cnt = m.Fps <= 0 ? "" : (m.FpsAvg <= 0 ? Lang.T("iniciando a contagem...") : (m.FpsSeconds < FpsWindowShown ? string.Format(Lang.T("contando h\u00E1 {0} de {1} (desde que o jogo come\u00E7ou)"), Mmss(m.FpsSeconds), Mmss(FpsWindowShown)) : Lang.T("tempo de quadro dos \u00FAltimos 60 s")));
                bool fspark = m.Fps > 0 && m.FrameAvgMs > 0 && ftHist.Count >= 2;
                float fh = 10 + 16 + (m.Fps > 0 ? 36 : 26) + (fstat ? 18 : 0) + (fspark ? 24 : 0) + (cnt.Length > 0 ? 28 : 4);
                RoundRect(g, new RectangleF(6, y, width - 12, fh), 10, CardFill, CardLine, 1);
                float fy = y + 10;
                Label(g, Lang.T("Taxa de quadros"), pad, fy, TextDim, fNormal);
                if (fstat) LabelRight(g, string.Format(Lang.T("m\u00E9dia e 1% \u00B7 {0} min"), FpsWindowShown / 60), width - pad, fy + 1, TextDim, fMonoSm);
                fy += 16;
                if (m.Fps > 0)
                {
                    g.DrawString(m.Fps.ToString(), fBig, B(Good), pad - 3, fy);
                    float bw = g.MeasureString(m.Fps.ToString(), fBig).Width;
                    int hz = ScreenHz();
                    Label(g, "FPS" + (hz > 0 ? Lang.T(" \u00B7 tela ") + hz + " Hz" : ""), pad - 4 + bw, fy + 16, TextDim, fMonoSm);
                    fy += 36;
                }
                else { g.DrawString(m.FpsHint, fSmall, B(TextDim), new RectangleF(pad, fy, w, 26)); fy += 26; }
                if (fstat)
                {
                    float xx = Pair(g, Lang.T("M\u00E9dia"), m.FpsAvg > 0 ? m.FpsAvg.ToString() : "--", pad, fy, TextC);
                    xx = Pair(g, Lang.T("1% low"), m.FpsLow1 > 0 ? m.FpsLow1.ToString() : "--", xx, fy, LowColor(m.FpsAvg, m.FpsLow1));
                    if (m.FrameAvgMs > 0) Pair(g, Lang.T("Quadro"), m.FrameAvgMs.ToString("0.0") + " ms", xx, fy, m.StutterSec > 0 ? Crit : TextC);
                    fy += 18;
                }
                if (fspark)
                {
                    RectangleF fr = new RectangleF(pad, fy + 2, w, 16);
                    g.DrawLine(P(CardLine, 1), fr.X, fr.Y + fr.Height / 2, fr.Right, fr.Y + fr.Height / 2);
                    float top = 1; foreach (float fv in ftHist) if (fv > top) top = fv;
                    Telemetry.Sparkline(g, fr, ftHist, Math.Max(top, 20f), Good);
                    for (int i = 0; i < stkHist.Count && i < ftHist.Count; i++)   // travadas marcadas em vermelho
                        if (stkHist[i] > 0) g.FillRectangle(B(Crit), fr.X + fr.Width * i / Math.Max(1, ftHist.Count - 1) - 1, fr.Bottom - 3, 2, 3);
                    fy += 24;
                }
                if (cnt.Length > 0) g.DrawString(cnt, fSmall, B(TextDim), new RectangleF(pad, fy, w, 26));
                y += fh + 6;
            }

            // ── Quatro cartoes pequenos: placa de video, processador, memoria e ping ──
            List<int> cells = new List<int>();
            if ((AppSettings.HideMask & 4) == 0) cells.Add(0);
            if ((AppSettings.HideMask & 1) == 0) cells.Add(1);
            if ((AppSettings.HideMask & 2) == 0) cells.Add(2);
            if ((AppSettings.HideMask & 16) == 0) cells.Add(3);
            float cw = (width - 18) / 2f, ch = 96;
            for (int i = 0; i < cells.Count; i++)
            {
                bool last = cells.Count % 2 == 1 && i == cells.Count - 1;   // sobrou um: ocupa a linha inteira
                RectangleF r = new RectangleF(6 + (i % 2) * (cw + 6), y + (i / 2) * (ch + 6), last ? width - 12 : cw, ch);
                RoundRect(g, r, 10, CardFill, CardLine, 1);
                MiniCard(g, m, cells[i], r);
            }
            if (cells.Count > 0) y += ((cells.Count + 1) / 2) * (ch + 6);

            // ── O que limita agora, em uma frase ──
            {
                bool act = GameAnalyzer.Active;
                Limit lim = act ? GameAnalyzer.Current : Limit.None;
                string tip = act ? LimitText.Tip(lim, GameAnalyzer.CpuOneCore) : Lang.T("Abra um jogo para ver o que limita o desempenho.");
                float tw = width - 12 - 36;
                float th = g.MeasureString(tip, fSmall, (int)tw).Height;
                float lh = 20 + (act ? 16 : 0) + th;
                RoundRect(g, new RectangleF(6, y, width - 12, lh), 10, CardFill, CardLine, 1);
                Color dc = !act ? TextDim : ((lim == Limit.None || lim == Limit.Cap) ? Good : (lim == Limit.Temp ? Crit : Warn));
                g.FillEllipse(B(dc), 18, y + 14, 7, 7);
                float ly = y + 9;
                if (act) { g.DrawString(Lang.T("O que limita agora: ") + LimitText.Short(lim), fSection, B(TextC), 32, ly); ly += 16; }
                g.DrawString(tip, fSmall, B(TextDim), new RectangleF(32, ly, tw, th + 2));
                y += lh + 6;
            }

            // Temperaturas
            y = SectionHeader(g, Lang.T("Temperaturas"), "Temp", y, width, out exp);
            if (exp)
            {
                if (m.CpuTemp >= 0)
                {
                    Color tcol = TempColor(m.CpuTemp);
                    Label(g, "CPU: " + Deg(m.CpuTemp), pad + 4, y, tcol, fNormal);
                    y += 18;
                    Bar(g, pad + 4, y, w - 8, barH - 2, Math.Min(100, m.CpuTemp), tcol);
                    y += barH + 6;
                }
                else
                {
                    Label(g, "CPU: " + (m.CpuTempHint.Length > 0 ? m.CpuTempHint : Lang.T("lendo...")), pad + 4, y, TextDim, fSmall);
                    y += 16;
                }

                if (m.GpuTemp >= 0)
                {
                    Label(g, "GPU: " + Deg(m.GpuTemp), pad + 4, y, TempColor(m.GpuTemp), fNormal);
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
            y = SectionHeader(g, Lang.T("Maiores processos"), "Procs", y, width, out exp);
            if (exp)
            {
                Label(g, Lang.T("Processo"), pad + 4, y, TextDim, fSmall);
                LabelRight(g, Lang.T("Mem\u00F3ria (MB)"), width - pad, y, TextDim, fSmall);
                y += 14;
                foreach (ProcInfo p in m.TopProcs)
                {
                    string nm = p.Name.Length > 22 ? p.Name.Substring(0, 22) + "\u2026" : p.Name;
                    Label(g, nm, pad + 4, y, TextC, fMonoSm);
                    LabelRight(g, string.Format("{0:N0}", p.MemMB), width - pad, y, TextC, fMonoSm);
                    y += 14;
                }
                y += 4;
            }

            CardEnd(y + 2);
            contentHeight = y + 10;
            bool same = cardsCur.Count == cardsPrev.Count;
            for (int i = 0; same && i < cardsCur.Count; i++) same = cardsCur[i] == cardsPrev[i];
            List<RectangleF> t = cardsPrev; cardsPrev = cardsCur; cardsCur = t;
            if (!same) try { BeginInvoke(new MethodInvoker(Invalidate)); } catch { }   // os cartoes mudaram: redesenha ja com o fundo certo
        }
    }

    public class SettingsForm : Form
    {
        const int WinW = 1060, WinH = 720, TitleH = 36, SideW = 216, FootH = 60;
        [StructLayout(LayoutKind.Sequential)] struct NcRect { public int L, T, R, B; }
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        // bordas e cantos da janela sem borda: o Windows mostra as setas duplas e redimensiona
        // A janela mantem a borda real do Windows (setas de redimensionar, sombra e Snap), mas sem a barra de titulo padrao:
        // no calculo da area cliente, o topo volta para cima e a barra propria (TitleBar) ocupa o lugar
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x83 && m.WParam != IntPtr.Zero)   // WM_NCCALCSIZE
            {
                NcRect r0 = (NcRect)Marshal.PtrToStructure(m.LParam, typeof(NcRect));
                base.WndProc(ref m);
                NcRect nr = (NcRect)Marshal.PtrToStructure(m.LParam, typeof(NcRect));
                nr.T = r0.T + (IsZoomed(Handle) ? nr.L - r0.L : 0);   // maximizada: a borda que sobra fora da tela tambem sai do topo
                Marshal.StructureToPtr(nr, m.LParam, false);
                m.Result = IntPtr.Zero;
                return;
            }
            base.WndProc(ref m);
            if (m.Msg != 0x84 || WindowState != FormWindowState.Normal) return;
            int v = m.LParam.ToInt32(); Point p = PointToClient(new Point((short)(v & 0xFFFF), (short)((v >> 16) & 0xFFFF)));
            int g = EdgeHit.Grip, c = 12, w = ClientSize.Width, h = ClientSize.Height;
            bool l = p.X < g, r = p.X >= w - g, t = p.Y < g, b = p.Y >= h - g;
            bool lc = p.X < c, rc = p.X >= w - c, tc = p.Y < c, bc = p.Y >= h - c;
            if ((t && lc) || (l && tc)) m.Result = (IntPtr)13;
            else if ((t && rc) || (r && tc)) m.Result = (IntPtr)14;
            else if ((b && lc) || (l && bc)) m.Result = (IntPtr)16;
            else if ((b && rc) || (r && bc)) m.Result = (IntPtr)17;
            else if (l) m.Result = (IntPtr)10;
            else if (r) m.Result = (IntPtr)11;
            else if (t) m.Result = (IntPtr)12;
            else if (b) m.Result = (IntPtr)15;
        }

        void ToggleMax() { WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized; }
        HudForm hud;
        string snapshot;
        bool saved, discard;   // discard: botao Cancelar (descarta sem perguntar)
        List<Action> refreshers = new List<Action>();
        Button[] colorBtns = new Button[7];

        public SettingsForm(HudForm owner)
        {
            hud = owner;
            snapshot = AppSettings.Serialize();
            Text = Lang.T("BMonitor HUD - Configura\u00E7\u00F5es");
            FormBorderStyle = FormBorderStyle.Sizable;   // estilo Cockpit: borda do Windows, barra de titulo propria (ver WndProc)
            TitleBar.RoundCorners(this);
            try { Icon = AppIcon.Get(); } catch { }   // icone do app na barra de tarefas (sem isso aparecia o icone padrao do Windows)
            HandleCreated += delegate { SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, 0x27); };   // SWP_FRAMECHANGED: recalcula sem a barra padrao
            MinimumSize = new Size(900, 600);
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = true;
            Font = new Font(Lang.T("Segoe UI"), 9);
            ClientSize = new Size(WinW, WinH);
            KeyPreview = true;
            KeyDown += delegate(object s, KeyEventArgs ke) { if (ke.Control && ke.KeyCode == Keys.F) { search.Focus(); ke.SuppressKeyPress = true; } else if (ke.Control && ke.KeyCode == Keys.K) { OpenPalette(); ke.SuppressKeyPress = true; } };

            TitleBar tb = new TitleBar(); tb.Caption = "BMonitor HUD  ·  " + Lang.T("Configurações"); tb.SetBounds(0, 0, WinW, TitleH);
            tb.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right; tb.MaxToggle = ToggleMax; Controls.Add(tb);
            Resize += delegate { tb.Invalidate(); };
            // marca no topo do menu lateral e a linha que separa o menu do conteudo
            Paint += delegate(object ps, PaintEventArgs pe)
            {
                Graphics pg = pe.Graphics; pg.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using (Brush b = new SolidBrush(Theme.Accent)) pg.FillEllipse(b, 24, TitleH + 23, 8, 8);
                pg.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
                TextRenderer.DrawText(pg, "BMonitor HUD", Fonts.SansSemi(10.5f), new Point(40, TitleH + 17), Theme.Text, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                using (Pen ln = new Pen(Theme.Line)) pg.DrawLine(ln, SideW - 1, TitleH, SideW - 1, ClientSize.Height);
            };

            // busca (acima do menu lateral), menu lateral com as categorias e a area da pagina
            SearchFrame sf = new SearchFrame(); sf.SetBounds(12, TitleH + 50, SideW - 25, 30); Controls.Add(sf);
            search = new TextBox(); search.SetBounds(32, 7, SideW - 25 - 42, 18); search.MaxLength = 40; search.BorderStyle = BorderStyle.None;
            ShowPlaceholder();
            search.GotFocus += delegate { if (searchEmpty) { searchEmpty = false; search.Text = ""; search.ForeColor = Theme.Text; } };
            search.LostFocus += delegate { if (search.Text.Trim().Length == 0) ShowPlaceholder(); };
            search.TextChanged += delegate { if (!searchEmpty) DoSearch(); };
            search.GotFocus += delegate { sf.Invalidate(); }; search.LostFocus += delegate { sf.Invalidate(); };
            sf.Controls.Add(search);
            sf.Click += delegate { search.Focus(); };
            nav = new NavList(); nav.SetBounds(0, TitleH + 90, SideW, WinH - TitleH - 90); nav.Footer = Updater.VersionText; Controls.Add(nav);
            nav.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left;
            nav.Order = new int[] { 0, 3, 4, 5, 6, 7, -1, 1, 2, 8, 9 };   // jogo e desempenho primeiro; visual e geral depois do divisor
            content = new EdgePanel(); content.SetBounds(SideW, TitleH, WinW - SideW, WinH - TitleH - FootH); content.BackColor = Theme.Bg; Controls.Add(content);
            content.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            string[] navNames = new string[] { Lang.T("Início"), Lang.T("Aparência"), Lang.T("Exibição"), Lang.T("Jogos"), Lang.T("Desempenho"), Lang.T("Windows"), Lang.T("Rede"), Lang.T("Sensores"), Lang.T("Segunda tela"), Lang.T("Geral") };
            string[] navIcons = new string[] { "home", "sliders", "monitor", "gamepad", "chart", "windows", "wifi", "activity", "phone", "settings" };
            navTitles = navNames;
            for (int i = 0; i < navNames.Length; i++) { nav.Items.Add(navNames[i]); nav.Icons.Add(navIcons[i]); Panel pg = Page(); pages.Add(pg); content.Controls.Add(pg); }
            BuildGeneral(pages[9]);
            BuildPhone(pages[8]);

            BuildVisual(pages[1]);
            BuildBar(pages[2]);
            BuildGame(pages[3]);
            BuildPerf(pages[4]);
            BuildWin(pages[5]);
            BuildNet(pages[6]);
            BuildSensors(pages[7]);
            BuildHome(pages[0]);
            foreach (Panel pg in pages) MakeAccordion(pg);
            nav.SelectedChanged += delegate { ShowPage(nav.Selected); Motion.Cascade(pages[nav.Selected]); if (nav.Selected == 8 && phoneRefresh != null) phoneRefresh(); };
            ShowPage(0);

            Button def = new GamerButton(); def.Text = Lang.T("Restaurar padrão"); def.SetBounds(SideW + 20, WinH - 46, 140, 32); def.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            def.Click += delegate { AppSettings.Defaults(); foreach (Action a in refreshers) a(); hud.ApplySettings(); };
            GamerButton ok = new GamerButton(); ok.Primary = true; ok.Text = Lang.T("Salvar"); ok.SetBounds(WinW - 20 - 84 - 8 - 84, WinH - 46, 84, 32); ok.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            ok.Click += delegate { AppSettings.Save(); saved = true; Close(); };
            Button cancel = new GamerButton(); cancel.Text = Lang.T("Cancelar"); cancel.SetBounds(WinW - 20 - 84, WinH - 46, 84, 32); cancel.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            cancel.Click += delegate { discard = true; Close(); };
            Controls.Add(def); Controls.Add(ok); Controls.Add(cancel);
            Label foot = new Label(); foot.SetBounds(SideW, WinH - FootH, WinW - SideW, 1); foot.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right; foot.BackColor = Theme.Line; Controls.Add(foot);
            Label saveHint = Lbl(this, Lang.T("Cancelar desfaz o que ainda não foi salvo"), SideW + 172, WinH - 46, WinW - SideW - 172 - 210, 32);
            saveHint.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            saveHint.ForeColor = Theme.Dim; saveHint.TextAlign = ContentAlignment.MiddleLeft;
            new ToolTip().SetToolTip(saveHint, Lang.T("Idioma, iniciar com o Windows e os drivers valem na hora."));
            Theme.Apply(this);
            content.BackColor = Theme.Bg; foreach (Panel pg in pages) pg.BackColor = Theme.Bg;   // estilo Cockpit: cartoes sobre o fundo de grafite
            search.BorderStyle = BorderStyle.None; search.BackColor = Theme.Input; search.Font = Fonts.Sans(9.5f);
            ShowPlaceholder();
            foreach (Panel pg in pages) Theme.DarkScroll(pg);

            bool lastGm = GameMode.On;
            System.Windows.Forms.Timer gmTimer = new System.Windows.Forms.Timer(); gmTimer.Interval = 400;
            gmTimer.Tick += delegate { if (GameMode.On != lastGm) { lastGm = GameMode.On; Theme.UpdateBorder(this); Invalidate(true); } };
            gmTimer.Start();
            Disposed += delegate { gmTimer.Stop(); gmTimer.Dispose(); };

            // lembra o tamanho que a pessoa escolheu arrastando as bordas
            try
            {
                string[] sz = Prefs.Get("ajustes.tamanho", "").Split(',');
                int sw, sh; Rectangle wa = Screen.PrimaryScreen.WorkingArea;
                if (sz.Length == 2 && int.TryParse(sz[0], out sw) && int.TryParse(sz[1], out sh))
                    Size = new Size(Math.Max(900, Math.Min(sw, wa.Width)), Math.Max(600, Math.Min(sh, wa.Height)));
            }
            catch { }
            FormClosed += delegate { try { if (WindowState == FormWindowState.Normal) Prefs.Set("ajustes.tamanho", Size.Width + "," + Size.Height); } catch { } };
        }

        // Fechar pelo X com mudancas pendentes: pergunta antes de descartar (antes, a mudanca sumia sem aviso)
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!saved && !discard && e.CloseReason == CloseReason.UserClosing && AppSettings.Serialize() != snapshot)
            {
                DialogResult r = MessageBox.Show(this, Lang.T("Salvar as alterações antes de fechar?"), Lang.T("BMonitor HUD"),
                    MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                if (r == DialogResult.Cancel) { e.Cancel = true; return; }
                if (r == DialogResult.Yes) { AppSettings.Save(); saved = true; }
            }
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (sensorTimer != null) { sensorTimer.Stop(); sensorTimer.Dispose(); }
            if (!saved) { AppSettings.Deserialize(snapshot); hud.ApplySettings(); } // cancelar = desfaz a pr\u00E9-visualiza\u00E7\u00E3o
            base.OnFormClosed(e);
        }

        // Aplica uma mudanca que vale na hora e nao deve ser desfeita por "Cancelar" (ex.: modo anti-cheat, que remove um driver):
        // altera a linha de base (snapshot), grava so ela no arquivo e mantem as pre-visualizacoes pendentes.
        void ApplyBaselineChange(Action change)
        {
            string live = AppSettings.Serialize();
            AppSettings.Deserialize(snapshot);
            change();
            snapshot = AppSettings.Serialize();
            AppSettings.Save();
            AppSettings.Deserialize(live);
            change();
        }

        // Icone "?" com a explicacao longa num balao (deixa a tela limpa)
        ToolTip helpTips;
        static string Wrap(string s, int width)
        {
            System.Text.StringBuilder b = new System.Text.StringBuilder(); int col = 0;
            foreach (string w in s.Split(' '))
            {
                if (col + w.Length > width && col > 0) { b.Append('\n'); col = 0; } else if (col > 0) { b.Append(' '); col++; }
                b.Append(w); col += w.Length;
            }
            return b.ToString();
        }
        void HelpMark(Control p, int x, int y, string tip)
        {
            if (helpTips == null) { helpTips = new ToolTip(); helpTips.AutoPopDelay = 30000; helpTips.InitialDelay = 150; helpTips.ReshowDelay = 100; helpTips.ShowAlways = true; }
            Label q = new Label(); q.Text = "?"; q.SetBounds(x, y, 20, 20); q.TextAlign = ContentAlignment.MiddleCenter;
            q.Font = Fonts.SansSemi(9f); q.ForeColor = Theme.Dim; q.Cursor = Cursors.Help;
            helpTips.SetToolTip(q, Wrap(tip, 70)); p.Controls.Add(q);
        }

        Action phoneRefresh;   // atualiza o QR code do painel no celular (o IP pode mudar com o tempo)

        // ── menu lateral e busca ──
        TextBox search; NavList nav; Panel content; List<Panel> pages = new List<Panel>(); bool searchEmpty;
        Dictionary<Control, Color> hl = new Dictionary<Control, Color>();

        void ShowPlaceholder() { searchEmpty = true; search.Text = Lang.T("Buscar"); search.ForeColor = Theme.Dim; }
        void ShowPage(int i) { for (int k = 0; k < pages.Count; k++) pages[k].Visible = k == i; }

        static string Norm(string s)
        {
            if (s == null) return "";
            System.Text.StringBuilder b = new System.Text.StringBuilder();
            foreach (char c in s.Normalize(System.Text.NormalizationForm.FormD)) if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark) b.Append(c);
            return b.ToString().ToLowerInvariant();
        }

        // controles com texto (rotulos, caixas, botoes) que contem a busca
        void Collect(Control c, string q, List<Control> found)
        {
            foreach (Control k in c.Controls)
            {
                if ((k is Label || k is CheckBox || k is Button) && k.Text.Length > 1 && Norm(k.Text).Contains(q)) found.Add(k);
                if (k.HasChildren) Collect(k, q, found);
            }
        }

        List<Control> hlBox = new List<Control>();
        void ClearHighlights()
        {
            foreach (KeyValuePair<Control, Color> kv in hl) { try { kv.Key.ForeColor = kv.Value; } catch { } } hl.Clear();
            foreach (Control c in hlBox) { GamerCheck gc = c as GamerCheck; if (gc != null) { gc.Highlight = false; gc.Invalidate(); } GamerButton gb = c as GamerButton; if (gb != null) { gb.Highlight = false; gb.Invalidate(); } if (c is ToolItem) { ((ToolItem)c).Highlight = false; c.Invalidate(); } }
            hlBox.Clear();
        }
        void Mark(Control c)
        {
            GamerCheck gc = c as GamerCheck; GamerButton gb = c as GamerButton;
            if (gc != null) { gc.Highlight = true; gc.Invalidate(); hlBox.Add(c); }
            else if (gb != null) { gb.Highlight = true; gb.Invalidate(); hlBox.Add(c); }
            else if (c is ToolItem) { ((ToolItem)c).Highlight = true; c.Invalidate(); hlBox.Add(c); }
            else { hl[c] = c.ForeColor; c.ForeColor = Theme.Accent; }
        }

        void DoSearch()
        {
            ClearHighlights();
            string q = Norm(search.Text.Trim());
            if (q.Length < 2) { nav.Hits = new int[0]; nav.Invalidate(); return; }
            int[] hits = new int[pages.Count]; List<Control>[] found = new List<Control>[pages.Count]; int firstPage = -1;
            for (int i = 0; i < pages.Count; i++)
            {
                found[i] = new List<Control>(); Collect(pages[i], q, found[i]); hits[i] = found[i].Count;
                foreach (Control c in found[i]) Mark(c);
                if (hits[i] > 0 && firstPage < 0) firstPage = i;
            }
            nav.Hits = hits; nav.Invalidate();
            int target = hits[nav.Selected] > 0 ? nav.Selected : firstPage;
            if (target >= 0) { nav.Selected = target; try { RevealSection(pages[target], found[target][0]); } catch { } try { pages[target].ScrollControlIntoView(found[target][0]); } catch { } }
        }

        // ── helpers ──
        static Panel Page() { Panel p = new EdgePanel(); p.Dock = DockStyle.Fill; p.BackColor = Theme.Panel; p.Visible = false; return p; }

        static Label Lbl(Control parent, string text, int x, int y, int w, int h)
        {
            Label l = new Label(); l.Text = text; l.SetBounds(x, y, w, h); parent.Controls.Add(l); return l;
        }

        CheckBox Chk(Control parent, string text, int x, int y, int w, int h, Func<bool> get, Action<bool> set, bool apply)
        {
            CheckBox cb = new GamerCheck();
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

        void Track(Control parent, int y, Func<int> get, Action<int> set) { Track(parent, y, get, set, 20); }
        void Track(Control parent, int y, Func<int> get, Action<int> set, int min)
        {
            TrackBar t = new TrackBar();
            t.Minimum = min; t.Maximum = 100; t.TickFrequency = 10; t.LargeChange = 10;
            t.Value = Math.Max(min, Math.Min(100, get()));
            t.SetBounds(8, y, 320, 40);
            parent.Controls.Add(t);
            Label v = Lbl(parent, t.Value + "%", 340, y + 6, 50, 20);
            t.Scroll += delegate { set(t.Value); v.Text = t.Value + "%"; hud.ApplySettings(); };
            refreshers.Add(delegate { t.Value = Math.Max(min, Math.Min(100, get())); v.Text = t.Value + "%"; });
        }

        // Linha de cor moderna (amostra + nome + HEX); o clique abre o seletor do programa.
        void ColorRowAdd(Control parent, string name, int idx, int x, int y, int w, int h)
        {
            ColorRow row = new ColorRow(name, delegate { return AppSettings.Colors[idx]; }, delegate(Color c) { AppSettings.Colors[idx] = c; });
            row.OnChanged = delegate { hud.ApplySettings(); foreach (Control k in themeCards) k.Invalidate(); };
            row.SetBounds(x, y, w, h);
            refreshers.Add(delegate { row.Invalidate(); });
            parent.Controls.Add(row);
        }

        void ColorRowAdd(Control parent, string name, int idx, int x, int y, int w) { ColorRowAdd(parent, name, idx, x, y, w, 30); }

        void ColorBtn(Control parent, int idx, int x, int y)
        {
            Button b = new Button();
            b.SetBounds(x, y, 100, 24);
            b.Text = Lang.T("Alterar...");
            b.FlatStyle = FlatStyle.Flat;
            Action paint = delegate
            {
                b.BackColor = Color.FromArgb(255, AppSettings.Colors[idx]);
                b.ForeColor = (0.299 * b.BackColor.R + 0.587 * b.BackColor.G + 0.114 * b.BackColor.B > 140) ? Color.Black : Color.White;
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
                        AppSettings.Colors[i] = Color.FromArgb(i == 6 ? 235 : 255, cd.Color);
                        paint();
                        hud.ApplySettings();
                    }
                }
            };
            refreshers.Add(paint);
            parent.Controls.Add(b);
        }

        // ── Aba: Aparência ──
        // ── Aba: Visual (temas, fundo, titulo, tamanho e o que aparece no HUD) ──
        public static readonly string[] PresetNames = new string[] { Lang.T("Neon Verde"), Lang.T("Gelo"), Lang.T("Vermelho Gamer"), Lang.T("Roxo Neon"), Lang.T("Laranja Fogo"), Lang.T("Branco Limpo"), Lang.T("Daltonismo: azul e laranja"), Lang.T("Daltonismo: ciano e rosa"), Lang.T("Alto contraste") };
        // baixo, medio, alto, critico, rotulos, fundo
        public static readonly int[][] PresetRgb = new int[][] {
            new int[] { 140,255,0,    0,230,255,   255,170,0,   255,60,80,   140,155,175,  16,20,28 },
            new int[] { 0,230,255,    120,170,255, 255,200,60,  255,70,90,   150,170,190,  10,18,30 },
            new int[] { 255,70,80,    255,125,60,  255,190,40,  255,235,235, 190,150,150,  24,10,14 },
            new int[] { 190,100,255,  255,90,220,  255,180,60,  255,70,90,   170,150,190,  18,12,30 },
            new int[] { 255,150,30,   255,200,60,  255,90,30,   255,50,60,   190,165,140,  26,16,10 },
            new int[] { 235,235,235,  200,210,220, 255,200,80,  255,80,90,   150,160,170,  14,16,20 },
            // acessibilidade: nunca dependem de verde x vermelho (paleta Okabe-Ito e variantes)
            new int[] { 86,180,233,   240,228,66,  230,159,0,   204,121,167, 170,170,180,  16,16,22 },
            new int[] { 0,210,200,    235,235,245, 255,130,170, 255,255,255, 170,175,185,  14,16,24 },
            new int[] { 255,255,255,  255,255,0,   255,140,0,   255,0,255,   220,220,220,  0,0,0 } };

        // o tema esta em uso se as quatro cores de uso e o fundo batem com as do HUD agora
        List<Control> themeCards = new List<Control>();
        static bool IsPreset(int i)
        {
            int[] c = PresetRgb[i];
            if (AppSettings.SingleColor) return false;
            for (int k = 0; k < 4; k++) { Color a = AppSettings.Colors[k]; if (a.R != c[k * 3] || a.G != c[k * 3 + 1] || a.B != c[k * 3 + 2]) return false; }
            Color bg = AppSettings.Colors[6];
            return bg.R == c[15] && bg.G == c[16] && bg.B == c[17];
        }

        void ApplyPreset(int i)
        {
            int[] c = PresetRgb[i];
            for (int k = 0; k < 5; k++) AppSettings.Colors[k] = Color.FromArgb(k == 4 ? 180 : 255, c[k * 3], c[k * 3 + 1], c[k * 3 + 2]);
            AppSettings.Colors[6] = Color.FromArgb(235, c[15], c[16], c[17]);
            AppSettings.SingleColor = false;
            foreach (Action a in refreshers) a();
            hud.ApplySettings();
        }

        // Titulo de secao: texto normal um pouco maior, sobre uma linha fina
        void Section(Control p, string text, ref int y)
        {
            Label l = Lbl(p, text, 8, y, 500, 20);
            l.Font = Fonts.SansSemi(10f); l.ForeColor = Theme.Text;
            Label line = new Label(); line.SetBounds(8, y + 24, 520, 1); line.BackColor = Theme.Line; p.Controls.Add(line);
            y += 32;
            List<SecGroup> gl; if (!secsByPanel.TryGetValue(p, out gl)) { gl = new List<SecGroup>(); secsByPanel[p] = gl; }
            SecGroup sg = new SecGroup(); sg.Head = l; sg.Line = line; sg.Text = text; gl.Add(sg);
        }

        // ── Secoes recolhiveis: o titulo vira um menu e so uma secao fica aberta por vez ──
        class SecGroup { public Label Head, Line; public string Text; public int Top, Height; public bool Open; public CockpitCard Card; public List<Control> Body = new List<Control>(); public List<int> Tops = new List<int>(); }
        Dictionary<Control, List<SecGroup>> secsByPanel = new Dictionary<Control, List<SecGroup>>();

        // Estilo Cockpit: cada secao vira um cartao com borda fina; com 2 ou mais, so uma fica aberta por vez
        const int CardX = 20, CardHead = 44, CardGap = 12;
        static int CardWidth(Control p) { return Math.Max(420, p.Width - 2 * CardX - SystemInformation.VerticalScrollBarWidth); }
        void MakeAccordion(Panel p)
        {
            List<SecGroup> gs; if (!secsByPanel.TryGetValue(p, out gs) || gs.Count < 1) return;
            foreach (SecGroup g in gs) g.Top = g.Head.Top;
            gs.Sort(delegate(SecGroup a, SecGroup b) { return a.Top.CompareTo(b.Top); });
            List<Control> all = new List<Control>(); foreach (Control c in p.Controls) all.Add(c);
            foreach (Control c in all)
            {
                bool isHead = false; foreach (SecGroup g in gs) if (g.Head == c || g.Line == c) isHead = true;
                if (isHead) continue;
                SecGroup owner = null; foreach (SecGroup g in gs) if (g.Top <= c.Top) owner = g;
                if (owner == null) continue;   // acima da primeira secao: fica fixo
                owner.Body.Add(c); owner.Tops.Add(c.Top);
            }
            bool acc = gs.Count >= 2;
            for (int i = 0; i < gs.Count; i++)
            {
                SecGroup g = gs[i]; g.Open = i == 0 || !acc;
                int ext = 0;
                for (int k = 0; k < g.Body.Count; k++) ext = Math.Max(ext, g.Tops[k] + g.Body[k].Height - (g.Top + 32));
                g.Height = Math.Max(0, ext);
                CockpitCard card = new CockpitCard(); g.Card = card;
                int cw = CardWidth(p);
                card.SetBounds(CardX, g.Top, cw, CardHead + g.Height + 16);
                p.Controls.Remove(g.Head); p.Controls.Remove(g.Line);
                g.Head.SetBounds(16, 13, cw - 32, 22); card.Controls.Add(g.Head);
                for (int k = 0; k < g.Body.Count; k++)
                {
                    Control c = g.Body[k]; p.Controls.Remove(c);
                    c.Left += 8; c.Top = CardHead + (g.Tops[k] - (g.Top + 32));
                    card.Controls.Add(c);
                }
                p.Controls.Add(card);
                if (acc)
                {
                    SecGroup me = g;
                    Action<SecGroup> toggle = delegate(SecGroup s) { bool was = s.Open; foreach (SecGroup o in gs) o.Open = false; s.Open = !was; LayoutAcc(p, gs); Motion.Cascade(p); };
                    g.Head.Cursor = Cursors.Hand; g.Head.Click += delegate { toggle(me); };
                    card.Cursor = Cursors.Hand; card.MouseClick += delegate(object o, MouseEventArgs e) { if (e.Y < CardHead) toggle(me); };
                }
            }
            LayoutAcc(p, gs);
            p.Resize += delegate { int w = CardWidth(p); foreach (SecGroup g in gs) { g.Card.Width = w; g.Head.Width = w - 32; } };
        }

        void LayoutAcc(Panel p, List<SecGroup> gs)
        {
            p.AutoScrollPosition = new Point(0, 0);
            bool acc = gs.Count >= 2;
            int cur = Math.Max(gs[0].Top, 20);
            foreach (SecGroup g in gs)
            {
                g.Head.Text = (acc ? (g.Open ? "▾  " : "▸  ") : "") + g.Text;
                foreach (Control c in g.Body) c.Visible = g.Open;
                g.Card.SetBounds(CardX, cur, CardWidth(p), g.Open ? CardHead + g.Height + 16 : CardHead + 2);
                g.Card.Invalidate();
                cur += g.Card.Height + CardGap;
            }
            p.AutoScrollMinSize = new Size(0, cur + 6);
        }

        // abre a secao que contem o controle (usado pela busca)
        void RevealSection(Panel p, Control c)
        {
            List<SecGroup> gs; if (!secsByPanel.TryGetValue(p, out gs)) return;
            foreach (SecGroup g in gs)
                if (g.Body.Contains(c) && !g.Open) { foreach (SecGroup o in gs) o.Open = false; g.Open = true; LayoutAcc(p, gs); return; }
        }

        void BuildVisual(Panel p)
        {
            p.AutoScroll = true;
            p.MouseEnter += delegate { p.Focus(); };   // a rodinha do mouse rola a aba
            int y = 6;

            Section(p, Lang.T("Temas prontos"), ref y);
            for (int i = 0; i < PresetNames.Length; i++)
            {
                int idx = i;
                ThemeCard b = new ThemeCard(); b.Text = PresetNames[i]; b.Rgb = PresetRgb[i];
                b.IsCurrent = delegate { return IsPreset(idx); };
                b.SetBounds(8 + (i % 3) * 168, y + (i / 3) * 76, 160, 68);
                b.Click += delegate { ApplyPreset(idx); };
                themeCards.Add(b); refreshers.Add(delegate { b.Invalidate(); });
                p.Controls.Add(b);
            }
            y += 76 * ((PresetNames.Length + 2) / 3) + 4;
            Lbl(p, Lang.T("Os três últimos temas funcionam sem depender de verde e vermelho (daltonismo) ou com cores bem fortes (alto contraste)."), 8, y - 4, 500, 34).ForeColor = Theme.Dim;
            y += 38;

            Section(p, Lang.T("Cores"), ref y);
            string[] names = new string[] { Lang.T("Uso baixo"), Lang.T("Uso m\u00E9dio"), Lang.T("Uso alto (alerta)"), Lang.T("Uso cr\u00EDtico"), Lang.T("R\u00F3tulos (CPU, GPU, RAM...)") };
            for (int i = 0; i < 5; i++) { ColorRowAdd(p, names[i], i, 8, y, 500, 30); y += 34; }
            y += 4;
            CheckBox one = Chk(p, Lang.T("Usar uma \u00FAnica cor nos n\u00FAmeros"), 8, y, 420, 24,
                delegate { return AppSettings.SingleColor; }, delegate(bool v) { AppSettings.SingleColor = v; }, true);
            one.CheckedChanged += delegate { foreach (Control k in themeCards) k.Invalidate(); };
            y += 30;
            ColorRowAdd(p, Lang.T("Cor \u00FAnica (todos os n\u00FAmeros)"), 5, 8, y, 500, 30); y += 38;
            ColorRowAdd(p, Lang.T("Cor do fundo do HUD"), 6, 8, y, 500, 30); y += 44;

            Section(p, "HUD", ref y);
            Lbl(p, Lang.T("Nome no topo do HUD"), 8, y + 3, 250, 20);
            TextBox title = new TextBox(); title.SetBounds(290, y, 218, 24); title.MaxLength = 18; title.Text = AppSettings.HudTitle;
            title.TextChanged += delegate { AppSettings.HudTitle = title.Text.Trim().Length == 0 ? "BMONITOR" : title.Text.Trim(); hud.ApplySettings(); };
            refreshers.Add(delegate { title.Text = AppSettings.HudTitle; });
            p.Controls.Add(title); y += 38;

            Lbl(p, Lang.T("Transpar\u00EAncia da janela completa"), 8, y, 400, 20); y += 20;
            Track(p, y, delegate { return AppSettings.OpacityFull; }, delegate(int v) { AppSettings.OpacityFull = v; }); y += 44;
            Lbl(p, Lang.T("Transpar\u00EAncia da barra compacta (fundo)"), 8, y, 400, 20); y += 20;
            Track(p, y, delegate { return AppSettings.OpacityBar; }, delegate(int v) { AppSettings.OpacityBar = v; }, 0); y += 44;
            Lbl(p, Lang.T("Transpar\u00EAncia dos n\u00FAmeros da barra compacta"), 8, y, 400, 20); y += 20;
            Track(p, y, delegate { return AppSettings.OpacityBarText; }, delegate(int v) { AppSettings.OpacityBarText = v; }); y += 44;

            Lbl(p, Lang.T("Tamanho do HUD completo"), 8, y, 300, 20); y += 20;
            TrackBar zt = new TrackBar(); zt.Minimum = 80; zt.Maximum = 150; zt.TickFrequency = 10; zt.LargeChange = 10;
            zt.Value = Math.Max(80, Math.Min(150, AppSettings.Zoom)); zt.SetBounds(8, y, 320, 40); p.Controls.Add(zt);
            Label zl = Lbl(p, zt.Value + "%", 340, y + 6, 60, 20);
            zt.Scroll += delegate { AppSettings.Zoom = zt.Value; zl.Text = zt.Value + "%"; hud.ApplySettings(); };
            refreshers.Add(delegate { zt.Value = Math.Max(80, Math.Min(150, AppSettings.Zoom)); zl.Text = zt.Value + "%"; });
            y += 50;

            Lbl(p, Lang.T("Tamanho da barra compacta"), 8, y, 300, 20); y += 20;
            TrackBar bzt = new TrackBar(); bzt.Minimum = 80; bzt.Maximum = 180; bzt.TickFrequency = 10; bzt.LargeChange = 10;
            bzt.Value = Math.Max(80, Math.Min(180, AppSettings.BarZoom)); bzt.SetBounds(8, y, 320, 40); p.Controls.Add(bzt);
            Label bzl = Lbl(p, bzt.Value + "%", 340, y + 6, 60, 20);
            bzt.Scroll += delegate { AppSettings.BarZoom = bzt.Value; bzl.Text = bzt.Value + "%"; hud.ApplySettings(); };
            refreshers.Add(delegate { bzt.Value = Math.Max(80, Math.Min(180, AppSettings.BarZoom)); bzl.Text = bzt.Value + "%"; });
            y += 50;

            Section(p, Lang.T("Posi\u00E7\u00E3o e comportamento"), ref y);
            Chk(p, Lang.T("Travar a posi\u00E7\u00E3o do HUD (n\u00E3o pode ser arrastado nem redimensionado). A barra compacta tamb\u00E9m deixa de receber cliques; para destravar use o \u00EDcone da bandeja."), 8, y, 500, 54,
                delegate { return AppSettings.LockPos; }, delegate(bool v) { AppSettings.LockPos = v; hud.OnLockChanged(); }, false);
            y += 60;
            Chk(p, Lang.T("Mostrar a temperatura da placa de vídeo no ícone da bandeja"), 8, y, 500, 24,
                delegate { return Prefs.On("tray_num"); }, delegate(bool v) { Prefs.Set("tray_num", v); }, false);
            y += 36;

            p.AutoScrollMinSize = new Size(0, y);
        }
        // Linha para escolher a ordem dos 3 itens de um grupo da barra (U uso, T temperatura, W consumo)
        void OrderRow(Panel p, string title, ref int y, Func<string> get, Action<string> set)
        {
            Label l = Lbl(p, title, 20, y + 6, 46, 20);
            l.Font = Fonts.SansSemi(9f); l.ForeColor = Theme.Dim;
            Panel box = new Panel(); box.SetBounds(70, y, 430, 32); box.BackColor = Theme.Panel; p.Controls.Add(box);
            Action fill = null;
            fill = delegate
            {
                box.Controls.Clear();
                string o = get();
                for (int i = 0; i < 3; i++)
                {
                    int idx = i, x = i * 140;
                    string name = o[i] == 'U' ? "Uso" : (o[i] == 'T' ? "Temp." : "Watts");
                    Button lb = new GamerButton(); lb.Text = "◀"; lb.SetBounds(x, 1, 26, 28); lb.Enabled = i > 0;
                    lb.Click += delegate { char[] c = get().ToCharArray(); char tmp = c[idx - 1]; c[idx - 1] = c[idx]; c[idx] = tmp; set(new string(c)); BeginInvoke(fill); };
                    Label n = new Label(); n.Text = (i + 1) + ". " + name; n.SetBounds(x + 30, 6, 82, 20); n.ForeColor = Theme.Text; n.AutoSize = false;
                    Button rb = new GamerButton(); rb.Text = "▶"; rb.SetBounds(x + 110, 1, 26, 28); rb.Enabled = i < 2;
                    rb.Click += delegate { char[] c = get().ToCharArray(); char tmp = c[idx + 1]; c[idx + 1] = c[idx]; c[idx] = tmp; set(new string(c)); BeginInvoke(fill); };
                    box.Controls.Add(lb); box.Controls.Add(n); box.Controls.Add(rb);
                }
            };
            fill();
            refreshers.Add(fill);
            y += 38;
        }

        // ── Aba: Exibição (o que aparece, e onde) ──
        // Cada item aparece UMA vez, com duas colunas: na barra compacta (faixa fina usada no jogo) e no HUD completo (janela com os detalhes).
        void BuildBar(Panel p)
        {
            p.AutoScroll = true;
            p.MouseEnter += delegate { p.Focus(); };   // a rodinha do mouse rola a aba
            int y = 6;
            const int xItem = 20, xBar = 150, xHud = 420;

            Section(p, Lang.T("O que mostrar"), ref y);
            string[] pn = { Lang.T("Só FPS"), Lang.T("Completo"), Lang.T("Para live") };
            int[] pbar = { 1, 2047, 1 | 2 | 16 }, phide = { 127, 0, 122 };
            for (int i = 0; i < 3; i++)
            {
                int k = i; Button pb = new GamerButton(); pb.Text = pn[i]; pb.SetBounds(20 + i * 150, y, 140, 28);
                pb.Click += delegate { AppSettings.BarMask = pbar[k]; AppSettings.HideMask = phide[k]; foreach (Action a in refreshers) a(); hud.ApplySettings(); };
                p.Controls.Add(pb);
            }
            y += 38;
            Lbl(p, Lang.T("Marque onde cada item aparece: na barra compacta (a faixa fina do topo, boa para jogar) e/ou no HUD completo (a janela com todos os detalhes)."), 8, y, 500, 36); y += 42;
            Label h1 = Lbl(p, Lang.T("Item"), xItem, y, xBar - xItem - 4, 20); Label h2 = Lbl(p, Lang.T("Barra compacta"), xBar, y, 220, 20); Label h3 = Lbl(p, Lang.T("HUD completo"), xHud, y, 110, 20);
            foreach (Label h in new Label[] { h1, h2, h3 }) h.ForeColor = Theme.Dim;
            y += 26;

            // uma linha: nome do item, caixas da barra (bit, texto, largura) e a caixa do HUD completo (bit da secao; 0 = so na barra)
            Action<string, int[], string[], int[], int> row = delegate(string name, int[] barBits, string[] barTexts, int[] barW, int hudBit)
            {
                Label nl = Lbl(p, name, xItem, y + 3, xBar - xItem - 4, 20);
                if (TextRenderer.MeasureText(name, nl.Font).Width > xBar - xItem - 4) nl.SetBounds(xItem, y - 4, xBar - xItem - 4, 34);   // nome longo (traducoes): duas linhas
                int x = xBar;
                for (int i = 0; i < barBits.Length; i++)
                {
                    int bit = barBits[i];
                    Chk(p, barTexts[i], x, y, barW[i], 24,
                        delegate { return (AppSettings.BarMask & bit) != 0; },
                        delegate(bool v) { if (v) AppSettings.BarMask |= bit; else AppSettings.BarMask &= ~bit; }, true);
                    x += barW[i];
                }
                if (hudBit > 0)
                    Chk(p, Lang.T("mostrar"), xHud, y, 100, 24,
                        delegate { return (AppSettings.HideMask & hudBit) == 0; },
                        delegate(bool v) { if (v) AppSettings.HideMask &= ~hudBit; else AppSettings.HideMask |= hudBit; }, true);
                y += 30;
            };
            string use = Lang.T("uso"), temp = Lang.T("temp."), watts = Lang.T("watts");
            row("FPS", new int[] { 1 }, new string[] { "FPS" }, new int[] { 80 }, 128);
            row("CPU", new int[] { 16, 32, 256 }, new string[] { use, temp, watts }, new int[] { 66, 80, 84 }, 1);
            row("GPU", new int[] { 2, 4, 8 }, new string[] { use, temp, watts }, new int[] { 66, 80, 84 }, 4);
            row(Lang.T("Memória RAM"), new int[] { 64 }, new string[] { Lang.T("uso") }, new int[] { 80 }, 2);
            row(Lang.T("Rede"), new int[] { 128, 512 }, new string[] { Lang.T("download/upload"), "ping" }, new int[] { 156, 74 }, 16);
            row(Lang.T("Gargalo (o que limita)"), new int[] { 1024 }, new string[] { Lang.T("mostrar") }, new int[] { 90 }, 0);
            Lbl(p, Lang.T("sempre"), xHud + 2, y - 27, 90, 20).ForeColor = Theme.Dim;   // no HUD completo o diagnostico aparece sempre
            row(Lang.T("Temperaturas"), new int[0], new string[0], new int[0], 32);
            row(Lang.T("Armazenamento"), new int[0], new string[0], new int[0], 8);
            row(Lang.T("Maiores processos"), new int[0], new string[0], new int[0], 64);
            Lbl(p, Lang.T("A barra compacta ajusta a largura sozinha. O consumo da CPU (watts) precisa do driver de sensores (aba Sensores)."), 8, y, 500, 36); y += 44;

            Section(p, Lang.T("Ordem dentro de cada grupo"), ref y);
            OrderRow(p, "GPU", ref y, delegate { return AppSettings.GpuOrder; }, delegate(string v) { AppSettings.GpuOrder = v; });
            OrderRow(p, "CPU", ref y, delegate { return AppSettings.CpuOrder; }, delegate(string v) { AppSettings.CpuOrder = v; });
            Lbl(p, Lang.T("Use as setas para trocar a posição. Cada item continua no seu grupo (GPU ou CPU)."), 8, y, 480, 20); y += 34;

            Section(p, Lang.T("Modo streamer"), ref y);
            Chk(p, Lang.T("Esconder o endereço do servidor do jogo e o QR code do celular"), 20, y, 450, 24, delegate { return AppSettings.Streamer; }, delegate(bool v) { AppSettings.Streamer = v; if (phoneRefresh != null) phoneRefresh(); }, true);
            HelpMark(p, 478, y + 2, Lang.T("Para transmitir ou gravar sem mostrar endereços de rede: o IP do servidor do jogo aparece como pontinhos no HUD e nos relatórios, e o QR code e o endereço do painel no celular ficam escondidos."));
            y += 38;

            Section(p, Lang.T("Formato"), ref y);
            Chk(p, Lang.T("Temperaturas em °F"), 20, y, 230, 24, delegate { return AppSettings.Fahrenheit; }, delegate(bool v) { AppSettings.Fahrenheit = v; }, true);
            Chk(p, Lang.T("Mostrar o relógio"), 260, y, 230, 24, delegate { return AppSettings.ShowClock; }, delegate(bool v) { AppSettings.ShowClock = v; }, true);
            y += 32;
            p.AutoScrollMinSize = new Size(0, y);
        }

        // ── Aba: Modo Gamer ──
        void BuildGame(Panel p)
        {
            p.AutoScroll = true;
            p.MouseEnter += delegate { p.Focus(); };   // a rodinha do mouse rola a aba
            int y = 6;
            Section(p, Lang.T("O que o Modo Gamer faz"), ref y);
            Lbl(p, Lang.T("Ao ligar o Modo Gamer (bot\u00E3o no HUD, bandeja ou atalho), o app faz:"), 8, y, 500, 20); y += 28;
            Chk(p, Lang.T("Plano Alto Desempenho tempor\u00E1rio (CPU 100%, tela/PC n\u00E3o desligam)"), 20, y, 430, 24,
                delegate { return AppSettings.GmPowerPlan; }, delegate(bool v) { AppSettings.GmPowerPlan = v; }, false); y += 30;
            Chk(p, Lang.T("Ventoinhas da GPU em 100% (se o driver permitir)"), 20, y, 430, 24,
                delegate { return AppSettings.GmGpuFans; }, delegate(bool v) { AppSettings.GmGpuFans = v; }, false); y += 30;
            Chk(p, Lang.T("Ventoinhas da placa-m\u00E3e/CPU em 100% (precisa do driver de sensores)"), 20, y, 440, 24,
                delegate { return AppSettings.GmBoardFans; }, delegate(bool v) { AppSettings.GmBoardFans = v; }, false); y += 30;
            Chk(p, Lang.T("Limpar a mem\u00F3ria RAM"), 20, y, 430, 24,
                delegate { return AppSettings.GmCleanRam; }, delegate(bool v) { AppSettings.GmCleanRam = v; }, false); y += 30;
            Chk(p, Lang.T("Fechar os programas escolhidos (veja Programas e servi\u00E7os, abaixo)"), 20, y, 480, 24,
                delegate { return AppSettings.GmClosePrograms; }, delegate(bool v) { AppSettings.GmClosePrograms = v; }, false); y += 30;
            Chk(p, Lang.T("Parar os servi\u00E7os escolhidos (veja Programas e servi\u00E7os, abaixo)"), 20, y, 480, 24,
                delegate { return AppSettings.GmServices; }, delegate(bool v) { AppSettings.GmServices = v; }, false); y += 30;
            Chk(p, Lang.T("Baixar a prioridade dos programas pesados em segundo plano (volta ao normal ao desligar)"), 20, y, 460, 24,
                delegate { return AppSettings.GmBackground; }, delegate(bool v) { AppSettings.GmBackground = v; }, false); y += 40;

            Label note = Lbl(p, Lang.T("As ventoinhas da placa-m\u00E3e s\u00F3 respondem se o driver de sensores estiver instalado (aba Sensores) e se a sua placa for compat\u00EDvel. ") +
                Lang.T("Caso contr\u00E1rio, elas seguem a curva da BIOS. Ao desligar o Modo Gamer (ou fechar o app), tudo volta ao normal: plano de energia, ventoinhas e servi\u00E7os."), 8, y, 450, 72);
            note.ForeColor = Theme.Dim;
            y += 80;

            Button tg = new GamerButton(); tg.Text = Lang.T("Ligar / desligar o Modo Gamer agora"); tg.SetBounds(8, y, 250, 30);
            tg.Click += delegate { hud.ToggleGame(); };
            p.Controls.Add(tg);
            y += 42;

            Section(p, Lang.T("Piloto automático de FPS"), ref y);
            Chk(p, Lang.T("Testar sozinho o que melhora o FPS em cada jogo"), 20, y, 450, 24,
                delegate { return AutoPilot.Enabled; }, delegate(bool v) { Prefs.Set("piloto", v); }, false);
            HelpMark(p, 478, y + 2, Lang.T("Durante a partida, liga e desliga um ajuste a cada 90 segundos (prioridade do jogo, núcleos da CPU, plano de energia) e compara o FPS médio e o 1% low dos trechos. Só fica o que melhora de verdade. Jogos com anti-cheat rígido podem não deixar mudar a prioridade: nesses, o piloto pula o ajuste."));
            y += 28;
            Label pilotNote = Lbl(p, Lang.T("Cada ajuste leva uns 20 a 30 minutos de jogo, somando as partidas. A troca é instantânea e quase sempre imperceptível. O que funcionar passa a valer sozinho sempre que o jogo abrir."), 20, y, 450, 36); pilotNote.ForeColor = Theme.Dim; y += 40;
            Button pilotSee = new GamerButton(); pilotSee.Text = Lang.T("Ver o que o piloto descobriu..."); pilotSee.SetBounds(20, y, 250, 28);
            pilotSee.Click += delegate { AutoPilot.Open(this); };
            p.Controls.Add(pilotSee); y += 42;

            Section(p, Lang.T("Gráficos automáticos"), ref y);
            Label gfxNote = Lbl(p, Lang.T("Escolha uma meta de FPS por jogo e o programa ajusta as configurações gráficas sozinho, uma por partida, com o jogo fechado. Funciona com GTA V e jogos feitos na Unreal Engine (Palworld e outros)."), 20, y, 450, 36); gfxNote.ForeColor = Theme.Dim; y += 40;
            Button gfxSee = new GamerButton(); gfxSee.Text = Lang.T("Escolher jogos e metas..."); gfxSee.SetBounds(20, y, 250, 28);
            gfxSee.Click += delegate { new GfxForm().Show(this); };
            p.Controls.Add(gfxSee); y += 42;

            Section(p, Lang.T("Escudo pré-partida"), ref y);
            Chk(p, Lang.T("Preparar o PC sozinho quando um jogo abrir"), 20, y, 450, 24,
                delegate { return Shield.Enabled; }, delegate(bool v) { Prefs.Set("escudo", v); }, false);
            HelpMark(p, 478, y + 2, Lang.T("Quando o jogo abre, o escudo confere em poucos segundos o que costuma causar engasgos e já resolve. No fim da partida, tudo o que foi pausado volta a funcionar sozinho, até se o programa fechar de repente."));
            y += 30;
            Chk(p, Lang.T("Pausar o Windows Update durante a partida"), 40, y, 430, 24,
                delegate { return Shield.Item("escudo_wu"); }, delegate(bool v) { Prefs.Set("escudo_wu", v); }, false); y += 28;
            Chk(p, Lang.T("Pausar o OneDrive durante a partida"), 40, y, 430, 24,
                delegate { return Shield.Item("escudo_od"); }, delegate(bool v) { Prefs.Set("escudo_od", v); }, false); y += 28;
            Chk(p, Lang.T("Limpar a memória RAM se estiver acima de 80%"), 40, y, 430, 24,
                delegate { return Shield.Item("escudo_ram"); }, delegate(bool v) { Prefs.Set("escudo_ram", v); }, false); y += 28;
            Chk(p, Lang.T("Avisar o que não dá para resolver sozinho (disco cheio, calor, Wi-Fi fraco, antivírus, programas pesados)"), 40, y, 430, 40,
                delegate { return Shield.Item("escudo_avisos"); }, delegate(bool v) { Prefs.Set("escudo_avisos", v); }, false); y += 46;
            Label shieldNote = Lbl(p, Lang.T("Os avisos também apontam o programa que mais causou engasgos nas suas últimas partidas daquele jogo, segundo o Detetive de engasgos."), 20, y, 450, 36); shieldNote.ForeColor = Theme.Dim; y += 44;

            // Liga sozinho quando um jogo da lista abre
            Section(p, Lang.T("Jogos"), ref y);
            Chk(p, Lang.T("Ligar sozinho quando um destes jogos abrir (desliga ao fechar)"), 20, y, 480, 24,
                delegate { return AppSettings.GmAuto; }, delegate(bool v) { AppSettings.GmAuto = v; }, false); y += 28;
            TextBox games = new TextBox(); games.SetBounds(20, y, 420, 44);
            games.Multiline = true; games.ReadOnly = true; games.ScrollBars = ScrollBars.Vertical;
            Action showGames = delegate { games.Text = AppSettings.GameList.Count == 0 ? Lang.T("(nenhum jogo escolhido)") : string.Join(", ", AppSettings.GameList.ToArray()); };
            showGames();
            refreshers.Add(showGames);
            p.Controls.Add(games); y += 50;
            Button pickGames = new GamerButton(); pickGames.Text = Lang.T("Escolher jogos instalados..."); pickGames.SetBounds(20, y, 250, 28);
            pickGames.Click += delegate
            {
                using (GamePickerForm gp = new GamePickerForm()) { if (gp.ShowDialog(this) == DialogResult.OK) { showGames(); AppSettings.Save(); } }
            };
            p.Controls.Add(pickGames); y += 34;
            Chk(p, Lang.T("Procurar jogos novos sozinho e adicionar à lista"), 20, y, 480, 24,
                delegate { return Prefs.On("auto_jogos"); }, delegate(bool v) { Prefs.Set("auto_jogos", v); }, false); y += 28;
            Lbl(p, Lang.T("O programa procura os jogos nas suas lojas (Steam, Epic, GOG, Riot, Rockstar, Xbox) e nos programas abertos. Basta marcar quais ligam o Modo Gamer."), 20, y, 430, 32); y += 38;
            Button addFg = new GamerButton(); addFg.Text = Lang.T("Adicionar o jogo em foco (em 5 s)"); addFg.SetBounds(20, y, 250, 28);
            addFg.Click += delegate
            {
                addFg.Enabled = false;
                int left = 5;
                System.Windows.Forms.Timer t = new System.Windows.Forms.Timer(); t.Interval = 1000;
                t.Tick += delegate
                {
                    left--;
                    if (left > 0) { addFg.Text = Lang.T("Abra o jogo agora... ") + left; return; }
                    t.Stop(); t.Dispose();
                    addFg.Enabled = true; addFg.Text = Lang.T("Adicionar o jogo em foco (em 5 s)");
                    try
                    {
                        Process fg = Process.GetProcessById(ProgramTools.ForegroundPid());
                        string name = fg.ProcessName.ToLowerInvariant();
                        if (fg.Id == Process.GetCurrentProcess().Id || ProgramTools.IsProtected(name))
                        { MessageBox.Show(this, Lang.T("Esse programa não pode ser adicionado (é o próprio HUD ou do sistema). Deixe o jogo em primeiro plano."), Lang.T("Jogos"), MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
                        List<string> l = new List<string>(AppSettings.GameList); if (!l.Contains(name)) l.Add(name);
                        AppSettings.GameList = l; showGames();
                        MessageBox.Show(this, Lang.T("Adicionado: ") + name, Lang.T("Jogos"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    catch { }
                };
                t.Start();
            };
            p.Controls.Add(addFg); y += 38;
            HelpMark(p, 478, y + 2, Lang.T("Sobe a prioridade do jogo no Windows. Pode ajudar o FPS, mas jogos com anti-cheat rígido podem reclamar: nesses, deixe desligado."));
            Chk(p, Lang.T("Prioridade alta para o jogo da lista (evite em jogos com anti-cheat)"), 20, y, 450, 24,
                delegate { return AppSettings.GmPriority; }, delegate(bool v) { AppSettings.GmPriority = v; }, false);
            y += 40;
            Section(p, Lang.T("Memória RAM"), ref y);
            Chk(p, Lang.T("Limpar automaticamente quando a RAM passar de"), 20, y, 300, 24,
                delegate { return AppSettings.AutoRam; }, delegate(bool v) { AppSettings.AutoRam = v; }, false);
            Num(p, 326, y, 56, 50, 95, delegate { return AppSettings.AutoRamLimit; }, delegate(int v) { AppSettings.AutoRamLimit = v; });
            Lbl(p, "%", 386, y + 4, 20, 20); y += 32;
            Lbl(p, Lang.T("Esperar no mínimo"), 20, y + 3, 140, 20);
            Num(p, 162, y, 56, 1, 60, delegate { return AppSettings.AutoRamCooldown; }, delegate(int v) { AppSettings.AutoRamCooldown = v; });
            Lbl(p, Lang.T("minuto(s) entre limpezas"), 224, y + 3, 200, 20); y += 32;
            Label ramNote = Lbl(p, Lang.T("A limpeza nunca mexe no programa em primeiro plano (o jogo). Liberar RAM é temporário: o Windows recarrega o que precisar."), 8, y, 500, 36); ramNote.ForeColor = Theme.Dim; y += 42;
            Button now = new GamerButton(); now.Text = Lang.T("Limpar RAM agora"); now.SetBounds(20, y, 200, 30);
            now.Click += delegate { hud.Mon.CleanRamAsync(); };
            p.Controls.Add(now); y += 44;

            Section(p, Lang.T("Programas e serviços"), ref y);
            Button prog = new GamerButton(); prog.Text = Lang.T("Escolher programas a fechar..."); prog.SetBounds(20, y, 230, 30);
            prog.Click += delegate { using (ProgramsForm f = new ProgramsForm()) f.ShowDialog(this); };
            p.Controls.Add(prog);
            Label progNote = Lbl(p, Lang.T("Navegador, chat, launchers... Programas do Windows, antivírus e anti-cheat ficam protegidos."), 262, y, 266, 50); progNote.ForeColor = Theme.Dim; y += 54;
            Button svc = new GamerButton(); svc.Text = Lang.T("Escolher serviços a parar..."); svc.SetBounds(20, y, 230, 30);
            svc.Click += delegate { using (ServicesForm f = new ServicesForm()) f.ShowDialog(this); };
            p.Controls.Add(svc);
            Label svcNote = Lbl(p, Lang.T("Serviços que não são do Windows (como no MSCONFIG): são parados no Modo Gamer e voltam ao desligar."), 262, y, 250, 40); svcNote.ForeColor = Theme.Dim; y += 50;

            Section(p, Lang.T("Avisos"), ref y);
            Chk(p, Lang.T("Mostrar aviso na tela ao ligar/desligar o Modo Gamer"), 20, y, 480, 24,
                delegate { return AppSettings.GmOsd; }, delegate(bool v) { AppSettings.GmOsd = v; }, false); y += 36;

            Section(p, Lang.T("Ajustes por jogo"), ref y);
            ToolRow(p, ref y, Lang.T("Perfis por jogo..."), Lang.T("Barra compacta, Modo Gamer e alertas diferentes para cada jogo."), delegate { new ProfilesForm().Show(); });
            ToolRow(p, ref y, Lang.T("Prioridade por jogo..."), Lang.T("Define prioridade do processo e núcleos da CPU para cada jogo, aplicada ao abrir."), delegate { new GamePrioForm().Show(); });
            ToolRow(p, ref y, Lang.T("Modo Foco e perfis..."), Lang.T("Fecha apps pesados, liga o plano de alta performance e muda tudo de uma vez: Economia, Equilibrado ou Máximo."), delegate { new FocusForm(hud.Mon).Show(); });
            y += 6;
            Section(p, Lang.T("Alertas durante o jogo"), ref y);
            Chk(p, Lang.T("Mostrar um aviso discreto na tela quando algo der problema"), 20, y, 480, 24,
                delegate { return AppSettings.AlertsOn; }, delegate(bool v) { AppSettings.AlertsOn = v; }, false); y += 28;
            string[] alN = { Lang.T("Temperatura alta"), Lang.T("Memória cheia (RAM ou vídeo)"), Lang.T("Ping alto"), Lang.T("Queda forte de FPS"), Lang.T("Travadas frequentes") };
            for (int ai = 0; ai < 5; ai++)
            {
                int bit = 1 << ai;
                Chk(p, alN[ai], 44, y, 400, 24,
                    delegate { return (AppSettings.AlertMask & bit) != 0; },
                    delegate(bool v) { if (v) AppSettings.AlertMask |= bit; else AppSettings.AlertMask &= ~bit; }, false);
                y += 26;
            }
            Chk(p, Lang.T("Notebook na bateria"), 44, y, 400, 24, delegate { return AppSettings.BatteryAlert; }, delegate(bool v) { AppSettings.BatteryAlert = v; }, false); y += 26;
            y += 10;
            p.AutoScrollMinSize = new Size(0, y);
        }

        // ── Inicio: o PC agora, perfil, atalhos, prova de ganho e checagens ──
        string[] navTitles = new string[0];
        LiveStrip strip; int homeHz; Action homeLayout; List<DisplayIssue> homeIssues; List<Control> homeCheckCtl = new List<Control>();

        void Head(Panel p, string text, ref int y)
        {
            Label l = Lbl(p, text, 8, y, 500, 20); l.Font = Fonts.SansSemi(10f); l.ForeColor = Theme.Text;
            Label line = new Label(); line.SetBounds(8, y + 24, 520, 1); line.BackColor = Theme.Line; p.Controls.Add(line);
            y += 34;
        }

        void BuildHome(Panel p)
        {
            // Estilo Cockpit: faixa ao vivo no topo; a esquerda Prova de ganho e Conselho; a direita Perfil, Acoes rapidas e Checagens
            p.AutoScroll = true;
            p.MouseEnter += delegate { p.Focus(); };
            homeHz = 0; try { homeHz = GfxTuner.ScreenHz(); } catch { }
            strip = new LiveStrip(); p.Controls.Add(strip);
            System.Windows.Forms.Timer tm = new System.Windows.Forms.Timer(); tm.Interval = 1000;
            tm.Tick += delegate { if (p.Visible) TickHome(); };
            tm.Start(); Disposed += delegate { tm.Stop(); tm.Dispose(); };
            TickHome();

            // coluna da esquerda: Prova de ganho + Conselho de upgrade no mesmo cartao
            CockpitCard lc = new CockpitCard(); lc.Title = Lang.T("Prova de ganho"); lc.Meta = Lang.T("FPS médio, antes e depois de otimizar"); p.Controls.Add(lc);
            Label gsub = Lbl(lc, Lang.T("Medido nas suas partidas, não em teste sintético"), 16, 36, 300, 18); gsub.ForeColor = Theme.Dim; gsub.Font = Fonts.Sans(8.5f);
            List<GainResult> gr = new List<GainResult>(); try { gr = Gains.All(); } catch { }
            int rows = Math.Min(5, gr.Count);
            GainBars bars = null; Label gempty = null;
            if (rows > 0) { bars = new GainBars(); bars.Items = gr.GetRange(0, rows); lc.Controls.Add(bars); }
            else { gempty = Lbl(lc, Lang.T("Depois de otimizar, jogue algumas partidas: aqui aparece quanto o FPS mudou em cada jogo."), 16, 64, 300, 36); gempty.ForeColor = Theme.Dim; }
            Button gb = new GamerButton(); gb.Text = Lang.T("Antes e depois..."); gb.Click += delegate { new GainsForm().Show(); }; lc.Controls.Add(gb);
            Label div = new Label(); div.BackColor = Theme.Line; lc.Controls.Add(div);
            Label uh = Lbl(lc, Lang.T("Conselho de upgrade"), 16, 0, 300, 22); uh.Font = Fonts.SansSemi(10f); uh.ForeColor = Theme.Text;
            string adv = null; int ng = 0; try { adv = UpgradeAdvisor.Advise(SessionStore.Load(), out ng); } catch { }
            string at = adv ?? Lang.T("Depois de 3 partidas gravadas, aqui aparece o que mais limitou o desempenho e qual peça vale trocar primeiro.");
            Label al = Lbl(lc, at, 16, 0, 300, 20); al.ForeColor = adv == null ? Theme.Dim : Theme.Text;
            Button upb = new GamerButton(); upb.Text = Lang.T("Qual peça comprar? Ver ganho e preço..."); upb.Click += delegate { UpgradeConsultant.Open(this); }; lc.Controls.Add(upb);

            // coluna da direita: Perfil
            CockpitCard pc = new CockpitCard(); pc.Title = Lang.T("Perfil"); p.Controls.Add(pc);
            Label psub = Lbl(pc, Lang.T("Vale para o PC inteiro, até você trocar"), 16, 36, 200, 18); psub.ForeColor = Theme.Dim; psub.Font = Fonts.Sans(8.5f); psub.AutoEllipsis = true;
            Segmented sg = new Segmented(); sg.Items = new string[] { Lang.T("Economia"), Lang.T("Equilibrado"), Lang.T("Máximo") };
            int cur; if (!int.TryParse(Prefs.Get("perfil", "1"), out cur) || cur < 0 || cur > 2) cur = 1;
            sg.Selected = cur; pc.Controls.Add(sg);
            ToolTip tip = new ToolTip(); tip.SetToolTip(sg, Lang.T("Máximo liga o Modo Foco, o plano de alto desempenho e a internet no máximo. Os outros voltam tudo ao normal."));
            sg.Picked += delegate(int i)
            {
                Cursor = Cursors.WaitCursor; string msg;
                try { msg = Boost.SetProfile(i, hud.Mon); } catch (Exception ex) { msg = ex.Message; }
                Cursor = Cursors.Default; psub.Text = msg; tip.SetToolTip(psub, msg);
            };

            // Acoes rapidas: com o atalho de teclado em uma tecla desenhada
            CockpitCard ac = new CockpitCard(); ac.Title = Lang.T("Ações rápidas"); p.Controls.Add(ac);
            string[] an = { Lang.T("Ligar o Modo Gamer"), Lang.T("Limpar memória"), Lang.T("Mostrar ou esconder o HUD"), Lang.T("Modo Foco...") };
            int[] ak = { 0, 1, 2, -1 };
            Action[] aa = { delegate { hud.ToggleGame(); }, delegate { hud.CleanRamToast(); }, delegate { hud.ToggleVisible(); }, delegate { new FocusForm(hud.Mon).Show(); } };
            List<ActionRow> arows = new List<ActionRow>();
            for (int i = 0; i < an.Length; i++)
            {
                Action a = aa[i];
                ActionRow r = new ActionRow(); r.Text = an[i]; r.TopLine = i > 0;
                if (ak[i] >= 0 && AppSettings.HkKeys[ak[i]] != 0) r.Key = HotkeyUtil.Describe(AppSettings.HkMods[ak[i]], AppSettings.HkKeys[ak[i]]).Replace("+", " ");
                r.Click += delegate { try { a(); } catch (Exception ex) { Log.Write("Inicio: " + ex.Message); } };
                ac.Controls.Add(r); arows.Add(r);
            }

            // Checagens: preenchidas quando a verificacao em segundo plano termina
            CockpitCard cc = new CockpitCard(); cc.Title = Lang.T("Checagens"); p.Controls.Add(cc);
            Label wait = Lbl(cc, Lang.T("Verificando a tela e a memória..."), 16, 44, 200, 22); wait.ForeColor = Theme.Dim;

            homeLayout = delegate
            {
                int off = p.AutoScrollPosition.Y;
                int X = 20, W = Math.Max(640, p.Width - 2 * X - SystemInformation.VerticalScrollBarWidth);
                strip.SetBounds(X, 20 + off, W, 84);
                int top = 20 + 84 + 16, rw = 300, lw = W - rw - 16, xr = X + lw + 16, ry = top;

                pc.SetBounds(xr, ry + off, rw, 116); psub.SetBounds(16, 36, rw - 32, 18); sg.SetBounds(16, 64, rw - 32, 34);
                ry += 116 + 16;
                for (int i = 0; i < arows.Count; i++) arows[i].SetBounds(8, 40 + i * 36, rw - 16, 36);
                int ah2 = 40 + arows.Count * 36 + 10;
                ac.SetBounds(xr, ry + off, rw, ah2); ry += ah2 + 16;
                int chh = LayoutChecks(cc, rw, wait);
                cc.SetBounds(xr, ry + off, rw, chh); cc.Invalidate(); ry += chh;

                int iw = lw - 32, y = 64;
                gsub.Width = iw;
                if (bars != null) { bars.SetBounds(16, y, iw, bars.Need); bars.Invalidate(); y += bars.Need; gb.SetBounds(lw - 16 - 150, y - GainBars.LegendH, 150, 28); }
                else
                {
                    int eh = TextRenderer.MeasureText(gempty.Text, gempty.Font, new Size(iw, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + 4;
                    gempty.SetBounds(16, y, iw, eh); y += eh + 8; gb.SetBounds(16, y, 150, 28); y += 28;
                }
                y += 20; div.SetBounds(16, y, iw, 1); y += 18;
                uh.SetBounds(16, y, iw, 22); y += 28;
                int th = TextRenderer.MeasureText(at, al.Font, new Size(iw, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + 4;
                al.SetBounds(16, y, iw, th); y += th + 12;
                upb.SetBounds(16, y, Math.Min(iw, 290), 30); y += 30 + 20;
                int lh = Math.Max(y, ry - top);
                lc.SetBounds(X, top + off, lw, lh); lc.Invalidate();
                p.AutoScrollMinSize = new Size(0, top + Math.Max(lh, ry - top) + 20);
            };
            p.Resize += delegate { if (homeLayout != null) homeLayout(); };
            homeLayout();
            Shown += delegate
            {
                ThreadPool.QueueUserWorkItem(delegate
                {
                    List<DisplayIssue> hz = new List<DisplayIssue>();
                    try { hz = DisplayCheck.Find(); RamCheck.Read(); } catch { }
                    try { BeginInvoke(new MethodInvoker(delegate { if (IsDisposed) return; homeIssues = hz; homeLayout(); })); } catch { }
                });
            };
        }

        void TickHome()
        {
            Sampler m = hud == null ? null : hud.Mon;
            if (m == null || strip == null) return;
            try { strip.Push(m, homeHz); } catch { }
        }

        // monta as linhas do cartao Checagens (refeitas quando a janela muda de tamanho); devolve a altura do cartao
        int LayoutChecks(CockpitCard cc, int rw, Label wait)
        {
            foreach (Control c in homeCheckCtl) { cc.Controls.Remove(c); c.Dispose(); }
            homeCheckCtl.Clear();
            if (homeIssues == null) { wait.SetBounds(16, 44, rw - 32, 22); return 80; }
            wait.Visible = false;
            int y = 40, ok = 0, warn = 0, iw = rw - 32;
            foreach (DisplayIssue d in homeIssues)
            {
                DisplayIssue cur = d; Button b = null;
                b = CheckRow(cc, ref y, iw, Theme.Warn, string.Format(Lang.T("{0} abaixo da taxa máxima"), cur.Label), DisplayCheck.Describe(cur), string.Format(Lang.T("Usar {0} Hz"), cur.MaxHz),
                    delegate
                    {
                        string e = DisplayCheck.Fix(cur);
                        if (e != null) { MessageBox.Show(this, e, Lang.T("Taxa de atualização"), MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
                        b.Enabled = false; b.Text = Lang.T("Feito");
                    });
                warn++;
            }
            if (homeIssues.Count == 0) { CheckRow(cc, ref y, iw, Theme.Good, Lang.T("Telas na taxa máxima"), null, null, null); ok++; }
            if (RamCheck.Slow) { CheckRow(cc, ref y, iw, Theme.Warn, Lang.T("Memória abaixo da velocidade de fábrica"), RamCheck.Describe(), null, null); warn++; }
            else { CheckRow(cc, ref y, iw, Theme.Good, Lang.T("Memória na velocidade de fábrica"), null, null, null); ok++; }
            cc.Meta = warn > 0 ? string.Format(Lang.T("{0} ok · {1} atenção"), ok, warn) : string.Format(Lang.T("{0} ok"), ok);
            Button more = new GamerButton(); more.Text = Lang.T("Checagem de saúde completa..."); more.SetBounds(16, y + 8, iw, 30);
            more.Click += delegate { hud.OpenHealth(); }; cc.Controls.Add(more); homeCheckCtl.Add(more);
            return y + 8 + 30 + 16;
        }

        Button CheckRow(Control p, ref int y, int iw, Color c, string title, string detail, string btn, Action act)
        {
            if (y > 40) { Label ln = new Label(); ln.BackColor = Theme.Line; ln.SetBounds(16, y, iw, 1); p.Controls.Add(ln); homeCheckCtl.Add(ln); }
            Dot d = new Dot(); d.Fill = c; d.SetBounds(14, y + 11, 14, 14); p.Controls.Add(d); homeCheckCtl.Add(d);
            Label t = Lbl(p, title, 34, y + 8, iw - 18, 20); t.ForeColor = Theme.Text; t.AutoEllipsis = true; homeCheckCtl.Add(t);
            y += 34;
            if (!string.IsNullOrEmpty(detail))
            {
                Label dl = Lbl(p, detail, 34, y - 4, iw - 18, 20); dl.ForeColor = Theme.Dim; dl.Font = Fonts.Sans(8.5f); homeCheckCtl.Add(dl);
                int dh = TextRenderer.MeasureText(detail, dl.Font, new Size(iw - 18, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + 4;
                dl.Height = dh; y += dh;
            }
            Button b = null;
            if (act != null)
            {
                b = new GamerButton(); b.Text = btn; b.SetBounds(34, y + 2, Math.Min(iw - 18, 160), 28);
                b.Click += delegate { act(); }; p.Controls.Add(b); homeCheckCtl.Add(b); y += 36;
            }
            y += 4;
            return b;
        }

        // ── Busca de comandos (Ctrl+K): ferramentas, secoes, opcoes e acoes ──
        public void OpenPalette()
        {
            CommandPalette.Normalize = Norm;
            List<PaletteCmd> cmds = new List<PaletteCmd>();
            string go = Lang.T("Ir para");
            for (int i = 0; i < pages.Count && i < navTitles.Length; i++)
            {
                int pi = i; string where = navTitles[i];
                cmds.Add(new PaletteCmd(navTitles[i], go, delegate { nav.Selected = pi; }));
                List<SecGroup> gs;
                if (secsByPanel.TryGetValue(pages[i], out gs))
                    foreach (SecGroup g in gs)
                    {
                        SecGroup sg = g;
                        cmds.Add(new PaletteCmd(g.Text, where, delegate
                        {
                            nav.Selected = pi;
                            if (!sg.Open) { foreach (SecGroup o in gs) o.Open = false; sg.Open = true; LayoutAcc(pages[pi], gs); }
                            try { pages[pi].ScrollControlIntoView(sg.Head); } catch { }
                        }));
                    }
                foreach (Control c in AllIn(pages[i]))
                {
                    Control k = c;
                    ToolItem ti = c as ToolItem;
                    if (ti != null) { if (ti.Act != null) cmds.Add(new PaletteCmd(ti.Title, where, ti.Act)); continue; }
                    if ((c is CheckBox || c is GamerButton) && c.Text.Trim().Length > 2)
                        cmds.Add(new PaletteCmd(c.Text.Trim(), where, delegate
                        {
                            nav.Selected = pi; ClearHighlights();
                            try { RevealSection(pages[pi], k); } catch { }
                            try { pages[pi].ScrollControlIntoView(k); } catch { }
                            Mark(k); try { k.Focus(); } catch { }
                        }));
                }
            }
            string act = Lang.T("Ação");
            cmds.Add(new PaletteCmd(Lang.T("Limpar memória agora"), act, delegate { hud.CleanRamToast(); }));
            cmds.Add(new PaletteCmd(Lang.T("Antes e depois das otimizações..."), act, delegate { new GainsForm().Show(); }));
            cmds.Add(new PaletteCmd(Lang.T("Ligar ou desligar o Modo Gamer"), act, delegate { hud.ToggleGame(); }));
            // sem repetir o mesmo titulo no mesmo lugar
            HashSet<string> seen = new HashSet<string>(); List<PaletteCmd> uniq = new List<PaletteCmd>();
            foreach (PaletteCmd c in cmds) if (seen.Add(c.Title + "|" + c.Where)) uniq.Add(c);
            new CommandPalette(uniq).ShowOver(this);
        }

        static IEnumerable<Control> AllIn(Control p)
        {
            foreach (Control c in p.Controls) { yield return c; foreach (Control d in AllIn(c)) yield return d; }
        }

        // Linha de ferramenta: titulo e explicacao; abre a janela ao clicar
        void ToolRow(Panel p, ref int y, string text, string caption, Action act)
        {
            ToolItem t = new ToolItem(); t.Title = text; t.Caption = caption; t.Act = act; t.Text = text;
            int ch = TextRenderer.MeasureText(caption, Fonts.Sans(8.5f), new Size(536 - 52, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Height;
            int th = Math.Max(60, 28 + ch + 12);
            t.SetBounds(0, y, 536, th); p.Controls.Add(t);
            y += th;
        }

        void TabStart(Panel p) { p.AutoScroll = true; p.MouseEnter += delegate { p.Focus(); }; }   // a rodinha do mouse rola a aba

        // ── Aba: Desempenho (medir, comparar e testar) ──
        void BuildPerf(Panel p)
        {
            TabStart(p);
            int y = 6;
            Section(p, Lang.T("Partidas"), ref y);
            ToolRow(p, ref y, Lang.T("Relatórios das partidas..."), Lang.T("Todas as partidas gravadas: gráfico de FPS, o que limitou, comparação e recomendações."), delegate { hud.OpenReports(); });
            ToolRow(p, ref y, Lang.T("Resumo do período..."), Lang.T("Quanto você jogou na semana ou no mês e o que mais limitou o desempenho."), delegate { hud.OpenWeekly(); });
            ToolRow(p, ref y, Lang.T("Tendência por jogo..."), Lang.T("Recordes e o FPS de cada jogo ao longo das semanas."), delegate { hud.OpenTrend(); });
            ToolRow(p, ref y, Lang.T("Detetive de engasgos..."), Lang.T("Cada queda de FPS, travada ou pico de ping da última partida, com a hora, a causa provável (programa, calor, memória, disco ou conexão) e o que fazer."), delegate { Detective.OpenLatest(this); });
            y += 6;
            Chk(p, Lang.T("Mostrar um aviso na bandeja uma vez por semana com o resumo das suas partidas"), 20, y, 480, 24,
                delegate { return AppSettings.WeeklyNotice; }, delegate(bool v) { AppSettings.WeeklyNotice = v; }, false); y += 36;
            Section(p, Lang.T("Medir o FPS"), ref y);
            Chk(p, Lang.T("Ligar a média e o 1% low do FPS agora (janela de 5 minutos)"), 20, y, 450, 24, delegate { return AppSettings.ShowFpsStats; }, delegate(bool v) { hud.SetFpsStats(v); }, false);
            HelpMark(p, 478, y + 2, Lang.T("Sempre começa desligada quando o programa abre. Liga aqui, na bandeja ou pelo atalho (aba Geral) e conta os quadros dos últimos 5 minutos a partir do momento em que liga."));
            y += 40;

            Section(p, Lang.T("Testar"), ref y);
            ToolRow(p, ref y, Lang.T("Modo benchmark..."), Lang.T("Grava um trecho do jogo para comparar antes e depois de mudar algo."), delegate { hud.OpenBenchmark(); });
            ToolRow(p, ref y, Lang.T("Teste de estabilidade..."), Lang.T("Coloca a CPU em 100% e mostra se a temperatura e o clock se mantêm."), delegate { hud.OpenStability(); });
            y += 6;
            Section(p, Lang.T("Ficha e suporte"), ref y);
            ToolRow(p, ref y, Lang.T("Ficha do PC (imagem)..."), Lang.T("Gera uma imagem com as peças, a nota de saúde e os recordes de FPS, para pedir ajuda ou mostrar o PC."), delegate { ShareCards.Share(this, ShareCards.PcCard(), "ficha-do-pc"); });
            ToolRow(p, ref y, Lang.T("Estado do programa..."), Lang.T("De onde vem cada leitura e o que está sem dados. Copia um relatório de suporte."), delegate { hud.OpenSelfCheck(); });
            y += 10;
            p.AutoScrollMinSize = new Size(0, y);
        }

        // ── Aba: Windows (deixar leve, corrigir e cuidar) ──
        void BuildWin(Panel p)
        {
            TabStart(p);
            int y = 6;
            Section(p, Lang.T("Deixar o Windows leve"), ref y);
            ToolRow(p, ref y, Lang.T("Modo leve..."), Lang.T("Windows mais enxuto, parecido com o LTSC: tira propaganda, Copilot, widgets, serviços e apps que vêm instalados. Tudo pode ser desfeito."), delegate { new LightForm().Show(); });
            ToolRow(p, ref y, Lang.T("Programas pesados..."), Lang.T("Lista o que mais gasta CPU e memória agora e fecha com um clique."), delegate { new HogForm().Show(); });
            ToolRow(p, ref y, Lang.T("Iniciam com o Windows..."), Lang.T("Programas que abrem sozinhos quando o PC liga. Desligue os que não precisa."), delegate { new StartupForm().Show(); });
            y += 6;
            Section(p, Lang.T("Corrigir e cuidar"), ref y);
            ToolRow(p, ref y, Lang.T("Correções rápidas..."), Lang.T("Ajustes simples do Windows, com um clique e botão Desfazer."), delegate { hud.OpenQuickFix(); });
            ToolRow(p, ref y, Lang.T("Checagem de saúde..."), Lang.T("Itens do Windows que influenciam os jogos e a tendência da temperatura e do disco."), delegate { hud.OpenHealth(); });
            ToolRow(p, ref y, Lang.T("Manutenção e drivers..."), Lang.T("Saúde dos discos, driver da placa de vídeo, otimizar discos e reparar o Windows (SFC e DISM)."), delegate { new MaintForm().Show(); });
            y += 6;
            Chk(p, Lang.T("Limpar os arquivos temporários toda semana e avisar na bandeja"), 20, y, 480, 24,
                delegate { return Prefs.On("manut_semanal"); }, delegate(bool v) { Prefs.Set("manut_semanal", v); }, false); y += 36;
            p.AutoScrollMinSize = new Size(0, y);
        }

        // ── Aba: Rede (internet, Wi-Fi e ping) ──
        void BuildNet(Panel p)
        {
            TabStart(p);
            int y = 6;
            Section(p, Lang.T("Internet e Wi-Fi"), ref y);
            ToolRow(p, ref y, Lang.T("Diagnóstico de rede..."), Lang.T("Descobre se o problema está no Wi-Fi, no roteador, no provedor, no DNS ou no servidor do jogo."), delegate { hud.OpenNetDoctor(); });
            ToolRow(p, ref y, Lang.T("Wi-Fi e internet..."), Lang.T("Testa o sinal, a banda e o canal, mede o ping e a velocidade e liga a internet no máximo."), delegate { new WifiForm().Show(); });
            ToolRow(p, ref y, Lang.T("Rede e DNS..."), Lang.T("Mede os DNS e usa o mais rápido; limpa o cache de DNS."), delegate { new NetForm().Show(); });
            y += 6;
            Section(p, "Ping", ref y);
            Chk(p, Lang.T("Medir o ping até o servidor do jogo (jogo da lista ou com o Modo Gamer ligado)"), 20, y, 456, 34, delegate { return AppSettings.PingGame; }, delegate(bool v) { AppSettings.PingGame = v; }, false);
            HelpMark(p, 484, y + 2, Lang.T("O programa descobre o servidor do jogo pelo tráfego de rede do jogo em foco e mede o ping até ele. Sem jogo, mede até o endereço escolhido logo abaixo."));
            y += 40;
            Lbl(p, Lang.T("Sem jogo, medir o ping até (IP ou endereço)"), 20, y + 4, 258, 20);
            TextBox pingBox = new TextBox(); pingBox.SetBounds(280, y, 170, 24); pingBox.Text = AppSettings.PingHost; pingBox.MaxLength = 64;
            pingBox.TextChanged += delegate { string h = pingBox.Text.Trim(); AppSettings.PingHost = (h.Length == 0 || h.IndexOf(' ') >= 0) ? "1.1.1.1" : h; };
            refreshers.Add(delegate { pingBox.Text = AppSettings.PingHost; });
            p.Controls.Add(pingBox); y += 38;

            p.AutoScrollMinSize = new Size(0, y);
        }

        // ── Aba: Segunda tela (celular, tablet ou outro monitor): tudo sobre o painel remoto fica aqui ──
        void BuildPhone(Panel p)
        {
            p.AutoScroll = true;
            p.MouseEnter += delegate { p.Focus(); };
            int y = 6;
            Label intro = Lbl(p, Lang.T("Tudo da segunda tela fica aqui: ligar o painel, QR code, aparelhos pareados e OBS. A mesa de botões e os widgets como agenda e clima são ajustados no próprio celular, tocando em Editar na Mesa."), 8, y, 510, 70); intro.ForeColor = Theme.Dim; y += 76;
            Section(p, Lang.T("Painel remoto (celular, tablet ou outra tela)"), ref y);
            y += 30;   // a caixa de selecao fica em y - 30; o QR code vem logo abaixo
            QrBox qr = new QrBox(); qr.Placeholder = Lang.T("O QR code aparece aqui quando o painel estiver ligado."); qr.SetBounds(38, y, 176, 176); p.Controls.Add(qr);
            Label phoneInfo = Lbl(p, "", 228, y + 112, 300, 34); phoneInfo.ForeColor = Theme.Dim; phoneInfo.Font = Fonts.Sans(7.75f);
            ComboBox netPick = new ComboBox(); netPick.DropDownStyle = ComboBoxStyle.DropDownList; netPick.SetBounds(228, y + 150, 300, 24); p.Controls.Add(netPick);
            bool fillingNets = false;
            string hintText = Lang.T("Aponte a câmera do celular para o código ou copie o endereço para abrir em outra tela, como um segundo monitor. O aparelho precisa estar na mesma rede do PC; se o PC estiver em duas redes, escolha abaixo a certa.");
            Label qrHint = Lbl(p, "", 228, y, 300, 66); qrHint.ForeColor = Theme.Text;
            Button phoneCopy = new GamerButton(); phoneCopy.Text = Lang.T("Copiar endereço"); phoneCopy.SetBounds(228, y + 76, 180, 28);   // ao lado: Ver tutorial
            Action refreshPhone = null;
            Chk(p, Lang.T("Mostrar os números do PC no navegador de outro aparelho ou tela"), 20, y - 30, 480, 24,
                delegate { return AppSettings.PhoneOn; }, delegate(bool v) { AppSettings.PhoneOn = v; hud.SyncPhone(); if (refreshPhone != null) refreshPhone(); }, false);
            refreshPhone = delegate
            {
                bool on = AppSettings.PhoneOn && PhoneServer.Running;
                List<string[]> nets = PhoneServer.Addresses(); fillingNets = true; netPick.Items.Clear();
                foreach (string[] a in nets) netPick.Items.Add(a[1] + "  (" + a[0] + ")");
                if (netPick.Items.Count > 0) netPick.SelectedIndex = Math.Max(0, Math.Min(PhoneServer.Pick, netPick.Items.Count - 1));
                netPick.Enabled = on && nets.Count > 1; fillingNets = false;
                bool shown = on && !AppSettings.Streamer;
                qr.Placeholder = AppSettings.Streamer && on ? Lang.T("Oculto pelo modo streamer.") : Lang.T("O QR code aparece aqui quando o painel estiver ligado.");
                qr.Url = shown ? PhoneServer.LocalUrl() : "";
                phoneInfo.Text = shown ? PhoneServer.LocalUrl() + (PhoneServer.FirewallNote.Length > 0 ? "\n" + PhoneServer.FirewallNote : "") : (AppSettings.PhoneOn && !on ? Lang.T("Não foi possível iniciar: ") + PhoneServer.LastError : "");
                phoneCopy.Enabled = shown; qrHint.Text = shown ? hintText : "";   // sem Visible: controles ocultos perdem a posicao quando a pagina rola
            };
            netPick.SelectedIndexChanged += delegate { if (!fillingNets && netPick.SelectedIndex >= 0) { PhoneServer.Pick = netPick.SelectedIndex; refreshPhone(); } };
            phoneRefresh = refreshPhone;
            refreshers.Add(refreshPhone);
            refreshPhone();
            phoneCopy.Click += delegate { try { if (PhoneServer.Running) { Clipboard.SetText(PhoneServer.LocalUrl()); phoneCopy.Text = Lang.T("Endereço copiado"); } } catch { } };
            p.Controls.Add(phoneCopy);
            // video curto mostrando o pareamento (baixa na primeira vez; sempre disponivel, mesmo com o painel desligado)
            GamerButton tutB = new GamerButton(); tutB.Text = Lang.T("Ver tutorial"); tutB.SetBounds(418, y + 76, 110, 28); p.Controls.Add(tutB);
            new ToolTip().SetToolTip(tutB, Lang.T("Vídeo curto mostrando como conectar o celular, o tablet ou um segundo monitor."));
            tutB.Click += delegate { Tutorial.Open(this, Tutorial.Pairing); };
            y += 186;
            // segunda tela neste PC: endereco que nunca muda, numa janela propria no outro monitor
            GamerButton screen2 = new GamerButton(); screen2.Text = Lang.T("Abrir na segunda tela"); screen2.SetBounds(38, y, 176, 28); p.Controls.Add(screen2);
            Label screen2Info = Lbl(p, Lang.T("Abre o painel numa janela própria no outro monitor deste PC. O endereço não muda, então a organização fica salva nas atualizações."), 228, y - 2, 300, 34); screen2Info.ForeColor = Theme.Dim; screen2Info.Font = Fonts.Sans(7.75f);
            screen2.Click += delegate { if (!PhoneServer.OpenOnSecondScreen()) MessageBox.Show(this, Lang.T("Ligue o painel acima para abrir a segunda tela."), Lang.T("BMonitor HUD"), MessageBoxButtons.OK, MessageBoxIcon.Information); };
            y += 40;
            Label phoneNote = Lbl(p, Lang.T("Enquanto o painel estiver ligado, o programa libera sozinho a porta 8765 no firewall do Windows, só para a sua rede local, e remove a liberação ao desligar. A chave no endereço protege o acesso: quem tiver o link, na sua rede, vê os números do PC."), 38, y, 490, 66); phoneNote.ForeColor = Theme.Dim; y += 72;
            // controle pelo mesmo painel (antes era uma secao separada): o aparelho escolhe o nivel ao abrir o QR ou o link
            Chk(p, Lang.T("Permitir controlar o PC por esses aparelhos (programas, volume, Mesa e energia)"), 20, y, 508, 34,
                delegate { return AppSettings.RemoteOn; }, delegate(bool v) { AppSettings.RemoteOn = v; }, false); y += 40;
            Label remNote = Lbl(p, Lang.T("Desligado por padrão. Aberto neste PC (por exemplo, num segundo monitor), o painel entra direto como Administrador. Em outro aparelho, a pessoa escolhe ao abrir: Controlar entra na hora e avisa aqui; Administrar pede o PIN. Desligar, reiniciar, suspender e forçar o fechamento de programas sempre pedem o PIN. Use só em redes em que você confia."), 38, y, 470, 96); remNote.ForeColor = Theme.Dim; y += 100;
            GamerButton pinB = new GamerButton(); pinB.Text = RemoteControl.HasPin ? Lang.T("Alterar PIN") : Lang.T("Definir PIN"); pinB.SetBounds(38, y, 140, 30); p.Controls.Add(pinB);
            pinB.Click += delegate { if (PinForm.Ask(this)) pinB.Text = Lang.T("Alterar PIN"); };
            y += 40;
            string wakeMac = WakeInfo.Mac();
            if (wakeMac.Length > 0)
            {
                Label wakeL = Lbl(p, Lang.T("Para ligar o PC de longe (Wake-on-LAN): ative a opção na BIOS e na placa de rede e use este endereço físico em um app de celular de Wake-on-LAN, na mesma rede: ") + wakeMac, 38, y, 364, 68);
                GamerButton wakeB = new GamerButton(); wakeB.Text = Lang.T("Copiar o MAC"); wakeB.SetBounds(408, y + 4, 120, 28); p.Controls.Add(wakeB);
                wakeB.Click += delegate { try { Clipboard.SetText(wakeMac); wakeB.Text = Lang.T("Copiado"); } catch { } };
                y += 68;
            }
            Label devsH = Lbl(p, Lang.T("Aparelhos pareados"), 38, y, 470, 20); devsH.ForeColor = Theme.Text; y += 22;
            ListBox devs = new ListBox(); devs.SetBounds(38, y, 470, 84); p.Controls.Add(devs); y += 92;
            Action refreshDevs = delegate
            {
                devs.Items.Clear();
                lock (RemoteControl.Sync) foreach (RemoteDevice d in RemoteControl.Devices) devs.Items.Add(d.Name + "  \u00B7  " + d.LevelText + "  \u00B7  " + Lang.T("último acesso ") + d.LastSeen.ToString("dd/MM HH:mm"));
            };
            refreshDevs();
            // aparelho novo pareado pelo QR/link com a janela aberta: a lista acompanha
            int devCount = RemoteControl.Devices.Count;
            System.Windows.Forms.Timer devT = new System.Windows.Forms.Timer(); devT.Interval = 2000;
            devT.Tick += delegate { int n = RemoteControl.Devices.Count; if (n != devCount) { devCount = n; refreshDevs(); } };
            devT.Start(); Disposed += delegate { devT.Stop(); devT.Dispose(); };
            GamerButton lvB = new GamerButton(); lvB.Text = Lang.T("Mudar permissão"); lvB.SetBounds(38, y, 150, 30); p.Controls.Add(lvB);
            lvB.Click += delegate
            {
                int ix = devs.SelectedIndex; if (ix < 0 || ix >= RemoteControl.Devices.Count) return;
                RemoteDevice d = RemoteControl.Devices[ix];
                int nl = PermForm.Ask(this, d); if (nl < 0 || nl == d.Level) return;
                RemoteControl.SetLevel(d, nl); refreshDevs(); devs.SelectedIndex = ix;
                MessageBox.Show(this, string.Format(Lang.T("Permissão de {0} alterada para {1}."), d.Name, d.LevelText), Lang.T("BMonitor HUD"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            };
            GamerButton rmB = new GamerButton(); rmB.Text = Lang.T("Remover"); rmB.SetBounds(198, y, 110, 30); p.Controls.Add(rmB);
            rmB.Click += delegate { int ix = devs.SelectedIndex; if (ix < 0 || ix >= RemoteControl.Devices.Count) return; RemoteControl.Remove(RemoteControl.Devices[ix]); refreshDevs(); };
            lvB.Enabled = false; rmB.Enabled = false;
            devs.SelectedIndexChanged += delegate { bool sel = devs.SelectedIndex >= 0; lvB.Enabled = sel; rmB.Enabled = sel; };
            GamerButton rmAll = new GamerButton(); rmAll.Text = Lang.T("Remover todos"); rmAll.SetBounds(318, y, 150, 30); p.Controls.Add(rmAll);
            rmAll.Click += delegate { if (RemoteControl.Devices.Count > 0 && MessageBox.Show(this, Lang.T("Remover todos os aparelhos pareados?"), Lang.T("BMonitor HUD"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes) { RemoteControl.RemoveAll(); refreshDevs(); } };
            y += 44;
            Section(p, Lang.T("Controle do OBS (aba Stream)"), ref y);
            CheckBox obsOn = new GamerCheck(); obsOn.Text = Lang.T("Ligar o controle do OBS pelo celular"); obsOn.SetBounds(20, y, 480, 24); obsOn.Checked = ObsConfig.Enabled; p.Controls.Add(obsOn); y += 30;
            Label obsNote = Lbl(p, Lang.T("No OBS, ligue o servidor WebSocket (Ferramentas > Configurações do servidor WebSocket). Aqui você informa o endereço, a porta e a senha dele. A senha fica só neste PC."), 38, y, 470, 60); obsNote.ForeColor = Theme.Dim; y += 66;
            Lbl(p, Lang.T("Endereço"), 38, y + 3, 70, 20); TextBox obsHost = new TextBox(); obsHost.SetBounds(112, y, 150, 24); obsHost.MaxLength = 64; obsHost.Text = ObsConfig.Host; p.Controls.Add(obsHost);
            Lbl(p, Lang.T("Porta"), 276, y + 3, 44, 20); TextBox obsPort = new TextBox(); obsPort.SetBounds(322, y, 60, 24); obsPort.MaxLength = 5; obsPort.Text = ObsConfig.Port.ToString(); p.Controls.Add(obsPort); y += 32;
            Lbl(p, Lang.T("Senha"), 38, y + 3, 70, 20); TextBox obsPass = new TextBox(); obsPass.SetBounds(112, y, 270, 24); obsPass.UseSystemPasswordChar = true; obsPass.MaxLength = 128; obsPass.Text = ObsConfig.Password; p.Controls.Add(obsPass); y += 36;
            GamerButton obsTest = new GamerButton(); obsTest.Text = Lang.T("Testar conexão"); obsTest.SetBounds(38, y, 150, 30); p.Controls.Add(obsTest);
            GamerButton obsSave = new GamerButton(); obsSave.Primary = true; obsSave.Text = Lang.T("Salvar e conectar"); obsSave.SetBounds(198, y, 170, 30); p.Controls.Add(obsSave); y += 36;
            Label obsMsg = Lbl(p, "", 38, y, 470, 20); y += 26;
            GamerButton obsEdit = new GamerButton(); obsEdit.Text = Lang.T("Editar os widgets da aba Stream..."); obsEdit.SetBounds(38, y, 350, 30); obsEdit.Enabled = ObsConfig.Enabled; p.Controls.Add(obsEdit); y += 44;
            Func<int> obsReadPort = delegate { int v; return int.TryParse(obsPort.Text.Trim(), out v) && v >= 1 && v <= 65535 ? v : 0; };
            obsTest.Click += delegate
            {
                int pt = obsReadPort(); if (pt == 0) { obsMsg.Text = Lang.T("Porta inválida."); return; }
                obsMsg.Text = Lang.T("Testando..."); obsMsg.Refresh();
                string r = ObsClient.Test(obsHost.Text.Trim().Length > 0 ? obsHost.Text.Trim() : "127.0.0.1", pt, obsPass.Text, 4000);
                obsMsg.Text = r.Length == 0 ? Lang.T("Conectado ao OBS.") : r;
            };
            obsSave.Click += delegate
            {
                int pt = obsReadPort(); if (pt == 0) { obsMsg.Text = Lang.T("Porta inválida."); return; }
                ObsConfig.Enabled = obsOn.Checked; ObsConfig.Host = obsHost.Text.Trim().Length > 0 ? obsHost.Text.Trim() : "127.0.0.1"; ObsConfig.Port = pt; ObsConfig.Password = obsPass.Text;
                ObsConfig.Save(); ObsClient.Reload(); obsEdit.Enabled = ObsConfig.Enabled;
                obsMsg.Text = ObsConfig.Enabled ? Lang.T("Salvo. Conectando ao OBS...") : Lang.T("Salvo. Controle do OBS desligado.");
            };
            obsEdit.Click += delegate { DeskForm.Open(this, Desk.Stream); };
            p.AutoScrollMinSize = new Size(0, y + 10);
        }

        // ── Aba: Geral (versão, iniciar com o Windows, atualizações) ──
        void BuildGeneral(Panel p)
        {
            Label ver = Lbl(p, Lang.T("BMonitor HUD  –  versão ") + Updater.VersionText, 8, 12, 450, 26);
            ver.Font = Fonts.SansSemi(12f);

            // O "iniciar com o Windows" vale na hora (é uma tarefa do sistema); não faz parte do Salvar/Cancelar.
            CheckBox cb = new GamerCheck();
            cb.Text = Lang.T("Iniciar o BMonitor HUD com o Windows"); cb.SetBounds(20, 54, 420, 24);
            cb.Checked = Autostart.IsEnabled();
            bool busy = false;
            cb.CheckedChanged += delegate
            {
                if (busy) return;
                busy = true;
                string err = cb.Checked ? Autostart.Enable() : Autostart.Disable();
                if (err != null)
                {
                    MessageBox.Show(this, Lang.T("Não foi possível alterar a inicialização com o Windows:\n") + err, Lang.T("Iniciar com o Windows"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    cb.Checked = Autostart.IsEnabled();   // volta ao estado real
                }
                busy = false;
            };
            p.Controls.Add(cb);
            Lbl(p, Lang.T("Abre automaticamente quando você entrar no Windows, sem pedir confirmação de administrador. Se mover a pasta do programa, desligue e ligue de novo."), 38, 80, 410, 64);

            Chk(p, Lang.T("Verificar atualizações ao iniciar"), 20, 156, 420, 24,
                delegate { return AppSettings.AutoUpdateCheck; }, delegate(bool v) { AppSettings.AutoUpdateCheck = v; hud.SyncAutoUpdateMenu(); }, false);
            Button chk = new GamerButton(); chk.Text = Lang.T("Verificar atualizações agora"); chk.SetBounds(20, 188, 220, 30);
            chk.Click += delegate { hud.CheckUpdates(true); };
            p.Controls.Add(chk);

            // Idioma
            Label langL = new Label(); langL.Text = Lang.T("Idioma / Language:"); langL.SetBounds(20, 236, 130, 22); p.Controls.Add(langL);
            ComboBox langC = new ComboBox(); langC.DropDownStyle = ComboBoxStyle.DropDownList;
            string[] langCodes = { "", "pt", "en", "es" };
            langC.Items.AddRange(new object[] { Lang.T("Auto (Windows)"), "Português", "English", "Español" });
            langC.SelectedIndex = Math.Max(0, Array.IndexOf(langCodes, AppSettings.Language));
            langC.SetBounds(155, 233, 160, 24); p.Controls.Add(langC);
            langC.SelectedIndexChanged += delegate
            {
                string newLang = langCodes[Math.Max(0, langC.SelectedIndex)];
                ApplyBaselineChange(delegate { AppSettings.Language = newLang; });   // vale na hora e nao e desfeito por Cancelar, sem salvar as outras mudancas pendentes
                MessageBox.Show(this, Lang.T("Idioma alterado. Para aplicar em todo o programa (menu da bandeja e janelas abertas), feche e abra o BMonitor HUD de novo."), Lang.T("BMonitor HUD"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            };

            // Modo portatil: dados ao lado do .exe (pen drive), nada no AppData
            CheckBox port = new GamerCheck(); port.Text = Lang.T("Modo portátil (guardar os dados ao lado do programa)"); port.SetBounds(20, 272, 440, 24);
            port.Checked = AppData.Portable; bool portBusy = false;
            port.CheckedChanged += delegate
            {
                if (portBusy) return;
                string err = AppData.SetPortable(port.Checked);
                if (err != null)
                {
                    MessageBox.Show(this, Lang.T("Não foi possível alterar o modo portátil (a pasta do programa precisa aceitar gravação):\n") + err, Lang.T("Modo portátil"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    portBusy = true; port.Checked = AppData.Portable; portBusy = false; return;
                }
                MessageBox.Show(this, port.Checked ? Lang.T("Modo portátil ligado. O histórico atual foi copiado para a pasta Dados, ao lado do programa. Feche e abra o BMonitor HUD de novo para valer.") : Lang.T("Modo portátil desligado. Feche e abra o BMonitor HUD de novo; os dados voltam para a pasta do Windows (a pasta Dados fica onde está)."), Lang.T("Modo portátil"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            };
            p.Controls.Add(port);
            Label portNote = Lbl(p, Lang.T("Para levar o programa num pen drive: copie a pasta inteira. O histórico, os relatórios e as configurações vão junto, sem deixar nada no computador onde você usar."), 38, 298, 410, 52); portNote.ForeColor = Theme.Dim;

            // Agradecimento + atalho para divulgar
            ThanksCard card = new ThanksCard(); card.SetBounds(20, 358, 440, 178); p.Controls.Add(card);
            card.SecretUnlocked += delegate(Point where)
            {
                ContextMenuStrip sm = new ContextMenuStrip(); Theme.StyleMenu(sm);
                sm.Items.Add(Lang.T("★ ProPrayer"), null, delegate { SecretThemes.Apply("proprayer"); refreshers.ForEach(delegate(Action a) { a(); }); hud.ApplySettings(); hud.ShowToast(Lang.T("ProPrayer ★ tema secreto")); });
                sm.Items.Add(Lang.T("⚔ Fatality"), null, delegate { SecretThemes.Apply("fatality"); refreshers.ForEach(delegate(Action a) { a(); }); hud.ApplySettings(); hud.ShowToast(Lang.T("FATALITY ⚔ tema secreto")); });
                sm.Items.Add("-");
                sm.Items.Add(Lang.T("Voltar ao normal"), null, delegate { SecretThemes.Apply(""); refreshers.ForEach(delegate(Action a) { a(); }); hud.ApplySettings(); });
                sm.Show(card, where);
            };
            if (Updater.Configured)
            {
                GamerButton share = new GamerButton(); share.Text = Lang.T("Copiar link para compartilhar"); share.SetBounds(20, 548, 250, 32);
                share.Click += delegate
                {
                    try { Clipboard.SetText("https://github.com/" + Updater.Repo + "/releases/latest"); share.Text = Lang.T("Link copiado. Obrigado por divulgar"); }
                    catch { share.Text = Lang.T("N\u00E3o consegui copiar"); }
                };
                p.Controls.Add(share);
            }
            if (Installer.IsInstalled)
            {
                GamerButton un = new GamerButton(); un.Text = Lang.T("Desinstalar o programa..."); un.SetBounds(290, 548, 210, 32);
                un.Click += delegate { if (Installer.Uninstall(this)) hud.Close(); };
                p.Controls.Add(un);
            }
            else if (Installer.CanInstall)
            {
                GamerButton inst2 = new GamerButton(); inst2.Primary = true; inst2.Text = Lang.T("Instalar no computador..."); inst2.SetBounds(290, 548, 210, 32);
                inst2.Click += delegate { if (Installer.OfferInstall(this, true)) hud.Close(); };
                p.Controls.Add(inst2);
            }
            int gy = 600;
            BuildHotkeys(p, ref gy);
            Section(p, Lang.T("Mais opções"), ref gy);
            Chk(p, Lang.T("Mostrar o botão na barra de tarefas (desmarcado: fica só na bandeja, perto do relógio)"),
                20, gy, 480, 40, delegate { return AppSettings.ShowTaskbar; }, delegate(bool v) { AppSettings.ShowTaskbar = v; }, true);
            gy += 48;
            ToolRow(p, ref gy, Lang.T("Regras de automação..."), Lang.T("Quando um número passar do limite, o programa faz uma ação sozinho, como limpar a memória ou abrir um programa."), delegate { RulesForm.Open(this); });
            ToolRow(p, ref gy, Lang.T("Assistente de configuração..."), Lang.T("Refaz as perguntas iniciais e ajusta o programa ao seu jeito de jogar."), delegate { hud.ShowWelcome(); });
            gy += 10;
            p.AutoScroll = true; p.MouseEnter += delegate { p.Focus(); }; p.AutoScrollMinSize = new Size(0, gy);
        }

        // ── Aba: Sensores ──
        Label sensorStatus;
        System.Windows.Forms.Timer sensorTimer;

        void BuildSensors(Panel p)
        {
            Lbl(p, Lang.T("Temperatura do processador e ventoinhas da placa-m\u00E3e"), 8, 10, 450, 20);
            Lbl(p, Lang.T("O Windows s\u00F3 libera esses dados atrav\u00E9s de um driver. O programa j\u00E1 traz tudo dentro dele (componente LibreHardwareMonitor + driver PawnIO assinado). Basta instalar o driver uma vez."), 8, 34, 450, 62);
            CheckBox cbAdv = Chk(p, Lang.T("Usar leitura avan\u00E7ada de sensores"), 20, 100, 420, 24,
                delegate { return AppSettings.UseSensors; },
                delegate(bool v) { AppSettings.UseSensors = v; if (v) hud.Mon.RestartSensors(); else hud.Mon.StopSensors(); }, false);

            sensorStatus = Lbl(p, hud.Mon.SensorStatus(), 8, 134, 450, 80);
            sensorStatus.BorderStyle = BorderStyle.FixedSingle;

            Button inst = new GamerButton(); inst.Text = Lang.T("Instalar driver de sensores"); inst.SetBounds(8, 226, 210, 30);
            inst.Click += delegate
            {
                if (AppSettings.AntiCheat) { MessageBox.Show(this, Lang.T("O modo compat\u00EDvel com anti-cheat est\u00E1 ativo. Desative-o (mais abaixo) para instalar o driver."), Lang.T("Driver de sensores"), MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
                if (MessageBox.Show(this, Lang.T("Instalar o driver PawnIO agora?\n\nEle j\u00E1 est\u00E1 dentro do programa. Pode ser desinstalado aqui mesmo."),
                    Lang.T("Driver de sensores"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                    hud.InstallSensorDriver();
            };
            Button un = new GamerButton(); un.Text = Lang.T("Desinstalar driver"); un.SetBounds(226, 226, 170, 30);
            un.Click += delegate
            {
                if (MessageBox.Show(this, Lang.T("Desinstalar o driver PawnIO? A temperatura da CPU e o controle das ventoinhas da placa-m\u00E3e deixam de funcionar."),
                    Lang.T("Driver de sensores"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                    hud.UninstallSensorDriver();
            };
            p.Controls.Add(inst); p.Controls.Add(un);

            Label warn = Lbl(p, Lang.T("Aten\u00E7\u00E3o: alguns jogos com anti-cheat r\u00EDgido podem n\u00E3o abrir com drivers de sensores instalados. Se isso acontecer, clique em Desinstalar driver."), 8, 270, 450, 50);
            warn.ForeColor = Theme.Warn;
            Lbl(p, Lang.T("Cr\u00E9ditos: LibreHardwareMonitor (MPL 2.0) e PawnIO. Detalhes no arquivo LICENCAS.txt."), 8, 322, 500, 36);

            // Modo compativel com anti-cheat
            int ay = 366;
            Section(p, Lang.T("Modo compat\u00EDvel com anti-cheat"), ref ay);
            Lbl(p, Lang.T("Para jogos com anti-cheat r\u00EDgido (FACEIT, Vanguard...): desinstala o driver, desliga a leitura avan\u00E7ada e a prioridade alta do jogo. ") +
                Lang.T("O HUD segue mostrando GPU NVIDIA, RAM, rede e FPS; ficam sem leitura a temperatura da CPU e as ventoinhas da placa-m\u00E3e."), 8, ay, 500, 62);
            ay += 66;
            GamerButton acBtn = new GamerButton(); acBtn.SetBounds(8, ay, 320, 34); p.Controls.Add(acBtn);
            Label acState = Lbl(p, "", 340, ay + 8, 170, 20); acState.Font = Fonts.SansSemi(9f);
            Action refreshAc = delegate
            {
                acBtn.Text = AppSettings.AntiCheat ? Lang.T("Desativar modo anti-cheat") : Lang.T("Ativar modo compat\u00EDvel com anti-cheat");
                acBtn.Primary = !AppSettings.AntiCheat;
                acState.Text = AppSettings.AntiCheat ? Lang.T("ativado") : Lang.T("desativado");
                acState.ForeColor = AppSettings.AntiCheat ? Theme.Accent : Theme.Dim;
                cbAdv.Enabled = !AppSettings.AntiCheat;
                if (AppSettings.AntiCheat) cbAdv.Checked = false;
                acBtn.Invalidate();
            };
            refreshAc();
            acBtn.Click += delegate
            {
                bool turnOn = !AppSettings.AntiCheat;
                string q = turnOn
                    ? Lang.T("Ativar o modo compat\u00EDvel com anti-cheat?\n\nIsso vai desinstalar o driver de sensores (PawnIO), desligar a leitura avan\u00E7ada e a prioridade alta do jogo. Voc\u00EA pode reverter aqui quando quiser.\n\nSe o jogo j\u00E1 estiver aberto, feche-o e abra de novo depois.")
                    : Lang.T("Desativar o modo anti-cheat?\n\nA leitura avan\u00E7ada volta e o driver de sensores ser\u00E1 instalado de novo. N\u00E3o fa\u00E7a isso com um jogo de anti-cheat r\u00EDgido aberto.");
                if (MessageBox.Show(this, q, Lang.T("Modo anti-cheat"), MessageBoxButtons.YesNo, turnOn ? MessageBoxIcon.Question : MessageBoxIcon.Warning) != DialogResult.Yes) return;
                ApplyBaselineChange(delegate
                {
                    AppSettings.AntiCheat = turnOn;
                    if (turnOn) { AppSettings.UseSensors = false; AppSettings.GmPriority = false; AppSettings.GmBoardFans = false; }
                    else { AppSettings.UseSensors = true; AppSettings.GmBoardFans = true; }
                });
                foreach (Action a in refreshers) a();
                refreshAc();
                hud.SetAntiCheatMode(turnOn);
            };

            p.AutoScroll = true; p.AutoScrollMinSize = new Size(0, ay + 10);

            sensorTimer = new System.Windows.Forms.Timer();
            sensorTimer.Interval = 1000;
            sensorTimer.Tick += delegate { sensorStatus.Text = hud.Mon.SensorStatus(); refreshAc(); };
            sensorTimer.Start();
        }

        // ── Atalhos de teclado (secao da aba Geral) ──
        Label hkStatus;

        void BuildHotkeys(Panel p, ref int oy)
        {
            Section(p, Lang.T("Atalhos de teclado (funcionam com o jogo aberto)"), ref oy);
            Lbl(p, Lang.T("Clique na caixa e pressione a combina\u00E7\u00E3o (Ctrl, Alt ou Shift + uma tecla). Para apagar, use o bot\u00E3o Limpar."), 8, oy, 450, 38);
            string[] names = new string[] { Lang.T("Ligar/desligar Modo Gamer"), Lang.T("Limpar mem\u00F3ria RAM"), Lang.T("Mostrar/ocultar o HUD"), Lang.T("Barra compacta / janela completa"), Lang.T("M\u00E9dia e 1% low do FPS (ligar/desligar)") };
            int y = oy + 52;
            for (int i = 0; i < names.Length; i++)
            {
                int idx = i;
                Lbl(p, names[i], 8, y + 4, 236, 32);
                HotkeyBox hb = new HotkeyBox();
                hb.SetBounds(250, y, 170, 24);
                hb.SetKey(AppSettings.HkMods[i], AppSettings.HkKeys[i]);
                hb.Changed += delegate
                {
                    AppSettings.HkMods[idx] = hb.Mods; AppSettings.HkKeys[idx] = hb.Vk;
                    hud.RegisterHotkeys();
                    hkStatus.Text = hud.HotkeyStatus;
                };
                refreshers.Add(delegate { hb.SetKey(AppSettings.HkMods[idx], AppSettings.HkKeys[idx]); });
                p.Controls.Add(hb);

                Button clr = new GamerButton(); clr.Text = Lang.T("Limpar"); clr.SetBounds(428, y - 1, 64, 26);
                clr.Click += delegate { hb.SetKey(0, 0); AppSettings.HkMods[idx] = 0; AppSettings.HkKeys[idx] = 0; hud.RegisterHotkeys(); hkStatus.Text = hud.HotkeyStatus; };
                p.Controls.Add(clr);
                y += 40;
            }
            hkStatus = Lbl(p, hud.HotkeyStatus, 8, y + 6, 450, 44);
            hkStatus.ForeColor = Theme.Danger;
            Lbl(p, Lang.T("Dica: evite combina\u00E7\u00F5es que o jogo j\u00E1 usa. O atalho funciona mesmo com o HUD oculto."), 8, y + 56, 450, 36);
            oy = y + 100;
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
            Text = Lang.T("Programas para fechar");
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = true;
            Font = new Font(Lang.T("Segoe UI"), 9);
            ClientSize = new Size(640, 520);
            MinimizeBox = false; MaximizeBox = false;
            FormBorderStyle = FormBorderStyle.FixedDialog;

            Label top = new Label();
            top.Text = Lang.T("Marque os programas que voc\u00EA quer fechar. Janelas abertas recebem um pedido de fechamento (salve seu trabalho antes).");
            top.SetBounds(10, 8, 620, 36);
            Controls.Add(top);

            lv = new ListView();
            lv.View = View.Details; lv.CheckBoxes = true; lv.FullRowSelect = true; lv.GridLines = true;
            lv.Columns.Add(Lang.T("Programa"), 150); lv.Columns.Add(Lang.T("Janela"), 311); lv.Columns.Add("Qtd.", 45); lv.Columns.Add(Lang.T("Mem\u00F3ria (MB)"), 110);
            lv.SetBounds(10, 48, 620, 340);
            Controls.Add(lv);

            cbBg = new GamerCheck(); cbBg.Text = Lang.T("Mostrar tamb\u00E9m programas em segundo plano (sem janela). Ser\u00E3o encerrados \u00E0 for\u00E7a."); cbBg.SetBounds(10, 394, 620, 22);
            cbBg.CheckedChanged += delegate { Reload(); };
            Controls.Add(cbBg);
            cbForce = new GamerCheck(); cbForce.Text = Lang.T("For\u00E7ar o fechamento dos que n\u00E3o responderem (pode perder dados n\u00E3o salvos)"); cbForce.SetBounds(10, 418, 620, 22);
            Controls.Add(cbForce);

            Button refresh = new GamerButton(); refresh.Text = Lang.T("Atualizar"); refresh.SetBounds(10, 456, 90, 30);
            refresh.Click += delegate { Reload(); };
            Button closeNow = new GamerButton(); closeNow.Text = Lang.T("Fechar selecionados agora"); closeNow.SetBounds(108, 456, 180, 30);
            closeNow.Click += delegate { CloseSelected(); };
            Button save = new GamerButton(); save.Text = Lang.T("Salvar sele\u00E7\u00E3o"); save.SetBounds(296, 456, 120, 30);
            save.Click += delegate { SaveSelection(); };
            Button close = new GamerButton(); close.Text = Lang.T("Fechar janela"); close.SetBounds(520, 456, 110, 30);
            close.Click += delegate { Close(); };
            Controls.Add(refresh); Controls.Add(closeNow); Controls.Add(save); Controls.Add(close);

            Theme.Apply(this);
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
                    li.SubItems.Add(p.HasWindow ? p.Title : Lang.T("(segundo plano)"));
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
                    li.SubItems.Add(Lang.T("(n\u00E3o est\u00E1 aberto agora)"));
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
            MessageBox.Show(this, Lang.T("Sele\u00E7\u00E3o salva (") + AppSettings.CloseList.Count + Lang.T(" programa(s)).\nEla ser\u00E1 usada pelo Modo Gamer se a op\u00E7\u00E3o estiver marcada."),
                Lang.T("Programas"), MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        void CloseSelected()
        {
            List<string> names = Checked();
            if (names.Count == 0) { MessageBox.Show(this, Lang.T("Nenhum programa marcado."), "Programas"); return; }
            if (MessageBox.Show(this, Lang.T("Fechar ") + names.Count + Lang.T(" programa(s) agora?\nDados n\u00E3o salvos podem ser perdidos."),
                "Confirmar", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            Cursor = Cursors.WaitCursor;
            string result;
            try { result = ProgramTools.CloseNames(names, cbForce.Checked, 0); }
            finally { Cursor = Cursors.Default; }
            Reload();
            MessageBox.Show(this, result, Lang.T("Programas"), MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    static class Program
    {
        [STAThread]
        static void Main()
        {
            AppDomain.CurrentDomain.UnhandledException += delegate(object o, UnhandledExceptionEventArgs a)
            {
                Log.Write("ERRO NAO TRATADO: " + a.ExceptionObject); CrashReport.Save(a.ExceptionObject);
                try { MessageBox.Show(Lang.T("O BMonitor HUD encontrou um erro e precisa fechar.\n\nDetalhes salvos em BMonitorHUD.log\n\n") + a.ExceptionObject, Lang.T("BMonitor HUD"), MessageBoxButtons.OK, MessageBoxIcon.Error); } catch { }
            };

            bool created;
            Mutex mx = new Mutex(true, "Local\\BMonitorHUD_Instance", out created);
            EventWaitHandle showEv = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\BMonitorHUD_Show");

            if (!created)
            {
                string[] cl0 = Environment.GetCommandLineArgs();
                if (cl0.Length > 1 && cl0[1] == "--desinstalar")
                {
                    MessageBox.Show(Lang.T("O BMonitor HUD est\u00E1 aberto. Feche-o (\u00EDcone da bandeja > Sair) e tente desinstalar de novo."), Lang.T("Desinstalar"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                // Já existe uma cópia aberta: pede para ela aparecer, em vez de fechar em silêncio.
                Log.Write("Segunda tentativa de abrir: pedindo para a janela existente aparecer.");
                try { showEv.Set(); } catch { }
                return;
            }

            try
            {
                Log.Write("Iniciando. Windows " + Environment.OSVersion.Version + ", .NET " + Environment.Version);
                try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
                Legacy.MigrateSettings();   // leva as configuracoes do nome antigo (PCMonitorHUD.ini) para BMonitorHUD.ini
                AppSettings.Load();
                GameMode.RecoverPower();
                ServiceTools.RecoverStopped();
                System.Threading.ThreadPool.QueueUserWorkItem(delegate { Shield.Recover(); });
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Legacy.MigrateSystem();     // tarefa de inicializacao antiga e versao antiga aberta
                string[] cl = Environment.GetCommandLineArgs();
                if (cl.Length > 1 && cl[1] == "--desinstalar") { if (Installer.IsInstalled) Installer.Uninstall(null); return; }
                if (Installer.ShouldOffer && Installer.OfferInstall(null, false)) return;   // primeira abertura: instala e reabre
                Application.ThreadException += delegate(object o, System.Threading.ThreadExceptionEventArgs a)
                {
                    Log.Write("Erro na interface: " + a.Exception);
                };

                HudForm form = new HudForm();
                try { CrashReport.OfferOnStart(null); } catch { }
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
                MessageBox.Show(Lang.T("Erro ao iniciar:\n") + ex.Message + Lang.T("\n\nDetalhes em BMonitorHUD.log"), Lang.T("BMonitor HUD"), MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally { GC.KeepAlive(mx); }
        }
    }
}
