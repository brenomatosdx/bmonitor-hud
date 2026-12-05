using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace PCMonitor
{
    // Regra de automacao: "quando [indicador] ficar [acima/abaixo] de [valor] por [N] segundos, faca [acao]"
    public class AutoRule
    {
        public bool On = true; public string Name = "", Metric = "cpu", Op = ">", Arg = "", Act = "alert", Target = "";
        public double Value = 90; public int Secs = 10;
        public int Count; public bool Fired; public DateTime LastFire = DateTime.MinValue;
    }

    public static class AutoRules
    {
        public static readonly object Sync = new object();
        public static List<AutoRule> Items = new List<AutoRule>();
        static bool loaded;

        // indicadores e acoes oferecidos no editor (chave, texto em portugues)
        public static readonly string[][] Metrics = new string[][] {
            new string[] { "cpu", Lang.T("Uso da CPU (%)") }, new string[] { "gpu", Lang.T("Uso da GPU (%)") }, new string[] { "ram", Lang.T("Uso da RAM (%)") },
            new string[] { "cpuT", Lang.T("Temperatura da CPU (°C)") }, new string[] { "gpuT", Lang.T("Temperatura da GPU (°C)") }, new string[] { "ping", Lang.T("Ping (ms)") },
            new string[] { "fps", Lang.T("FPS") }, new string[] { "game", Lang.T("Jogo aberto (1 = sim, 0 = não)") }, new string[] { "feed", Lang.T("Valor enviado por webhook (nome abaixo)") },
            new string[] { "proc", Lang.T("Programa aberto (nome abaixo; 1 = sim)") }, new string[] { "fg", Lang.T("Programa em primeiro plano (nome abaixo; 1 = sim)") }, new string[] { "idle", Lang.T("Minutos sem mexer no PC") },
            new string[] { "time", Lang.T("Dentro do horário (abaixo, ex. 22:00-07:00; 1 = sim)") }, new string[] { "mic", Lang.T("Microfone em uso (1 = sim)") }, new string[] { "cam", Lang.T("Câmera em uso (1 = sim)") }, new string[] { "live", Lang.T("No ar: microfone ou câmera em uso (1 = sim)") } };
        public static readonly string[][] Acts = new string[][] {
            new string[] { "alert", Lang.T("Avisar no celular e na bandeja") }, new string[] { "url", Lang.T("Chamar um endereço http (Home Assistant, IFTTT, webhook)") }, new string[] { "open", Lang.T("Abrir programa, pasta ou endereço") }, new string[] { "hotkey", Lang.T("Apertar um atalho de teclado") },
            new string[] { "macro", Lang.T("Rodar uma macro") }, new string[] { "sound", Lang.T("Tocar um som (.wav)") }, new string[] { "game", Lang.T("Ligar o Modo Gamer") }, new string[] { "clean", Lang.T("Limpar a RAM") }, new string[] { "pw_screen", Lang.T("Apagar a tela") },
            new string[] { "page", Lang.T("Trocar a página do celular (1, 2, 3, mesa ou stream)") }, new string[] { "mute", Lang.T("Silêncio de emergência (som e microfones)") }, new string[] { "unmute", Lang.T("Tirar o silêncio de emergência") } };

        static string FilePath() { string f = AppData.Combine("regras.txt"); try { Directory.CreateDirectory(Path.GetDirectoryName(f)); } catch { } return f; }
        static string Clean(string s) { return (s ?? "").Replace("\t", " ").Replace("\r", " ").Replace("\n", " "); }

        public static void Load()
        {
            lock (Sync)
            {
                loaded = true; Items.Clear();
                try
                {
                    string f = FilePath(); if (!File.Exists(f)) return;
                    foreach (string line in File.ReadAllLines(f, Encoding.UTF8))
                    {
                        string[] p = line.Split('\t'); if (p.Length < 9 || Items.Count >= 30) continue;
                        AutoRule r = new AutoRule(); r.On = p[0] == "1"; r.Name = p[1]; r.Metric = p[2]; r.Op = p[3] == "<" ? "<" : ">";
                        double v; double.TryParse(p[4], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v); r.Value = v;
                        int s; int.TryParse(p[5], out s); r.Secs = Math.Max(0, Math.Min(3600, s)); r.Act = p[6]; r.Target = p[7]; r.Arg = p[8];
                        if (Array.Exists(Acts, delegate(string[] a) { return a[0] == r.Act; })) Items.Add(r);
                    }
                }
                catch (Exception ex) { Log.Write("Regras: nao li o arquivo: " + ex.Message); }
            }
        }

        public static void Save()
        {
            lock (Sync)
            {
                try
                {
                    StringBuilder b = new StringBuilder();
                    foreach (AutoRule r in Items) b.Append(r.On ? "1" : "0").Append('\t').Append(Clean(r.Name)).Append('\t').Append(r.Metric).Append('\t').Append(r.Op).Append('\t')
                        .Append(r.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append('\t').Append(r.Secs).Append('\t').Append(r.Act).Append('\t').Append(Clean(r.Target)).Append('\t').Append(Clean(r.Arg)).Append("\r\n");
                    File.WriteAllText(FilePath(), b.ToString(), new UTF8Encoding(false));
                }
                catch (Exception ex) { Log.Write("Regras: nao salvei: " + ex.Message); }
            }
        }

        static double Read(Sampler m, AutoRule r, out bool ok)
        {
            ok = true;
            switch (r.Metric)
            {
                case "cpu": return m.CpuTotal;
                case "gpu": ok = m.GpuUsage >= 0; return m.GpuUsage;
                case "ram": return m.RamPercent;
                case "cpuT": ok = m.CpuTemp >= 0; return m.CpuTemp;
                case "gpuT": ok = m.GpuTemp >= 0; return m.GpuTemp;
                case "ping": ok = m.PingMs >= 0; return m.PingMs;
                case "fps": ok = m.Fps >= 0; return m.Fps;
                case "game": return m.GamePid != 0 ? 1 : 0;
                case "feed": { double v; ok = Feeds.TryNumber(r.Arg, out v); return v; }
                case "proc": return Live.Running(r.Arg) ? 1 : 0;
                case "fg": return Live.InForeground(r.Arg) ? 1 : 0;
                case "idle": return Live.IdleMinutes();
                case "time": return Live.InWindow(r.Arg) ? 1 : 0;
                case "mic": return Live.Mic() ? 1 : 0;
                case "cam": return Live.Cam() ? 1 : 0;
                case "live": return Live.Mic() || Live.Cam() ? 1 : 0;
            }
            ok = false; return 0;
        }

        public static string Describe(AutoRule r)
        {
            string mt = r.Metric; foreach (string[] m in Metrics) if (m[0] == r.Metric) mt = m[1];
            string at = r.Act; foreach (string[] a in Acts) if (a[0] == r.Act) at = a[1];
            return (r.On ? "\u2714 " : "\u2716 ") + (r.Name.Length > 0 ? r.Name + ": " : "") + mt + (r.Arg.Length > 0 && (r.Metric == "feed" || r.Metric == "proc" || r.Metric == "fg" || r.Metric == "time") ? " [" + r.Arg + "]" : "") + " " + r.Op + " " + r.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) + " / " + r.Secs + " s \u2192 " + at;
        }

        // Chamado 1 vez por segundo pelo Sampler
        public static void Tick(Sampler m)
        {
            lock (Sync)
            {
                if (!loaded) Load();
                foreach (AutoRule r in Items)
                {
                    if (!r.On) { r.Count = 0; continue; }
                    bool ok; double v = Read(m, r, out ok);
                    bool hit = ok && (r.Op == ">" ? v > r.Value : v < r.Value);
                    if (!hit) { r.Count = 0; r.Fired = false; continue; }
                    r.Count++;
                    if (r.Count >= Math.Max(1, r.Secs) && !r.Fired && (DateTime.Now - r.LastFire).TotalSeconds >= 30)
                    {
                        r.Fired = true; r.LastFire = DateTime.Now; AutoRule rr = r;
                        ThreadPool.QueueUserWorkItem(delegate { Fire(rr, v); });
                    }
                }
            }
        }

        static void Fire(AutoRule r, double v)
        {
            try
            {
                Log.Write("Regra '" + r.Name + "' disparou (" + r.Act + ")");
                if (r.Act == "alert")
                {
                    string t = r.Target.Length > 0 ? r.Target : (r.Name.Length > 0 ? r.Name : Lang.T("Regra de automação disparada"));
                    Inbox.Add(t);
                    Action<string, string> n = RemoteControl.Notify; if (n != null) n("BMonitor HUD", t);
                    return;
                }
                if (r.Act == "page") { PhoneServer.ForcePage(r.Target); return; }
                if (r.Act == "mute" || r.Act == "unmute") { Live.Panic(r.Act == "mute"); return; }
                if (r.Act == "url")
                {
                    Uri u; if (!Uri.TryCreate(r.Target, UriKind.Absolute, out u) || (u.Scheme != "http" && u.Scheme != "https")) { Log.Write("Regras: endereco invalido"); return; }
                    using (System.Net.WebClient w = new System.Net.WebClient()) { w.Headers["User-Agent"] = "BMonitorHUD"; w.DownloadString(u); }
                    return;
                }
                DeskButton b = new DeskButton(); b.Name = r.Name; b.Kind = r.Act; b.Target = r.Target;
                Desk.RunKind(b, "regra");
            }
            catch (Exception ex) { Log.Write("Regras: falha ao executar: " + ex.Message); }
        }
    }

    public class RulesForm : Form
    {
        ListBox list; TextBox name, arg, target; ComboBox metric, op, act; NumericUpDown val, secs; CheckBox on;
        RulesForm()
        {
            Text = Lang.T("Regras de automação"); FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false; Font = new Font(Lang.T("Segoe UI"), 9); ClientSize = new Size(580, 520);
            Label h = new Label(); h.Text = Lang.T("Quando um indicador passar do valor por alguns segundos, o programa faz a ação escolhida (no máximo uma vez a cada 30 s por regra). Em \"Nome ou horário\" vai o nome do programa ou a janela de horário."); h.SetBounds(16, 8, 548, 50); Controls.Add(h);
            list = new ListBox(); list.SetBounds(16, 62, 548, 142); list.HorizontalScrollbar = true; Controls.Add(list);
            AddL(Lang.T("Nome:"), 218); name = new TextBox(); name.MaxLength = 40; name.SetBounds(150, 214, 414, 24); Controls.Add(name);
            AddL(Lang.T("Quando:"), 250); metric = new ComboBox(); metric.DropDownStyle = ComboBoxStyle.DropDownList; metric.SetBounds(150, 246, 414, 24); Controls.Add(metric);
            foreach (string[] m in AutoRules.Metrics) metric.Items.Add(m[1]);
            AddL(Lang.T("Nome ou horário:"), 282); arg = new TextBox(); arg.MaxLength = 24; arg.SetBounds(150, 278, 414, 24); Controls.Add(arg);
            AddL(Lang.T("Condição:"), 314); op = new ComboBox(); op.DropDownStyle = ComboBoxStyle.DropDownList; op.Items.Add(Lang.T("acima de")); op.Items.Add(Lang.T("abaixo de")); op.SetBounds(150, 310, 100, 24); Controls.Add(op);
            val = new NumericUpDown(); val.Minimum = -100000; val.Maximum = 1000000; val.DecimalPlaces = 1; val.SetBounds(258, 310, 90, 24); Controls.Add(val);
            Label por = new Label(); por.Text = Lang.T("por"); por.SetBounds(356, 314, 24, 20); Controls.Add(por);
            secs = new NumericUpDown(); secs.Minimum = 0; secs.Maximum = 3600; secs.SetBounds(384, 310, 70, 24); Controls.Add(secs);
            Label seg = new Label(); seg.Text = Lang.T("segundos"); seg.SetBounds(460, 314, 100, 20); Controls.Add(seg);
            AddL(Lang.T("Fazer:"), 346); act = new ComboBox(); act.DropDownStyle = ComboBoxStyle.DropDownList; act.SetBounds(150, 342, 414, 24); Controls.Add(act);
            foreach (string[] a in AutoRules.Acts) act.Items.Add(a[1]);
            AddL(Lang.T("Texto ou destino:"), 378); target = new TextBox(); target.MaxLength = 200; target.SetBounds(150, 374, 414, 24); Controls.Add(target);
            on = new CheckBox(); on.Text = Lang.T("Regra ligada"); on.Checked = true; on.SetBounds(150, 408, 200, 22); Controls.Add(on);
            GamerButton save = new GamerButton(); save.Primary = true; save.Text = Lang.T("Salvar regra"); save.SetBounds(16, 448, 130, 32); Controls.Add(save);
            GamerButton neu = new GamerButton(); neu.Text = Lang.T("Nova regra"); neu.SetBounds(154, 448, 120, 32); Controls.Add(neu);
            GamerButton del = new GamerButton(); del.Text = Lang.T("Remover"); del.SetBounds(282, 448, 110, 32); Controls.Add(del);
            GamerButton close = new GamerButton(); close.Text = Lang.T("Fechar"); close.SetBounds(474, 448, 90, 32); Controls.Add(close); CancelButton = close;
            close.Click += delegate { Close(); };
            neu.Click += delegate { list.ClearSelected(); Fill(new AutoRule()); };
            list.SelectedIndexChanged += delegate { int i = list.SelectedIndex; AutoRule r = null; lock (AutoRules.Sync) if (i >= 0 && i < AutoRules.Items.Count) r = AutoRules.Items[i]; if (r != null) Fill(r); };
            save.Click += delegate
            {
                int i = list.SelectedIndex;
                lock (AutoRules.Sync)
                {
                    AutoRule r = i >= 0 && i < AutoRules.Items.Count ? AutoRules.Items[i] : null;
                    if (r == null) { if (AutoRules.Items.Count >= 30) return; r = new AutoRule(); AutoRules.Items.Add(r); }
                    r.Name = name.Text.Trim(); r.Metric = AutoRules.Metrics[Math.Max(0, metric.SelectedIndex)][0]; r.Arg = arg.Text.Trim(); r.Op = op.SelectedIndex == 1 ? "<" : ">";
                    r.Value = (double)val.Value; r.Secs = (int)secs.Value; r.Act = AutoRules.Acts[Math.Max(0, act.SelectedIndex)][0]; r.Target = target.Text.Trim(); r.On = on.Checked; r.Count = 0; r.Fired = false;
                }
                AutoRules.Save(); Reload(i >= 0 ? i : AutoRules.Items.Count - 1);
            };
            del.Click += delegate { int i = list.SelectedIndex; lock (AutoRules.Sync) if (i >= 0 && i < AutoRules.Items.Count) AutoRules.Items.RemoveAt(i); AutoRules.Save(); Reload(-1); Fill(new AutoRule()); };
            Fill(new AutoRule()); Reload(-1);
            Theme.Apply(this);
        }
        void AddL(string t, int y) { Label l = new Label(); l.Text = t; l.SetBounds(16, y + 4, 130, 20); Controls.Add(l); }
        void Reload(int sel)
        {
            list.Items.Clear(); lock (AutoRules.Sync) foreach (AutoRule r in AutoRules.Items) list.Items.Add(AutoRules.Describe(r));
            if (sel >= 0 && sel < list.Items.Count) list.SelectedIndex = sel;
        }
        void Fill(AutoRule r)
        {
            name.Text = r.Name; arg.Text = r.Arg; target.Text = r.Target; val.Value = (decimal)r.Value; secs.Value = r.Secs; on.Checked = r.On; op.SelectedIndex = r.Op == "<" ? 1 : 0;
            metric.SelectedIndex = Math.Max(0, Array.FindIndex(AutoRules.Metrics, delegate(string[] m) { return m[0] == r.Metric; }));
            act.SelectedIndex = Math.Max(0, Array.FindIndex(AutoRules.Acts, delegate(string[] a) { return a[0] == r.Act; }));
        }
        public static void Open(IWin32Window owner)
        {
            AutoRules.Load();
            using (RulesForm f = new RulesForm()) f.ShowDialog(owner);
        }
    }
}
