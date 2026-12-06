using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.Win32;

// Instalador do BMonitor HUD (um unico .exe). O pacote do programa vai dentro dele como recurso "pacote.zip".
// Assistente em passos: tipo de instalacao (padrao ou portatil), pasta e opcoes, instalacao e conclusao.
//   Padrao  : "Arquivos de Programas\BMonitor HUD", atalhos e registro em "Aplicativos instalados".
//   Portatil: so extrai os arquivos na pasta escolhida; nada e gravado no registro nem criado fora dela.
// Linha de comando: /S ou /silent (sem janelas), /D=pasta, /PORTABLE, /UPDATE (usado pela atualizacao automatica:
//   fecha o programa, troca os arquivos da pasta atual e abre de novo).
// So grava os arquivos do pacote: nunca apaga nada alem do que o proprio programa instalou.
static class Setup
{
    const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\BMonitorHUD";
    const string Lnk = "BMonitor HUD.lnk";
    static string Target = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "BMonitor HUD");
    static string Version = "";

    [STAThread]
    static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        try { using (Stream vs = Assembly.GetExecutingAssembly().GetManifestResourceStream("versao.txt")) if (vs != null) using (StreamReader r = new StreamReader(vs)) Version = r.ReadToEnd().Trim(); } catch { }
        bool dirGiven = false;
        foreach (string a in args) if (a.StartsWith("/D=", StringComparison.OrdinalIgnoreCase) && a.Length > 3) { Target = a.Substring(3).Trim('"'); dirGiven = true; }
        bool portable = Array.IndexOf(args, "/PORTABLE") >= 0, update = Array.IndexOf(args, "/UPDATE") >= 0;
        bool silent = update || Array.IndexOf(args, "/S") >= 0 || Array.IndexOf(args, "/silent") >= 0;
        if (silent)
        {
            try
            {
                CloseRunning(null, false);
                Install(update ? "update" : portable ? "portable" : "std", true, update, null);
                if (update) CleanupSelf();
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
        }
        Application.Run(new SetupForm(dirGiven));
        return 0;
    }

    static Stream Package()
    {
        Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("pacote.zip");
        if (s == null) throw new InvalidDataException("Instalador sem o pacote do programa.");
        return s;
    }

    static void CloseRunning(IWin32Window owner, bool ask)
    {
        List<Process> ps = new List<Process>(Process.GetProcessesByName("BMonitorHUD"));
        if (ps.Count == 0) return;
        if (ask && MessageBox.Show(owner, "O BMonitor HUD está aberto. Fechar para continuar a instalação?", "Instalar o BMonitor HUD", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            throw new OperationCanceledException();
        foreach (Process p in ps)
        {
            try
            {
                if (!ask) { if (p.WaitForExit(8000)) continue; }   // atualizacao: o programa acabou de mandar se fechar
                p.CloseMainWindow(); if (!p.WaitForExit(3000)) p.Kill();
            }
            catch { }
            finally { p.Dispose(); }
        }
        System.Threading.Thread.Sleep(600);
    }

    // Depois de uma atualizacao automatica o instalador esta numa pasta temporaria propria: apaga ela.
    static void CleanupSelf()
    {
        try
        {
            string dir = Path.GetDirectoryName(Application.ExecutablePath);
            if (dir == null || !Path.GetFileName(dir).StartsWith("BMonitorHUD-update-", StringComparison.OrdinalIgnoreCase)) return;
            ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", "/c ping -n 4 127.0.0.1 >nul & rmdir /s /q \"" + dir + "\"");
            psi.CreateNoWindow = true; psi.UseShellExecute = false; psi.WorkingDirectory = Path.GetTempPath();
            Process.Start(psi);
        }
        catch { }
    }

    // mode: "std" (padrao), "portable" (portatil) ou "update" (troca os arquivos da instalacao atual e abre o programa).
    public static void Install(string mode, bool desktop, bool launch, Action<int> progress)
    {
        if (!Directory.Exists(Target)) Directory.CreateDirectory(Target);
        string root = Path.GetFullPath(Target).TrimEnd('\\') + "\\";
        using (ZipArchive zip = new ZipArchive(Package(), ZipArchiveMode.Read))
        {
            int n = 0, total = zip.Entries.Count;
            foreach (ZipArchiveEntry e in zip.Entries)
            {
                n++;
                string rel = e.FullName.Replace('/', '\\');
                if (rel.Length == 0 || rel.EndsWith("\\")) continue;
                if (rel.StartsWith("\\") || rel.Contains("..") || rel.Contains(":")) continue;   // caminho suspeito
                string ext = Path.GetExtension(rel).ToLowerInvariant();
                if (mode == "update" && (ext == ".ini" || ext == ".log")) continue;   // nunca mexe nas configuracoes do usuario
                string dest = Path.GetFullPath(Path.Combine(Target, rel));
                if (!dest.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                using (Stream src = e.Open()) using (FileStream dst = new FileStream(dest, FileMode.Create, FileAccess.Write)) src.CopyTo(dst);
                if (progress != null) progress(n * 90 / Math.Max(1, total));
            }
        }
        string exe = Path.Combine(Target, "BMonitorHUD.exe");
        if (!File.Exists(exe)) throw new FileNotFoundException("O pacote não contém o BMonitorHUD.exe.");

        if (mode == "std")
        {
            Shortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), Lnk), exe);
            string deskLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Lnk);
            if (desktop) Shortcut(deskLnk, exe);
        }

        string ver = FileVersionInfo.GetVersionInfo(exe).FileVersion ?? "";
        if (mode != "portable")
        {
            using (RegistryKey bk = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            {
                RegistryKey k = mode == "update" ? bk.OpenSubKey(UninstallKey, true) : bk.CreateSubKey(UninstallKey);   // na atualizacao so renova a versao de quem ja esta instalado
                if (k != null)
                {
                    using (k)
                    {
                        k.SetValue("DisplayName", "BMonitor HUD");
                        k.SetValue("DisplayVersion", ver);
                        k.SetValue("Publisher", "Breno Matos");
                        k.SetValue("InstallLocation", Target);
                        k.SetValue("DisplayIcon", exe + ",0");
                        k.SetValue("UninstallString", "\"" + exe + "\" --desinstalar");
                        k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                        k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                    }
                }
            }
        }
        if (progress != null) progress(100);
        if (launch) { try { Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = Target }); } catch { } }
    }

    static void Shortcut(string lnkPath, string exe)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(lnkPath));
        Type t = Type.GetTypeFromProgID("WScript.Shell");
        object sh = Activator.CreateInstance(t);
        object lnk = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, sh, new object[] { lnkPath });
        Type lt = lnk.GetType();
        lt.InvokeMember("TargetPath", BindingFlags.SetProperty, null, lnk, new object[] { exe });
        lt.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, lnk, new object[] { Path.GetDirectoryName(exe) });
        lt.InvokeMember("IconLocation", BindingFlags.SetProperty, null, lnk, new object[] { exe + ",0" });
        lt.InvokeMember("Description", BindingFlags.SetProperty, null, lnk, new object[] { "BMonitor HUD - monitor de desempenho com overlay para jogos" });
        lt.InvokeMember("Save", BindingFlags.InvokeMethod, null, lnk, null);
    }

    // Assistente no estilo dos instaladores classicos do Windows: faixa branca com titulo, passos, linha e botoes embaixo.
    class SetupForm : Form
    {
        Panel hdr, body; Label title, sub, foot;
        Panel p1, p2, p3, p4;
        RadioButton rbStd, rbPort;
        TextBox path; Button browse; CheckBox desk, run;
        ProgressBar bar; Label status;
        Button next, cancel;
        int step; bool portable, userFolder, installing;
        Bitmap shield;

        public SetupForm(bool dirGiven)
        {
            userFolder = dirGiven;
            Text = "Instalação do BMonitor HUD" + (Version.Length > 0 ? " v" + Version : "");
            StartPosition = FormStartPosition.CenterScreen; FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = true;
            ClientSize = new Size(500, 393); BackColor = SystemColors.Control; Font = new Font("Segoe UI", 9f);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            hdr = new Panel(); hdr.SetBounds(0, 0, 500, 62); hdr.BackColor = Color.White; Controls.Add(hdr);
            title = new Label(); title.Font = new Font("Segoe UI", 9f, FontStyle.Bold); title.SetBounds(20, 12, 380, 20); title.BackColor = Color.White; hdr.Controls.Add(title);
            sub = new Label(); sub.SetBounds(32, 34, 390, 20); sub.BackColor = Color.White; hdr.Controls.Add(sub);
            PictureBox pic = new PictureBox(); pic.SetBounds(446, 10, 40, 40); pic.SizeMode = PictureBoxSizeMode.Zoom; pic.BackColor = Color.White;
            try { pic.Image = new Icon(Icon, 48, 48).ToBitmap(); } catch { }
            hdr.Controls.Add(pic);
            Label l1 = new Label(); l1.BorderStyle = BorderStyle.Fixed3D; l1.SetBounds(0, 62, 500, 2); Controls.Add(l1);

            body = new Panel(); body.SetBounds(0, 64, 500, 270); Controls.Add(body);

            p1 = new Panel(); p1.Dock = DockStyle.Fill; body.Controls.Add(p1);
            Label w = new Label(); w.Text = "Bem-vindo ao assistente de instalação do BMonitor HUD. Para começar, selecione o tipo de instalação desejado."; w.SetBounds(12, 14, 476, 36); p1.Controls.Add(w);
            rbStd = new RadioButton(); rbStd.Text = "Instalação padrão (recomendado)"; rbStd.Checked = true; rbStd.SetBounds(16, 66, 460, 22); p1.Controls.Add(rbStd);
            Label d1 = new Label(); d1.Text = "Instala o BMonitor HUD em Arquivos de Programas, cria atalhos e registra o programa em Aplicativos instalados."; d1.SetBounds(38, 90, 440, 40); d1.ForeColor = SystemColors.GrayText; p1.Controls.Add(d1);
            rbPort = new RadioButton(); rbPort.Text = "Instalação portátil"; rbPort.SetBounds(16, 144, 460, 22); p1.Controls.Add(rbPort);
            Label d2 = new Label(); d2.Text = "Extrai uma versão portátil numa pasta à sua escolha. No modo portátil, as configurações ficam na pasta do programa e nada é gravado no registro."; d2.SetBounds(38, 168, 440, 52); d2.ForeColor = SystemColors.GrayText; p1.Controls.Add(d2);

            p2 = new Panel(); p2.Dock = DockStyle.Fill; p2.Visible = false; body.Controls.Add(p2);
            Label f = new Label(); f.Text = "O BMonitor HUD será instalado na pasta abaixo. Para usar outra pasta, clique em Procurar."; f.SetBounds(12, 14, 476, 36); p2.Controls.Add(f);
            Label fl = new Label(); fl.Text = "Pasta de destino:"; fl.SetBounds(16, 62, 300, 18); p2.Controls.Add(fl);
            path = new TextBox(); path.SetBounds(16, 84, 380, 23); p2.Controls.Add(path);
            browse = new Button(); browse.Text = "Procurar..."; browse.SetBounds(404, 82, 80, 27); browse.Click += delegate { Browse(); }; p2.Controls.Add(browse);
            desk = new CheckBox(); desk.Text = "Criar atalho na Área de Trabalho"; desk.Checked = true; desk.SetBounds(16, 130, 460, 22); p2.Controls.Add(desk);

            p3 = new Panel(); p3.Dock = DockStyle.Fill; p3.Visible = false; body.Controls.Add(p3);
            status = new Label(); status.Text = "Preparando..."; status.SetBounds(16, 60, 468, 22); p3.Controls.Add(status);
            bar = new ProgressBar(); bar.SetBounds(16, 90, 468, 18); p3.Controls.Add(bar);

            p4 = new Panel(); p4.Dock = DockStyle.Fill; p4.Visible = false; body.Controls.Add(p4);
            Label dn = new Label(); dn.Text = "O BMonitor HUD foi instalado no computador.\r\n\r\nPara remover depois: Configurações do Windows > Aplicativos > BMonitor HUD."; dn.SetBounds(16, 24, 468, 70); p4.Controls.Add(dn);
            run = new CheckBox(); run.Text = "Abrir o BMonitor HUD ao terminar"; run.Checked = true; run.SetBounds(16, 110, 460, 22); p4.Controls.Add(run);

            Label l2 = new Label(); l2.BorderStyle = BorderStyle.Fixed3D; l2.SetBounds(12, 340, 476, 2); Controls.Add(l2);
            foot = new Label(); foot.Text = "Instalador do BMonitor HUD" + (Version.Length > 0 ? " v" + Version : ""); foot.ForeColor = SystemColors.GrayText; foot.SetBounds(12, 360, 220, 18); Controls.Add(foot);
            try { shield = new Bitmap(SystemIcons.Shield.ToBitmap(), new Size(16, 16)); } catch { }
            next = new Button(); next.SetBounds(296, 352, 96, 27); next.Click += delegate { Next(); }; Controls.Add(next);
            cancel = new Button(); cancel.Text = "Cancelar"; cancel.SetBounds(402, 352, 86, 27); cancel.Click += delegate { Close(); }; Controls.Add(cancel);
            AcceptButton = next; CancelButton = cancel;
            Show1();
        }

        void Show1()
        {
            step = 1; title.Text = "Tipo de instalação"; sub.Text = "Selecione o tipo de instalação a ser executado.";
            SetPage(p1); next.Text = "Próximo >"; Shield(true); next.Enabled = true; cancel.Enabled = true;
        }

        void Shield(bool on)
        {
            if (on && shield != null) { next.Image = shield; next.ImageAlign = ContentAlignment.MiddleLeft; next.TextImageRelation = TextImageRelation.ImageBeforeText; }
            else next.Image = null;
        }

        void SetPage(Panel p) { foreach (Control c in body.Controls) c.Visible = (c == p); }

        void Browse()
        {
            using (FolderBrowserDialog d = new FolderBrowserDialog())
            {
                d.Description = "Escolha a pasta de destino"; d.SelectedPath = path.Text;
                if (d.ShowDialog(this) == DialogResult.OK) { path.Text = d.SelectedPath; userFolder = true; }
            }
        }

        void Next()
        {
            if (step == 1)
            {
                portable = rbPort.Checked;
                if (!userFolder)
                    Target = portable ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "BMonitor HUD portátil")
                                      : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "BMonitor HUD");
                path.Text = Target; desk.Visible = !portable;
                step = 2; title.Text = "Local de instalação"; sub.Text = portable ? "Escolha a pasta da versão portátil." : "Escolha a pasta de destino.";
                SetPage(p2); next.Text = "Instalar"; Shield(!portable);
            }
            else if (step == 2)
            {
                string t = path.Text.Trim();
                if (t.Length < 4 || !Path.IsPathRooted(t)) { MessageBox.Show(this, "Escolha uma pasta válida.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
                Target = t;
                step = 3; title.Text = "Instalando"; sub.Text = "Aguarde enquanto o BMonitor HUD é instalado.";
                SetPage(p3); next.Enabled = false; cancel.Enabled = false; Shield(false); Application.DoEvents();
                DoInstall();
            }
            else if (step == 4)
            {
                if (run.Checked) { try { Process.Start(new ProcessStartInfo(Path.Combine(Target, "BMonitorHUD.exe")) { WorkingDirectory = Target }); } catch { } }
                Close();
            }
        }

        void DoInstall()
        {
            installing = true;
            try
            {
                status.Text = "Instalando..."; Application.DoEvents();
                CloseRunning(this, true);
                Install(portable ? "portable" : "std", desk.Checked, false, delegate(int pct) { bar.Value = Math.Min(100, pct); status.Text = "Copiando arquivos... " + pct + "%"; Application.DoEvents(); });
                installing = false;
                step = 4; title.Text = "Instalação concluída"; sub.Text = "O BMonitor HUD está pronto para usar.";
                SetPage(p4); next.Text = "Concluir"; next.Enabled = true; cancel.Visible = false; Shield(false);
            }
            catch (OperationCanceledException) { installing = false; BackToFolder("Instalação cancelada."); }
            catch (Exception ex)
            {
                installing = false;
                MessageBox.Show(this, "Não foi possível instalar:\n" + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                BackToFolder("");
            }
        }

        void BackToFolder(string msg)
        {
            step = 2; title.Text = "Local de instalação"; sub.Text = msg.Length > 0 ? msg : "Escolha a pasta de destino.";
            SetPage(p2); bar.Value = 0; next.Text = "Instalar"; next.Enabled = true; cancel.Enabled = true; Shield(!portable);
        }

        protected override void OnFormClosing(FormClosingEventArgs e) { if (installing) e.Cancel = true; base.OnFormClosing(e); }
    }
}
