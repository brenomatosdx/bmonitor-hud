using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PCMonitor
{
    // Instalacao propria: na primeira abertura oferece mover o programa para "Arquivos de Programas",
    // criar atalhos (Area de Trabalho e Menu Iniciar) e registrar em "Aplicativos instalados".
    // So copia e apaga os arquivos listados em ARQUIVOS.txt (gerado no empacotamento): nunca mexe em outros arquivos da pasta.
    public static class Installer
    {
        // Instalacoes feitas antes da troca de nome ficam na pasta antiga; elas continuam reconhecidas como instaladas.
        const string LegacyFolder = "PC Monitor HUD", LegacyLnk = "PC Monitor HUD.lnk";
        static string InitTarget()
        {
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string legacy = Path.Combine(pf, LegacyFolder);
            try { if (string.Equals(Norm(AppDomain.CurrentDomain.BaseDirectory), Norm(legacy), StringComparison.OrdinalIgnoreCase)) return legacy; } catch { }
            return Path.Combine(pf, Lang.T("BMonitor HUD"));
        }
        public static string TargetDir = InitTarget();
        public static string DesktopDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        public static string StartMenuDir = Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms);
        public static bool WriteRegistry = true;      // os testes desligam
        const string ManifestName = "ARQUIVOS.txt";
        const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\BMonitorHUD";
        const string LnkName = "BMonitor HUD.lnk";

        static string Norm(string p) { return Path.GetFullPath(p).TrimEnd('\\'); }
        public static string CurrentDir { get { return Norm(AppDomain.CurrentDomain.BaseDirectory); } }
        public static bool IsInstalled { get { return string.Equals(CurrentDir, Norm(TargetDir), StringComparison.OrdinalIgnoreCase); } }
        public static string InstalledExe { get { return Path.Combine(TargetDir, "BMonitorHUD.exe"); } }

        // So oferece se o pacote tem a lista de arquivos (ou seja, veio do zip oficial) e ainda nao esta instalado.
        public static bool CanInstall { get { return !IsInstalled && !AppData.Portable &&File.Exists(Path.Combine(CurrentDir, ManifestName)); } }
        public static bool ShouldOffer { get { return CanInstall && !AppSettings.InstallDeclined; } }

        // Arquivos do pacote (relativos), lidos do ARQUIVOS.txt; recusa caminhos suspeitos.
        public static List<string> PackageFiles(string dir)
        {
            List<string> l = new List<string>();
            foreach (string line in File.ReadAllLines(Path.Combine(dir, ManifestName)))
            {
                string r = line.Trim().Replace('/', '\\');
                if (r.Length == 0 || r.StartsWith("\\") || r.Contains("..") || r.Contains(":")) continue;
                if (!l.Contains(r)) l.Add(r);
            }
            if (!l.Contains(ManifestName)) l.Add(ManifestName);
            if (!l.Contains("BMonitorHUD.exe")) throw new InvalidDataException("A lista de arquivos não contém o BMonitorHUD.exe.");
            return l;
        }

        // Copia o pacote para TargetDir e cria atalhos/registro. Retorna a lista dos arquivos de origem copiados.
        public static List<string> InstallCore(string srcDir)
        {
            List<string> files = PackageFiles(srcDir);
            Directory.CreateDirectory(TargetDir);
            List<string> copied = new List<string>();
            foreach (string rel in files)
            {
                string from = Path.Combine(srcDir, rel);
                if (!File.Exists(from)) continue;
                string to = Path.Combine(TargetDir, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(to));
                File.Copy(from, to, true);
                copied.Add(from);
            }
            // configuracoes: leva as do usuario, mas nunca sobrescreve as que ja existem na instalacao
            string ini = Path.Combine(srcDir, "BMonitorHUD.ini");
            if (File.Exists(ini))
            {
                string dst = Path.Combine(TargetDir, "BMonitorHUD.ini");
                if (!File.Exists(dst)) File.Copy(ini, dst);
                copied.Add(ini);
            }
            string log = Path.Combine(srcDir, "BMonitorHUD.log");
            if (File.Exists(log)) copied.Add(log);

            if (!File.Exists(InstalledExe) || new FileInfo(InstalledExe).Length != new FileInfo(Path.Combine(srcDir, "BMonitorHUD.exe")).Length)
                throw new IOException(Lang.T("A cópia do programa não foi concluída."));

            CreateShortcut(Path.Combine(DesktopDir, LnkName));
            CreateShortcut(Path.Combine(StartMenuDir, LnkName));
            try { File.Delete(Path.Combine(DesktopDir, LegacyLnk)); File.Delete(Path.Combine(StartMenuDir, LegacyLnk)); } catch { }   // atalhos do nome antigo
            if (WriteRegistry) RegisterUninstall();
            return copied;
        }

        public static void CreateShortcut(string lnkPath)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(lnkPath));
            Type t = Type.GetTypeFromProgID("WScript.Shell");
            object sh = Activator.CreateInstance(t);
            object lnk = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, sh, new object[] { lnkPath });
            Type lt = lnk.GetType();
            lt.InvokeMember("TargetPath", BindingFlags.SetProperty, null, lnk, new object[] { InstalledExe });
            lt.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, lnk, new object[] { TargetDir });
            lt.InvokeMember("IconLocation", BindingFlags.SetProperty, null, lnk, new object[] { InstalledExe + ",0" });
            lt.InvokeMember("Description", BindingFlags.SetProperty, null, lnk, new object[] { Lang.T("BMonitor HUD - monitor de desempenho com overlay para jogos") });
            lt.InvokeMember("Save", BindingFlags.InvokeMethod, null, lnk, null);
        }

        public static string ShortcutTarget(string lnkPath)
        {
            Type t = Type.GetTypeFromProgID("WScript.Shell");
            object sh = Activator.CreateInstance(t);
            object lnk = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, sh, new object[] { lnkPath });
            return (string)lnk.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null, lnk, null);
        }

        static long DirSizeKb(string d)
        {
            long n = 0;
            try { foreach (string f in Directory.GetFiles(d, "*", SearchOption.AllDirectories)) n += new FileInfo(f).Length; } catch { }
            return n / 1024;
        }

        static void RegisterUninstall()
        {
            using (RegistryKey bk = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            using (RegistryKey k = bk.CreateSubKey(UninstallKey))
            {
                k.SetValue("DisplayName", Lang.T("BMonitor HUD"));
                k.SetValue("DisplayVersion", Updater.VersionText);
                k.SetValue("Publisher", Lang.T("Breno Matos"));
                k.SetValue("InstallLocation", TargetDir);
                k.SetValue("DisplayIcon", InstalledExe + ",0");
                k.SetValue("UninstallString", "\"" + InstalledExe + Lang.T("\" --desinstalar"));
                k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                k.SetValue("EstimatedSize", (int)Math.Min(int.MaxValue, DirSizeKb(TargetDir)), RegistryValueKind.DWord);
            }
        }

        static void RemoveUninstallEntry()
        {
            try
            {
                using (RegistryKey bk = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                {
                    bk.DeleteSubKey(UninstallKey, false);
                    bk.DeleteSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PCMonitorHUD", false);   // chave do nome antigo
                }
            }
            catch { }
        }

        // Script que espera o programa fechar, abre a copia instalada e apaga os arquivos antigos (so os copiados).
        public static string WriteMoveScript(string srcDir, List<string> files, int waitPid, string launchExe)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine(Lang.T("@echo off"));
            if (waitPid > 0)
            {
                sb.AppendLine(":wait");
                sb.AppendLine(Lang.T("tasklist /FI \"PID eq ") + waitPid + Lang.T("\" 2>nul | find \"") + waitPid + Lang.T("\" >nul"));
                sb.AppendLine(Lang.T("if not errorlevel 1 (ping -n 2 127.0.0.1 >nul & goto wait)"));
            }
            foreach (string f in files) sb.AppendLine(Lang.T("del /f /q \"") + f + Lang.T("\" 2>nul"));
            HashSet<string> dirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string f in files) { string d = Path.GetDirectoryName(f); while (d != null && d.Length > srcDir.Length && d.StartsWith(srcDir, StringComparison.OrdinalIgnoreCase)) { dirs.Add(d); d = Path.GetDirectoryName(d); } }
            List<string> dl = new List<string>(dirs); dl.Sort(delegate(string a, string b) { return b.Length.CompareTo(a.Length); });
            foreach (string d in dl) sb.AppendLine(Lang.T("rmdir \"") + d + Lang.T("\" 2>nul"));   // rmdir sem /s: so remove se estiver vazia
            sb.AppendLine(Lang.T("rmdir \"") + srcDir + Lang.T("\" 2>nul"));
            if (!string.IsNullOrEmpty(launchExe)) sb.AppendLine(Lang.T("start \"\" \"") + launchExe + "\"");
            string cmd = Path.Combine(Path.GetTempPath(), "bmonitorhud-instalar-" + Guid.NewGuid().ToString("N") + ".cmd");
            File.WriteAllText(cmd, sb.ToString(), Encoding.Default);
            return cmd;
        }

        static void RunScript(string cmd)
        {
            ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", "/c \"\"" + cmd + "\"\"");
            psi.CreateNoWindow = true; psi.UseShellExecute = false; psi.WorkingDirectory = Path.GetTempPath();
            Process.Start(psi);
        }

        // Pergunta e instala. true = o programa deve fechar (a copia instalada abre logo em seguida).
        public static bool OfferInstall(IWin32Window owner, bool fromSettings)
        {
            string q = Lang.T("Instalar o BMonitor HUD neste computador?\n\n") +
                Lang.T("• Os arquivos serão movidos para:\n   ") + TargetDir + "\n" +
                Lang.T("• Um atalho será criado na Área de Trabalho e no Menu Iniciar.\n") +
                Lang.T("• Suas configurações são mantidas.\n") +
                Lang.T("• O programa fecha e abre de novo, já instalado.\n\n") +
                (fromSettings ? "" : Lang.T("Se escolher \"Não\", o programa continua funcionando desta pasta e não perguntaremos de novo (você pode instalar depois em Configurações > Geral)."));
            if (MessageBox.Show(owner, q, Lang.T("Instalar o BMonitor HUD"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            {
                if (!fromSettings) { AppSettings.InstallDeclined = true; AppSettings.Save(); }
                return false;
            }
            try
            {
                string src = CurrentDir;
                bool wasAuto = Autostart.IsEnabled();      // a tarefa Lang.T("iniciar com o Windows") aponta para o caminho antigo
                AppSettings.Save();                        // garante o .ini mais recente antes de copiar
                List<string> copied = InstallCore(src);
                if (wasAuto) { Autostart.Disable(); Autostart.EnableFor(InstalledExe); }
                string cmd = WriteMoveScript(src, copied, Process.GetCurrentProcess().Id, InstalledExe);
                RunScript(cmd);
                Log.Write("Instalado em " + TargetDir);
                return true;
            }
            catch (Exception ex)
            {
                Log.Write("Instalacao falhou: " + ex);
                MessageBox.Show(owner, Lang.T("Não foi possível instalar:\n") + ex.Message + Lang.T("\n\nO programa continua funcionando desta pasta."), Lang.T("Instalar o BMonitor HUD"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
        }

        // ── Desinstalar ──
        public static bool Uninstall(IWin32Window owner)
        {
            if (MessageBox.Show(owner, Lang.T("Desinstalar o BMonitor HUD?\n\nO programa, os atalhos e a inicialização com o Windows serão removidos de ") + TargetDir + ".",
                "Desinstalar", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return false;
            try
            {
                try { if (PawnIo.Installed() && MessageBox.Show(owner, Lang.T("Remover também o driver de sensores (PawnIO)?"), "Desinstalar", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes) PawnIo.Uninstall(); } catch { }
                Autostart.Disable();
                try { File.Delete(Path.Combine(DesktopDir, LnkName)); } catch { }
                try { File.Delete(Path.Combine(StartMenuDir, LnkName)); } catch { }
                try { File.Delete(Path.Combine(DesktopDir, LegacyLnk)); File.Delete(Path.Combine(StartMenuDir, LegacyLnk)); } catch { }
                RemoveUninstallEntry();
                int pid = Process.GetCurrentProcess().Id;
                StringBuilder sb = new StringBuilder();
                sb.AppendLine(Lang.T("@echo off"));
                sb.AppendLine(":wait");
                sb.AppendLine(Lang.T("tasklist /FI \"PID eq ") + pid + Lang.T("\" 2>nul | find \"") + pid + Lang.T("\" >nul"));
                sb.AppendLine(Lang.T("if not errorlevel 1 (ping -n 2 127.0.0.1 >nul & goto wait)"));
                sb.AppendLine(Lang.T("rmdir /s /q \"") + TargetDir + "\"");
                string cmd = Path.Combine(Path.GetTempPath(), "bmonitorhud-desinstalar-" + Guid.NewGuid().ToString("N") + ".cmd");
                File.WriteAllText(cmd, sb.ToString(), Encoding.Default);
                RunScript(cmd);
                Log.Write("Desinstalacao agendada.");
                return true;
            }
            catch (Exception ex)
            {
                Log.Write("Desinstalacao falhou: " + ex);
                MessageBox.Show(owner, Lang.T("Não foi possível desinstalar:\n") + ex.Message, Lang.T("Desinstalar"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
        }
    }

    // Migracao da troca de nome (PC Monitor HUD -> BMonitor HUD): leva as configuracoes e a inicializacao com o Windows,
    // e oferece fechar a versao antiga se ela ainda estiver aberta.
    public static class Legacy
    {
        public static void MigrateSettings()
        {
            try
            {
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                string newHere = Path.Combine(baseDir, "BMonitorHUD.ini"), oldHere = Path.Combine(baseDir, "PCMonitorHUD.ini");
                string newData = Path.Combine(appData, "BMonitorHUD", "BMonitorHUD.ini"), oldData = Path.Combine(appData, "PCMonitorHUD", "PCMonitorHUD.ini");
                if (File.Exists(newHere) || File.Exists(newData)) return;      // ja tem configuracoes novas
                if (File.Exists(oldHere))
                {
                    try { File.Copy(oldHere, newHere); return; }
                    catch { Directory.CreateDirectory(Path.GetDirectoryName(newData)); File.Copy(oldHere, newData); return; }
                }
                if (File.Exists(oldData)) { Directory.CreateDirectory(Path.GetDirectoryName(newData)); File.Copy(oldData, newData); }
            }
            catch { }
        }

        public static void MigrateSystem()
        {
            try { Autostart.MigrateLegacy(); } catch { }
            try
            {
                List<Process> old = new List<Process>();
                foreach (Process p in Process.GetProcessesByName("PCMonitorHUD")) old.Add(p);
                if (old.Count == 0) return;
                if (MessageBox.Show(Lang.T("A vers\u00E3o antiga (PC Monitor HUD) ainda est\u00E1 aberta e usaria os mesmos atalhos de teclado.\n\nFechar a vers\u00E3o antiga agora?"),
                    Lang.T("BMonitor HUD"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                foreach (Process p in old)
                {
                    try { p.CloseMainWindow(); if (!p.WaitForExit(2500)) p.Kill(); }
                    catch { }
                    finally { p.Dispose(); }
                }
                Log.Write("Versao antiga (PC Monitor HUD) fechada.");
            }
            catch { }
        }
    }}
