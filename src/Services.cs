using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Management;
using System.ServiceProcess;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PCMonitor
{
    public class SvcItem
    {
        public string Name, Display, Vendor, State, StartMode;
        public bool Protected;
    }

    // Servicos que NAO sao da Microsoft (mesmo criterio do MSCONFIG: fabricante do arquivo do servico).
    // O Modo Gamer para os marcados e reinicia ao desligar.
    public static class ServiceTools
    {
        // Nunca oferecidos para parar: anti-cheat, audio, driver de video e antivirus.
        static readonly string[] ProtectedWords = new string[] {
            "anticheat", "easyanticheat", "vgc", "vanguard", "beservice", "battleye", "faceit", "ricochet",
            "nvdisplay", Lang.T("nvidia display"), "audio", "realtek", "rtkaud",
            "antivirus", "kaspersky", "avast", "norton", "mcafee", "bitdefender", "bmonitor", "pcmonitor" };

        static readonly Regex NameRx = new Regex(@"^[\w .$\-]{1,256}$");

        public static bool IsProtected(string name, string display)
        {
            string s = ((name ?? "") + " " + (display ?? "")).ToLowerInvariant();
            foreach (string w in ProtectedWords) if (s.Contains(w)) return true;
            return false;
        }

        static string ExeOf(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            path = path.Trim();
            string exe;
            if (path.StartsWith("\""))
            {
                int q = path.IndexOf('"', 1);
                exe = q > 0 ? path.Substring(1, q - 1) : path.Substring(1);
            }
            else
            {
                int i = path.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
                exe = i >= 0 ? path.Substring(0, i + 4) : path;
            }
            return Environment.ExpandEnvironmentVariables(exe);
        }

        // Servicos hospedados no svchost: o arquivo de verdade e a ServiceDll.
        static string RealFile(string name, string exe)
        {
            if (Path.GetFileName(exe).Equals("svchost.exe", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + name + @"\Parameters"))
                    {
                        object v = k != null ? k.GetValue("ServiceDll") : null;
                        if (v != null) return Environment.ExpandEnvironmentVariables(v.ToString());
                    }
                }
                catch { }
                return "";
            }
            return exe;
        }

        static string Company(string file)
        {
            try { if (file.Length == 0 || !File.Exists(file)) return null; return FileVersionInfo.GetVersionInfo(file).CompanyName; }
            catch { return null; }
        }

        static string StateText(string s)
        {
            if (string.Equals(s, "Running", StringComparison.OrdinalIgnoreCase)) return Lang.T("Em execução");
            if (string.Equals(s, "Stopped", StringComparison.OrdinalIgnoreCase)) return "Parado";
            return s ?? "";
        }

        static string StartText(string s)
        {
            if (string.Equals(s, "Auto", StringComparison.OrdinalIgnoreCase)) return "Automático";
            if (string.Equals(s, "Manual", StringComparison.OrdinalIgnoreCase)) return "Manual";
            if (string.Equals(s, "Disabled", StringComparison.OrdinalIgnoreCase)) return "Desabilitado";
            return s ?? "";
        }

        public static List<SvcItem> List()
        {
            List<SvcItem> l = new List<SvcItem>();
            string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Name, DisplayName, State, StartMode, PathName FROM Win32_Service"))
            using (ManagementObjectCollection c = s.Get())
            {
                foreach (ManagementObject o in c)
                {
                    try
                    {
                        string name = o["Name"] as string ?? "", disp = o["DisplayName"] as string ?? name;
                        string file = RealFile(name, ExeOf(o["PathName"] as string));
                        if (file.Length == 0) continue;
                        string comp = Company(file);
                        if (comp != null && comp.IndexOf("Microsoft", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                        if (string.IsNullOrEmpty(comp) && file.StartsWith(win, StringComparison.OrdinalIgnoreCase)) continue;   // componente do sistema
                        SvcItem it = new SvcItem();
                        it.Name = name; it.Display = disp;
                        it.Vendor = string.IsNullOrEmpty(comp) ? Lang.T("Desconhecido") : comp;
                        it.State = StateText(o["State"] as string);
                        it.StartMode = StartText(o["StartMode"] as string);
                        it.Protected = IsProtected(name, disp);
                        l.Add(it);
                    }
                    catch { }
                    finally { o.Dispose(); }
                }
            }
            l.Sort(delegate(SvcItem a, SvcItem b) { return string.Compare(a.Display, b.Display, StringComparison.CurrentCultureIgnoreCase); });
            return l;
        }

        // ── Parar / restaurar durante o Modo Gamer ──
        static readonly List<string> stopped = new List<string>();
        static string StopFile() { return AppData.Combine("gm_services.txt"); }

        static void SaveStopped()
        {
            try
            {
                if (stopped.Count == 0) { File.Delete(StopFile()); return; }
                Directory.CreateDirectory(Path.GetDirectoryName(StopFile()));
                File.WriteAllLines(StopFile(), stopped.ToArray());
            }
            catch { }
        }

        // Para o servico e, antes, os que dependem dele (todos voltam depois).
        static void StopTree(ServiceController sc, ref int fail)
        {
            foreach (ServiceController d in sc.DependentServices)
            {
                try { if (d.Status != ServiceControllerStatus.Stopped && d.Status != ServiceControllerStatus.StopPending) StopTree(d, ref fail); }
                finally { d.Dispose(); }
            }
            sc.Refresh();
            if (sc.Status == ServiceControllerStatus.Stopped) return;
            if (!sc.CanStop) { fail++; return; }
            sc.Stop();
            sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(10));
            if (!stopped.Contains(sc.ServiceName)) stopped.Add(sc.ServiceName);
            SaveStopped();
        }

        public static string StopSelected()
        {
            int before = stopped.Count, fail = 0;
            foreach (string name in AppSettings.ServiceList)
            {
                if (!NameRx.IsMatch(name) || IsProtected(name, "")) continue;
                try
                {
                    using (ServiceController sc = new ServiceController(name))
                    {
                        if (sc.Status == ServiceControllerStatus.Running) StopTree(sc, ref fail);
                    }
                }
                catch (Exception ex) { fail++; Log.Write("Servico " + name + ": " + ex.Message); }
            }
            int n = stopped.Count - before;
            return Lang.T("Serviços: ") + n + Lang.T(" parado(s)") + (fail > 0 ? ", " + fail + Lang.T(" não pôde(m) parar") : "");
        }

        public static string StartStopped()
        {
            if (stopped.Count == 0) return null;
            int started = 0, fail = 0;
            for (int i = stopped.Count - 1; i >= 0; i--)
            {
                try
                {
                    using (ServiceController sc = new ServiceController(stopped[i]))
                    {
                        sc.Refresh();
                        if (sc.Status == ServiceControllerStatus.Stopped)
                        {
                            sc.Start();
                            sc.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(8));
                        }
                        started++;
                    }
                }
                catch (Exception ex) { fail++; Log.Write("Reiniciar servico " + stopped[i] + ": " + ex.Message); }
            }
            stopped.Clear();
            SaveStopped();
            return Lang.T("Serviços: ") + started + Lang.T(" reiniciado(s)") + (fail > 0 ? ", " + fail + Lang.T(" falhou") : "");
        }

        // Ao abrir o app: se ele fechou de repente com o Modo Gamer ligado, religa os servicos parados.
        public static void RecoverStopped()
        {
            try
            {
                string f = StopFile();
                if (!File.Exists(f)) return;
                foreach (string line in File.ReadAllLines(f)) { string n = line.Trim(); if (NameRx.IsMatch(n) && !stopped.Contains(n)) stopped.Add(n); }
                if (stopped.Count > 0) { Log.Write("Modo Gamer: religando serviços após encerramento inesperado."); StartStopped(); }
                else File.Delete(f);
            }
            catch (Exception ex) { Log.Write("RecoverStopped: " + ex.Message); }
        }
    }

    // Janela: escolher os servicos de terceiros que o Modo Gamer pode parar.
    public class ServicesForm : Form
    {
        ListView lv;

        public ServicesForm()
        {
            Text = Lang.T("Serviços para parar");
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;
            ShowInTaskbar = false;
            Font = new Font(Lang.T("Segoe UI"), 9);
            ClientSize = new Size(640, 520);
            MinimizeBox = false; MaximizeBox = false;
            FormBorderStyle = FormBorderStyle.FixedDialog;

            Label top = new Label();
            top.Text = Lang.T("Serviços que não são do Windows (como no MSCONFIG). Os marcados são parados ao ligar o Modo Gamer e iniciados de novo ao desligar.");
            top.SetBounds(10, 8, 620, 36);
            Controls.Add(top);

            lv = new ListView();
            lv.View = View.Details; lv.CheckBoxes = true; lv.FullRowSelect = true;
            lv.Columns.Add(Lang.T("Serviço"), 250); lv.Columns.Add("Fabricante", 170); lv.Columns.Add("Status", 85); lv.Columns.Add(Lang.T("Inicialização"), 105);
            lv.SetBounds(10, 48, 620, 340);
            lv.ItemCheck += delegate(object s, ItemCheckEventArgs e)
            {
                SvcItem it = lv.Items[e.Index].Tag as SvcItem;
                if (it != null && it.Protected) e.NewValue = e.CurrentValue;   // protegido: não marca
            };
            Controls.Add(lv);

            Label warn = new Label();
            warn.Text = Lang.T("Pare só o que você conhece (launchers, atualizadores, sincronização). Serviços de áudio, anti-cheat, vídeo e antivírus ficam protegidos e aparecem em cinza. Parar um serviço pode desligar o programa que depende dele até o Modo Gamer terminar.");
            warn.ForeColor = Theme.Warn;
            warn.SetBounds(10, 394, 620, 52);
            Controls.Add(warn);

            Button refresh = new GamerButton(); refresh.Text = Lang.T("Atualizar"); refresh.SetBounds(10, 456, 90, 30);
            refresh.Click += delegate { Reload(); };
            Button save = new GamerButton(); save.Text = Lang.T("Salvar seleção"); save.SetBounds(108, 456, 130, 30);
            save.Click += delegate { SaveSelection(); };
            Button close = new GamerButton(); close.Text = Lang.T("Fechar janela"); close.SetBounds(540, 456, 90, 30);
            close.Click += delegate { Close(); };
            Controls.Add(refresh); Controls.Add(save); Controls.Add(close);

            Theme.Apply(this);
            Reload();
        }

        bool Saved(string name)
        {
            foreach (string s in AppSettings.ServiceList) if (string.Equals(s, name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        void Reload()
        {
            Cursor = Cursors.WaitCursor;
            try
            {
                List<string> checkedNow = new List<string>();
                foreach (ListViewItem it in lv.Items) { SvcItem si = it.Tag as SvcItem; if (it.Checked && si != null) checkedNow.Add(si.Name); }
                lv.BeginUpdate();
                lv.Items.Clear();
                Dictionary<string, bool> shown = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                foreach (SvcItem s in ServiceTools.List())
                {
                    ListViewItem li = new ListViewItem(s.Display);
                    li.SubItems.Add(s.Vendor); li.SubItems.Add(s.State); li.SubItems.Add(s.StartMode);
                    li.Tag = s;
                    if (s.Protected) li.ForeColor = Color.Gray;
                    else li.Checked = Saved(s.Name) || checkedNow.Contains(s.Name);
                    lv.Items.Add(li);
                    shown[s.Name] = true;
                }
                foreach (string name in AppSettings.ServiceList)
                {
                    if (shown.ContainsKey(name)) continue;
                    ListViewItem li = new ListViewItem(name);
                    li.SubItems.Add(Lang.T("(não encontrado)")); li.SubItems.Add("-"); li.SubItems.Add("-");
                    SvcItem miss = new SvcItem(); miss.Name = name; miss.Display = name;
                    li.Tag = miss; li.Checked = true; li.ForeColor = Color.Gray;
                    lv.Items.Add(li);
                }
                lv.EndUpdate();
            }
            finally { Cursor = Cursors.Default; }
        }

        void SaveSelection()
        {
            List<string> l = new List<string>();
            foreach (ListViewItem it in lv.Items)
            {
                SvcItem si = it.Tag as SvcItem;
                if (it.Checked && si != null && !si.Protected) l.Add(si.Name);
            }
            AppSettings.ServiceList = l;
            AppSettings.Save();
            MessageBox.Show(this, Lang.T("Seleção salva (") + l.Count + Lang.T(" serviço(s)).\nEla será usada pelo Modo Gamer se a opção estiver marcada."),
                Lang.T("Serviços"), MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }
}
