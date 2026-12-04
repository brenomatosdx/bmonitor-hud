using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PCMonitor
{
    // ══════════════════════════════════════════════════════════════════════════
    //  Correcoes rapidas: ajustes simples do Windows e do programa, aplicados com um clique e com como desfazer
    // ══════════════════════════════════════════════════════════════════════════
    public class Fix
    {
        public string Id = "", Title = "", Detail = "", Button = "";
        public Func<bool> Needed;
        public Func<string> Apply, Undo;      // Undo == null: nao tem como desfazer
        public bool Manual;                   // abre uma tela em vez de mudar sozinho
    }

    public static class QuickFixes
    {
        const string GameBarKey = @"Software\Microsoft\GameBar", StoreKey = @"System\GameConfigStore", DvrKey = @"Software\Microsoft\Windows\CurrentVersion\GameDVR";
        public const string SaverGuid = "a1841308-3541-4fab-bc81-f71556f20b4a", BalancedGuid = "381b4222-f694-41f0-9685-ff5bb260df2e";
        static Dictionary<string, string> undo;   // id -> valor antigo (guardado em disco para poder desfazer depois)
        public static string TestDir;             // so para testes

        static string UndoFile()
        {
            string d = TestDir ?? AppData.Dir;
            Directory.CreateDirectory(d);
            return Path.Combine(d, "correcoes.txt");
        }
        static void LoadUndo()
        {
            undo = new Dictionary<string, string>();
            try { if (File.Exists(UndoFile())) foreach (string l in File.ReadAllLines(UndoFile(), Encoding.UTF8)) { int i = l.IndexOf('='); if (i > 0) undo[l.Substring(0, i)] = l.Substring(i + 1); } } catch { }
        }
        static void SaveUndo() { try { List<string> l = new List<string>(); foreach (KeyValuePair<string, string> kv in undo) l.Add(kv.Key + "=" + kv.Value); File.WriteAllLines(UndoFile(), l.ToArray(), Encoding.UTF8); } catch { } }
        public static void Reset() { undo = null; }
        public static bool Applied(string id) { if (undo == null) LoadUndo(); return undo.ContainsKey(id); }

        static int RegInt(string key, string name, int def)
        {
            try { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(key)) { object o = k == null ? null : k.GetValue(name); return o == null ? def : Convert.ToInt32(o); } }
            catch { return def; }
        }
        static bool RegSet(string key, string name, int v)
        {
            try { using (RegistryKey k = Registry.CurrentUser.CreateSubKey(key)) { k.SetValue(name, v, RegistryValueKind.DWord); return true; } }
            catch { return false; }
        }

        static string Power(string args)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("powercfg", args); psi.UseShellExecute = false; psi.CreateNoWindow = true; psi.RedirectStandardOutput = true;
                using (Process p = Process.Start(psi)) { string o = p.StandardOutput.ReadToEnd(); p.WaitForExit(8000); return o; }
            }
            catch { return ""; }
        }
        public static string ActivePlan() { Match m = Regex.Match(Power("/getactivescheme"), "[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}"); return m.Success ? m.Value.ToLowerInvariant() : ""; }

        static string Pair(int a, int b) { return a + "," + b; }
        static void Split2(string s, out int a, out int b) { a = 0; b = 0; try { string[] p = s.Split(','); a = int.Parse(p[0]); if (p.Length > 1) b = int.Parse(p[1]); } catch { } }

        // Lista as correcoes que fazem sentido agora (mais as que ja foram aplicadas e podem ser desfeitas)
        public static List<Fix> Build()
        {
            if (undo == null) LoadUndo();
            List<Fix> l = new List<Fix>();

            Fix gm = new Fix(); gm.Id = "gamemode"; gm.Title = Lang.T("Ligar o Modo de Jogo do Windows"); gm.Button = Lang.T("Ligar");
            gm.Detail = Lang.T("Desligado: o Windows não prioriza o jogo nem evita atualizações durante a partida.");
            gm.Needed = delegate { return RegInt(GameBarKey, "AutoGameModeEnabled", 1) == 0; };
            gm.Apply = delegate { undo["gamemode"] = Pair(RegInt(GameBarKey, "AutoGameModeEnabled", 1), RegInt(GameBarKey, "AllowAutoGameMode", 1)); RegSet(GameBarKey, "AutoGameModeEnabled", 1); RegSet(GameBarKey, "AllowAutoGameMode", 1); SaveUndo(); return Lang.T("Modo de Jogo ligado."); };
            gm.Undo = delegate { int a, b; Split2(undo["gamemode"], out a, out b); RegSet(GameBarKey, "AutoGameModeEnabled", a); RegSet(GameBarKey, "AllowAutoGameMode", b); undo.Remove("gamemode"); SaveUndo(); return Lang.T("Modo de Jogo voltou ao que era."); };
            l.Add(gm);

            Fix dvr = new Fix(); dvr.Id = "dvr"; dvr.Title = Lang.T("Desligar a gravação de tela em segundo plano"); dvr.Button = Lang.T("Desligar");
            dvr.Detail = Lang.T("Ligada: o Xbox Game Bar grava o jogo o tempo todo e pode custar FPS.");
            dvr.Needed = delegate { return RegInt(StoreKey, "GameDVR_Enabled", 0) != 0 || RegInt(DvrKey, "AppCaptureEnabled", 0) != 0; };
            dvr.Apply = delegate { undo["dvr"] = Pair(RegInt(StoreKey, "GameDVR_Enabled", 0), RegInt(DvrKey, "AppCaptureEnabled", 0)); RegSet(StoreKey, "GameDVR_Enabled", 0); RegSet(DvrKey, "AppCaptureEnabled", 0); SaveUndo(); return Lang.T("Gravação em segundo plano desligada."); };
            dvr.Undo = delegate { int a, b; Split2(undo["dvr"], out a, out b); RegSet(StoreKey, "GameDVR_Enabled", a); RegSet(DvrKey, "AppCaptureEnabled", b); undo.Remove("dvr"); SaveUndo(); return Lang.T("Gravação em segundo plano voltou ao que era."); };
            l.Add(dvr);

            Fix pw = new Fix(); pw.Id = "power"; pw.Title = Lang.T("Sair do plano de energia Economia de energia"); pw.Button = Lang.T("Usar Equilibrado");
            pw.Detail = Lang.T("O plano Economia de energia reduz o desempenho. O Equilibrado já resolve; o Modo Gamer usa Alto desempenho só durante o jogo.");
            pw.Needed = delegate { return ActivePlan() == SaverGuid; };
            pw.Apply = delegate { undo["power"] = ActivePlan(); Power("/setactive " + BalancedGuid); SaveUndo(); return Lang.T("Plano de energia trocado para Equilibrado."); };
            pw.Undo = delegate { string g = undo["power"]; if (Regex.IsMatch(g, "^[0-9a-f-]{36}$")) Power("/setactive " + g); undo.Remove("power"); SaveUndo(); return Lang.T("Plano de energia anterior restaurado."); };
            l.Add(pw);

            Fix bg = new Fix(); bg.Id = "bgprio"; bg.Title = Lang.T("Baixar a prioridade dos programas pesados ao ligar o Modo Gamer"); bg.Button = Lang.T("Ligar");
            bg.Detail = Lang.T("Desligado: programas em segundo plano continuam disputando a CPU com o jogo.");
            bg.Needed = delegate { return !AppSettings.GmBackground; };
            bg.Apply = delegate { undo["bgprio"] = "0"; AppSettings.GmBackground = true; AppSettings.Save(); SaveUndo(); return Lang.T("Opção ligada."); };
            bg.Undo = delegate { AppSettings.GmBackground = false; AppSettings.Save(); undo.Remove("bgprio"); SaveUndo(); return Lang.T("Opção desligada."); };
            l.Add(bg);

            Fix al = new Fix(); al.Id = "alerts"; al.Title = Lang.T("Ligar os alertas durante o jogo"); al.Button = Lang.T("Ligar");
            al.Detail = Lang.T("Desligados: você não é avisado de calor, memória cheia, ping alto ou travadas.");
            al.Needed = delegate { return !AppSettings.AlertsOn; };
            al.Apply = delegate { undo["alerts"] = "0"; AppSettings.AlertsOn = true; AppSettings.Save(); SaveUndo(); return Lang.T("Alertas ligados."); };
            al.Undo = delegate { AppSettings.AlertsOn = false; AppSettings.Save(); undo.Remove("alerts"); SaveUndo(); return Lang.T("Alertas desligados."); };
            l.Add(al);

            long tmp = 0; try { tmp = TempCleaner.Scan(); } catch { }
            Fix tf = new Fix(); tf.Id = "temp"; tf.Title = string.Format(Lang.T("Limpar arquivos temporários ({0} MB)"), tmp / 1048576L); tf.Button = Lang.T("Limpar");
            tf.Detail = Lang.T("Arquivos antigos da pasta Temp. Apagar é seguro, mas não dá para desfazer.");
            tf.Needed = delegate { return tmp > 300L * 1048576; };
            tf.Apply = delegate { long freed = TempCleaner.Clean(); return string.Format(Lang.T("Liberados cerca de {0} MB."), freed / 1048576L); };
            l.Add(tf);

            int startN = 0; try { foreach (StartItem s in StartupTools.List()) if (s.Enabled) startN++; } catch { }
            Fix st = new Fix(); st.Id = "startup"; st.Manual = true; st.Button = Lang.T("Escolher..."); st.Title = string.Format(Lang.T("{0} programas iniciam com o Windows"), startN);
            st.Detail = Lang.T("Muitos programas na inicialização consomem memória e CPU o tempo todo. Você escolhe quais desativar.");
            st.Needed = delegate { return startN > 10; };
            st.Apply = delegate { using (StartupForm f = new StartupForm()) f.ShowDialog(); return ""; };
            l.Add(st);

            // por jogo: o Modo Gamer deu mais FPS nas partidas gravadas, mas nao liga sozinho
            try
            {
                Dictionary<string, List<SessionInfo>> by = new Dictionary<string, List<SessionInfo>>();
                foreach (SessionInfo s in SessionStore.Load()) { List<SessionInfo> x; if (!by.TryGetValue(s.Name.ToLowerInvariant(), out x)) { x = new List<SessionInfo>(); by[s.Name.ToLowerInvariant()] = x; } if (x.Count < 10) x.Add(s); }
                foreach (KeyValuePair<string, List<SessionInfo>> kv in by)
                {
                    double fg = 0, fn = 0; int ng = 0, nn = 0;
                    foreach (SessionInfo s in kv.Value) { if (s.GameMode) { fg += s.AvgFps; ng++; } else { fn += s.AvgFps; nn++; } }
                    if (ng < 2 || nn < 2) continue;
                    double gain = (fg / ng - fn / nn) * 100 / (fn / nn);
                    string game = kv.Key; string id = "game:" + game;
                    bool already = AppSettings.GmAuto && AppSettings.GameList.Contains(game);
                    if (gain < 5 && !Applied(id)) continue;
                    Fix gf = new Fix(); gf.Id = id; gf.Button = Lang.T("Ligar sozinho");
                    gf.Title = string.Format(Lang.T("Ligar o Modo Gamer sozinho em {0}"), game);
                    gf.Detail = string.Format(Lang.T("Nas suas partidas, o FPS médio é {0}% maior com o Modo Gamer. Hoje ele não liga sozinho neste jogo."), ((int)gain).ToString());
                    gf.Needed = delegate { return !already; };
                    gf.Apply = delegate
                    {
                        undo[id] = (AppSettings.GmAuto ? "1" : "0") + "," + (AppSettings.GameList.Contains(game) ? "1" : "0");
                        if (!AppSettings.GameList.Contains(game)) { List<string> gl = new List<string>(AppSettings.GameList); gl.Add(game); AppSettings.GameList = gl; }
                        AppSettings.GmAuto = true; AppSettings.Save(); SaveUndo(); return string.Format(Lang.T("O Modo Gamer vai ligar sozinho em {0}."), game);
                    };
                    gf.Undo = delegate
                    {
                        int a, b; Split2(undo[id], out a, out b);
                        AppSettings.GmAuto = a == 1;
                        if (b == 0) { List<string> gl = new List<string>(AppSettings.GameList); gl.Remove(game); AppSettings.GameList = gl; }
                        AppSettings.Save(); undo.Remove(id); SaveUndo(); return Lang.T("Desfeito.");
                    };
                    l.Add(gf);
                }
            }
            catch { }
            return l;
        }
    }

    public class QuickFixForm : Form
    {
        Panel box; Label status;

        public QuickFixForm()
        {
            Text = Lang.T("Correções rápidas"); StartPosition = FormStartPosition.CenterScreen; ShowInTaskbar = true;
            Font = new Font("Segoe UI", 9); ClientSize = new Size(680, 560); MinimizeBox = false; MaximizeBox = false; FormBorderStyle = FormBorderStyle.FixedDialog;
            Label top = new Label(); top.Text = Lang.T("Ajustes simples que costumam ajudar nos jogos. Cada um muda só uma configuração e quase todos têm o botão Desfazer. Nada é aplicado sem o seu clique.");
            top.SetBounds(10, 8, 660, 36); Controls.Add(top);
            box = new Panel(); box.SetBounds(10, 48, 660, 420); box.AutoScroll = true; Controls.Add(box);
            status = new Label(); status.SetBounds(10, 474, 660, 22); status.ForeColor = Theme.Dim; Controls.Add(status);
            Button all = new GamerButton(); all.Text = Lang.T("Aplicar todas as sugeridas"); all.SetBounds(10, 510, 220, 34); all.Click += delegate { ApplyAll(); }; Controls.Add(all);
            Button close = new GamerButton(); close.Text = Lang.T("Fechar"); close.SetBounds(570, 510, 100, 34); close.Click += delegate { Close(); }; Controls.Add(close);
            Theme.Apply(this);
            Build();
        }

        void ApplyAll()
        {
            int n = 0; List<string> done = new List<string>();
            foreach (Fix f in QuickFixes.Build())
                if (f.Needed() && !f.Manual && !QuickFixes.Applied(f.Id) && f.Id != "temp")
                { try { f.Apply(); n++; } catch (Exception ex) { Log.Write("Correcao " + f.Id + ": " + ex.Message); } }
            status.Text = n == 0 ? Lang.T("Nada para aplicar.") : string.Format(Lang.T("{0} correção(ões) aplicada(s). Para limpar os temporários, use o botão da própria linha."), n);
            Build();
        }

        void Build()
        {
            box.SuspendLayout(); box.Controls.Clear();
            int y = 0, shown = 0;
            foreach (Fix f in QuickFixes.Build())
            {
                bool applied = QuickFixes.Applied(f.Id), needed = f.Needed();
                if (!needed && !applied) continue;
                shown++;
                Fix fx = f;
                StatusIcon ic = new StatusIcon(applied ? 0 : 1); ic.SetBounds(4, y, 28, 28); box.Controls.Add(ic);
                Label t = new Label(); t.Text = f.Title; t.Font = Fonts.SansSemi(9.5f); t.ForeColor = Theme.Text; t.SetBounds(36, y, 450, 20); box.Controls.Add(t);
                Label d = new Label(); d.Text = applied ? Lang.T("Aplicado.") : f.Detail; d.ForeColor = Theme.Dim; d.SetBounds(36, y + 20, 450, 36); box.Controls.Add(d);
                if (applied && f.Undo != null)
                {
                    Button b = new GamerButton(); b.Text = Lang.T("Desfazer"); b.SetBounds(500, y + 8, 140, 30);
                    b.Click += delegate { try { status.Text = fx.Undo(); } catch (Exception ex) { status.Text = ex.Message; } Build(); }; box.Controls.Add(b);
                }
                else if (!applied)
                {
                    Button b = new GamerButton(); b.Text = f.Button; b.SetBounds(500, y + 8, 140, 30);
                    b.Click += delegate { try { string r = fx.Apply(); if (r.Length > 0) status.Text = r; Changes.Add(Lang.T("Correção: ") + fx.Title, "qf"); } catch (Exception ex) { status.Text = ex.Message; } Build(); }; box.Controls.Add(b);
                }
                y += 62;
            }
            if (shown == 0)
            {
                Label ok = new Label(); ok.Text = Lang.T("Nenhuma correção necessária agora: as configurações que influenciam os jogos já estão boas."); ok.ForeColor = Theme.Text; ok.Font = Fonts.Sans(10f); ok.SetBounds(36, 16, 612, 40);
                StatusIcon oi = new StatusIcon(0); oi.SetBounds(4, 10, 28, 28); box.Controls.Add(oi); box.Controls.Add(ok);
            }
            box.ResumeLayout();
        }
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  Diagnostico de rede: roteador, internet, DNS e servidor do jogo
    // ══════════════════════════════════════════════════════════════════════════
    public class NetStats
    {
        public int Sent, Lost; public double Avg, Jitter, Max;
        public double Loss { get { return Sent > 0 ? Lost * 100.0 / Sent : 0; } }
    }

    public static class NetDoctor
    {
        public static NetStats PingStats(IPAddress ip, int count, int gapMs, Action<int> tick)
        {
            NetStats s = new NetStats(); List<double> t = new List<double>();
            using (Ping p = new Ping())
                for (int i = 0; i < count; i++)
                {
                    s.Sent++;
                    try { PingReply r = p.Send(ip, 1000); if (r.Status == IPStatus.Success) t.Add(r.RoundtripTime); else s.Lost++; }
                    catch { s.Lost++; }
                    if (tick != null) tick(i + 1);
                    Thread.Sleep(gapMs);
                }
            if (t.Count > 0)
            {
                double sum = 0, jit = 0; foreach (double v in t) { sum += v; if (v > s.Max) s.Max = v; }
                s.Avg = sum / t.Count;
                for (int i = 1; i < t.Count; i++) jit += Math.Abs(t[i] - t[i - 1]);
                s.Jitter = t.Count > 1 ? jit / (t.Count - 1) : 0;
            }
            return s;
        }

        // Interface ativa com roteador (gateway) IPv4: devolve o gateway e se e Wi-Fi
        public static IPAddress Gateway(out bool wifi, out string name)
        {
            wifi = false; name = "";
            try
            {
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback || ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    foreach (GatewayIPAddressInformation g in ni.GetIPProperties().GatewayAddresses)
                        if (g.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any))
                        { wifi = ni.NetworkInterfaceType == NetworkInterfaceType.Wireless80211; name = ni.Name; return g.Address; }
                }
            }
            catch { }
            return null;
        }

        // Qualidade do sinal do Wi-Fi em % (netsh); -1 se nao der para ler
        public static int WifiSignal()
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("netsh", "wlan show interfaces"); psi.UseShellExecute = false; psi.CreateNoWindow = true; psi.RedirectStandardOutput = true;
                using (Process p = Process.Start(psi))
                {
                    string o = p.StandardOutput.ReadToEnd(); p.WaitForExit(6000);
                    foreach (string line in o.Split('\n')) { Match m = Regex.Match(line, @"^\s*[A-Za-zÀ-ÿ]+\s*:\s*(\d{1,3})\s*%\s*$"); if (m.Success) return int.Parse(m.Groups[1].Value); }
                }
            }
            catch { }
            return -1;
        }

        // Tempo medio (ms) para resolver 3 nomes que nao estao no cache (pergunta de verdade ao servidor DNS)
        public static double DnsMs()
        {
            double sum = 0; int n = 0;
            for (int i = 0; i < 3; i++)
            {
                string host = Guid.NewGuid().ToString("N").Substring(0, 10) + ".example.com";
                Stopwatch sw = Stopwatch.StartNew();
                try { Dns.GetHostAddresses(host); } catch { }
                sw.Stop(); sum += sw.Elapsed.TotalMilliseconds; n++;
            }
            return n > 0 ? sum / n : 0;
        }

        // Velocidade de envio (upload) em Mbps: manda dados aleatorios ao teste publico da Cloudflare (sem conta, nada seu e enviado).
        // Comeca com 1 MB; se for rapido, repete com mais dados para medir melhor. -1 = nao deu para medir.
        public static double UploadMbps(Action<int> progress)
        {
            try
            {
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
                byte[] data = new byte[8 * 1024 * 1024]; new Random().NextBytes(data);
                double best = -1; int size = 1024 * 1024;
                for (int pass = 0; pass < 3; pass++)
                {
                    HttpWebRequest rq = (HttpWebRequest)WebRequest.Create("https://speed.cloudflare.com/__up");
                    rq.Method = "POST"; rq.ContentType = "text/plain"; rq.ContentLength = size; rq.Timeout = 20000; rq.ReadWriteTimeout = 20000; rq.AllowWriteStreamBuffering = false; rq.UserAgent = "BMonitorHUD";
                    Stopwatch sw = Stopwatch.StartNew();
                    using (Stream s = rq.GetRequestStream()) { s.Write(data, 0, size); }
                    using (WebResponse rs = rq.GetResponse()) { }
                    sw.Stop();
                    double sec = Math.Max(0.001, sw.Elapsed.TotalSeconds), mbps = size * 8.0 / sec / 1e6;
                    if (pass > 0 || mbps > best) best = mbps;
                    if (progress != null) progress(pass + 1);
                    if (sec >= 1.5 || size >= data.Length) break;
                    size = Math.Min(data.Length, sec < 0.4 ? size * 4 : size * 2);
                }
                return best;
            }
            catch { return -1; }
        }

        // Regras: de onde vem o problema (rede local, provedor, DNS, servidor do jogo)
        public static List<string> Analyze(bool wifi, int signal, NetStats gw, NetStats net, double dnsMs, NetStats game, string target)
        {
            List<string> l = new List<string>();
            bool localBad = gw != null && gw.Sent > 0 && (gw.Loss >= 2 || gw.Jitter >= 15 || gw.Avg >= 30);
            if (localBad)
            {
                l.Add(string.Format(Lang.T("Problema na rede local, entre o PC e o roteador (perda {0}%, variação {1} ms)."), gw.Loss.ToString("0"), gw.Jitter.ToString("0")));
                if (wifi && signal >= 0 && signal < 60) l.Add(string.Format(Lang.T("O sinal do Wi-Fi está fraco ({0}%). Aproxime-se do roteador ou use um cabo de rede."), signal));
                else if (wifi) l.Add(Lang.T("Você está no Wi-Fi: com cabo de rede a conexão costuma ficar bem mais estável."));
                else l.Add(Lang.T("Confira o cabo de rede e a porta do roteador, e reinicie o roteador."));
            }
            else if (net != null && net.Sent > 0 && (net.Loss >= 2 || net.Avg >= 100 || net.Jitter >= 20))
            {
                l.Add(string.Format(Lang.T("A rede local está boa, mas a internet apresenta problema (perda {0}%, ping {1} ms, variação {2} ms). O problema está além do seu roteador: provedor ou horário de pico."), net.Loss.ToString("0"), net.Avg.ToString("0"), net.Jitter.ToString("0")));
                l.Add(Lang.T("Reinicie o modem e o roteador. Se continuar, fale com o provedor."));
            }
            if (dnsMs >= 150) l.Add(string.Format(Lang.T("O DNS está lento ({0} ms). Troque o DNS do Windows para 1.1.1.1 ou 8.8.8.8 (Configurações > Rede > propriedades da conexão > servidor DNS)."), dnsMs.ToString("0")));
            if (game != null && game.Sent >= 10)
            {
                if (game.Loss >= 2 || game.Jitter >= 20) l.Add(string.Format(Lang.T("O servidor do jogo ({0}) tem perda de pacotes ou variação alta (perda {1}%, variação {2} ms)."), target, game.Loss.ToString("0"), game.Jitter.ToString("0")));
                else if (net != null && net.Sent > 0 && game.Avg - net.Avg >= 60) l.Add(string.Format(Lang.T("O servidor do jogo está bem mais longe que a internet em geral ({0} ms contra {1} ms). Escolha no jogo um servidor ou região mais próximo."), game.Avg.ToString("0"), net.Avg.ToString("0")));
            }
            if (l.Count == 0) l.Add(Lang.T("Rede boa: sem perda de pacotes e com ping e variação baixos."));
            return l;
        }
    }

    public class NetDoctorForm : Form
    {
        readonly Sampler m; TextBox result; Button go; ProgressBar bar; Label step; volatile bool running; CheckBox upChk;

        public NetDoctorForm(Sampler sampler)
        {
            m = sampler;
            Text = Lang.T("Diagnóstico de rede"); StartPosition = FormStartPosition.CenterScreen; ShowInTaskbar = true;
            Font = new Font("Segoe UI", 9); ClientSize = new Size(620, 500); MinimizeBox = false; MaximizeBox = false; FormBorderStyle = FormBorderStyle.FixedDialog;
            Label top = new Label(); top.Text = Lang.T("Mede o roteador, a internet, o DNS e o servidor do jogo (se houver um jogo aberto) e diz de onde vem o problema. Leva cerca de 40 segundos.");
            top.SetBounds(10, 8, 600, 38); Controls.Add(top);
            go = new GamerButton(); go.Text = Lang.T("Iniciar diagnóstico"); go.SetBounds(10, 52, 200, 34); go.Click += delegate { Start(); }; Controls.Add(go);
            upChk = new GamerCheck(); upChk.Text = Lang.T("Medir também o envio (upload)"); upChk.SetBounds(220, 58, 390, 24); Controls.Add(upChk);
            new ToolTip().SetToolTip(upChk, Lang.T("Envia alguns MB de dados aleatórios ao teste público da Cloudflare (sem conta; nada seu é enviado) e gasta um pouco da sua internet. Útil para quem faz live."));
            step = new Label(); step.SetBounds(220, 80, 390, 14); step.ForeColor = Theme.Dim; Controls.Add(step);
            bar = new ProgressBar(); bar.SetBounds(10, 96, 600, 14); bar.Maximum = 100; Controls.Add(bar);
            result = new TextBox(); result.Multiline = true; result.ReadOnly = true; result.ScrollBars = ScrollBars.Vertical; result.SetBounds(10, 120, 600, 330); Controls.Add(result);
            Button close = new GamerButton(); close.Text = Lang.T("Fechar"); close.SetBounds(510, 458, 100, 34); close.Click += delegate { Close(); }; Controls.Add(close);
            Theme.Apply(this);
        }

        void Ui(Action a) { try { if (!IsDisposed) BeginInvoke(a); } catch { } }
        void Append(string s) { Ui(delegate { result.AppendText(s + "\r\n"); }); }
        void Prog(int pct, string txt) { Ui(delegate { bar.Value = Math.Max(0, Math.Min(100, pct)); step.Text = txt; }); }

        static string Line(string name, NetStats s)
        {
            if (s == null || s.Sent == 0) return name + ": -";
            return string.Format(Lang.T("{0}: ping médio {1} ms, variação {2} ms, perda {3}% ({4} de {5})"), name, s.Avg.ToString("0"), s.Jitter.ToString("0"), s.Loss.ToString("0"), s.Lost, s.Sent);
        }

        void Start()
        {
            if (running) return;
            running = true; go.Enabled = false; result.Text = "";
            string gameTarget = m.PingIsGame ? m.PingTarget : ""; string host = AppSettings.PingHost; bool doUpload = upChk.Checked;
            Thread t = new Thread(delegate()
            {
                try
                {
                    bool wifi; string nic; IPAddress gwIp = NetDoctor.Gateway(out wifi, out nic);
                    int signal = wifi ? NetDoctor.WifiSignal() : -1;
                    Append(gwIp == null ? Lang.T("Conexão: sem roteador detectado (sem rede?)") : string.Format(Lang.T("Conexão: {0} ({1}){2}"), wifi ? "Wi-Fi" : Lang.T("cabo"), nic, signal >= 0 ? string.Format(Lang.T(", sinal {0}%"), signal) : ""));
                    NetStats gw = null, net = null, game = null; double dns = 0;
                    if (gwIp != null) { Prog(5, Lang.T("Testando o roteador...")); gw = NetDoctor.PingStats(gwIp, 20, 150, delegate(int i) { Prog(5 + i, Lang.T("Testando o roteador...")); }); Append(Line(Lang.T("Roteador"), gw)); }
                    IPAddress netIp; if (!IPAddress.TryParse("1.1.1.1", out netIp)) netIp = IPAddress.Loopback;
                    Prog(30, Lang.T("Testando a internet...")); net = NetDoctor.PingStats(netIp, 20, 150, delegate(int i) { Prog(30 + i, Lang.T("Testando a internet...")); }); Append(Line(Lang.T("Internet (1.1.1.1)"), net));
                    Prog(55, Lang.T("Testando o DNS...")); dns = NetDoctor.DnsMs(); Append(string.Format(Lang.T("DNS: {0} ms por consulta"), dns.ToString("0")));
                    IPAddress gIp;
                    if (gameTarget.Length > 0 && IPAddress.TryParse(gameTarget, out gIp)) { Prog(65, Lang.T("Testando o servidor do jogo...")); game = NetDoctor.PingStats(gIp, 20, 150, delegate(int i) { Prog(65 + i, Lang.T("Testando o servidor do jogo...")); }); Append(Line(Lang.T("Servidor do jogo"), game)); }
                    else Append(Lang.T("Servidor do jogo: nenhum jogo detectado agora (abra o jogo e repita para testar o servidor dele)."));
                    double up = -2;
                    if (doUpload)
                    {
                        Prog(80, Lang.T("Testando a velocidade de envio (upload)..."));
                        up = NetDoctor.UploadMbps(delegate(int i) { Prog(80 + i * 5, Lang.T("Testando a velocidade de envio (upload)...")); });
                        Append(up >= 0 ? string.Format(Lang.T("Velocidade de envio (upload): {0} Mbps"), up.ToString("0.0")) : Lang.T("Velocidade de envio (upload): não foi possível medir (sem acesso ao teste)."));
                    }
                    Append("");
                    if (wifi)
                    {
                        Prog(95, Lang.T("Analisando o Wi-Fi..."));
                        List<string> wl = new List<string>(); try { wl = WifiScan.Analyze(WifiScan.Interfaces(), WifiScan.Networks()); } catch { }
                        if (wl.Count > 0) { Append(Lang.T("WI-FI:")); foreach (string s in wl) Append("• " + s); Append(""); }
                    }
                    Append(Lang.T("DIAGNÓSTICO:"));
                    foreach (string s in NetDoctor.Analyze(wifi, signal, gw, net, dns, game, AppSettings.Hide(gameTarget))) Append("• " + s);
                    if (up >= 0 && up < 5) Append("• " + string.Format(Lang.T("O envio está lento ({0} Mbps). Para transmitir (live) ou enviar vídeos, o ideal é pelo menos 5 a 10 Mbps; feche programas que estejam enviando arquivos (nuvem, backup) e confira o plano do provedor."), up.ToString("0.0")));
                    Prog(100, Lang.T("Concluído."));
                }
                catch (Exception ex) { Append(Lang.T("Erro no diagnóstico: ") + ex.Message); }
                finally { running = false; Ui(delegate { go.Enabled = true; }); }
            });
            t.IsBackground = true; t.Start();
        }
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  Modo benchmark: grava um trecho fixo do jogo e guarda o resultado para comparar
    // ══════════════════════════════════════════════════════════════════════════
    public class BenchResult
    {
        public DateTime When; public string Game = "", Label = "";
        public int Secs, Avg, Low1, MinFps, Cpu, Gpu, CpuTemp, GpuTemp, Stutters; public Limit Main;

        public string Line()
        {
            return string.Join(";", new string[] { When.ToString("yyyy-MM-dd HH:mm:ss"), Game.Replace(';', ' '), Label.Replace(';', ' ').Replace('\r', ' ').Replace('\n', ' '), Secs.ToString(), Avg.ToString(), Low1.ToString(), MinFps.ToString(), Cpu.ToString(), Gpu.ToString(), CpuTemp.ToString(), GpuTemp.ToString(), Stutters.ToString(), ((int)Main).ToString() });
        }
        public static BenchResult Parse(string line)
        {
            try
            {
                string[] f = line.Split(';'); if (f.Length < 13) return null;
                BenchResult r = new BenchResult();
                r.When = DateTime.ParseExact(f[0], "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture); r.Game = f[1]; r.Label = f[2];
                r.Secs = int.Parse(f[3]); r.Avg = int.Parse(f[4]); r.Low1 = int.Parse(f[5]); r.MinFps = int.Parse(f[6]); r.Cpu = int.Parse(f[7]); r.Gpu = int.Parse(f[8]);
                r.CpuTemp = int.Parse(f[9]); r.GpuTemp = int.Parse(f[10]); r.Stutters = int.Parse(f[11]); r.Main = (Limit)int.Parse(f[12]);
                return r;
            }
            catch { return null; }
        }

        public static string TestDir;
        static string FilePath() { string d = TestDir ?? AppData.Dir; Directory.CreateDirectory(d); return Path.Combine(d, "benchmarks.csv"); }
        public static void Save(BenchResult r) { File.AppendAllText(FilePath(), r.Line() + "\r\n", Encoding.UTF8); }
        public static List<BenchResult> Load()
        {
            List<BenchResult> l = new List<BenchResult>();
            try { if (File.Exists(FilePath())) foreach (string s in File.ReadAllLines(FilePath(), Encoding.UTF8)) { BenchResult r = Parse(s); if (r != null) l.Add(r); } } catch { }
            l.Sort(delegate(BenchResult a, BenchResult b) { return b.When.CompareTo(a.When); });
            return l;
        }

        // Calcula o resultado a partir das amostras de 1 por segundo (fps, cpu, gpu, temp cpu, temp gpu, travadas, limite)
        public static BenchResult FromSamples(string game, string label, List<int[]> s, int avgOverride, int lowOverride)
        {
            BenchResult r = new BenchResult(); r.When = DateTime.Now; r.Game = game; r.Label = label; r.Secs = s.Count;
            if (s.Count == 0) return r;
            long sf = 0, sc = 0, sg = 0; List<int> fps = new List<int>(); int[] cnt = new int[7]; r.MinFps = int.MaxValue;
            foreach (int[] x in s)
            {
                sf += x[0]; sc += x[1]; sg += x[2]; fps.Add(x[0]); if (x[0] < r.MinFps) r.MinFps = x[0];
                if (x[3] > r.CpuTemp) r.CpuTemp = x[3]; if (x[4] > r.GpuTemp) r.GpuTemp = x[4]; r.Stutters += x[5]; cnt[Math.Max(0, Math.Min(6, x[6]))]++;
            }
            fps.Sort();
            r.Avg = avgOverride > 0 ? avgOverride : (int)(sf / s.Count);
            r.Low1 = lowOverride > 0 ? lowOverride : fps[Math.Max(0, (int)(fps.Count * 0.01))];
            r.Cpu = (int)(sc / s.Count); r.Gpu = (int)(sg / s.Count);
            int best = 0; for (int i = 1; i < 7; i++) if (cnt[i] > cnt[best]) best = i;
            r.Main = best != 0 && cnt[best] * 100 >= s.Count * 15 ? (Limit)best : Limit.None;
            return r;
        }

        static string Delta(double a, double b, string unit, bool higherIsBetter)
        {
            double d = b - a; string pct = a > 0 ? " (" + (d >= 0 ? "+" : "") + (d * 100 / a).ToString("0", CultureInfo.InvariantCulture) + "%)" : "";
            string mark = Math.Abs(d) < Math.Max(1.5, a * 0.02) ? "=" : ((d > 0) == higherIsBetter ? Lang.T("melhor") : Lang.T("pior"));
            return a.ToString("0") + " → " + b.ToString("0") + unit + pct + "  [" + mark + "]";
        }

        public string Report()
        {
            StringBuilder b = new StringBuilder();
            b.AppendLine(string.Format(Lang.T("Benchmark: {0}{1} – {2}, {3} s"), Game, Label.Length > 0 ? " (" + Label + ")" : "", When.ToString("dd/MM/yyyy HH:mm"), Secs));
            b.AppendLine(string.Format(Lang.T("FPS médio {0}  ·  1% low {1}  ·  mínimo {2}"), Avg, Low1, MinFps));
            b.AppendLine(string.Format(Lang.T("CPU média {0}%  ·  GPU média {1}%  ·  temp. máx. CPU {2} °C, GPU {3} °C"), Cpu, Gpu, CpuTemp, GpuTemp));
            b.AppendLine(string.Format(Lang.T("Travadas: {0} ({1} por minuto)  ·  limitou: {2}"), Stutters, (Secs > 0 ? Stutters * 60.0 / Secs : 0).ToString("0.0"), LimitText.Long(Main)));
            return b.ToString().TrimEnd();
        }

        public static string Compare(BenchResult a, BenchResult b)   // a = antes, b = depois
        {
            StringBuilder s = new StringBuilder();
            s.AppendLine(string.Format(Lang.T("ANTES:  {0} {1}, {2}"), a.Game, a.Label.Length > 0 ? "(" + a.Label + ")" : "", a.When.ToString("dd/MM HH:mm")));
            s.AppendLine(string.Format(Lang.T("DEPOIS: {0} {1}, {2}"), b.Game, b.Label.Length > 0 ? "(" + b.Label + ")" : "", b.When.ToString("dd/MM HH:mm")));
            s.AppendLine();
            s.AppendLine(Lang.T("FPS médio:  ") + Delta(a.Avg, b.Avg, "", true));
            s.AppendLine(Lang.T("1% low:      ") + Delta(a.Low1, b.Low1, "", true));
            s.AppendLine(Lang.T("FPS mínimo: ") + Delta(a.MinFps, b.MinFps, "", true));
            s.AppendLine(Lang.T("Travadas/min: ") + Delta(a.Secs > 0 ? a.Stutters * 60.0 / a.Secs : 0, b.Secs > 0 ? b.Stutters * 60.0 / b.Secs : 0, "", false));
            s.AppendLine(Lang.T("Temp. CPU:    ") + Delta(a.CpuTemp, b.CpuTemp, " °C", false));
            s.AppendLine(Lang.T("Temp. GPU:    ") + Delta(a.GpuTemp, b.GpuTemp, " °C", false));
            double d = a.Avg > 0 ? (b.Avg - a.Avg) * 100.0 / a.Avg : 0;
            s.Append(Lang.T("Resumo: ") + (Math.Abs(d) < 3 ? Lang.T("FPS praticamente igual (diferença menor que 3%, pode ser só variação da cena).") : (d > 0 ? string.Format(Lang.T("FPS médio subiu {0}%."), d.ToString("0")) : string.Format(Lang.T("FPS médio caiu {0}%."), (-d).ToString("0")))));
            if (!string.Equals(a.Game, b.Game, StringComparison.OrdinalIgnoreCase)) s.Append("\r\n" + Lang.T("Atenção: são jogos diferentes, a comparação não é justa."));
            return s.ToString();
        }
    }

    public class BenchmarkForm : Form
    {
        readonly Sampler m; readonly Action<bool> setStats;
        TextBox label, result; ComboBox dur; Button go; ListView lv; Label info;
        System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer();
        int phase, count, total, lostSecs; List<int[]> samples = new List<int[]>(); string game = ""; bool prevStats;
        List<BenchResult> all = new List<BenchResult>();

        public BenchmarkForm(Sampler sampler, Action<bool> setStatsOnOff)
        {
            m = sampler; setStats = setStatsOnOff;
            Text = Lang.T("Modo benchmark"); StartPosition = FormStartPosition.CenterScreen; ShowInTaskbar = true;
            Font = new Font("Segoe UI", 9); ClientSize = new Size(680, 600); MinimizeBox = false; MaximizeBox = false; FormBorderStyle = FormBorderStyle.FixedDialog;
            Label top = new Label(); top.Text = Lang.T("Grava um trecho fixo do jogo (FPS médio, 1% low, travadas e temperaturas) para você comparar antes e depois de mudar algo. Clique em Iniciar, volte ao jogo e faça sempre o mesmo trecho: o teste começa depois de 5 segundos.");
            top.SetBounds(10, 8, 660, 50); Controls.Add(top);
            Label l1 = new Label(); l1.Text = Lang.T("Nome do teste (opcional):"); l1.SetBounds(10, 68, 170, 20); Controls.Add(l1);
            label = new TextBox(); label.SetBounds(180, 65, 220, 24); label.MaxLength = 40; Controls.Add(label);
            Label l2 = new Label(); l2.Text = Lang.T("Duração:"); l2.SetBounds(415, 68, 70, 20); Controls.Add(l2);
            dur = new ComboBox(); dur.DropDownStyle = ComboBoxStyle.DropDownList; dur.Items.AddRange(new object[] { Lang.T("30 segundos"), Lang.T("1 minuto"), Lang.T("2 minutos"), Lang.T("3 minutos") }); dur.SelectedIndex = 1; dur.SetBounds(485, 65, 120, 24); Controls.Add(dur);
            go = new GamerButton(); go.Text = Lang.T("Iniciar benchmark"); go.SetBounds(10, 100, 200, 34); go.Click += delegate { Begin(); }; Controls.Add(go);
            info = new Label(); info.SetBounds(220, 108, 450, 22); info.ForeColor = Theme.Dim; Controls.Add(info);
            result = new TextBox(); result.Multiline = true; result.ReadOnly = true; result.ScrollBars = ScrollBars.Vertical; result.SetBounds(10, 146, 660, 150); Controls.Add(result);
            lv = new ListView(); lv.View = View.Details; lv.FullRowSelect = true; lv.MultiSelect = true; lv.HideSelection = false;
            lv.Columns.Add(Lang.T("Data"), 110); lv.Columns.Add(Lang.T("Jogo"), 130); lv.Columns.Add(Lang.T("Nome"), 150); lv.Columns.Add(Lang.T("FPS médio"), 80); lv.Columns.Add("1% low", 70); lv.Columns.Add(Lang.T("Travadas"), 70);
            lv.SetBounds(10, 306, 660, 220); lv.SelectedIndexChanged += delegate { ShowSel(); }; Controls.Add(lv);
            Button cmp = new GamerButton(); cmp.Text = Lang.T("Comparar as 2 selecionadas"); cmp.SetBounds(10, 554, 220, 34); cmp.Click += delegate { Compare(); }; Controls.Add(cmp);
            Button close = new GamerButton(); close.Text = Lang.T("Fechar"); close.SetBounds(570, 554, 100, 34); close.Click += delegate { Close(); }; Controls.Add(close);
            tick.Interval = 1000; tick.Tick += delegate { Step(); };
            Theme.Apply(this);
            Reload();
        }

        void Reload()
        {
            all = BenchResult.Load(); lv.Items.Clear();
            foreach (BenchResult r in all)
            {
                ListViewItem li = new ListViewItem(r.When.ToString("dd/MM HH:mm")); li.SubItems.Add(r.Game); li.SubItems.Add(r.Label); li.SubItems.Add(r.Avg.ToString()); li.SubItems.Add(r.Low1.ToString()); li.SubItems.Add(r.Stutters.ToString()); li.Tag = r; lv.Items.Add(li);
            }
            if (result.Text.Length == 0) result.Text = all.Count == 0 ? Lang.T("Ainda não há testes. Clique em Iniciar benchmark, volte ao jogo e faça o trecho que quer medir.") : Lang.T("Selecione um teste para ver os detalhes, ou dois para comparar.");
        }

        void ShowSel() { if (lv.SelectedItems.Count == 1) result.Text = ((BenchResult)lv.SelectedItems[0].Tag).Report(); }

        void Compare()
        {
            if (lv.SelectedItems.Count != 2) { MessageBox.Show(this, Lang.T("Selecione exatamente 2 testes (segure Ctrl e clique)."), Lang.T("Comparar"), MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            BenchResult x = (BenchResult)lv.SelectedItems[0].Tag, y = (BenchResult)lv.SelectedItems[1].Tag;
            result.Text = x.When <= y.When ? BenchResult.Compare(x, y) : BenchResult.Compare(y, x);
        }

        void Begin()
        {
            if (phase != 0) return;
            int[] secs = { 30, 60, 120, 180 }; total = secs[Math.Max(0, dur.SelectedIndex)];
            phase = 1; count = 5; samples.Clear(); lostSecs = 0; game = "";
            go.Enabled = false; Hide();
            AlertToast.Show(string.Format(Lang.T("Benchmark começa em {0} s: volte ao jogo."), count));
            tick.Start();
        }

        void Step()
        {
            if (phase == 1)
            {
                count--;
                if (count > 0) { if (count <= 3) AlertToast.Show(string.Format(Lang.T("Benchmark começa em {0} s: volte ao jogo."), count)); return; }
                phase = 2; count = 0; prevStats = AppSettings.ShowFpsStats; setStats(true);
                AlertToast.Show(string.Format(Lang.T("Gravando {0} s..."), total));
                return;
            }
            if (phase == 2)
            {
                count++;
                if (m.GamePid == 0 || m.Fps <= 0) { lostSecs++; if (lostSecs >= 10) { Finish(false); return; } }
                else
                {
                    lostSecs = 0;
                    if (game.Length == 0) game = m.GameName.Length > 0 ? m.GameName : "jogo";
                    samples.Add(new int[] { m.Fps, (int)Math.Round(m.CpuTotal), Math.Max(0, m.GpuUsage), Math.Max(0, m.CpuTemp), Math.Max(0, m.GpuTemp), m.StutterSec, (int)GameAnalyzer.Current });
                }
                if (count >= total) Finish(true);
            }
        }

        void Finish(bool ok)
        {
            tick.Stop(); phase = 0; go.Enabled = true;
            int avg = m.FpsAvg, low = m.FpsLow1;   // media e 1% low reais, calculados com os tempos de cada quadro
            setStats(prevStats);
            Show(); Activate();
            if (!ok || samples.Count < 10)
            {
                result.Text = Lang.T("Benchmark cancelado: o jogo ficou mais de 10 segundos sem aparecer (minimizado ou fechado). Mantenha o jogo em primeiro plano durante o teste.");
                return;
            }
            BenchResult r = BenchResult.FromSamples(game, label.Text.Trim(), samples, avg, low);
            try { BenchResult.Save(r); } catch (Exception ex) { Log.Write("Benchmark: " + ex.Message); }
            Reload(); result.Text = r.Report();
            AlertToast.Show(string.Format(Lang.T("Benchmark concluído: {0} FPS em média."), r.Avg));
        }

        protected override void OnFormClosing(FormClosingEventArgs e) { if (phase != 0) { tick.Stop(); phase = 0; try { setStats(prevStats); } catch { } } base.OnFormClosing(e); }
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  Estado do programa: de onde vem cada leitura e o que esta sem dados + relatorio de suporte
    // ══════════════════════════════════════════════════════════════════════════
    public static class SupportReport
    {
        // Tira o que e pessoal antes de o usuario mandar o texto para alguem: enderecos IP, nome de usuario e do computador
        public static string Redact(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            StringBuilder b = new StringBuilder();
            foreach (string line in s.Replace("\r", "").Split('\n'))
            {
                string l = line;
                if (l.IndexOf("versao", StringComparison.OrdinalIgnoreCase) < 0) l = Regex.Replace(l, @"\b\d{1,3}\.\d{1,3}\.\d{1,3}\.\d{1,3}\b", "x.x.x.x");
                try { if (Environment.UserName.Length > 2) l = Regex.Replace(l, Regex.Escape(Environment.UserName), "<usuario>", RegexOptions.IgnoreCase); } catch { }
                try { if (Environment.MachineName.Length > 2) l = Regex.Replace(l, Regex.Escape(Environment.MachineName), "<pc>", RegexOptions.IgnoreCase); } catch { }
                b.AppendLine(l);
            }
            return b.ToString().TrimEnd();
        }

        public static string Build(Sampler m)
        {
            StringBuilder b = new StringBuilder();
            b.AppendLine("BMonitor HUD v" + Updater.VersionText);
            b.AppendLine("Windows " + Environment.OSVersion.Version + (Environment.Is64BitOperatingSystem ? " 64-bit" : " 32-bit"));
            string sp = SystemInfo.Summary(); if (sp.Length > 0) b.AppendLine(sp);
            b.AppendLine();
            b.AppendLine("== " + Lang.T("Estado das leituras") + " ==");
            foreach (string[] r in m.HealthReport()) b.AppendLine("[" + r[1] + "] " + r[0] + ": " + r[2]);
            b.AppendLine();
            b.AppendLine("== " + Lang.T("Log (últimas linhas)") + " ==");
            b.AppendLine(Log.Tail(40));
            return Redact(b.ToString());
        }
    }

    public class SelfCheckForm : Form
    {
        readonly Sampler m; Panel box; Label status;

        public SelfCheckForm(Sampler sampler)
        {
            m = sampler;
            Text = Lang.T("Estado do programa"); StartPosition = FormStartPosition.CenterScreen; ShowInTaskbar = true;
            Font = new Font("Segoe UI", 9); ClientSize = new Size(680, 560); MinimizeBox = false; MaximizeBox = false; FormBorderStyle = FormBorderStyle.FixedDialog;
            Label top = new Label(); top.Text = Lang.T("De onde vem cada leitura do programa e o que está sem dados. Se algo não funcionar no seu PC, copie o relatório de suporte e envie para quem está ajudando: endereços de rede e o seu nome de usuário são ocultados.");
            top.SetBounds(10, 8, 660, 38); Controls.Add(top);
            box = new Panel(); box.SetBounds(10, 52, 660, 400); box.AutoScroll = true; Controls.Add(box);
            status = new Label(); status.SetBounds(10, 458, 660, 22); status.ForeColor = Theme.Dim; Controls.Add(status);
            Button re = new GamerButton(); re.Text = Lang.T("Atualizar"); re.SetBounds(10, 510, 120, 34); re.Click += delegate { Build(); }; Controls.Add(re);
            Button cp = new GamerButton(); cp.Text = Lang.T("Copiar relatório de suporte"); cp.SetBounds(140, 510, 240, 34);
            cp.Click += delegate { try { Clipboard.SetText(SupportReport.Build(m)); status.Text = Lang.T("Relatório copiado. Cole (Ctrl+V) onde quiser."); } catch (Exception ex) { status.Text = ex.Message; } };
            Controls.Add(cp);
            Button close = new GamerButton(); close.Text = Lang.T("Fechar"); close.SetBounds(570, 510, 100, 34); close.Click += delegate { Close(); }; Controls.Add(close);
            Theme.Apply(this);
            Build();
        }

        void Build()
        {
            box.SuspendLayout(); box.Controls.Clear();
            int y = 0;
            foreach (string[] r in m.HealthReport())
            {
                bool ok = r[1] == "ok", warn = r[1] == "aviso";
                StatusIcon ic = new StatusIcon(ok ? 0 : (warn ? 1 : 2)); ic.SetBounds(4, y - 3, 28, 28); box.Controls.Add(ic);
                Label n = new Label(); n.Text = r[0]; n.Font = Fonts.SansSemi(9.5f); n.ForeColor = Theme.Text; box.Controls.Add(n);
                int nh = TextRenderer.MeasureText(r[0], n.Font, new Size(200, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + 4;
                n.SetBounds(34, y, 200, Math.Max(24, nh));
                Label d = new Label(); d.Text = r[2]; d.ForeColor = warn ? Theme.Text : Theme.Dim; box.Controls.Add(d);
                int dh = TextRenderer.MeasureText(r[2] ?? "", d.Font, new Size(400, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + 4;
                d.SetBounds(240, y, 400, Math.Max(24, dh));
                y += Math.Max(30, Math.Max(nh, dh) + 8);
            }
            box.ResumeLayout();
        }
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  Resumo do periodo (semana ou mes): quanto jogou, em que jogos, o que mais limitou
    // ══════════════════════════════════════════════════════════════════════════
    public class GameAgg
    {
        public string Name = ""; public int Secs, Matches, Stutters; public double FpsSecs; public int[] LimitSecs = new int[7]; public int MaxCpuTemp, MaxGpuTemp;
        public int AvgFps { get { return Secs > 0 ? (int)Math.Round(FpsSecs / Secs) : 0; } }
    }

    public class WeekData
    {
        public int Days, Matches, TotalSecs, MaxCpuTemp, MaxGpuTemp, AvgPing, Stutters;
        public double AvgFps; public double[] DaySecs = new double[30]; public DateTime From;
        public List<GameAgg> Games = new List<GameAgg>();
        public Limit MainLimit; public double MainLimitPct;
        public SessionInfo Best, Worst;
        public double StutterPerMin { get { return TotalSecs > 0 ? Stutters * 60.0 / TotalSecs : 0; } }

        public static WeekData Build(List<SessionInfo> all, int days, DateTime now)
        {
            WeekData w = new WeekData(); w.Days = Math.Max(1, Math.Min(30, days)); w.From = now.Date.AddDays(-(w.Days - 1));
            Dictionary<string, GameAgg> by = new Dictionary<string, GameAgg>(); double fpsSecs = 0; long pingSum = 0; int pingN = 0; double[] lim = new double[7];
            foreach (SessionInfo s in all)
            {
                if (s.Start < w.From || s.Start > now.AddDays(1)) continue;
                w.Matches++; w.TotalSecs += s.Seconds; fpsSecs += (double)s.AvgFps * s.Seconds; w.Stutters += s.Stutters;
                if (s.MaxCpuTemp > w.MaxCpuTemp) w.MaxCpuTemp = s.MaxCpuTemp; if (s.MaxGpuTemp > w.MaxGpuTemp) w.MaxGpuTemp = s.MaxGpuTemp;
                if (s.AvgPing > 0) { pingSum += s.AvgPing; pingN++; }
                int di = (int)(s.Start.Date - w.From).TotalDays; if (di >= 0 && di < 30) w.DaySecs[di] += s.Seconds;
                string key = s.Name.ToLowerInvariant(); GameAgg g; if (!by.TryGetValue(key, out g)) { g = new GameAgg(); g.Name = s.Name; by[key] = g; w.Games.Add(g); }
                g.Secs += s.Seconds; g.Matches++; g.Stutters += s.Stutters; g.FpsSecs += (double)s.AvgFps * s.Seconds;
                if (s.MaxCpuTemp > g.MaxCpuTemp) g.MaxCpuTemp = s.MaxCpuTemp; if (s.MaxGpuTemp > g.MaxGpuTemp) g.MaxGpuTemp = s.MaxGpuTemp;
                for (int k = 0; k < 7; k++) { double secs = s.Pct[k] * s.Seconds / 100.0; lim[k] += secs; g.LimitSecs[k] += (int)secs; }
                if (s.Seconds >= 300) { if (w.Best == null || s.AvgFps > w.Best.AvgFps) w.Best = s; if (w.Worst == null || s.AvgFps < w.Worst.AvgFps) w.Worst = s; }
            }
            w.AvgFps = w.TotalSecs > 0 ? fpsSecs / w.TotalSecs : 0; w.AvgPing = pingN > 0 ? (int)(pingSum / pingN) : 0;
            w.Games.Sort(delegate(GameAgg a, GameAgg b) { return b.Secs.CompareTo(a.Secs); });
            int best = 0; double bv = 0; for (int k = 1; k < 7; k++) if (lim[k] > bv) { bv = lim[k]; best = k; }
            w.MainLimit = w.TotalSecs > 0 && bv * 100 / w.TotalSecs >= 15 ? (Limit)best : Limit.None; w.MainLimitPct = w.TotalSecs > 0 ? bv * 100 / w.TotalSecs : 0;
            return w;
        }

        static string Hours(int secs) { return secs >= 3600 ? (secs / 3600.0).ToString("0.#") + " h" : (secs / 60) + " min"; }

        public List<string> Highlights()
        {
            List<string> l = new List<string>();
            if (Matches == 0) { l.Add(Lang.T("Nenhuma partida gravada neste período. Jogue por mais de 1 minuto com o programa aberto e o resumo aparece aqui.")); return l; }
            l.Add(string.Format(Lang.T("Você jogou {0} em {1} partida(s), com FPS médio de {2}."), Hours(TotalSecs), Matches, (int)AvgFps));
            if (Games.Count > 1) l.Add(string.Format(Lang.T("O jogo mais jogado foi {0}, com {1} ({2}% do tempo)."), Games[0].Name, Hours(Games[0].Secs), (int)(Games[0].Secs * 100.0 / TotalSecs)));
            if (MainLimit != Limit.None) l.Add(string.Format(Lang.T("O que mais limitou o desempenho foi {0}, em {1}% do tempo. {2}"), LimitText.Long(MainLimit), (int)MainLimitPct, LimitText.Tip(MainLimit)));
            else l.Add(Lang.T("Nenhum limite dominante: o desempenho ficou equilibrado na maior parte do tempo."));
            if (StutterPerMin >= 3) l.Add(string.Format(Lang.T("Muitas travadas: {0} por minuto em média. Veja as recomendações no relatório das partidas."), StutterPerMin.ToString("0.0")));
            if (MaxGpuTemp >= 85 || MaxCpuTemp >= 90) l.Add(string.Format(Lang.T("Temperaturas altas: CPU até {0} °C e GPU até {1} °C. Vale limpar a poeira e melhorar o fluxo de ar."), MaxCpuTemp, MaxGpuTemp));
            if (AvgPing >= 100) l.Add(string.Format(Lang.T("Ping médio alto: {0} ms. Rode o diagnóstico de rede."), AvgPing));
            return l;
        }

        public string Text()
        {
            StringBuilder b = new StringBuilder();
            b.AppendLine(string.Format(Lang.T("Resumo dos últimos {0} dias (BMonitor HUD)"), Days));
            foreach (string s in Highlights()) b.AppendLine("• " + s);
            if (Games.Count > 0) { b.AppendLine(); foreach (GameAgg g in Games) b.AppendLine(string.Format("{0}: {1}, {2} FPS", g.Name, Hours(g.Secs), g.AvgFps)); }
            return b.ToString().TrimEnd();
        }
    }

    public class DayBars : Control
    {
        public double[] Secs = new double[7]; public int Days = 7; public DateTime From = DateTime.Today;
        public DayBars() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.Clear(Theme.Input);
            using (Pen p = new Pen(Theme.Line2)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            double max = 600; for (int i = 0; i < Days; i++) if (Secs[i] > max) max = Secs[i];
            int top = 20, bot = Height - 22; float bw = (Width - 20f) / Days;
            Font f = Fonts.Mono(7.5f);
            {
                TextRenderer.DrawText(g, Lang.T("horas jogadas por dia"), Fonts.Sans(8f), new Point(6, 3), Theme.Dim, TextFormatFlags.NoPadding);
                for (int i = 0; i < Days; i++)
                {
                    float h = (float)(Secs[i] / max * (bot - top)); float x = 10 + i * bw;
                    if (h > 0) using (SolidBrush br = new SolidBrush(Theme.Accent)) g.FillRectangle(br, x + bw * 0.3f, bot - h, bw * 0.4f, h);
                    if (Days <= 10 || i % 5 == 0) TextRenderer.DrawText(g, From.AddDays(i).ToString("dd/MM"), f, new Point((int)(x + bw * 0.1f), bot + 4), Theme.Dim, TextFormatFlags.NoPadding);
                    if (Secs[i] >= 60 && Days <= 10) TextRenderer.DrawText(g, (Secs[i] / 3600.0).ToString("0.0") + "h", f, new Point((int)(x + bw * 0.2f), (int)(bot - h - 12)), Theme.Text, TextFormatFlags.NoPadding);
                }
            }
        }
    }

    // Resumo do periodo como imagem (para compartilhar)
    public static class WeekExport
    {
        static void Str(Graphics g, string t, Font f, Color c, float x, float y) { using (SolidBrush br = new SolidBrush(c)) g.DrawString(t, f, br, x, y, StringFormat.GenericTypographic); }

        public static Bitmap Render(WeekData w)
        {
            const int W = 900; int gamesShown = Math.Min(6, w.Games.Count); int H = 560 + gamesShown * 26;
            Bitmap bmp = new Bitmap(W, H);
            Color bg = Theme.Bg, card = Theme.Panel, lime = Theme.Accent, dim = Theme.Dim, white = Theme.Text;
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit; g.Clear(bg);
                using (SolidBrush a = new SolidBrush(lime)) g.FillRectangle(a, 0, 0, W, 3);
                Font f1 = Fonts.SansSemi(20f), f2 = Fonts.Sans(10f), big = Fonts.MonoSemi(22f), small = Fonts.Mono(8.5f);
                {
                    Str(g, string.Format(Lang.T("Resumo dos últimos {0} dias"), w.Days), f1, white, 28, 20);
                    Str(g, w.From.ToString("dd/MM/yyyy") + " – " + DateTime.Today.ToString("dd/MM/yyyy"), f2, dim, 30, 58);
                    string hours = w.TotalSecs >= 3600 ? (w.TotalSecs / 3600.0).ToString("0.#") + " h" : (w.TotalSecs / 60) + " min";
                    string[] lab = { Lang.T("TEMPO JOGADO"), Lang.T("PARTIDAS"), Lang.T("FPS MÉDIO"), Lang.T("LIMITOU") };
                    string[] val = { hours, w.Matches.ToString(), ((int)w.AvgFps).ToString(), LimitText.Short(w.MainLimit) };
                    for (int i = 0; i < 4; i++)
                    {
                        int x = 28 + i * 213;
                        using (SolidBrush cb = new SolidBrush(card)) g.FillRectangle(cb, x, 92, 201, 82);
                        Str(g, lab[i], small, dim, x + 14, 102); Str(g, val[i], big, i == 3 && w.MainLimit != Limit.None ? Theme.Warn : white, x + 12, 122);
                    }
                    DayBars bars = new DayBars(); bars.Size = new Size(844, 150); bars.Days = w.Days; bars.Secs = w.DaySecs; bars.From = w.From;
                    using (Bitmap bb = new Bitmap(844, 150)) { bars.DrawToBitmap(bb, new Rectangle(0, 0, 844, 150)); g.DrawImage(bb, 28, 190); }
                    bars.Dispose();
                    float y = 360;
                    foreach (string s in w.Highlights().GetRange(0, Math.Min(3, w.Highlights().Count)))
                    { using (SolidBrush br = new SolidBrush(white)) g.DrawString("• " + s, f2, br, new RectangleF(30, y, W - 60, 44)); y += 46; }
                    y = Math.Max(y + 6, 506);
                    for (int i = 0; i < gamesShown; i++)
                    {
                        GameAgg ga = w.Games[i]; string t = ga.Secs >= 3600 ? (ga.Secs / 3600.0).ToString("0.#") + " h" : (ga.Secs / 60) + " min";
                        Str(g, ga.Name, f2, white, 30, y); Str(g, t, f2, dim, 330, y); Str(g, ga.AvgFps + " FPS", f2, lime, 470, y); y += 26;
                    }
                    Str(g, Lang.T("Gerado pelo BMonitor HUD"), small, lime, 30, H - 28);
                }
            }
            return bmp;
        }
    }

    public class WeeklyForm : Form
    {
        ComboBox period; TextBox summary; ListView games; DayBars bars; WeekData data;

        public WeeklyForm()
        {
            Text = Lang.T("Resumo do período"); StartPosition = FormStartPosition.CenterScreen; ShowInTaskbar = true;
            Font = new Font("Segoe UI", 9); ClientSize = new Size(680, 640); MinimizeBox = false; MaximizeBox = false; FormBorderStyle = FormBorderStyle.FixedDialog;
            Label l = new Label(); l.Text = Lang.T("Período:"); l.SetBounds(10, 14, 60, 20); Controls.Add(l);
            period = new ComboBox(); period.DropDownStyle = ComboBoxStyle.DropDownList; period.Items.AddRange(new object[] { Lang.T("Últimos 7 dias"), Lang.T("Últimos 30 dias") }); period.SelectedIndex = 0; period.SetBounds(70, 11, 160, 24);
            period.SelectedIndexChanged += delegate { Fill(); }; Controls.Add(period);
            summary = new TextBox(); summary.Multiline = true; summary.ReadOnly = true; summary.ScrollBars = ScrollBars.Vertical; summary.SetBounds(10, 46, 660, 190); Controls.Add(summary);
            bars = new DayBars(); bars.SetBounds(10, 246, 660, 130); Controls.Add(bars);
            games = new ListView(); games.View = View.Details; games.FullRowSelect = true; games.HideSelection = false;
            games.Columns.Add(Lang.T("Jogo"), 190); games.Columns.Add(Lang.T("Tempo"), 90); games.Columns.Add(Lang.T("Partidas"), 80); games.Columns.Add(Lang.T("FPS médio"), 90); games.Columns.Add(Lang.T("Travadas"), 80); games.Columns.Add(Lang.T("Limitou"), 90);
            games.SetBounds(10, 386, 660, 190); Controls.Add(games);
            Button cp = new GamerButton(); cp.Text = Lang.T("Copiar resumo"); cp.SetBounds(10, 590, 160, 34); cp.Click += delegate { try { Clipboard.SetText(data.Text()); MessageBox.Show(this, Lang.T("Resumo copiado. Cole onde quiser (Ctrl+V)."), Lang.T("Resumo do período")); } catch { } }; Controls.Add(cp);
            Button ex = new GamerButton(); ex.Text = Lang.T("Exportar imagem..."); ex.SetBounds(180, 590, 180, 34);
            ex.Click += delegate
            {
                try
                {
                    using (SaveFileDialog d = new SaveFileDialog())
                    {
                        d.Filter = "PNG|*.png"; d.FileName = "BMonitor-resumo-" + DateTime.Now.ToString("yyyyMMdd") + ".png"; d.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
                        if (d.ShowDialog(this) != DialogResult.OK) return;
                        using (Bitmap bmp = WeekExport.Render(data)) bmp.Save(d.FileName, System.Drawing.Imaging.ImageFormat.Png);
                        try { Process.Start("explorer.exe", "/select,\"" + d.FileName + "\""); } catch { }
                    }
                }
                catch (Exception e2) { MessageBox.Show(this, Lang.T("Não foi possível salvar: ") + e2.Message); }
            };
            Controls.Add(ex);
            Button close = new GamerButton(); close.Text = Lang.T("Fechar"); close.SetBounds(570, 590, 100, 34); close.Click += delegate { Close(); }; Controls.Add(close);
            Theme.Apply(this);
            Fill();
        }

        void Fill()
        {
            int days = period.SelectedIndex == 1 ? 30 : 7;
            data = WeekData.Build(SessionStore.Load(), days, DateTime.Now);
            summary.Text = string.Join("\r\n\r\n", data.Highlights().ConvertAll<string>(delegate(string s) { return "• " + s; }).ToArray());
            bars.Days = days; bars.Secs = data.DaySecs; bars.From = data.From; bars.Invalidate();
            games.Items.Clear();
            foreach (GameAgg g in data.Games)
            {
                int best = 0; for (int k = 1; k < 7; k++) if (g.LimitSecs[k] > g.LimitSecs[best]) best = k;
                ListViewItem li = new ListViewItem(g.Name); li.SubItems.Add(g.Secs >= 3600 ? (g.Secs / 3600.0).ToString("0.#") + " h" : (g.Secs / 60) + " min"); li.SubItems.Add(g.Matches.ToString()); li.SubItems.Add(g.AvgFps.ToString()); li.SubItems.Add(g.Stutters.ToString());
                li.SubItems.Add(best != 0 && g.LimitSecs[best] * 100 >= g.Secs * 15 ? LimitText.Short((Limit)best) : "OK"); games.Items.Add(li);
            }
        }
    }
}
