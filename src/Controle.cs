using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

namespace PCMonitor
{
    // Aparelho pareado (celular/tablet) com permissao de controlar o PC. Nivel 1 = Controlar, nivel 2 = Administrar (precisa de PIN).
    public class RemoteDevice
    {
        public string Hash = "", Name = ""; public int Level = 1; public DateTime Created = DateTime.Now, LastSeen = DateTime.Now;
        public string LevelText { get { return Level >= 2 ? Lang.T("Administrar") : Lang.T("Controlar"); } }
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  Controle do PC pelo celular: pareamento por aparelho, PIN, programas abertos e energia.
    //  Tudo vem DESLIGADO (AppSettings.RemoteOn) e so vale na rede local; o que e perigoso exige aparelho Administrador + PIN.
    // ══════════════════════════════════════════════════════════════════════════
    public static class RemoteControl
    {
        public static readonly object Sync = new object();
        public static List<RemoteDevice> Devices = new List<RemoteDevice>();
        static string pinSalt = "", pinHash = "";
        static int pinFails; static DateTime pinLock = DateTime.MinValue;
        public static Action<string, string> Notify;                     // aviso na bandeja do PC (titulo, texto)
        public static Func<string, string, string, bool> OnSetting;       // muda uma configuracao do HUD (definido pela janela principal)

        static string FilePath() { string f = AppData.Combine("dispositivos.txt"); try { Directory.CreateDirectory(Path.GetDirectoryName(f)); } catch { } return f; }
        static string Sha(string s) { using (SHA256 h = SHA256.Create()) { byte[] b = h.ComputeHash(Encoding.UTF8.GetBytes(s)); StringBuilder sb = new StringBuilder(); foreach (byte x in b) sb.Append(x.ToString("x2")); return sb.ToString(); } }
        static string Rand(int bytes) { byte[] b = new byte[bytes]; using (RNGCryptoServiceProvider r = new RNGCryptoServiceProvider()) r.GetBytes(b); StringBuilder sb = new StringBuilder(); foreach (byte x in b) sb.Append(x.ToString("x2")); return sb.ToString(); }
        static string Clean(string s) { if (s == null) return ""; s = s.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim(); return s.Length > 40 ? s.Substring(0, 40) : s; }

        public static void Load()
        {
            try
            {
                lock (Sync)
                {
                    Devices.Clear(); pinSalt = ""; pinHash = "";
                    string f = FilePath(); if (!File.Exists(f)) return;
                    foreach (string ln in File.ReadAllLines(f, Encoding.UTF8))
                    {
                        string[] p = ln.Split('\t');
                        if (p[0] == "pin" && p.Length >= 3) { pinSalt = p[1]; pinHash = p[2]; }
                        else if (p[0] == "dev" && p.Length >= 6)
                        {
                            RemoteDevice d = new RemoteDevice(); d.Hash = p[1]; d.Name = p[2]; int lv; d.Level = int.TryParse(p[3], out lv) && lv >= 2 ? 2 : 1;
                            long a, b; if (long.TryParse(p[4], out a)) d.Created = new DateTime(a); if (long.TryParse(p[5], out b)) d.LastSeen = new DateTime(b);
                            Devices.Add(d);
                        }
                    }
                }
            }
            catch (Exception ex) { Log.Write("Controle remoto: nao li os aparelhos: " + ex.Message); }
        }

        static void Save()
        {
            try
            {
                StringBuilder sb = new StringBuilder();
                if (pinHash.Length > 0) sb.Append("pin\t").Append(pinSalt).Append('\t').Append(pinHash).Append("\r\n");
                foreach (RemoteDevice d in Devices) sb.Append("dev\t").Append(d.Hash).Append('\t').Append(d.Name).Append('\t').Append(d.Level).Append('\t').Append(d.Created.Ticks).Append('\t').Append(d.LastSeen.Ticks).Append("\r\n");
                File.WriteAllText(FilePath(), sb.ToString(), new UTF8Encoding(false));
            }
            catch (Exception ex) { Log.Write("Controle remoto: nao salvei os aparelhos: " + ex.Message); }
        }

