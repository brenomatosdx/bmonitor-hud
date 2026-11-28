using System;
using System.Diagnostics;
using System.IO;
using System.Security;
using System.Security.Principal;
using System.Text;

namespace PCMonitor
{
    // "Iniciar com o Windows" via Agendador de Tarefas. O app exige administrador (manifesto), e o Windows
    // ignora entradas da chave Run que pedem elevacao; uma tarefa com "privilegios mais altos" abre sem aviso do UAC.
    public static class Autostart
    {
        const string TaskName = "BMonitorHUD";

        static string ExePath { get { return Process.GetCurrentProcess().MainModule.FileName; } }

        static int RunSchtasks(string args, out string output)
        {
            ProcessStartInfo psi = new ProcessStartInfo("schtasks.exe", args);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            using (Process p = Process.Start(psi))
            {
                string o = p.StandardOutput.ReadToEnd(), e = p.StandardError.ReadToEnd();
                if (!p.WaitForExit(20000)) { try { p.Kill(); } catch { } output = "tempo esgotado"; return -1; }
                output = (o + " " + e).Trim();
                return p.ExitCode;
            }
        }

        const string LegacyTaskName = "PCMonitorHUD";   // nome da tarefa antes da troca para BMonitor HUD

        // Se existia a tarefa de inicializacao do nome antigo, remove e PERGUNTA se o usuario quer manter a inicializacao
        // (nunca cria a tarefa nova sozinho: criar algo que persiste no boot sem o usuario pedir e um comportamento que
        // antivirus tratam como suspeito, e o usuario deve decidir).
        public static void MigrateLegacy()
        {
            try
            {
                string o;
                if (RunSchtasks("/query /tn " + LegacyTaskName, out o) != 0) return;
                RunSchtasks("/delete /tn " + LegacyTaskName + " /f", out o);
                if (System.Windows.Forms.MessageBox.Show("Voc\u00EA usava o programa iniciando junto com o Windows.\n\nQuer manter a inicializa\u00E7\u00E3o autom\u00E1tica com o novo nome (BMonitor HUD)?",
                    "BMonitor HUD", System.Windows.Forms.MessageBoxButtons.YesNo, System.Windows.Forms.MessageBoxIcon.Question) == System.Windows.Forms.DialogResult.Yes)
                {
                    string err = Enable();
                    Log.Write("Inicializacao com o Windows recriada com o nome novo" + (err == null ? "." : " (falhou: " + err + ")."));
                }
                else Log.Write("Inicializacao com o Windows do nome antigo removida (usuario optou por nao manter).");
            }
            catch (Exception ex) { Log.Write("MigrateLegacy: " + ex.Message); }
        }
        // Ligado = a tarefa existe E aponta para este .exe (se a pasta foi movida, volta a aparecer desligado).
        public static bool IsEnabled()
        {
            try
            {
                string xml;
                if (RunSchtasks("/query /tn " + TaskName + " /xml", out xml) != 0) return false;
                return xml.IndexOf(SecurityElement.Escape(ExePath), StringComparison.OrdinalIgnoreCase) >= 0;
            }
            catch { return false; }
        }

        // Retorna null se deu certo, ou a mensagem de erro.
        public static string Enable() { return EnableFor(ExePath); }

        public static string EnableFor(string exeFile)
        {
            string tmp = Path.Combine(Path.GetTempPath(), "BMonitorHUD-task-" + Guid.NewGuid().ToString("N") + ".xml");
            try
            {
                string user = SecurityElement.Escape(WindowsIdentity.GetCurrent().Name);
                string exe = SecurityElement.Escape(exeFile);
                string dir = SecurityElement.Escape(Path.GetDirectoryName(exeFile));
                string xml =
                    "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" +
                    "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n" +
                    " <RegistrationInfo><Description>Inicia o BMonitor HUD com o Windows</Description></RegistrationInfo>\r\n" +
                    " <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>" + user + "</UserId><Delay>PT10S</Delay></LogonTrigger></Triggers>\r\n" +
                    " <Principals><Principal id=\"Author\"><UserId>" + user + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>\r\n" +
                    " <Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>" +
                    "<StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><AllowHardTerminate>true</AllowHardTerminate><StartWhenAvailable>false</StartWhenAvailable>" +
                    "<ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Enabled>true</Enabled></Settings>\r\n" +
                    " <Actions Context=\"Author\"><Exec><Command>" + exe + "</Command><WorkingDirectory>" + dir + "</WorkingDirectory></Exec></Actions>\r\n" +
                    "</Task>\r\n";
                File.WriteAllText(tmp, xml, Encoding.Unicode);
                string o;
                int rc = RunSchtasks("/create /tn " + TaskName + " /xml \"" + tmp + "\" /f", out o);
                if (rc != 0) { Log.Write("Autostart: falha ao criar tarefa: " + o); return o.Length > 0 ? o : "codigo " + rc; }
                Log.Write("Autostart ligado.");
                return null;
            }
            catch (Exception ex) { Log.Write("Autostart: " + ex.Message); return ex.Message; }
            finally { try { File.Delete(tmp); } catch { } }
        }

        public static string Disable()
        {
            try
            {
                string o;
                if (RunSchtasks("/query /tn " + TaskName, out o) != 0) return null;   // ja nao existe
                int rc = RunSchtasks("/delete /tn " + TaskName + " /f", out o);
                if (rc != 0) { Log.Write("Autostart: falha ao remover tarefa: " + o); return o.Length > 0 ? o : "codigo " + rc; }
                Log.Write("Autostart desligado.");
                return null;
            }
            catch (Exception ex) { Log.Write("Autostart: " + ex.Message); return ex.Message; }
        }
    }
}
