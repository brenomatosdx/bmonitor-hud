using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PCMonitor
{
    // ══════════════════════════════════════════════════════════════════════════
    //  Internet no maximo: tira limites do Windows para jogos e da placa de rede, tudo reversivel
    // ══════════════════════════════════════════════════════════════════════════
    public static class NetBoost
    {
        const string Nope = "\u0001";
        const string Tcp = @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\";
        const string Prof = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile";
        const string NicClass = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e972-e325-11ce-bfc1-08002be10318}";
        static string F() { return AppData.Combine("rede_antes.txt"); }
        public static bool IsOn() { return File.Exists(F()); }

        static string[] T(string k, string n, string kind, string v) { return new string[] { k, n, kind, v }; }

        static List<string[]> Plan()
        {
            List<string[]> l = new List<string[]>();
            List<string> guids = new List<string>();
            foreach (NetworkInterface ni in NetTools.Active())
            {
                guids.Add(ni.Id.ToLowerInvariant());
                l.Add(T(Tcp + ni.Id, "TcpAckFrequency", "DWord", "1"));   // sem espera para confirmar pacotes (menos ping)
                l.Add(T(Tcp + ni.Id, "TCPNoDelay", "DWord", "1"));
            }
            l.Add(T(Prof, "NetworkThrottlingIndex", "DWord", "-1"));       // o Windows limita a rede enquanto toca midia
            l.Add(T(Prof, "SystemResponsiveness", "DWord", "0"));
            l.Add(T(Prof + @"\Tasks\Games", "GPU Priority", "DWord", "8"));
            l.Add(T(Prof + @"\Tasks\Games", "Priority", "DWord", "6"));
            l.Add(T(Prof + @"\Tasks\Games", "Scheduling Category", "String", "High"));
            l.Add(T(Prof + @"\Tasks\Games", "SFIO Priority", "String", "High"));
            try
            {
                using (RegistryKey b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey c = b.OpenSubKey(NicClass))
                    if (c != null)
                        foreach (string sub in c.GetSubKeyNames())
                        {
                            if (sub.Length != 4) continue;
                            using (RegistryKey k = c.OpenSubKey(sub))
                            {
                                string id = k == null ? null : k.GetValue("NetCfgInstanceId") as string;
                                if (id != null && guids.Contains(id.ToLowerInvariant())) l.Add(T(NicClass + "\\" + sub, "PnPCapabilities", "DWord", "24"));   // placa nunca desliga para economizar energia
                            }
                        }
            }
            catch { }
            return l;
        }

        public static string On(bool restartAdapters)
        {
            if (IsOn()) return null;
            try
            {
                List<string[]> plan = Plan();
                StringBuilder sb = new StringBuilder();
                using (RegistryKey b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                    foreach (string[] t in plan)
                    {
                        object v = null; string kind = t[2];
                        using (RegistryKey k = b.OpenSubKey(t[0])) if (k != null) { v = k.GetValue(t[1], null); if (v != null) kind = k.GetValueKind(t[1]).ToString(); }
                        sb.AppendLine(t[0] + "\t" + t[1] + "\t" + kind + "\t" + (v == null ? Nope : Convert.ToString(v)));
                    }
                Directory.CreateDirectory(Path.GetDirectoryName(F()));
                File.WriteAllText(F(), sb.ToString());   // guarda como estava ANTES de mexer
                using (RegistryKey b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                    foreach (string[] t in plan)
                        using (RegistryKey k = b.CreateSubKey(t[0]))
                            if (t[2] == "DWord") k.SetValue(t[1], int.Parse(t[3]), RegistryValueKind.DWord); else k.SetValue(t[1], t[3], RegistryValueKind.String);
                NetTools.FlushDns();
                if (restartAdapters) Restart();
                Log.Write("Internet no maximo ligada");
                return null;
            }
            catch (Exception ex) { Log.Write("NetBoost.On: " + ex.Message); return Lang.T("Não foi possível aplicar os ajustes de rede."); }
        }

        // desliga e liga de novo as placas ativas para a economia de energia deixar de valer na hora (cai por uns segundos)
        static void Restart()
        {
            foreach (NetworkInterface ni in NetTools.Active())
            {
                NetTools.Run("netsh", "interface set interface name=\"" + ni.Name + "\" admin=disabled");
                Thread.Sleep(1200);
                NetTools.Run("netsh", "interface set interface name=\"" + ni.Name + "\" admin=enabled");
            }
        }

        public static string Off()
        {
            try
            {
                if (!IsOn()) return null;
                using (RegistryKey b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                    foreach (string line in File.ReadAllLines(F()))
                    {
                        string[] f = line.Split('\t');
                        if (f.Length < 4) continue;
                        if (f[3] == Nope) { using (RegistryKey k = b.OpenSubKey(f[0], true)) if (k != null) k.DeleteValue(f[1], false); continue; }
                        using (RegistryKey k = b.CreateSubKey(f[0]))
                            if (f[2] == "DWord") k.SetValue(f[1], int.Parse(f[3]), RegistryValueKind.DWord); else k.SetValue(f[1], f[3], RegistryValueKind.String);
                    }
                File.Delete(F());
                Log.Write("Internet no maximo desligada");
                return null;
            }
            catch (Exception ex) { Log.Write("NetBoost.Off: " + ex.Message); return Lang.T("Não foi possível desfazer os ajustes de rede."); }
        }
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  Wi-Fi pela API nativa do Windows (wlanapi): independe do idioma
    // ══════════════════════════════════════════════════════════════════════════
    public class Bss { public string Ssid, Mac, Band; public int Quality, Rssi, Channel, Phy; }
    public class WifiNow { public string Ssid, Mac, Profile, Adapter; public int Quality, Phy; public long RxKbps, TxKbps; }

    public static class Wlan
    {
        [DllImport("wlanapi.dll")] static extern int WlanOpenHandle(uint ver, IntPtr res, out uint neg, out IntPtr h);
        [DllImport("wlanapi.dll")] static extern int WlanCloseHandle(IntPtr h, IntPtr res);
        [DllImport("wlanapi.dll")] static extern int WlanEnumInterfaces(IntPtr h, IntPtr res, out IntPtr list);
        [DllImport("wlanapi.dll")] static extern int WlanGetNetworkBssList(IntPtr h, ref Guid g, IntPtr ssid, int bssType, bool sec, IntPtr res, out IntPtr list);
        [DllImport("wlanapi.dll")] static extern int WlanQueryInterface(IntPtr h, ref Guid g, int op, IntPtr res, out int size, out IntPtr data, IntPtr type);
        [DllImport("wlanapi.dll")] static extern int WlanScan(IntPtr h, ref Guid g, IntPtr ssid, IntPtr ie, IntPtr res);
        [DllImport("wlanapi.dll")] static extern int WlanGetProfileList(IntPtr h, ref Guid g, IntPtr res, out IntPtr list);
        [DllImport("wlanapi.dll")] static extern void WlanFreeMemory(IntPtr p);

        class Ifc { public Guid Id; public int State; public string Desc; }

        static bool Open(out IntPtr h)
        {
            h = IntPtr.Zero; uint n;
            try { return WlanOpenHandle(2, IntPtr.Zero, out n, out h) == 0 && h != IntPtr.Zero; } catch { return false; }
        }

        static List<Ifc> Interfaces(IntPtr h)
        {
            List<Ifc> l = new List<Ifc>(); IntPtr p;
            if (WlanEnumInterfaces(h, IntPtr.Zero, out p) != 0 || p == IntPtr.Zero) return l;
            try
            {
                int n = Marshal.ReadInt32(p, 0);
                for (int i = 0; i < n; i++)
                {
                    IntPtr e = new IntPtr(p.ToInt64() + 8 + i * 532);
                    byte[] g = new byte[16]; Marshal.Copy(e, g, 0, 16);
                    Ifc f = new Ifc(); f.Id = new Guid(g); f.Desc = Marshal.PtrToStringUni(new IntPtr(e.ToInt64() + 16)); f.State = Marshal.ReadInt32(e, 528);
                    l.Add(f);
                }
            }
            finally { WlanFreeMemory(p); }
            return l;
        }

        static string SsidAt(IntPtr p, int off)
        {
            int len = Math.Min(32, Marshal.ReadInt32(p, off));
            if (len <= 0) return "";
            byte[] b = new byte[len]; Marshal.Copy(new IntPtr(p.ToInt64() + off + 4), b, 0, len);
            return Encoding.UTF8.GetString(b);
        }
        static string MacAt(IntPtr p, int off)
        {
            byte[] b = new byte[6]; Marshal.Copy(new IntPtr(p.ToInt64() + off), b, 0, 6);
            return BitConverter.ToString(b).Replace('-', ':').ToLowerInvariant();
        }

        public static string PhyName(int p)
        {
            switch (p)
            {
                case 4: return "802.11a"; case 5: return "802.11b"; case 6: return "802.11g";
                case 7: return "Wi-Fi 4 (n)"; case 8: return "Wi-Fi 5 (ac)"; case 10: return "Wi-Fi 6 (ax)"; case 11: return "Wi-Fi 7 (be)";
                default: return "802.11";
            }
        }

        // rede conectada agora (null = sem Wi-Fi conectado) e as redes visiveis; scan = pede uma varredura nova (3,5 s)
        public static WifiNow Current(out List<Bss> list, bool scan)
        {
            list = new List<Bss>(); IntPtr h;
            if (!Open(out h)) return null;
            try
            {
                foreach (Ifc i in Interfaces(h))
                {
                    if (i.State != 1) continue;
                    Guid g = i.Id; WifiNow w = new WifiNow(); w.Adapter = i.Desc;
                    IntPtr data; int size;
                    if (WlanQueryInterface(h, ref g, 7, IntPtr.Zero, out size, out data, IntPtr.Zero) == 0 && data != IntPtr.Zero)
                    {
                        w.Profile = Marshal.PtrToStringUni(new IntPtr(data.ToInt64() + 8));
                        w.Ssid = SsidAt(data, 520); w.Mac = MacAt(data, 560); w.Phy = Marshal.ReadInt32(data, 568);
                        w.Quality = Marshal.ReadInt32(data, 576); w.RxKbps = (uint)Marshal.ReadInt32(data, 580); w.TxKbps = (uint)Marshal.ReadInt32(data, 584);
                        WlanFreeMemory(data);
                    }
                    if (scan) { WlanScan(h, ref g, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero); Thread.Sleep(3500); }
                    IntPtr bl;
                    if (WlanGetNetworkBssList(h, ref g, IntPtr.Zero, 3, false, IntPtr.Zero, out bl) == 0 && bl != IntPtr.Zero)
                    {
                        int n = Marshal.ReadInt32(bl, 4);
                        Dictionary<string, Bss> seen = new Dictionary<string, Bss>();
                        for (int k = 0; k < n; k++)
                        {
                            IntPtr e = new IntPtr(bl.ToInt64() + 8 + k * 360);
                            Bss b = new Bss(); b.Ssid = SsidAt(e, 0); b.Mac = MacAt(e, 40); b.Phy = Marshal.ReadInt32(e, 52);
                            b.Rssi = Marshal.ReadInt32(e, 56); b.Quality = Marshal.ReadInt32(e, 60);
                            long khz = (uint)Marshal.ReadInt32(e, 92);
                            if (khz < 3000000) { b.Band = "2.4 GHz"; b.Channel = (int)((khz - 2407000) / 5000); if (khz == 2484000) b.Channel = 14; }
                            else if (khz < 5900000) { b.Band = "5 GHz"; b.Channel = (int)((khz - 5000000) / 5000); }
                            else { b.Band = "6 GHz"; b.Channel = (int)((khz - 5950000) / 5000); }
                            Bss old; if (!seen.TryGetValue(b.Mac, out old) || old.Quality < b.Quality) seen[b.Mac] = b;
                        }
                        list.AddRange(seen.Values);
                        WlanFreeMemory(bl);
                    }
                    return w;
                }
            }
            finally { WlanCloseHandle(h, IntPtr.Zero); }
            return null;
        }

        // qualidade do sinal (0-100) ou -1 se nao houver Wi-Fi conectado
        public static int Quality()
        {
            IntPtr h; if (!Open(out h)) return -1;
            try
            {
                foreach (Ifc i in Interfaces(h))
                {
                    if (i.State != 1) continue;
                    Guid g = i.Id; IntPtr data; int size;
                    if (WlanQueryInterface(h, ref g, 7, IntPtr.Zero, out size, out data, IntPtr.Zero) == 0 && data != IntPtr.Zero)
                    { int q = Marshal.ReadInt32(data, 576); WlanFreeMemory(data); return q; }
                }
            }
            catch { }
            finally { WlanCloseHandle(h, IntPtr.Zero); }
            return -1;
        }

        // nomes dos perfis de Wi-Fi salvos no PC
        public static List<string> Profiles()
        {
            List<string> r = new List<string>(); IntPtr h; if (!Open(out h)) return r;
            try
            {
                foreach (Ifc i in Interfaces(h))
                {
                    Guid g = i.Id; IntPtr pl;
                    if (WlanGetProfileList(h, ref g, IntPtr.Zero, out pl) != 0 || pl == IntPtr.Zero) continue;
                    int n = Marshal.ReadInt32(pl, 0);
                    for (int k = 0; k < n; k++) r.Add(Marshal.PtrToStringUni(new IntPtr(pl.ToInt64() + 8 + k * 516)));
                    WlanFreeMemory(pl);
                }
            }
            catch { }
            finally { WlanCloseHandle(h, IntPtr.Zero); }
            return r;
        }
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  Janela: teste e melhorias de Wi-Fi e rede
    // ══════════════════════════════════════════════════════════════════════════
    public class WifiForm : Form
    {
        class Fnd { public int Lv; public string Tx; public Fnd(int l, string t) { Lv = l; Tx = t; } }

        Panel box; Label score, prog; Button run, boost, dns, router, five;
        string gateway = "", fiveProfile = "";
        bool running;

        public WifiForm()
        {
            Text = Lang.T("Wi-Fi e rede");
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = true;
            Font = new Font(Lang.T("Segoe UI"), 9);
            ClientSize = new Size(700, 600);
            MinimizeBox = false; MaximizeBox = false;
            FormBorderStyle = FormBorderStyle.FixedDialog;

            Label top = new Label();
            top.Text = Lang.T("Analisa o seu Wi-Fi ou cabo: sinal, banda, canais dos vizinhos, latência e velocidade. Depois corrige o que dá para corrigir daqui e mostra o que mudar no roteador.");
            top.SetBounds(10, 8, 680, 36); Controls.Add(top);
            score = new Label(); score.Font = Fonts.SansSemi(13f); score.SetBounds(10, 46, 680, 28); Controls.Add(score);
            box = new Panel(); box.SetBounds(10, 80, 680, 410); box.AutoScroll = true; Controls.Add(box);
            prog = new Label(); prog.ForeColor = Theme.Dim; prog.SetBounds(10, 494, 680, 20); Controls.Add(prog);

            run = new GamerButton(); run.Text = Lang.T("Analisar de novo"); run.SetBounds(10, 520, 160, 32); run.Click += delegate { Start(); };
            boost = new GamerButton(); boost.SetBounds(180, 520, 220, 32); boost.Click += delegate { ToggleBoost(); };
            dns = new GamerButton(); dns.Text = Lang.T("DNS mais rápido..."); dns.SetBounds(410, 520, 150, 32); dns.Click += delegate { using (NetForm f = new NetForm()) f.ShowDialog(this); };
            router = new GamerButton(); router.Text = Lang.T("Abrir o roteador"); router.SetBounds(570, 520, 120, 32); router.Click += delegate { OpenRouter(); };
            five = new GamerButton(); five.Text = Lang.T("Conectar à rede de 5 GHz"); five.SetBounds(10, 558, 280, 32); five.Enabled = false; five.Click += delegate { Connect5(); };
            Button close = new GamerButton(); close.Text = Lang.T("Fechar"); close.SetBounds(590, 558, 100, 32); close.Click += delegate { Close(); };
            Controls.Add(run); Controls.Add(boost); Controls.Add(dns); Controls.Add(router); Controls.Add(five); Controls.Add(close);
            Theme.Apply(this);
            RefreshBoost();
            Start();
        }

        void RefreshBoost() { boost.Text = NetBoost.IsOn() ? Lang.T("Desligar internet no máximo") : Lang.T("Internet no máximo"); }

        void ToggleBoost()
        {
            Cursor = Cursors.WaitCursor;
            string err;
            if (NetBoost.IsOn()) err = NetBoost.Off();
            else
            {
                bool rs = MessageBox.Show(this, Lang.T("Para a economia de energia da placa de rede deixar de valer agora, o programa pode reiniciar a conexão (cai por alguns segundos). Reiniciar agora?\n\nSe responder Não, o ajuste vale depois de reiniciar o PC."), Lang.T("Internet no máximo"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
                err = NetBoost.On(rs);
            }
            Cursor = Cursors.Default;
            if (err != null) MessageBox.Show(this, err, Lang.T("Internet no máximo"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            RefreshBoost(); Start();
        }

        void OpenRouter()
        {
            if (gateway.Length == 0) return;
            try { Process.Start("http://" + gateway); } catch { }
        }

        void Connect5()
        {
            if (fiveProfile.Length == 0) return;
            Cursor = Cursors.WaitCursor;
            int r = NetTools.Run("netsh", "wlan connect name=\"" + fiveProfile + "\"");
            Cursor = Cursors.Default;
            prog.Text = r == 0 ? Lang.T("Conectando à rede de 5 GHz... analise de novo em alguns segundos.") : Lang.T("Não foi possível conectar nessa rede.");
        }

        void Start()
        {
            if (running) return;
            running = true; run.Enabled = false; five.Enabled = false; router.Enabled = false;
            score.Text = Lang.T("Analisando..."); score.ForeColor = Theme.Dim;
            box.Controls.Clear();
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<Fnd> f = new List<Fnd>();
                try { f = Analyze(delegate(string s) { try { BeginInvoke(new MethodInvoker(delegate { prog.Text = s; })); } catch { } }); }
                catch (Exception ex) { Log.Write("WifiForm: " + ex.Message); f.Add(new Fnd(2, Lang.T("A análise falhou. Tente de novo."))); }
                try { BeginInvoke(new MethodInvoker(delegate { Show_(f); })); } catch { }
            });
        }

        static string Ms(int v) { return v < 0 ? "-" : v.ToString(); }

        // ping repetido: media, variacao e perda
        static void PingStats(string ip, int n, out int avg, out int jit, out int loss)
        {
            List<int> r = new List<int>(); int lost = 0;
            using (Ping p = new Ping())
                for (int i = 0; i < n; i++)
                {
                    try { PingReply rep = p.Send(ip, 1000); if (rep.Status == IPStatus.Success) r.Add((int)rep.RoundtripTime); else lost++; } catch { lost++; }
                    Thread.Sleep(120);
                }
            avg = -1; jit = 0; loss = n > 0 ? lost * 100 / n : 0;
            if (r.Count == 0) return;
            long s = 0; foreach (int x in r) s += x; avg = (int)(s / r.Count);
            long d = 0; for (int i = 1; i < r.Count; i++) d += Math.Abs(r[i] - r[i - 1]); jit = r.Count > 1 ? (int)(d / (r.Count - 1)) : 0;
        }

        static double ChLoad(List<Bss> all, Bss me, int ch)
        {
            double s = 0;
            foreach (Bss b in all)
            {
                if (b.Band != me.Band || b.Ssid == me.Ssid) continue;
                int d = Math.Abs(b.Channel - ch); double w = b.Quality / 100.0;
                if (me.Band == "2.4 GHz") { if (d <= 4) s += w * (1 - d / 5.0); } else if (d == 0) s += w;
            }
            return s;
        }
        static int Neighbors(List<Bss> all, Bss me, int ch)
        {
            int n = 0;
            foreach (Bss b in all)
            {
                if (b.Band != me.Band || b.Ssid == me.Ssid || b.Quality < 15) continue;
                if (Math.Abs(b.Channel - ch) <= (me.Band == "2.4 GHz" ? 3 : 0)) n++;
            }
            return n;
        }

        static string FindGateway(bool wifi)
        {
            try
            {
                foreach (NetworkInterface ni in NetTools.Active())
                {
                    bool w = ni.NetworkInterfaceType == NetworkInterfaceType.Wireless80211;
                    if (w != wifi) continue;
                    foreach (GatewayIPAddressInformation g in ni.GetIPProperties().GatewayAddresses)
                        if (g.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork) return g.Address.ToString();
                }
            }
            catch { }
            return "";
        }

        List<Fnd> Analyze(Action<string> say)
        {
            List<Fnd> f = new List<Fnd>(); fiveProfile = ""; gateway = "";
            say(Lang.T("Procurando redes Wi-Fi..."));
            List<Bss> bss = new List<Bss>(); WifiNow w = null;
            try { w = Wlan.Current(out bss, true); } catch { }
            bool wifi = w != null && w.Ssid != null && w.Ssid.Length > 0;
            gateway = FindGateway(wifi);
            if (gateway.Length == 0) gateway = FindGateway(!wifi);

            if (wifi)
            {
                Bss me = bss.Find(delegate(Bss b) { return b.Mac == w.Mac; });
                string band = me != null ? me.Band : "?"; int ch = me != null ? me.Channel : 0;
                f.Add(new Fnd(0, string.Format(Lang.T("Conectado a {0}: banda {1}, canal {2}, {3}, {4} Mbps de velocidade de conexão."), w.Ssid, band, ch, Wlan.PhyName(w.Phy), w.RxKbps / 1000)));
                if (w.Quality >= 70) f.Add(new Fnd(0, string.Format(Lang.T("Sinal forte ({0}%)."), w.Quality)));
                else if (w.Quality >= 40) f.Add(new Fnd(1, string.Format(Lang.T("Sinal médio ({0}%): aproxime o PC do roteador ou tire obstáculos do caminho (paredes, espelhos, micro-ondas)."), w.Quality)));
                else f.Add(new Fnd(2, string.Format(Lang.T("Sinal fraco ({0}%): é a principal causa de lentidão e ping alto. Aproxime-se do roteador, use um repetidor ou mesh, ou ligue um cabo."), w.Quality)));

                if (band == "2.4 GHz")
                {
                    List<string> prof = Wlan.Profiles(); Bss five5 = null, sameSsid = null;
                    foreach (Bss b in bss)
                    {
                        if (b.Band == "2.4 GHz" || b.Quality < 25) continue;
                        if (b.Ssid == w.Ssid) { if (sameSsid == null || b.Quality > sameSsid.Quality) sameSsid = b; }
                        else if (prof.Contains(b.Ssid) && (five5 == null || b.Quality > five5.Quality)) five5 = b;
                    }
                    if (five5 != null) { fiveProfile = five5.Ssid; f.Add(new Fnd(1, string.Format(Lang.T("Há uma rede de 5 GHz salva neste PC ({0}, sinal {1}%). A banda de 5 GHz é bem mais rápida e tem menos interferência: use o botão Conectar à rede de 5 GHz."), five5.Ssid, five5.Quality))); }
                    else if (sameSsid != null) f.Add(new Fnd(1, string.Format(Lang.T("Seu roteador também transmite em 5 GHz (sinal {0}%), mas com o mesmo nome. Dê nomes diferentes às bandas no roteador (por exemplo, Casa e Casa_5G) e conecte na de 5 GHz, que é mais rápida."), sameSsid.Quality)));
                    else f.Add(new Fnd(1, Lang.T("Você está na banda de 2,4 GHz, mais lenta e congestionada, e nenhuma rede de 5 GHz apareceu: ligue a banda de 5 GHz no roteador ou aproxime-se dele.")));
                }
                else f.Add(new Fnd(0, string.Format(Lang.T("Você está na banda de {0}, a mais rápida."), band)));

                if (me != null)
                {
                    int[] cand = band == "2.4 GHz" ? new int[] { 1, 6, 11 } : (band == "5 GHz" ? new int[] { 36, 40, 44, 48, 149, 153, 157, 161 } : new int[0]);
                    double mine = ChLoad(bss, me, ch); int best = ch; double bl = mine;
                    foreach (int c in cand) { double l = ChLoad(bss, me, c); if (l < bl - 0.0001) { bl = l; best = c; } }
                    int nb = Neighbors(bss, me, ch);
                    if (best != ch && mine - bl >= 0.5) f.Add(new Fnd(mine - bl >= 1.2 ? 2 : 1, string.Format(Lang.T("O canal {0} está disputado ({1} rede(s) vizinha(s) atrapalhando). Mude o canal do roteador para o {2}: costuma reduzir quedas e ping (botão Abrir o roteador)."), ch, nb, best)));
                    else f.Add(new Fnd(0, string.Format(Lang.T("O canal {0} tem pouca concorrência ({1} rede(s) vizinha(s))."), ch, nb)));
                }

                if (w.Phy > 0 && w.Phy < 7) f.Add(new Fnd(2, Lang.T("A conexão usa um padrão Wi-Fi antigo (802.11 a/b/g): um roteador ou adaptador mais novo pode ser muito mais rápido.")));
                else if (w.Phy == 7) f.Add(new Fnd(1, Lang.T("A conexão usa Wi-Fi 4 (802.11n): um roteador ou adaptador Wi-Fi 5 ou 6 pode ser bem mais rápido.")));
                if (w.Quality >= 70 && w.RxKbps > 0 && w.RxKbps < 100000) f.Add(new Fnd(1, string.Format(Lang.T("Velocidade de conexão baixa ({0} Mbps) mesmo com bom sinal: no roteador, use largura de canal de 80 MHz em 5 GHz (ou 40 MHz em 2,4 GHz)."), w.RxKbps / 1000)));
            }
            else
            {
                try
                {
                    foreach (NetworkInterface ni in NetTools.Active())
                    {
                        if (ni.NetworkInterfaceType != NetworkInterfaceType.Ethernet && ni.NetworkInterfaceType != NetworkInterfaceType.GigabitEthernet) continue;
                        long mb = ni.Speed / 1000000;
                        if (mb > 0 && mb < 1000) f.Add(new Fnd(2, string.Format(Lang.T("O cabo de rede está a {0} Mbps: troque o cabo (Cat5e ou superior) ou a porta do roteador para chegar a 1 Gbps."), mb)));
                        else f.Add(new Fnd(0, string.Format(Lang.T("Cabo de rede a {0} Mbps."), mb)));
                    }
                }
                catch { }
                if (f.Count == 0) f.Add(new Fnd(2, Lang.T("Nenhuma conexão de rede ativa encontrada.")));
            }

            f.Add(NetBoost.IsOn() ? new Fnd(0, Lang.T("Internet no máximo: ligada (sem limites do Windows e sem economia de energia na placa).")) : new Fnd(1, Lang.T("Internet no máximo está desligada: ela tira limites do Windows para jogos e a economia de energia da placa de rede. Use o botão Internet no máximo.")));

            int avg, jit, loss;
            if (gateway.Length > 0)
            {
                say(Lang.T("Medindo a latência até o roteador..."));
                PingStats(gateway, 15, out avg, out jit, out loss);
                int lv = (loss >= 3 || avg >= 30 || avg < 0) ? 2 : ((loss >= 1 || avg >= 12 || jit >= 15) ? 1 : 0);
                string t = string.Format(Lang.T("Latência até o roteador: {0} ms (variação {1} ms, perda {2}%)."), Ms(avg), jit, loss);
                if (lv > 0) t += " " + Lang.T("Isso indica problema no Wi-Fi ou no cabo entre o PC e o roteador.");
                f.Add(new Fnd(lv, t));
                int gl = lv;
                say(Lang.T("Medindo a latência até a internet..."));
                PingStats("1.1.1.1", 15, out avg, out jit, out loss);
                lv = (loss >= 3 || avg >= 150 || avg < 0) ? 2 : ((loss >= 1 || avg >= 80 || jit >= 25) ? 1 : 0);
                t = string.Format(Lang.T("Latência até a internet: {0} ms (variação {1} ms, perda {2}%)."), Ms(avg), jit, loss);
                if (lv > 0 && gl == 0) t += " " + Lang.T("Como o roteador responde bem, o problema está fora de casa (provedor).");
                f.Add(new Fnd(lv, t));
            }

            say(Lang.T("Medindo a velocidade de download..."));
            double mbps = SpeedTest();
            if (mbps < 0) f.Add(new Fnd(1, Lang.T("Não foi possível medir a velocidade (sem internet?).")));
            else f.Add(new Fnd(mbps < 10 ? 2 : (mbps < 30 ? 1 : 0), string.Format(Lang.T("Velocidade de download: {0} Mbps."), mbps.ToString("0.0"))));
            return f;
        }

        // baixa ate ~25 MB do servidor de testes da Cloudflare por no maximo 8 s
        static double SpeedTest()
        {
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;
                HttpWebRequest rq = (HttpWebRequest)WebRequest.Create("https://speed.cloudflare.com/__down?bytes=25000000");
                rq.Timeout = 8000; rq.UserAgent = "BMonitorHUD";
                long total = 0; Stopwatch sw = null;
                using (WebResponse rs = rq.GetResponse())
                using (Stream s = rs.GetResponseStream())
                {
                    byte[] buf = new byte[65536]; int n; sw = Stopwatch.StartNew();
                    while ((n = s.Read(buf, 0, buf.Length)) > 0) { total += n; if (sw.ElapsedMilliseconds > 8000) break; }
                    sw.Stop();
                }
                return sw.ElapsedMilliseconds <= 0 ? -1 : total * 8.0 / 1000000.0 / (sw.ElapsedMilliseconds / 1000.0);
            }
            catch { return -1; }
        }

        void Show_(List<Fnd> f)
        {
            if (IsDisposed) return;
            running = false; run.Enabled = true; router.Enabled = gateway.Length > 0; five.Enabled = fiveProfile.Length > 0; prog.Text = ""; RefreshBoost();
            box.SuspendLayout(); box.Controls.Clear();
            int y = 0, bad = 0, warn = 0;
            Font fn = new Font(Lang.T("Segoe UI"), 9);
            foreach (Fnd x in f)
            {
                if (x.Lv == 2) bad++; else if (x.Lv == 1) warn++;
                Color c = x.Lv == 0 ? Color.FromArgb(70, 200, 110) : (x.Lv == 1 ? Color.FromArgb(235, 190, 60) : Color.FromArgb(235, 90, 80));
                Label dot = new Label(); dot.Text = "●"; dot.ForeColor = c; dot.Font = new Font("Segoe UI", 12f); dot.SetBounds(2, y - 3, 24, 24); box.Controls.Add(dot);
                int h = TextRenderer.MeasureText(x.Tx, fn, new Size(630, 0), TextFormatFlags.WordBreak).Height + 6;
                Label t = new Label(); t.Text = x.Tx; t.ForeColor = Theme.Text; t.SetBounds(30, y, 630, h); box.Controls.Add(t);
                y += h + 8;
            }
            box.ResumeLayout();
            int s = Math.Max(0, 100 - 15 * bad - 7 * warn);
            score.Text = Lang.T("Nota da conexão: ") + s + " / 100";
            score.ForeColor = s >= 85 ? Color.FromArgb(70, 200, 110) : (s >= 60 ? Color.FromArgb(235, 190, 60) : Color.FromArgb(235, 90, 80));
        }
    }
}
