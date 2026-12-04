using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Management;
using System.ServiceProcess;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PCMonitor
{
    // ══════════════════════════════════════════════════════════════════════════
    //  Servicos do Windows que quase ninguem usa: desliga e volta ao que era com um clique
    // ══════════════════════════════════════════════════════════════════════════
    public class TuneSvc { public string Id, Title, Why; public int Start; }

    public static class ServiceTuner
    {
        static TuneSvc S(string id, string title, string why) { TuneSvc s = new TuneSvc(); s.Id = id; s.Title = title; s.Why = why; return s; }
        static string F() { return AppData.Combine("servicos_antes.txt"); }
        static string Key(string id) { return @"SYSTEM\CurrentControlSet\Services\" + id; }

        public static List<TuneSvc> List()
        {
            TuneSvc[] known = new TuneSvc[] {
                S("DiagTrack", Lang.T("Telemetria do Windows"), Lang.T("Envia dados de uso à Microsoft em segundo plano.")),
                S("dmwappushservice", Lang.T("Mensagens push WAP"), Lang.T("Quase nunca usado; fica rodando à toa.")),
                S("MapsBroker", Lang.T("Mapas baixados"), Lang.T("Só serve se você usa mapas offline no Windows.")),
                S("lfsvc", Lang.T("Localização"), Lang.T("Dá a posição do PC aos aplicativos. Desative se não usa.")),
                S("WerSvc", Lang.T("Relatório de erros do Windows"), Lang.T("Gera e envia relatórios quando um programa trava.")),
                S("RetailDemo", Lang.T("Modo demonstração de loja"), Lang.T("Só usado em vitrines de loja.")),
                S("WMPNetworkSvc", Lang.T("Compartilhamento do Media Player"), Lang.T("Compartilha mídia na rede; raramente usado.")),
                S("Fax", Lang.T("Fax"), Lang.T("Serviço de fax; quase ninguém usa.")),
                S("PhoneSvc", Lang.T("Serviço de telefone"), Lang.T("Integração com telefone; pouco usado.")),
                S("wisvc", Lang.T("Windows Insider"), Lang.T("Só para quem recebe versões de teste do Windows.")),
                S("XblAuthManager", Lang.T("Xbox: autenticação"), Lang.T("Não desative se joga pela Microsoft Store ou Game Pass.")),
                S("XblGameSave", Lang.T("Xbox: jogos salvos"), Lang.T("Não desative se joga pela Microsoft Store ou Game Pass.")),
                S("XboxNetApiSvc", Lang.T("Xbox: rede"), Lang.T("Não desative se joga pela Microsoft Store ou Game Pass."))
            };
            List<TuneSvc> l = new List<TuneSvc>();
            using (RegistryKey b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                foreach (TuneSvc s in known)
                    using (RegistryKey k = b.OpenSubKey(Key(s.Id)))
                    {
                        if (k == null) continue;
                        object v = k.GetValue("Start"); s.Start = v == null ? 3 : Convert.ToInt32(v);
                        l.Add(s);
                    }
            return l;
        }

        static Dictionary<string, int> Saved()
        {
            Dictionary<string, int> d = new Dictionary<string, int>();
            try
            {
                if (File.Exists(F()))
                    foreach (string line in File.ReadAllLines(F())) { string[] f = line.Split('|'); int v; if (f.Length == 2 && int.TryParse(f[1], out v)) d[f[0]] = v; }
            }
            catch { }
            return d;
        }
        static void SaveAll(Dictionary<string, int> d)
        {
            try
            {
                StringBuilder sb = new StringBuilder();
                foreach (KeyValuePair<string, int> kv in d) sb.AppendLine(kv.Key + "|" + kv.Value);
                Directory.CreateDirectory(Path.GetDirectoryName(F()));
                File.WriteAllText(F(), sb.ToString());
            }
            catch { }
        }

        static bool SetStart(string id, int v)
        {
            try
            {
                using (RegistryKey b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey k = b.OpenSubKey(Key(id), true)) { if (k == null) return false; k.SetValue("Start", v, RegistryValueKind.DWord); }
                return true;
            }
            catch { return false; }
        }

        // desligar (4 = desativado, guardando o valor de antes) ou voltar ao que era
        public static bool Set(TuneSvc s, bool disable)
        {
            Dictionary<string, int> d = Saved();
            if (disable)
            {
                if (s.Start != 4) d[s.Id] = s.Start;
                if (!SetStart(s.Id, 4)) return false;
                try { using (ServiceController sc = new ServiceController(s.Id)) if (sc.Status == ServiceControllerStatus.Running && sc.CanStop) { sc.Stop(); sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(6)); } } catch { }
                SaveAll(d); Log.Write("Servico desativado: " + s.Id);
                return true;
            }
            int orig; if (!d.TryGetValue(s.Id, out orig)) orig = 3;
            if (!SetStart(s.Id, orig)) return false;
            d.Remove(s.Id); SaveAll(d); Log.Write("Servico restaurado: " + s.Id);
            return true;
        }
    }

    public class TuneServicesForm : Form
    {
        ListView lv; List<TuneSvc> items = new List<TuneSvc>();

        public TuneServicesForm()
        {
            Text = Lang.T("Serviços do Windows");
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = true;
            Font = new Font(Lang.T("Segoe UI"), 9);
            ClientSize = new Size(700, 500);
            MinimizeBox = false; MaximizeBox = false;
            FormBorderStyle = FormBorderStyle.FixedDialog;

            Label top = new Label();
            top.Text = Lang.T("Serviços que rodam o tempo todo e quase ninguém usa. Marcados = desativados: param na hora e não voltam ao ligar o PC. Desmarque e clique em Aplicar para devolver ao que era antes. Só os serviços desta lista são mexidos, e nada é apagado.");
            top.SetBounds(10, 8, 680, 52); Controls.Add(top);

            lv = new ListView(); lv.View = View.Details; lv.CheckBoxes = true; lv.FullRowSelect = true;
            lv.Columns.Add(Lang.T("Serviço"), 230); lv.Columns.Add(Lang.T("Para que serve"), 330); lv.Columns.Add(Lang.T("Estado"), 100);
            lv.SetBounds(10, 64, 680, 380); Controls.Add(lv);

            Button apply = new GamerButton(); apply.Text = Lang.T("Aplicar"); apply.SetBounds(10, 454, 110, 32); apply.Click += delegate { Apply(); };
            Button close = new GamerButton(); close.Text = Lang.T("Fechar"); close.SetBounds(590, 454, 100, 32); close.Click += delegate { Close(); };
            Controls.Add(apply); Controls.Add(close);
            Theme.Apply(this);
            Reload();
        }

        void Reload()
        {
            items = ServiceTuner.List(); lv.Items.Clear();
            foreach (TuneSvc s in items)
            {
                ListViewItem li = new ListViewItem(s.Title); li.SubItems.Add(s.Why);
                li.SubItems.Add(s.Start == 4 ? Lang.T("Desativado") : Lang.T("Ativo"));
                li.Tag = s; li.Checked = s.Start == 4; lv.Items.Add(li);
            }
        }

        void Apply()
        {
            int ok = 0, fail = 0;
            Cursor = Cursors.WaitCursor;
            foreach (ListViewItem li in lv.Items)
            {
                TuneSvc s = (TuneSvc)li.Tag;
                if (li.Checked == (s.Start == 4)) continue;
                if (ServiceTuner.Set(s, li.Checked)) ok++; else fail++;
            }
            Cursor = Cursors.Default;
            if (ok > 0) Changes.Add(ok + Lang.T(" serviço(s) do Windows alterado(s)"), "svc");
            MessageBox.Show(this, ok + Lang.T(" serviço(s) alterado(s).") + (fail > 0 ? "\n" + fail + Lang.T(" não puderam ser alterados.") : ""), Lang.T("Serviços do Windows"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            Reload();
        }
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  Manutencao: saude dos discos, driver de video, otimizar discos e reparar o Windows
    // ══════════════════════════════════════════════════════════════════════════
    public class MaintForm : Form
    {
        ListView disks; Label gpu; TextBox outp; Button o1, o2, o3, cancel; Label state; Process cur; string vendor = "";

        public MaintForm()
        {
            Text = Lang.T("Manutenção e drivers");
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = true;
            Font = new Font(Lang.T("Segoe UI"), 9);
            ClientSize = new Size(720, 620);
            MinimizeBox = false; MaximizeBox = false;
            FormBorderStyle = FormBorderStyle.FixedDialog;

            Label h1 = new Label(); h1.Text = Lang.T("Saúde dos discos"); h1.Font = Fonts.SansSemi(10f); h1.SetBounds(10, 8, 700, 20); Controls.Add(h1);
            disks = new ListView(); disks.View = View.Details; disks.FullRowSelect = true;
            disks.Columns.Add(Lang.T("Disco"), 250); disks.Columns.Add(Lang.T("Tipo"), 70); disks.Columns.Add(Lang.T("Saúde"), 110); disks.Columns.Add(Lang.T("Temp."), 60); disks.Columns.Add(Lang.T("Desgaste"), 80); disks.Columns.Add(Lang.T("Horas ligado"), 100);
            disks.SetBounds(10, 30, 700, 96); Controls.Add(disks);

            Label h2 = new Label(); h2.Text = Lang.T("Driver da placa de vídeo"); h2.Font = Fonts.SansSemi(10f); h2.SetBounds(10, 134, 700, 20); Controls.Add(h2);
            gpu = new Label(); gpu.SetBounds(10, 156, 700, 36); Controls.Add(gpu);
            Button dl = new GamerButton(); dl.Text = Lang.T("Abrir a página do driver"); dl.SetBounds(10, 196, 220, 30); dl.Click += delegate { OpenDriverPage(); };
            Button wu = new GamerButton(); wu.Text = Lang.T("Windows Update"); wu.SetBounds(240, 196, 170, 30); wu.Click += delegate { try { Process.Start("ms-settings:windowsupdate"); } catch { } };
            Controls.Add(dl); Controls.Add(wu);

            Label h3 = new Label(); h3.Text = Lang.T("Otimizar e reparar"); h3.Font = Fonts.SansSemi(10f); h3.SetBounds(10, 236, 700, 20); Controls.Add(h3);
            o1 = new GamerButton(); o1.Text = Lang.T("Otimizar discos"); o1.SetBounds(10, 260, 220, 32);
            o1.Click += delegate { Run(Sys("defrag.exe"), "/C /O /U", Oem()); };
            o2 = new GamerButton(); o2.Text = Lang.T("Reparar arquivos (SFC)"); o2.SetBounds(240, 260, 230, 32);
            o2.Click += delegate { Run(Sys("sfc.exe"), "/scannow", Encoding.Unicode); };
            o3 = new GamerButton(); o3.Text = Lang.T("Reparar imagem (DISM)"); o3.SetBounds(480, 260, 230, 32);
            o3.Click += delegate { Run(Sys("dism.exe"), "/Online /Cleanup-Image /RestoreHealth", Oem()); };
            Controls.Add(o1); Controls.Add(o2); Controls.Add(o3);

            outp = new TextBox(); outp.Multiline = true; outp.ReadOnly = true; outp.ScrollBars = ScrollBars.Vertical; outp.Font = Fonts.Mono(8.5f);
            outp.SetBounds(10, 300, 700, 270); Controls.Add(outp);
            state = new Label(); state.ForeColor = Theme.Dim; state.SetBounds(10, 578, 440, 34); Controls.Add(state);
            cancel = new GamerButton(); cancel.Text = Lang.T("Cancelar"); cancel.SetBounds(460, 580, 140, 30); cancel.Enabled = false; cancel.Click += delegate { try { if (cur != null && !cur.HasExited) cur.Kill(); } catch { } };
            Button close = new GamerButton(); close.Text = Lang.T("Fechar"); close.SetBounds(610, 580, 100, 30); close.Click += delegate { Close(); };
            Controls.Add(cancel); Controls.Add(close);
            Theme.Apply(this);

            outp.Text = Lang.T("Otimizar discos: faz TRIM no SSD e desfragmenta o HD. Reparar arquivos (SFC) verifica e conserta arquivos do Windows (leva uns 10 minutos). Se o SFC avisar que não conseguiu consertar algo, rode o DISM e depois o SFC de novo.");
            gpu.Text = Lang.T("Lendo...");
            ThreadPool.QueueUserWorkItem(delegate { LoadInfo(); });
        }

        static Encoding Oem() { try { return Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage); } catch { return Encoding.Default; } }
        // programa de 32 bits no Windows de 64 bits precisa do "sysnative" para chamar o sfc/dism de 64 bits
        static string Sys(string exe)
        {
            string win = Environment.GetEnvironmentVariable("SystemRoot") ?? @"C:\Windows";
            string dir = (!Environment.Is64BitProcess && Environment.Is64BitOperatingSystem) ? "sysnative" : "System32";
            return Path.Combine(win, dir, exe);
        }

        void LoadInfo()
        {
            List<string[]> rows = new List<string[]>(); string g = "";
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\Microsoft\Windows\Storage", "SELECT * FROM MSFT_PhysicalDisk"))
                    foreach (ManagementObject o in s.Get())
                    {
                        string name = Convert.ToString(o["FriendlyName"]); int mt = Conv(o["MediaType"]), hs = Conv(o["HealthStatus"]);
                        string temp = "-", wear = "-", hours = "-";
                        try
                        {
                            foreach (ManagementObject r in o.GetRelated("MSFT_StorageReliabilityCounter"))
                            {
                                int t = Conv(r["Temperature"]), w = Conv(r["Wear"]), ph = Conv(r["PowerOnHours"]);
                                if (t > 0) temp = t + " °C"; if (w >= 0) wear = w + "%"; if (ph > 0) hours = ph + " h";
                            }
                        }
                        catch { }
                        rows.Add(new string[] { name, mt == 3 ? "HD" : (mt == 4 ? "SSD" : "?"), hs == 0 ? Lang.T("Saudável") : (hs == 1 ? Lang.T("Atenção") : (hs == 2 ? Lang.T("Com falha") : Lang.T("Desconhecida"))), temp, wear, hours });
                    }
            }
            catch { }
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Name, DriverVersion, DriverDate, AdapterCompatibility FROM Win32_VideoController"))
                    foreach (ManagementObject o in s.Get())
                    {
                        string n = Convert.ToString(o["Name"]); if (n.Contains("Basic") || n.Contains("Remote")) continue;
                        string comp = Convert.ToString(o["AdapterCompatibility"]); string dv = Convert.ToString(o["DriverVersion"]);
                        string dd = ""; int months = -1;
                        try { DateTime d = ManagementDateTimeConverter.ToDateTime(Convert.ToString(o["DriverDate"])); dd = d.ToString("dd/MM/yyyy"); months = (int)((DateTime.Now - d).TotalDays / 30.4); } catch { }
                        string line = n + " · " + Lang.T("driver ") + dv + (dd.Length > 0 ? " (" + dd + ", " + months + Lang.T(" meses)") : "");
                        if (months > 6) line += "\n" + Lang.T("O driver tem mais de 6 meses: atualizar costuma dar mais FPS e corrigir travamentos em jogos novos.");
                        else if (months >= 0) line += "\n" + Lang.T("Driver recente.");
                        g += (g.Length > 0 ? "\n" : "") + line; if (vendor.Length == 0) vendor = comp ?? "";
                    }
            }
            catch { }
            try { BeginInvoke(new MethodInvoker(delegate { Fill(rows, g); })); } catch { }
        }

        static int Conv(object o) { try { return o == null ? -1 : Convert.ToInt32(o); } catch { return -1; } }

        void Fill(List<string[]> rows, string g)
        {
            if (IsDisposed) return;
            disks.Items.Clear();
            foreach (string[] r in rows) { ListViewItem li = new ListViewItem(r[0]); for (int i = 1; i < r.Length; i++) li.SubItems.Add(r[i]); disks.Items.Add(li); }
            if (rows.Count == 0) disks.Items.Add(new ListViewItem(Lang.T("Não foi possível ler os discos neste PC.")));
            gpu.Text = g.Length > 0 ? g : Lang.T("Placa de vídeo não identificada.");
        }

        void OpenDriverPage()
        {
            string v = vendor.ToLowerInvariant(), url = "https://www.google.com/search?q=driver+placa+de+video";
            if (v.Contains("nvidia")) url = "https://www.nvidia.com/Download/index.aspx";
            else if (v.Contains("amd") || v.Contains("advanced micro")) url = "https://www.amd.com/en/support";
            else if (v.Contains("intel")) url = "https://www.intel.com/content/www/us/en/download-center/home.html";
            try { Process.Start(url); } catch { }
        }

        void Run(string exe, string args, Encoding enc)
        {
            if (cur != null) return;
            if (!File.Exists(exe)) { outp.Text = Lang.T("Ferramenta do Windows não encontrada: ") + exe; return; }
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(exe, args); psi.UseShellExecute = false; psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true; psi.RedirectStandardError = true; psi.StandardOutputEncoding = enc;
                Process p = new Process(); p.StartInfo = psi; p.EnableRaisingEvents = true;
                p.OutputDataReceived += delegate(object s, DataReceivedEventArgs e) { Append(e.Data); };
                p.Exited += delegate
                {
                    int code = -1; try { code = p.ExitCode; } catch { }
                    try { BeginInvoke(new MethodInvoker(delegate { Finished(code); })); } catch { }
                };
                outp.Clear(); cur = p; SetBusy(true);
                state.Text = Lang.T("Rodando... pode levar vários minutos. Não desligue o PC.");
                p.Start(); p.BeginOutputReadLine();
            }
            catch (Exception ex) { cur = null; SetBusy(false); outp.Text = ex.Message; }
        }

        void SetBusy(bool b) { o1.Enabled = !b; o2.Enabled = !b; o3.Enabled = !b; cancel.Enabled = b; }

        void Append(string s)
        {
            if (string.IsNullOrEmpty(s)) return;
            s = s.Replace("\0", "").Trim(); if (s.Length == 0) return;
            try { BeginInvoke(new MethodInvoker(delegate { if (!IsDisposed) outp.AppendText(s + "\r\n"); })); } catch { }
        }

        void Finished(int code)
        {
            cur = null; SetBusy(false);
            state.Text = code == 0 ? Lang.T("Concluído sem erros.") : Lang.T("Terminou com código ") + code + Lang.T(" (veja o resultado acima).");
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            try { if (cur != null && !cur.HasExited) cur.Kill(); } catch { }
            base.OnFormClosing(e);
        }
    }
}