        // ---- PIN ----
        public static bool HasPin { get { lock (Sync) return pinHash.Length > 0; } }
        public static bool PinLocked { get { return DateTime.Now < pinLock; } }
        public static bool ValidPin(string pin) { if (pin == null || pin.Length < 4 || pin.Length > 8) return false; foreach (char c in pin) if (c < '0' || c > '9') return false; return true; }
        public static bool SetPin(string pin)
        {
            if (!ValidPin(pin)) return false;
            lock (Sync) { pinSalt = Rand(8); pinHash = Sha(pinSalt + pin); Save(); }
            Log.Write("Controle remoto: PIN definido"); return true;
        }
        public static void ClearPin() { lock (Sync) { pinSalt = ""; pinHash = ""; Save(); } }
        public static bool CheckPin(string pin)
        {
            lock (Sync)
            {
                if (pinHash.Length == 0 || DateTime.Now < pinLock || !ValidPin(pin)) { if (pinHash.Length > 0) Fail(ref pinFails, ref pinLock); return false; }
                if (Sha(pinSalt + pin) == pinHash) { pinFails = 0; return true; }
                Fail(ref pinFails, ref pinLock); return false;
            }
        }
        static void Fail(ref int n, ref DateTime until) { n++; if (n >= 5) { n = 0; until = DateTime.Now.AddMinutes(5); Log.Write("Controle remoto: muitas tentativas erradas, bloqueado por 5 minutos"); } }

        // ---- pareamento ----
        // Quem abre o painel (QR ou link, que ja levam a chave) escolhe o nivel no proprio aparelho:
        // Controlar (1) entra direto e avisa na bandeja do PC; Administrar (2) exige o PIN.
        // Aberto no proprio PC (segundo monitor, navegador do PC) vira Administrador sem perguntar.
        // Devolve o token do aparelho (so o aparelho guarda; aqui fica so o hash) ou null com o motivo em err.
        public static string TryPair(int want, string pin, string name, bool self, out int level, out string err)
        {
            level = 0; err = ""; RemoteDevice d;
            lock (Sync)
            {
                if (!AppSettings.RemoteOn) { err = "off"; return null; }
                if (self) want = 2;
                else if (want == 2)
                {
                    if (pinHash.Length == 0) { err = "nopin"; return null; }
                    if (!CheckPin(pin)) { err = "pin"; return null; }
                }
                else if (want != 1) { err = "bad"; return null; }
                if (Devices.Count >= 30) { err = "full"; return null; }
                string tk = Rand(16), nm = Clean(name).Length == 0 ? Lang.T("Aparelho") : Clean(name);
                d = new RemoteDevice(); d.Hash = Sha(tk); d.Name = self ? Lang.T("Este PC") + " (" + nm + ")" : nm; d.Level = want; Devices.Add(d);
                Save(); level = d.Level;
                Log.Write("Controle remoto: aparelho pareado: " + d.Name + " (" + d.LevelText + ")");
                if (!self) Tell(Lang.T("Novo aparelho pareado"), d.Name + " · " + d.LevelText);
                return tk;
            }
        }

        public static int LevelOf(string token)
        {
            if (!AppSettings.RemoteOn || string.IsNullOrEmpty(token)) return 0;
            string h = Sha(token);
            lock (Sync)
            {
                foreach (RemoteDevice d in Devices)
                    if (d.Hash == h) { if ((DateTime.Now - d.LastSeen).TotalMinutes >= 1) { d.LastSeen = DateTime.Now; Save(); } return d.Level; }
            }
            return 0;
        }
        public static string NameOf(string token)
        {
            if (string.IsNullOrEmpty(token)) return "?"; string h = Sha(token);
            lock (Sync) foreach (RemoteDevice d in Devices) if (d.Hash == h) return d.Name;
            return "?";
        }
        public static void Remove(RemoteDevice d) { lock (Sync) { Devices.Remove(d); Save(); } Log.Write("Controle remoto: aparelho removido: " + d.Name); }
        public static void RemoveAll() { lock (Sync) { Devices.Clear(); Save(); } Log.Write("Controle remoto: todos os aparelhos removidos"); }
        public static void SetLevel(RemoteDevice d, int level) { lock (Sync) { d.Level = level >= 2 ? 2 : 1; Save(); } }

