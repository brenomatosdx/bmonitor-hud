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
// Instala em "Arquivos de Programas\BMonitor HUD", cria atalhos e registra em "Aplicativos instalados".
// So grava os arquivos do pacote: nunca apaga nada alem do que o proprio programa instalou.
static class Setup
{
    const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\BMonitorHUD";
    const string Lnk = "BMonitor HUD.lnk";
    static string Target = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "BMonitor HUD");

    [STAThread]
    static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        foreach (string a in args) if (a.StartsWith("/D=", StringComparison.OrdinalIgnoreCase) && a.Length > 3) Target = a.Substring(3).Trim('"');   // pasta de destino (instalacao silenciosa/testes)
        bool silent = Array.IndexOf(args, "/S") >= 0 || Array.IndexOf(args, "/silent") >= 0;
        if (silent)
        {
            try { Install(true, false, null); return 0; }
            catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
        }
        Application.Run(new SetupForm());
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
        foreach (Process p in ps) { try { p.CloseMainWindow(); if (!p.WaitForExit(3000)) p.Kill(); } catch { } finally { p.Dispose(); } }
        System.Threading.Thread.Sleep(600);
    }

    public static void Install(bool desktop, bool launch, Action<int> progress)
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
                string dest = Path.GetFullPath(Path.Combine(Target, rel));
                if (!dest.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                using (Stream src = e.Open()) using (FileStream dst = new FileStream(dest, FileMode.Create, FileAccess.Write)) src.CopyTo(dst);
                if (progress != null) progress(n * 90 / Math.Max(1, total));
            }
        }
        string exe = Path.Combine(Target, "BMonitorHUD.exe");
        if (!File.Exists(exe)) throw new FileNotFoundException("O pacote não contém o BMonitorHUD.exe.");

        Shortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), Lnk), exe);
        string deskLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Lnk);
        if (desktop) Shortcut(deskLnk, exe);

        string ver = FileVersionInfo.GetVersionInfo(exe).FileVersion ?? "";
        using (RegistryKey bk = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
        using (RegistryKey k = bk.CreateSubKey(UninstallKey))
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

    class SetupForm : Form
    {
        CheckBox desk, run; ProgressBar bar; Button go, cancel; Label status;
        public SetupForm()
        {
            Text = "Instalar o BMonitor HUD"; StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false;
            ClientSize = new Size(520, 320); BackColor = Color.FromArgb(16, 20, 28); ForeColor = Color.FromArgb(235, 240, 248); Font = new Font("Segoe UI", 9.5f);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            Label t = new Label(); t.Text = "BMonitor HUD"; t.Font = new Font("Segoe UI", 20, FontStyle.Bold); t.ForeColor = Color.FromArgb(140, 255, 0); t.SetBounds(24, 18, 470, 40); Controls.Add(t);
            Label s = new Label(); s.Text = "Monitor de desempenho com overlay para jogos: FPS, ping, temperaturas e diagnóstico de gargalo."; s.ForeColor = Color.FromArgb(150, 160, 178); s.SetBounds(26, 62, 470, 40); Controls.Add(s);
            Label p = new Label(); p.Text = "Será instalado em:\n" + Target; p.SetBounds(26, 112, 470, 44); Controls.Add(p);
            desk = new CheckBox(); desk.Text = "Criar atalho na Área de Trabalho"; desk.Checked = true; desk.SetBounds(26, 164, 460, 24); Controls.Add(desk);
            run = new CheckBox(); run.Text = "Abrir o BMonitor HUD ao terminar"; run.Checked = true; run.SetBounds(26, 192, 460, 24); Controls.Add(run);
            bar = new ProgressBar(); bar.SetBounds(26, 232, 468, 14); Controls.Add(bar);
            status = new Label(); status.SetBounds(26, 252, 468, 22); status.ForeColor = Color.FromArgb(150, 160, 178); Controls.Add(status);
            go = new Button(); go.Text = "Instalar"; go.SetBounds(284, 280, 100, 30); go.Click += delegate { DoInstall(); }; Controls.Add(go);
            cancel = new Button(); cancel.Text = "Cancelar"; cancel.SetBounds(394, 280, 100, 30); cancel.Click += delegate { Close(); }; Controls.Add(cancel);
            foreach (Button b in new Button[] { go, cancel }) { b.FlatStyle = FlatStyle.Flat; b.BackColor = Color.FromArgb(26, 32, 44); b.ForeColor = Color.White; b.FlatAppearance.BorderColor = Color.FromArgb(70, 80, 100); }
            AcceptButton = go;
        }

        void DoInstall()
        {
            go.Enabled = false; cancel.Enabled = false; desk.Enabled = false; run.Enabled = false;
            try
            {
                status.Text = "Instalando..."; Application.DoEvents();
                CloseRunning(this, true);
                Install(desk.Checked, false, delegate(int pct) { bar.Value = Math.Min(100, pct); Application.DoEvents(); });
                status.Text = "Instalação concluída.";
                if (run.Checked) { try { Process.Start(new ProcessStartInfo(Path.Combine(Target, "BMonitorHUD.exe")) { WorkingDirectory = Target }); } catch { } }
                MessageBox.Show(this, "BMonitor HUD instalado.\n\nPara remover depois: Configurações do Windows > Aplicativos > BMonitor HUD.", "Instalar o BMonitor HUD", MessageBoxButtons.OK, MessageBoxIcon.Information);
                Close();
            }
            catch (OperationCanceledException) { status.Text = "Instalação cancelada."; go.Enabled = true; cancel.Enabled = true; desk.Enabled = true; run.Enabled = true; bar.Value = 0; }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Não foi possível instalar:\n" + ex.Message, "Instalar o BMonitor HUD", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                go.Enabled = true; cancel.Enabled = true; desk.Enabled = true; run.Enabled = true; status.Text = "";
            }
        }
    }
}
