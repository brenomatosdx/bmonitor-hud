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
        static string pinSalt = "", pinHash = "", passSalt = "", passHash = "";
        static string pairCode = ""; static DateTime pairExpire = DateTime.MinValue; static int pairLevel = 1;
        static int pairFails, pinFails; static DateTime pairLock = DateTime.MinValue, pinLock = DateTime.MinValue;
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
                    Devices.Clear(); pinSalt = ""; pinHash = ""; passSalt = ""; passHash = "";
                    string f = FilePath(); if (!File.Exists(f)) return;
                    foreach (string ln in File.ReadAllLines(f, Encoding.UTF8))
                    {
                        string[] p = ln.Split('\t');
                        if (p[0] == "pin" && p.Length >= 3) { pinSalt = p[1]; pinHash = p[2]; }
                        else if (p[0] == "pass" && p.Length >= 3) { passSalt = p[1]; passHash = p[2]; }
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
                if (passHash.Length > 0) sb.Append("pass\t").Append(passSalt).Append('\t').Append(passHash).Append("\r\n");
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

        // ---- senha fixa de pareamento (alternativa ao codigo de 6 digitos: o dono escolhe e digita uma vez no celular) ----
        public static bool HasPass { get { lock (Sync) return passHash.Length > 0; } }
        public static bool ValidPass(string s) { return s != null && s.Length >= 6 && s.Length <= 32 && s.Trim() == s; }
        public static bool SetPass(string s)
        {
            if (!ValidPass(s)) return false;
            lock (Sync) { passSalt = Rand(8); passHash = Sha(passSalt + s); Save(); }
            Log.Write("Controle remoto: senha de pareamento definida"); return true;
        }
        public static void ClearPass() { lock (Sync) { passSalt = ""; passHash = ""; Save(); } Log.Write("Controle remoto: senha de pareamento removida"); }

        // ---- pareamento ----
        public static string NewPairCode(int level)
        {
            lock (Sync)
            {
                byte[] b = new byte[4]; using (RNGCryptoServiceProvider r = new RNGCryptoServiceProvider()) r.GetBytes(b);
                pairCode = (BitConverter.ToUInt32(b, 0) % 1000000).ToString("000000"); pairExpire = DateTime.Now.AddMinutes(3); pairLevel = level >= 2 ? 2 : 1;
                return pairCode;
            }
        }
        public static void ClearPairCode() { lock (Sync) pairCode = ""; }
        public static int PairSecondsLeft { get { lock (Sync) return pairCode.Length == 0 ? 0 : Math.Max(0, (int)(pairExpire - DateTime.Now).TotalSeconds); } }

        // devolve o token do aparelho (so o celular guarda; aqui fica so o hash) ou null
        public static string TryPair(string code, string name, out int level)
        {
            level = 0;
            lock (Sync)
            {
                if (!AppSettings.RemoteOn || DateTime.Now < pairLock) return null;
                bool byCode = pairCode.Length == 6 && DateTime.Now < pairExpire && code == pairCode;
                bool byPass = !byCode && passHash.Length > 0 && ValidPass(code) && Sha(passSalt + code) == passHash;
                if (byCode || byPass)
                {
                    string tk = Rand(16);
                    RemoteDevice d = new RemoteDevice(); d.Hash = Sha(tk); d.Name = Clean(name).Length == 0 ? Lang.T("Aparelho") : Clean(name); d.Level = byCode ? pairLevel : 1; Devices.Add(d);
                    if (byCode) pairCode = ""; pairFails = 0; Save(); level = d.Level;
                    Log.Write("Controle remoto: aparelho pareado: " + d.Name + " (" + d.LevelText + ")");
                    return tk;
                }
                Fail(ref pairFails, ref pairLock);
                return null;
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

        // ---- energia ----
        static void RunShutdown(string args) { try { ProcessStartInfo psi = new ProcessStartInfo("shutdown.exe", args); psi.UseShellExecute = false; psi.CreateNoWindow = true; Process.Start(psi); } catch (Exception ex) { Log.Write("Controle remoto: shutdown: " + ex.Message); } }

        // lock/cancel: nivel Controlar; sleep/restart/shutdown: Administrar + PIN (verificado antes de chegar aqui). Reiniciar/desligar dao 20 s para cancelar.
        public static bool Power(string kind, string dev)
        {
            Log.Write("Controle remoto (" + dev + "): energia '" + kind + "'");
            switch (kind)
            {
                case "lock": return LockWorkStation();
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
    //  Janelas: definir o PIN e parear um aparelho
    // ══════════════════════════════════════════════════════════════════════════
    public class PinForm : Form
    {
        TextBox a, b; Label msg; bool pass;
        PinForm(bool pass)
        {
            this.pass = pass;
            Text = pass ? Lang.T("Senha de pareamento do celular") : Lang.T("PIN do controle pelo celular"); FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false; Font = new Font(Lang.T("Segoe UI"), 9); ClientSize = new Size(380, 230);
            Label l1 = new Label(); l1.Text = pass ? Lang.T("Crie uma senha de 6 a 32 caracteres. Digite-a uma vez no celular para parear (fica salva lá). Aparelhos pareados assim entram como Controlar.") : Lang.T("Crie um PIN de 4 a 8 números. Ele é pedido no celular para desligar, reiniciar, suspender ou forçar o fechamento de programas."); l1.SetBounds(20, 16, 340, 52); Controls.Add(l1);
            Label l2 = new Label(); l2.Text = pass ? Lang.T("Nova senha:") : Lang.T("Novo PIN:"); l2.SetBounds(20, 80, 100, 20); Controls.Add(l2);
            a = new TextBox(); a.UseSystemPasswordChar = true; a.MaxLength = pass ? 32 : 8; a.SetBounds(130, 77, 220, 24); Controls.Add(a);
            Label l3 = new Label(); l3.Text = Lang.T("Repita:"); l3.SetBounds(20, 112, 100, 20); Controls.Add(l3);
            b = new TextBox(); b.UseSystemPasswordChar = true; b.MaxLength = pass ? 32 : 8; b.SetBounds(130, 109, 220, 24); Controls.Add(b);
            msg = new Label(); msg.SetBounds(20, 142, 340, 20); msg.ForeColor = Theme.Warn; Controls.Add(msg);
            GamerButton ok = new GamerButton(); ok.Primary = true; ok.Text = pass ? Lang.T("Salvar senha") : Lang.T("Salvar PIN"); ok.SetBounds(150, 178, 110, 32);
            ok.Click += delegate
            {
                if (pass ? !RemoteControl.ValidPass(a.Text) : !RemoteControl.ValidPin(a.Text)) { msg.Text = pass ? Lang.T("Use de 6 a 32 caracteres, sem espaço no começo ou no fim.") : Lang.T("Use de 4 a 8 números."); return; }
                if (a.Text != b.Text) { msg.Text = pass ? Lang.T("As duas senhas são diferentes.") : Lang.T("Os dois PINs são diferentes."); return; }
                if (pass) RemoteControl.SetPass(a.Text); else RemoteControl.SetPin(a.Text); DialogResult = DialogResult.OK; Close();
            };
            GamerButton cancel = new GamerButton(); cancel.Text = Lang.T("Cancelar"); cancel.SetBounds(270, 178, 90, 32); cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(ok); Controls.Add(cancel); AcceptButton = ok; CancelButton = cancel;
            Theme.Apply(this);
        }
        public static bool Ask(IWin32Window owner) { using (PinForm f = new PinForm(false)) return f.ShowDialog(owner) == DialogResult.OK; }
        public static bool AskPass(IWin32Window owner) { using (PinForm f = new PinForm(true)) return f.ShowDialog(owner) == DialogResult.OK; }
    }

    public class PairForm : Form
    {
        QrBox qr; Label code, info; ComboBox lvl; System.Windows.Forms.Timer t; int baseCount; int closeIn = -1;
        PairForm()
        {
            Text = Lang.T("Parear novo aparelho"); FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false; Font = new Font(Lang.T("Segoe UI"), 9); ClientSize = new Size(520, 330);
            baseCount = RemoteControl.Devices.Count;
            qr = new QrBox(); qr.SetBounds(24, 24, 190, 190); Controls.Add(qr);
            Label l1 = new Label(); l1.Text = Lang.T("Aponte a câmera do celular para o código, abra o link e o aparelho fica pareado. O código vale por 3 minutos e só funciona uma vez."); l1.SetBounds(236, 24, 262, 62); Controls.Add(l1);
            code = new Label(); code.Font = new Font(Lang.T("Segoe UI"), 24, FontStyle.Bold); code.SetBounds(236, 92, 262, 44); code.ForeColor = Theme.Accent; Controls.Add(code);
            Label l2 = new Label(); l2.Text = Lang.T("Permissão deste aparelho:"); l2.SetBounds(236, 146, 262, 20); Controls.Add(l2);
            lvl = new ComboBox(); lvl.DropDownStyle = ComboBoxStyle.DropDownList; lvl.Items.Add(Lang.T("Controlar (programas, aparência, bloquear)")); lvl.Items.Add(Lang.T("Administrar (também desligar e reiniciar, com PIN)")); lvl.SelectedIndex = 0; lvl.SetBounds(236, 168, 262, 24); Controls.Add(lvl);
            lvl.SelectedIndexChanged += delegate
            {
                if (lvl.SelectedIndex == 1 && !RemoteControl.HasPin) { MessageBox.Show(this, Lang.T("Defina um PIN antes de criar um aparelho Administrador."), Lang.T("BMonitor HUD"), MessageBoxButtons.OK, MessageBoxIcon.Information); lvl.SelectedIndex = 0; return; }
                NewCode();
            };
            info = new Label(); info.SetBounds(24, 228, 474, 40); info.ForeColor = Theme.Dim; Controls.Add(info);
            GamerButton nw = new GamerButton(); nw.Text = Lang.T("Novo código"); nw.SetBounds(24, 280, 130, 32); nw.Click += delegate { NewCode(); }; Controls.Add(nw);
            GamerButton close = new GamerButton(); close.Text = Lang.T("Fechar"); close.SetBounds(408, 280, 90, 32); close.Click += delegate { Close(); }; Controls.Add(close); CancelButton = close;
            Theme.Apply(this);
            t = new System.Windows.Forms.Timer(); t.Interval = 1000; t.Tick += delegate { Tick(); }; t.Start();
            NewCode();
        }
        void NewCode()
        {
            string c = RemoteControl.NewPairCode(lvl.SelectedIndex == 1 ? 2 : 1);
            code.Text = c.Substring(0, 3) + " " + c.Substring(3);
            qr.Placeholder = Lang.T("Oculto pelo modo streamer."); qr.Url = AppSettings.Streamer ? "" : PhoneServer.LocalUrl() + "&p=" + c;
            Tick();
        }
        void Tick()
        {
            if (closeIn >= 0) { if (--closeIn < 0) Close(); return; }
            if (RemoteControl.Devices.Count > baseCount)
            {
                RemoteDevice d = RemoteControl.Devices[RemoteControl.Devices.Count - 1];
                info.Text = Lang.T("Aparelho pareado: ") + d.Name; info.ForeColor = Theme.Accent; code.Text = "OK"; qr.Url = ""; closeIn = 2; return;
            }
            int s = RemoteControl.PairSecondsLeft;
            info.ForeColor = Theme.Dim; info.Text = s > 0 ? Lang.T("O código expira em ") + (s / 60) + ":" + (s % 60).ToString("00") + "." : Lang.T("O código expirou. Clique em Novo código.");
        }
        protected override void OnFormClosed(FormClosedEventArgs e) { try { t.Stop(); t.Dispose(); } catch { } RemoteControl.ClearPairCode(); base.OnFormClosed(e); }
        public static void Open(IWin32Window owner)
        {
            if (!PhoneServer.Running) { MessageBox.Show(owner, Lang.T("Ligue primeiro o painel no celular (marque a opção acima)."), Lang.T("BMonitor HUD"), MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            using (PairForm f = new PairForm()) f.ShowDialog(owner);
        }
    }

    public class PermForm : Form
    {
        RadioButton rc, ra; int chosen = -1;
        PermForm(RemoteDevice d)
        {
            Text = Lang.T("Mudar permissão"); FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false; Font = new Font(Lang.T("Segoe UI"), 9); ClientSize = new Size(440, 270);
            Label h = new Label(); h.Font = new Font(Lang.T("Segoe UI"), 11, FontStyle.Bold); h.Text = d.Name; h.SetBounds(20, 16, 400, 24); Controls.Add(h);
            Label cur = new Label(); cur.Text = Lang.T("Permissão atual: ") + d.LevelText; cur.ForeColor = Theme.Accent; cur.SetBounds(20, 42, 400, 20); Controls.Add(cur);
            rc = new RadioButton(); rc.Text = Lang.T("Controlar"); rc.Font = new Font(Lang.T("Segoe UI"), 10, FontStyle.Bold); rc.SetBounds(20, 76, 400, 24); Controls.Add(rc);
            Label rcN = new Label(); rcN.Text = Lang.T("Programas abertos, aparência e bloquear o PC. Não desliga nem reinicia."); rcN.ForeColor = Theme.Dim; rcN.SetBounds(42, 100, 380, 34); Controls.Add(rcN);
            ra = new RadioButton(); ra.Text = Lang.T("Administrar"); ra.Font = new Font(Lang.T("Segoe UI"), 10, FontStyle.Bold); ra.SetBounds(20, 140, 400, 24); Controls.Add(ra);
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
