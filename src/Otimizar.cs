using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PCMonitor
{
    // ══════════════════════════════════════════════════════════════════════════
    //  1) Programas pesados em segundo plano: lista o que mais gasta memoria/CPU e encerra o que a pessoa marcar
    // ══════════════════════════════════════════════════════════════════════════
    public class HogItem { public string Name, Title; public int Count; public long MemMB; public double Cpu; }

    public static class AppHogs
    {
        // processos do sistema e do proprio programa nunca aparecem
        static readonly string[] Keep = new string[] {
            "explorer", "svchost", "csrss", "dwm", "winlogon", "wininit", "services", "lsass", "system", "idle", "registry", "smss",
            "fontdrvhost", "sihost", "ctfmon", "taskhostw", "runtimebroker", "searchhost", "searchindexer", "startmenuexperiencehost",
            "shellexperiencehost", "textinputhost", "audiodg", "msmpeng", "nissrv", "securityhealthservice", "securityhealthsystray",
            "bmonitorhud", "lockapp", "applicationframehost", "conhost", "wudfhost", "spoolsv", "claude", "cmd", "powershell", "dllhost" };

        static bool Protected(Process p, string sysRoot)
        {
            try
            {
                if (p.Id <= 4 || p.Id == Process.GetCurrentProcess().Id) return true;
                if (Array.IndexOf(Keep, p.ProcessName.ToLowerInvariant()) >= 0) return true;
                string path = p.MainModule.FileName;   // sem acesso = nao mexe
                return path.StartsWith(sysRoot, StringComparison.OrdinalIgnoreCase);
            }
            catch { return true; }
        }

        // mede 0,8 s para calcular o uso de CPU de cada processo
        public static List<HogItem> Scan()
        {
            string sys = Environment.GetEnvironmentVariable("SystemRoot") ?? @"C:\Windows";
            int me = Process.GetCurrentProcess().SessionId;
            Dictionary<int, double> t0 = new Dictionary<int, double>();
            Process[] a = Process.GetProcesses();
            foreach (Process p in a) { try { t0[p.Id] = p.TotalProcessorTime.TotalMilliseconds; } catch { } }
            DateTime s0 = DateTime.UtcNow;
            Thread.Sleep(800);
            double wall = (DateTime.UtcNow - s0).TotalMilliseconds * Environment.ProcessorCount;
            Dictionary<string, HogItem> g = new Dictionary<string, HogItem>();
            foreach (Process p in Process.GetProcesses())
            {
                try
                {
                    if (p.SessionId != me || Protected(p, sys)) continue;
                    string n = p.ProcessName;
                    HogItem h; if (!g.TryGetValue(n, out h)) { h = new HogItem(); h.Name = n; h.Title = ""; g[n] = h; }
                    h.Count++; h.MemMB += p.WorkingSet64 / 1048576L;
                    double b; if (t0.TryGetValue(p.Id, out b)) h.Cpu += (p.TotalProcessorTime.TotalMilliseconds - b) * 100.0 / wall;
                    if (h.Title.Length == 0 && !string.IsNullOrEmpty(p.MainWindowTitle)) h.Title = p.MainWindowTitle;
                }
                catch { }
            }
            List<HogItem> l = new List<HogItem>();
            foreach (HogItem h in g.Values) if (h.MemMB >= 120 || h.Cpu >= 3) l.Add(h);
            l.Sort(delegate(HogItem x, HogItem y) { return y.MemMB.CompareTo(x.MemMB); });
            if (l.Count > 40) l.RemoveRange(40, l.Count - 40);
            return l;
        }

        // encerra todos os processos com esse nome; devolve quantos fechou
        public static int Kill(string name)
        {
            int n = 0;
            foreach (Process p in Process.GetProcessesByName(name))
            {
                try { p.Kill(); p.WaitForExit(2500); n++; } catch { }
            }
            if (n > 0) Log.Write("Programa encerrado pela lista de pesados: " + name + " (" + n + ")");
            return n;
        }
    }

    public class HogForm : Form
    {
        ListView lv; Label status; Button kill, refresh; List<HogItem> items = new List<HogItem>();

        readonly bool pick;
        public HogForm() : this(false) { }
        public HogForm(bool pickMode)
        {
            pick = pickMode;
            Text = Lang.T("Programas pesados em segundo plano");
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = true;
            Font = new Font(Lang.T("Segoe UI"), 9);
            ClientSize = new Size(700, 500);
            MinimizeBox = false; MaximizeBox = false;
            FormBorderStyle = FormBorderStyle.FixedDialog;

            Label top = new Label();
            top.Text = Lang.T("Programas do seu usu\u00E1rio que mais usam mem\u00F3ria e CPU agora. Marque os que voc\u00EA n\u00E3o precisa e clique em Encerrar: eles s\u00E3o fechados na hora e a mem\u00F3ria \u00E9 liberada. Salve seu trabalho antes. Itens do Windows, antiv\u00EDrus e este programa n\u00E3o aparecem.");
            top.SetBounds(10, 8, 680, 52); Controls.Add(top);

            lv = new ListView();
            lv.View = View.Details; lv.CheckBoxes = true; lv.FullRowSelect = true;
            lv.Columns.Add(Lang.T("Programa"), 150); lv.Columns.Add(Lang.T("Processos"), 70); lv.Columns.Add(Lang.T("Mem\u00F3ria (MB)"), 100); lv.Columns.Add("CPU %", 70); lv.Columns.Add(Lang.T("Janela"), 270);
            lv.SetBounds(10, 64, 680, 340);
            Controls.Add(lv);

            status = new Label(); status.SetBounds(10, 410, 680, 34); Controls.Add(status);

            refresh = new GamerButton(); refresh.Text = Lang.T("Atualizar"); refresh.SetBounds(10, 454, 110, 32);
            refresh.Click += delegate { Reload_(); };
            kill = new GamerButton(); kill.Text = pick ? Lang.T("Usar no Modo Foco") : Lang.T("Encerrar selecionados"); kill.SetBounds(130, 454, 190, 32);
            kill.Click += delegate { if (pick) SavePick(); else KillChecked(); };
            Button close = new GamerButton(); close.Text = Lang.T("Fechar"); close.SetBounds(590, 454, 100, 32);
            close.Click += delegate { Close(); };
            Controls.Add(refresh); Controls.Add(kill); Controls.Add(close);
            Theme.Apply(this);
            Reload_();
        }

        void Reload_()
        {
            status.Text = Lang.T("Medindo o uso dos programas...");
            kill.Enabled = false; refresh.Enabled = false;
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<HogItem> l = new List<HogItem>();
                try { l = AppHogs.Scan(); } catch { }
                try { BeginInvoke(new MethodInvoker(delegate { Show_(l); })); } catch { }
            });
        }

        void Show_(List<HogItem> l)
        {
            if (IsDisposed) return;
            items = l; lv.Items.Clear();
            long total = 0;
            foreach (HogItem h in l)
            {
                ListViewItem li = new ListViewItem(h.Name);
                li.SubItems.Add(h.Count.ToString()); li.SubItems.Add(h.MemMB.ToString()); li.SubItems.Add(h.Cpu.ToString("0.0")); li.SubItems.Add(h.Title);
                li.Tag = h; li.Checked = pick && Boost.FocusApps().Contains(h.Name); lv.Items.Add(li); total += h.MemMB;
            }
            status.Text = l.Count == 0 ? Lang.T("Nada pesado em segundo plano agora.") : l.Count + Lang.T(" programa(s), ") + total + Lang.T(" MB no total.");
            kill.Enabled = true; refresh.Enabled = true;
        }

        void SavePick()
        {
            List<string> n = new List<string>();
            foreach (ListViewItem li in lv.Items) if (li.Checked) n.Add(((HogItem)li.Tag).Name);
            Boost.SetFocusApps(n); Close();
        }

        void KillChecked()
        {
            List<HogItem> sel = new List<HogItem>();
            foreach (ListViewItem li in lv.Items) if (li.Checked) sel.Add((HogItem)li.Tag);
            if (sel.Count == 0) { status.Text = Lang.T("Marque pelo menos um programa."); return; }
            long mb = 0; foreach (HogItem h in sel) mb += h.MemMB;
            if (MessageBox.Show(this, Lang.T("Encerrar ") + sel.Count + Lang.T(" programa(s)? Trabalho n\u00E3o salvo neles ser\u00E1 perdido."), Lang.T("Encerrar programas"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            Cursor = Cursors.WaitCursor;
            int ok = 0, fail = 0;
            foreach (HogItem h in sel) { if (AppHogs.Kill(h.Name) > 0) ok++; else fail++; }
            Cursor = Cursors.Default;
            Reload_();
            status.Text = ok + Lang.T(" encerrado(s), cerca de ") + mb + Lang.T(" MB liberados.") + (fail > 0 ? "  " + fail + Lang.T(" n\u00E3o puderam ser fechados.") : "");
        }
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  2) Efeitos visuais do Windows reduzidos (transparencia, animacoes) com um clique, reversivel
    // ══════════════════════════════════════════════════════════════════════════
    public static class VisualFx
    {
        const string Nope = "\u0001";
        class Tw { public string Key, Name; public object Value; public RegistryValueKind Kind; }
        static Tw T(string k, string n, object v, RegistryValueKind kind) { Tw t = new Tw(); t.Key = k; t.Name = n; t.Value = v; t.Kind = kind; return t; }

        static List<Tw> All()
        {
            const string adv = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
            List<Tw> l = new List<Tw>();
            l.Add(T(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 0, RegistryValueKind.DWord));
            l.Add(T(@"Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects", "VisualFXSetting", 2, RegistryValueKind.DWord));
            l.Add(T(adv, "TaskbarAnimations", 0, RegistryValueKind.DWord));
            l.Add(T(adv, "ListviewAlphaSelect", 0, RegistryValueKind.DWord));
            l.Add(T(adv, "ListviewShadow", 0, RegistryValueKind.DWord));
            l.Add(T(@"Control Panel\Desktop\WindowMetrics", "MinAnimate", "0", RegistryValueKind.String));
            return l;
        }

        static string File_() { return AppData.Combine("efeitos_antes.txt"); }

        [DllImport("user32.dll")] static extern bool SystemParametersInfo(uint action, uint param, IntPtr v, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, string l, uint flags, uint timeout, out IntPtr res);

        static bool ClientAnim()
        {
            IntPtr p = Marshal.AllocHGlobal(4);
            try { Marshal.WriteInt32(p, 1); SystemParametersInfo(0x1042, 0, p, 0); return Marshal.ReadInt32(p) != 0; }
            finally { Marshal.FreeHGlobal(p); }
        }
        static void SetClientAnim(bool on) { SystemParametersInfo(0x1043, 0, on ? (IntPtr)1 : IntPtr.Zero, 3); }
        static void SetMinAnim(bool on)
        {
            IntPtr p = Marshal.AllocHGlobal(8);
            try { Marshal.WriteInt32(p, 0, 8); Marshal.WriteInt32(p, 4, on ? 1 : 0); SystemParametersInfo(0x49, 8, p, 3); }
            finally { Marshal.FreeHGlobal(p); }
        }
        static void Broadcast()
        {
            IntPtr r; SendMessageTimeout((IntPtr)0xFFFF, 0x1A, IntPtr.Zero, "ImmersiveColorSet", 2, 1500, out r);
            SendMessageTimeout((IntPtr)0xFFFF, 0x1A, IntPtr.Zero, "WindowMetrics", 2, 1500, out r);
        }

        public static bool IsOn() { return File.Exists(File_()); }

        public static string TurnOn()
        {
            if (IsOn()) return null;
            try
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("@client\t" + (ClientAnim() ? "1" : "0"));
                    foreach (Tw t in All())
                    {
                        object cur = null; RegistryValueKind kind = t.Kind;
                        using (RegistryKey k = Registry.CurrentUser.OpenSubKey(t.Key))
                            if (k != null) { cur = k.GetValue(t.Name, null); if (cur != null) kind = k.GetValueKind(t.Name); }
                        sb.AppendLine(t.Key + "\t" + t.Name + "\t" + kind + "\t" + (cur == null ? Nope : cur.ToString()));
                    }
                Directory.CreateDirectory(Path.GetDirectoryName(File_()));
                File.WriteAllText(File_(), sb.ToString());   // guarda o estado de antes ANTES de mexer
                    foreach (Tw t in All())
                        using (RegistryKey k = Registry.CurrentUser.CreateSubKey(t.Key)) k.SetValue(t.Name, t.Value, t.Kind);
                SetClientAnim(false); SetMinAnim(false); Broadcast();
                Log.Write("Efeitos visuais do Windows reduzidos");
                return null;
            }
            catch (Exception ex) { Log.Write("VisualFx.TurnOn: " + ex.Message); return Lang.T("N\u00E3o foi poss\u00EDvel mudar os efeitos visuais."); }
        }

        public static string TurnOff()
        {
            try
            {
                if (!IsOn()) return null;
                bool client = true; string minAnim = null;
                    foreach (string line in File.ReadAllLines(File_()))
                    {
                        string[] f = line.Split('\t');
                        if (f[0] == "@client") { client = f.Length > 1 && f[1] == "1"; continue; }
                        if (f.Length < 4) continue;
                        if (f[3] == Nope) { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(f[0], true)) if (k != null) k.DeleteValue(f[1], false); continue; }
                        RegistryValueKind kind = (RegistryValueKind)Enum.Parse(typeof(RegistryValueKind), f[2]);
                        object v = kind == RegistryValueKind.DWord ? (object)int.Parse(f[3]) : f[3];
                        using (RegistryKey k = Registry.CurrentUser.CreateSubKey(f[0])) k.SetValue(f[1], v, kind);
                        if (f[1] == "MinAnimate") minAnim = f[3];
                    }
                SetClientAnim(client); SetMinAnim(minAnim != "0"); Broadcast();
                File.Delete(File_());
                Log.Write("Efeitos visuais do Windows restaurados");
                return null;
            }
            catch (Exception ex) { Log.Write("VisualFx.TurnOff: " + ex.Message); return Lang.T("N\u00E3o foi poss\u00EDvel mudar os efeitos visuais."); }
        }
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  3) Rede: limpar cache DNS, medir os servidores DNS e trocar para o mais rapido (com volta ao anterior)
    // ══════════════════════════════════════════════════════════════════════════
    public class DnsCand { public string Name, Ip1, Ip2; public long Ms = -1; public bool IsCurrent; }

    public static class NetTools
    {
        public static List<DnsCand> Candidates()
        {
            List<DnsCand> l = new List<DnsCand>();
            l.Add(Mk("Cloudflare", "1.1.1.1", "1.0.0.1")); l.Add(Mk("Google", "8.8.8.8", "8.8.4.4"));
            l.Add(Mk("Quad9", "9.9.9.9", "149.112.112.112")); l.Add(Mk("OpenDNS", "208.67.222.222", "208.67.220.220"));
            return l;
        }
        static DnsCand Mk(string n, string a, string b) { DnsCand c = new DnsCand(); c.Name = n; c.Ip1 = a; c.Ip2 = b; return c; }

        static string File_() { return AppData.Combine("dns_antes.txt"); }
        public static bool IsApplied() { return File.Exists(File_()); }

        public static int Run(string exe, string args)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(exe, args); psi.UseShellExecute = false; psi.CreateNoWindow = true; psi.RedirectStandardOutput = true;
                using (Process p = Process.Start(psi)) { p.StandardOutput.ReadToEnd(); p.WaitForExit(15000); return p.HasExited ? p.ExitCode : -1; }
            }
            catch { return -1; }
        }

        public static bool FlushDns() { return Run("ipconfig", "/flushdns") == 0; }

        // placas ativas com saida para a internet (IPv4)
        public static List<NetworkInterface> Active()
        {
            List<NetworkInterface> l = new List<NetworkInterface>();
            try
            {
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback || ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    IPInterfaceProperties ip = ni.GetIPProperties();
                    bool gw = false;
                    foreach (GatewayIPAddressInformation g in ip.GatewayAddresses) if (g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)) gw = true;
                    if (gw) l.Add(ni);
                }
            }
            catch { }
            return l;
        }

        public static string CurrentDns()
        {
            try
            {
                List<string> d = new List<string>();
                foreach (NetworkInterface ni in Active())
                    foreach (IPAddress a in ni.GetIPProperties().DnsAddresses) if (a.AddressFamily == AddressFamily.InterNetwork && !d.Contains(a.ToString())) d.Add(a.ToString());
                return string.Join(", ", d.ToArray());
            }
            catch { return ""; }
        }

        static string NameServerOf(string guid)
        {
            try
            {
                using (RegistryKey b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey k = b.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\" + guid))
                    return k == null ? "" : ((k.GetValue("NameServer") as string) ?? "").Trim();
            }
            catch { return ""; }
        }

        // tempo medio (ms) de uma consulta DNS real a esse servidor; -1 se nao respondeu
        public static long Query(string ip)
        {
            try
            {
                byte[] q = Packet();
                long sum = 0; int ok = 0;
                for (int i = 0; i < 5; i++)
                {
                    using (UdpClient u = new UdpClient())
                    {
                        u.Client.ReceiveTimeout = 1500; u.Client.SendTimeout = 1500;
                        u.Connect(ip, 53);
                        Stopwatch sw = Stopwatch.StartNew();
                        u.Send(q, q.Length);
                        IPEndPoint ep = null; byte[] r = u.Receive(ref ep); sw.Stop();
                        if (r.Length > 12 && i > 0) { sum += sw.ElapsedMilliseconds; ok++; }   // a primeira so aquece
                    }
                }
                return ok > 0 ? sum / ok : -1;
            }
            catch { return -1; }
        }
        static byte[] Packet()
        {
            List<byte> b = new List<byte>();
            b.AddRange(new byte[] { 0x12, 0x34, 0x01, 0x00, 0, 1, 0, 0, 0, 0, 0, 0 });
            foreach (string part in "www.google.com".Split('.')) { b.Add((byte)part.Length); b.AddRange(Encoding.ASCII.GetBytes(part)); }
            b.AddRange(new byte[] { 0, 0, 1, 0, 1 });
            return b.ToArray();
        }

        public static string Apply(DnsCand c)
        {
            List<NetworkInterface> act = Active();
            if (act.Count == 0) return Lang.T("Nenhuma conex\u00E3o de rede ativa encontrada.");
            if (!IsApplied())   // guarda o DNS de antes de cada placa (vazio = automatico)
            {
                StringBuilder sb = new StringBuilder();
                foreach (NetworkInterface ni in act) sb.AppendLine(ni.Id + "\t" + ni.Name + "\t" + NameServerOf(ni.Id));
                try { Directory.CreateDirectory(Path.GetDirectoryName(File_())); File.WriteAllText(File_(), sb.ToString()); } catch { }
            }
            int bad = 0;
            foreach (NetworkInterface ni in act)
            {
                string n = "name=\"" + ni.Name + "\"";
                int r = Run("netsh", "interface ip set dns " + n + " static " + c.Ip1 + " primary");
                if (r == 0) Run("netsh", "interface ip add dns " + n + " " + c.Ip2 + " index=2"); else bad++;
            }
            FlushDns();
            Log.Write("DNS trocado para " + c.Name + " (" + c.Ip1 + ")");
            if (bad < act.Count) Changes.Add(Lang.T("DNS trocado para ") + c.Name, "dns");
            return bad == act.Count ? Lang.T("O Windows n\u00E3o aceitou trocar o DNS.") : null;
        }

        public static string Restore()
        {
            try
            {
                if (!File.Exists(File_())) return null;
                int bad = 0;
                foreach (string line in File.ReadAllLines(File_()))
                {
                    string[] f = line.Split('\t');
                    if (f.Length < 3) continue;
                    string n = "name=\"" + f[1] + "\"";
                    string[] ips = f[2].Split(new char[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    int r;
                    if (ips.Length == 0) r = Run("netsh", "interface ip set dns " + n + " dhcp");
                    else
                    {
                        r = Run("netsh", "interface ip set dns " + n + " static " + ips[0] + " primary");
                        for (int i = 1; i < ips.Length; i++) Run("netsh", "interface ip add dns " + n + " " + ips[i] + " index=" + (i + 1));
                    }
                    if (r != 0) bad++;
                }
                FlushDns();
                File.Delete(File_());
                Log.Write("DNS restaurado ao que era antes");
                return bad > 0 ? Lang.T("Alguma placa n\u00E3o p\u00F4de ser restaurada.") : null;
            }
            catch { return Lang.T("N\u00E3o foi poss\u00EDvel restaurar o DNS."); }
        }
    }

    public class NetForm : Form
    {
        ListView lv; Label status, now; Button flush, test, use, back; List<DnsCand> list = new List<DnsCand>();

        public NetForm()
        {
            Text = Lang.T("Rede e DNS");
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = true;
            Font = new Font(Lang.T("Segoe UI"), 9);
            ClientSize = new Size(640, 400);
            MinimizeBox = false; MaximizeBox = false;
            FormBorderStyle = FormBorderStyle.FixedDialog;

            Label top = new Label();
            top.Text = Lang.T("O DNS traduz o endere\u00E7o dos sites e dos jogos em IP; um DNS lento atrasa cada conex\u00E3o. Teste os servidores (tempo real de resposta) e use o mais r\u00E1pido com um clique. A mudan\u00E7a vale na hora e voc\u00EA pode voltar ao DNS de antes quando quiser.");
            top.SetBounds(10, 8, 620, 52); Controls.Add(top);
            now = new Label(); now.SetBounds(10, 62, 620, 20); Controls.Add(now);

            lv = new ListView(); lv.View = View.Details; lv.FullRowSelect = true;
            lv.Columns.Add(Lang.T("Servidor"), 200); lv.Columns.Add("IP", 150); lv.Columns.Add(Lang.T("Resposta (ms)"), 110);
            lv.SetBounds(10, 88, 620, 160); Controls.Add(lv);

            status = new Label(); status.SetBounds(10, 256, 620, 40); Controls.Add(status);

            flush = new GamerButton(); flush.Text = Lang.T("Limpar cache DNS"); flush.SetBounds(10, 304, 190, 32);
            flush.Click += delegate { status.Text = NetTools.FlushDns() ? Lang.T("Cache DNS limpo.") : Lang.T("N\u00E3o foi poss\u00EDvel limpar o cache DNS."); };
            test = new GamerButton(); test.Text = Lang.T("Testar servidores"); test.SetBounds(210, 304, 190, 32);
            test.Click += delegate { RunTest(); };
            use = new GamerButton(); use.Text = Lang.T("Usar o mais r\u00E1pido"); use.SetBounds(410, 304, 220, 32); use.Enabled = false;
            use.Click += delegate { UseBest(); };
            back = new GamerButton(); back.Text = Lang.T("Voltar ao DNS anterior"); back.SetBounds(10, 352, 220, 32);
            back.Click += delegate { Cursor = Cursors.WaitCursor; string e = NetTools.Restore(); Cursor = Cursors.Default; status.Text = e ?? Lang.T("DNS de antes restaurado."); Refresh_(); };
            Button close = new GamerButton(); close.Text = Lang.T("Fechar"); close.SetBounds(530, 352, 100, 32);
            close.Click += delegate { Close(); };
            Controls.Add(flush); Controls.Add(test); Controls.Add(use); Controls.Add(back); Controls.Add(close);
            Theme.Apply(this);
            Refresh_();
            RunTest();
        }

        void Refresh_()
        {
            string c = NetTools.CurrentDns();
            now.Text = Lang.T("DNS em uso: ") + (c.Length == 0 ? Lang.T("n\u00E3o identificado") : c) + (NetTools.IsApplied() ? Lang.T("  (trocado pelo programa)") : "");
            back.Enabled = NetTools.IsApplied();
        }

        void RunTest()
        {
            test.Enabled = false; use.Enabled = false;
            status.Text = Lang.T("Testando os servidores...");
            string cur = NetTools.CurrentDns();
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<DnsCand> l = NetTools.Candidates();
                string first = cur.Split(',')[0].Trim();
                if (first.Length > 0 && l.Find(delegate(DnsCand x) { return x.Ip1 == first || x.Ip2 == first; }) == null)
                { DnsCand c = new DnsCand(); c.Name = Lang.T("Atual"); c.Ip1 = first; c.Ip2 = ""; c.IsCurrent = true; l.Insert(0, c); }
                foreach (DnsCand c in l) c.Ms = NetTools.Query(c.Ip1);
                try { BeginInvoke(new MethodInvoker(delegate { Done(l); })); } catch { }
            });
        }

        void Done(List<DnsCand> l)
        {
            if (IsDisposed) return;
            list = l; lv.Items.Clear();
            DnsCand best = null;
            foreach (DnsCand c in l)
            {
                ListViewItem li = new ListViewItem(c.Name); li.SubItems.Add(c.Ip1); li.SubItems.Add(c.Ms < 0 ? Lang.T("sem resposta") : c.Ms.ToString());
                lv.Items.Add(li);
                if (c.Ms >= 0 && !c.IsCurrent && (best == null || c.Ms < best.Ms)) best = c;
            }
            test.Enabled = true; back.Enabled = NetTools.IsApplied();
            use.Tag = best; use.Enabled = best != null;
            status.Text = best == null ? Lang.T("Nenhum servidor respondeu. Confira sua conex\u00E3o.") : Lang.T("Mais r\u00E1pido: ") + best.Name + " (" + best.Ms + " ms).";
        }

        void UseBest()
        {
            DnsCand b = use.Tag as DnsCand; if (b == null) return;
            Cursor = Cursors.WaitCursor; string e = NetTools.Apply(b); Cursor = Cursors.Default;
            status.Text = e ?? Lang.T("Pronto: agora usando ") + b.Name + ".";
            Refresh_();
        }
    }
}