        // ---- programas abertos ----
        delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc p, IntPtr l);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr h);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool LockWorkStation();
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int val, int size);

        static string Esc(string t)
        {
            if (t == null) return ""; StringBuilder b = new StringBuilder();
            foreach (char ch in t) { if (ch == '\\' || ch == '"') b.Append('\\').Append(ch); else if (ch < ' ') b.Append(' '); else b.Append(ch); }
            return b.ToString();
        }

        static readonly string[] Protected = new string[] { "system", "idle", "smss", "csrss", "wininit", "winlogon", "services", "lsass", "svchost", "dwm", "explorer", "fontdrvhost", "registry", "memory compression", "bmonitorhud", "searchhost", "startmenuexperiencehost", "shellexperiencehost", "textinputhost", "sihost", "ctfmon", "taskhostw" };

        public static string AppsJson()
        {
            List<string> items = new List<string>(); uint self = (uint)Process.GetCurrentProcess().Id; Dictionary<uint, bool> seen = new Dictionary<uint, bool>();
            EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                try
                {
                    if (!IsWindowVisible(h) || GetWindow(h, 4) != IntPtr.Zero) return true;
                    int len = GetWindowTextLength(h); if (len <= 0) return true;
                    int ex = GetWindowLong(h, -20); if ((ex & 0x80) != 0 && (ex & 0x40000) == 0) return true;
                    int cloaked; if (DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return true;
                    uint pid; GetWindowThreadProcessId(h, out pid); if (pid == self) return true;
                    StringBuilder sb = new StringBuilder(len + 2); GetWindowText(h, sb, sb.Capacity); string title = sb.ToString();
                    if (title == "Program Manager") return true;
                    string pn = "", mb = "0"; bool prot = false;
                    try { using (Process p = Process.GetProcessById((int)pid)) { pn = p.ProcessName; mb = (p.WorkingSet64 / 1048576).ToString(); } } catch { return true; }
                    foreach (string x in Protected) if (pn.Equals(x, StringComparison.OrdinalIgnoreCase)) prot = true;
                    if (title.Length > 70) title = title.Substring(0, 70);
                    items.Add("{\"h\":" + h.ToInt64() + ",\"p\":" + pid + ",\"n\":\"" + Esc(pn) + "\",\"t\":\"" + Esc(title) + "\",\"m\":" + mb + ",\"pr\":" + (prot ? 1 : 0) + "}");
                }
                catch { }
                return items.Count < 60;
            }, IntPtr.Zero);
            return "{\"apps\":[" + string.Join(",", items.ToArray()) + "]}";
        }

        // fecha a janela do jeito normal (o programa ainda pode perguntar se quer salvar)
        public static bool CloseWindow(long hwnd, uint pid, string dev)
        {
            IntPtr h = new IntPtr(hwnd); if (!IsWindow(h)) return false;
            uint real; GetWindowThreadProcessId(h, out real); if (real != pid || real == (uint)Process.GetCurrentProcess().Id) return false;
            Log.Write("Controle remoto (" + dev + "): fechar janela do processo " + pid);
            return PostMessage(h, 0x0010, IntPtr.Zero, IntPtr.Zero);
        }

        // encerra o processo a forca (so Administrador + PIN); nunca mexe nos do Windows nem no proprio BMonitor
        public static bool KillProcess(int pid, string dev)
        {
            try
            {
                if (pid == Process.GetCurrentProcess().Id) return false;
                using (Process p = Process.GetProcessById(pid))
                {
                    foreach (string x in Protected) if (p.ProcessName.Equals(x, StringComparison.OrdinalIgnoreCase)) return false;
                    Log.Write("Controle remoto (" + dev + "): encerrar a forca '" + p.ProcessName + "' (" + pid + ")");
                    p.Kill(); return true;
                }
            }
            catch { return false; }
        }

        // ---- processos pesados (agrupados por nome, com as instancias) ----
        public static string ProcsJson()
        {
            Dictionary<int, TimeSpan> t0 = new Dictionary<int, TimeSpan>(); Process[] all = Process.GetProcesses();
            foreach (Process p in all) { try { t0[p.Id] = p.TotalProcessorTime; } catch { } }
            DateTime a = DateTime.UtcNow; System.Threading.Thread.Sleep(400); double el = (DateTime.UtcNow - a).TotalSeconds * Environment.ProcessorCount;
            Dictionary<string, List<string>> inst = new Dictionary<string, List<string>>(); Dictionary<string, double[]> sum = new Dictionary<string, double[]>();
            int self = Process.GetCurrentProcess().Id;
            foreach (Process p in all)
            {
                try
                {
                    if (p.Id == self || p.Id <= 4) continue;
                    string n = p.ProcessName; TimeSpan b; double cpu = 0;
                    if (t0.TryGetValue(p.Id, out b)) cpu = Math.Max(0, (p.TotalProcessorTime - b).TotalSeconds / el * 100);
                    double mb = p.WorkingSet64 / 1048576.0; long ago = 0; try { ago = (long)(DateTime.Now - p.StartTime).TotalSeconds; } catch { }
                    if (!inst.ContainsKey(n)) { inst[n] = new List<string>(); sum[n] = new double[2]; }
                    sum[n][0] += cpu; sum[n][1] += mb;
                    if (inst[n].Count < 25) inst[n].Add("{\"p\":" + p.Id + ",\"c\":" + cpu.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + ",\"m\":" + (int)mb + ",\"a\":" + ago + "}");
                }
                catch { }
                finally { p.Dispose(); }
            }
            List<KeyValuePair<string, double[]>> top = new List<KeyValuePair<string, double[]>>(sum);
            top.Sort(delegate(KeyValuePair<string, double[]> x, KeyValuePair<string, double[]> y) { return y.Value[1].CompareTo(x.Value[1]); });
            List<string> items = new List<string>();
            for (int i = 0; i < top.Count && i < 14; i++)
            {
                string n = top[i].Key; bool prot = false; foreach (string x in Protected) if (n.Equals(x, StringComparison.OrdinalIgnoreCase)) prot = true;
                items.Add("{\"n\":\"" + Esc(n) + "\",\"c\":" + inst[n].Count + ",\"cpu\":" + top[i].Value[0].ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + ",\"m\":" + (int)top[i].Value[1] + ",\"pr\":" + (prot ? 1 : 0) + ",\"i\":[" + string.Join(",", inst[n].ToArray()) + "]}");
            }
            return "{\"p\":[" + string.Join(",", items.ToArray()) + "]}";
        }

        // encerra todas as instancias de um programa (Administrador + PIN); respeita a lista de protegidos
        public static bool KillByName(string name, string dev)
        {
            if (string.IsNullOrEmpty(name)) return false;
            bool any = false;
            foreach (Process p in Process.GetProcessesByName(name)) { int id = p.Id; p.Dispose(); if (KillProcess(id, dev)) any = true; }
            return any;
        }

        // ---- energia ----
        static void RunShutdown(string args) { try { ProcessStartInfo psi = new ProcessStartInfo("shutdown.exe", args); psi.UseShellExecute = false; psi.CreateNoWindow = true; Process.Start(psi); } catch (Exception ex) { Log.Write("Controle remoto: shutdown: " + ex.Message); } }

        // lock/cancel: nivel Controlar; sleep/restart/shutdown: Administrar + PIN (verificado antes de chegar aqui). Reiniciar/desligar dao 20 s para cancelar.
        public static bool Power(string kind, string dev)
        {
            Log.Write("Controle remoto (" + dev + "): energia '" + kind + "'");
            switch (kind)
            {
                case "lock": return LockWorkStation();
                case "screen": return PostMessage(new IntPtr(0xFFFF), 0x0112, new IntPtr(0xF170), new IntPtr(2));   // desliga so a tela (mexer o mouse liga de novo)
                case "sleep":
                    System.Threading.ThreadPool.QueueUserWorkItem(delegate { System.Threading.Thread.Sleep(1500); try { Application.SetSuspendState(PowerState.Suspend, false, false); } catch { } });
                    return true;
                case "restart":
                    RunShutdown("/r /t 20 /c \"BMonitor HUD: reiniciando a pedido de " + dev.Replace("\"", "") + "\""); Tell(Lang.T("Reiniciando em 20 segundos"), Lang.T("Pedido pelo celular: ") + dev); return true;
                case "shutdown":
                    RunShutdown("/s /t 20 /c \"BMonitor HUD: desligando a pedido de " + dev.Replace("\"", "") + "\""); Tell(Lang.T("Desligando em 20 segundos"), Lang.T("Pedido pelo celular: ") + dev); return true;
                case "cancel":
                    RunShutdown("/a"); Tell(Lang.T("Desligamento cancelado"), Lang.T("Cancelado pelo celular: ") + dev); return true;
            }
            return false;
        }
        static void Tell(string title, string text) { try { if (Notify != null) Notify(title, text); } catch { } }
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  Janelas: definir o PIN e mudar a permissao de um aparelho
    // ══════════════════════════════════════════════════════════════════════════
    public class PinForm : Form
    {
        TextBox a, b; Label msg;
        PinForm()
        {
            Text = Lang.T("PIN do controle pelo celular"); FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false; Font = new Font(Lang.T("Segoe UI"), 9); ClientSize = new Size(380, 230);
            Label l1 = new Label(); l1.Text = Lang.T("Crie um PIN de 4 a 8 números. Ele é pedido para parear um aparelho como Administrador e para desligar, reiniciar, suspender ou forçar o fechamento de programas."); l1.SetBounds(20, 16, 340, 52); Controls.Add(l1);
            Label l2 = new Label(); l2.Text = Lang.T("Novo PIN:"); l2.SetBounds(20, 80, 100, 20); Controls.Add(l2);
            a = new TextBox(); a.UseSystemPasswordChar = true; a.MaxLength = 8; a.SetBounds(130, 77, 220, 24); Controls.Add(a);
            Label l3 = new Label(); l3.Text = Lang.T("Repita:"); l3.SetBounds(20, 112, 100, 20); Controls.Add(l3);
            b = new TextBox(); b.UseSystemPasswordChar = true; b.MaxLength = 8; b.SetBounds(130, 109, 220, 24); Controls.Add(b);
            msg = new Label(); msg.SetBounds(20, 142, 340, 20); msg.ForeColor = Theme.Warn; Controls.Add(msg);
            GamerButton ok = new GamerButton(); ok.Primary = true; ok.Text = Lang.T("Salvar PIN"); ok.SetBounds(150, 178, 110, 32);
            ok.Click += delegate
            {
                if (!RemoteControl.ValidPin(a.Text)) { msg.Text = Lang.T("Use de 4 a 8 números."); return; }
                if (a.Text != b.Text) { msg.Text = Lang.T("Os dois PINs são diferentes."); return; }
                RemoteControl.SetPin(a.Text); DialogResult = DialogResult.OK; Close();
            };
            GamerButton cancel = new GamerButton(); cancel.Text = Lang.T("Cancelar"); cancel.SetBounds(270, 178, 90, 32); cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(ok); Controls.Add(cancel); AcceptButton = ok; CancelButton = cancel;
            Theme.Apply(this);
        }
        public static bool Ask(IWin32Window owner) { using (PinForm f = new PinForm()) return f.ShowDialog(owner) == DialogResult.OK; }
    }

    public class PermForm : Form
    {
        RadioButton rc, ra; int chosen = -1;
        PermForm(RemoteDevice d)
        {
            Text = Lang.T("Mudar permissão"); FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false; Font = new Font(Lang.T("Segoe UI"), 9); ClientSize = new Size(440, 270);
            Label h = new Label(); h.Font = Fonts.SansSemi(11f); h.Text = d.Name; h.SetBounds(20, 16, 400, 24); Controls.Add(h);
            Label cur = new Label(); cur.Text = Lang.T("Permissão atual: ") + d.LevelText; cur.ForeColor = Theme.Accent; cur.SetBounds(20, 42, 400, 20); Controls.Add(cur);
            rc = new RadioButton(); rc.Text = Lang.T("Controlar"); rc.Font = Fonts.SansSemi(10f); rc.SetBounds(20, 76, 400, 24); Controls.Add(rc);
            Label rcN = new Label(); rcN.Text = Lang.T("Programas abertos, aparência e bloquear o PC. Não desliga nem reinicia."); rcN.ForeColor = Theme.Dim; rcN.SetBounds(42, 100, 380, 34); Controls.Add(rcN);
            ra = new RadioButton(); ra.Text = Lang.T("Administrar"); ra.Font = Fonts.SansSemi(10f); ra.SetBounds(20, 140, 400, 24); Controls.Add(ra);
            Label raN = new Label(); raN.Text = Lang.T("Também desliga, reinicia e suspende o PC e força o fechamento de programas, sempre com o PIN."); raN.ForeColor = Theme.Dim; raN.SetBounds(42, 164, 380, 34); Controls.Add(raN);
            if (d.Level >= 2) ra.Checked = true; else rc.Checked = true;
            GamerButton ok = new GamerButton(); ok.Primary = true; ok.Text = Lang.T("Salvar"); ok.SetBounds(228, 218, 100, 32); Controls.Add(ok);
            ok.Click += delegate
            {
                int nl = ra.Checked ? 2 : 1;
                if (nl == 2 && !RemoteControl.HasPin) { MessageBox.Show(this, Lang.T("Defina um PIN antes de criar um aparelho Administrador."), Lang.T("BMonitor HUD"), MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
                chosen = nl; DialogResult = DialogResult.OK;
            };
            GamerButton cn = new GamerButton(); cn.Text = Lang.T("Cancelar"); cn.SetBounds(338, 218, 82, 32); cn.Click += delegate { DialogResult = DialogResult.Cancel; }; Controls.Add(cn);
            AcceptButton = ok; CancelButton = cn;
            Theme.Apply(this);
        }
        // Devolve o novo nível (1 ou 2) ou -1 se cancelou.
        public static int Ask(IWin32Window owner, RemoteDevice d)
        {
            using (PermForm f = new PermForm(d)) return f.ShowDialog(owner) == DialogResult.OK ? f.chosen : -1;
        }
    }
}
