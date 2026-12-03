using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace PCMonitor
{
    // Registro das otimizacoes feitas pelo programa, para comparar as partidas antes e depois
    public class ChangeItem { public DateTime When; public string Desc = ""; }

    public static class Changes
    {
        static string F() { return AppData.Combine("alteracoes.txt"); }
        static readonly object L = new object();

        public static void Add(string desc)
        {
            if (string.IsNullOrEmpty(desc)) return;
            lock (L)
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(F()));
                    File.AppendAllText(F(), DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "|" + desc.Replace("\r", " ").Replace("\n", " ") + "\r\n", Encoding.UTF8);
                }
                catch { }
            }
        }

        // mais recentes primeiro
        public static List<ChangeItem> Load()
        {
            List<ChangeItem> l = new List<ChangeItem>();
            lock (L)
            {
                try
                {
                    if (File.Exists(F()))
                        foreach (string line in File.ReadAllLines(F(), Encoding.UTF8))
                        {
                            int i = line.IndexOf('|'); if (i < 19) continue;
                            ChangeItem c = new ChangeItem();
                            if (!DateTime.TryParseExact(line.Substring(0, i), "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out c.When)) continue;
                            c.Desc = line.Substring(i + 1); l.Add(c);
                        }
                }
                catch { }
            }
            l.Sort(delegate(ChangeItem a, ChangeItem b) { return b.When.CompareTo(a.When); });
            return l;
        }
    }

    public class GainResult
    {
        public string Game = "", Change = ""; public DateTime When;
        public int NBefore, NAfter, FpsB, FpsA, LowB, LowA, PingB, PingA;
        public double FpsPct { get { return FpsB > 0 ? (FpsA - FpsB) * 100.0 / FpsB : 0; } }
    }

    public static class Gains
    {
        const int MinSecs = 120;

        // Para cada jogo, compara as partidas antes e depois da mudanca mais recente que tenha partidas dos dois lados
        public static List<GainResult> All()
        {
            List<GainResult> r = new List<GainResult>();
            List<ChangeItem> ch = Changes.Load();
            if (ch.Count == 0) return r;
            Dictionary<string, List<SessionInfo>> by = new Dictionary<string, List<SessionInfo>>(StringComparer.OrdinalIgnoreCase);
            List<string> order = new List<string>();
            try
            {
                foreach (SessionInfo s in SessionStore.Load())
                {
                    if (s.Seconds < MinSecs || string.IsNullOrEmpty(s.Name)) continue;
                    List<SessionInfo> l;
                    if (!by.TryGetValue(s.Name, out l)) { l = new List<SessionInfo>(); by[s.Name] = l; order.Add(s.Name); }
                    l.Add(s);
                }
            }
            catch { }
            foreach (string g in order)
            {
                GainResult x = For(by[g], ch);
                if (x != null) r.Add(x);
            }
            return r;
        }

        public static GainResult ForGame(string game)
        {
            foreach (GainResult x in All()) if (string.Equals(x.Game, game, StringComparison.OrdinalIgnoreCase)) return x;
            return null;
        }

        static GainResult For(List<SessionInfo> ss, List<ChangeItem> ch)
        {
            // ss e ch vem do mais novo para o mais velho
            foreach (ChangeItem c in ch)
            {
                List<SessionInfo> b = new List<SessionInfo>(), a = new List<SessionInfo>();
                foreach (SessionInfo s in ss)
                {
                    if (s.Start >= c.When) { if (a.Count < 5) a.Add(s); }
                    else if (b.Count < 5) b.Add(s);
                }
                if (a.Count == 0 || b.Count == 0) continue;
                GainResult x = new GainResult();
                x.Game = ss[0].Name; x.Change = c.Desc; x.When = c.When; x.NBefore = b.Count; x.NAfter = a.Count;
                Avg(b, out x.FpsB, out x.LowB, out x.PingB); Avg(a, out x.FpsA, out x.LowA, out x.PingA);
                return x;
            }
            return null;
        }

        static void Avg(List<SessionInfo> l, out int fps, out int low, out int ping)
        {
            long f = 0, lo = 0, p = 0; int np = 0;
            foreach (SessionInfo s in l) { f += s.AvgFps; lo += s.P1Fps; if (s.AvgPing > 0) { p += s.AvgPing; np++; } }
            fps = (int)(f / l.Count); low = (int)(lo / l.Count); ping = np > 0 ? (int)(p / np) : 0;
        }

        public static string Pct(double v) { return (v >= 0 ? "+" : "") + v.ToString("0", CultureInfo.CurrentCulture) + "%"; }

        public static string Line(GainResult x)
        {
            return string.Format(Lang.T("{0}: FPS médio {1} → {2} ({3}) depois de: {4}"), x.Game, x.FpsB, x.FpsA, Pct(x.FpsPct), x.Change);
        }

        static bool wired;
        // avisa ao fim de uma partida quando ja existe comparacao para o jogo
        public static void Init()
        {
            if (wired) return; wired = true;
            GameAnalyzer.SessionEnded += delegate(SessionInfo i)
            {
                try
                {
                    if (i == null || i.Seconds < MinSecs) return;
                    GainResult x = ForGame(i.Name);
                    if (x != null && x.When > i.Start.AddDays(-30)) Boost.Say(Line(x));
                }
                catch { }
            };
        }
    }

    public class GainsForm : Form
    {
        ListView lv, lc; Label note;

        public GainsForm()
        {
            Text = Lang.T("Antes e depois");
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = true;
            Font = new Font(Lang.T("Segoe UI"), 9);
            ClientSize = new Size(700, 520);
            MinimizeBox = false; MaximizeBox = false;
            FormBorderStyle = FormBorderStyle.FixedDialog;

            Label top = new Label();
            top.Text = Lang.T("Compara as partidas de cada jogo antes e depois da última otimização feita pelo programa (até 5 partidas de cada lado, só partidas de 2 minutos ou mais). Jogue algumas partidas depois de otimizar para ver o resultado.");
            top.SetBounds(10, 8, 680, 52); Controls.Add(top);

            lv = new ListView(); lv.View = View.Details; lv.FullRowSelect = true;
            lv.Columns.Add(Lang.T("Jogo"), 150); lv.Columns.Add(Lang.T("FPS médio"), 110); lv.Columns.Add(Lang.T("1% mais baixo"), 110); lv.Columns.Add(Lang.T("Ping"), 90); lv.Columns.Add(Lang.T("Depois de"), 210);
            lv.SetBounds(10, 64, 680, 200); Controls.Add(lv);

            note = new Label(); note.SetBounds(10, 270, 680, 36); note.ForeColor = Theme.Dim; Controls.Add(note);

            Label h2 = new Label(); h2.Text = Lang.T("Otimizações registradas"); h2.SetBounds(10, 310, 680, 20); Controls.Add(h2);
            lc = new ListView(); lc.View = View.Details; lc.FullRowSelect = true;
            lc.Columns.Add(Lang.T("Quando"), 130); lc.Columns.Add(Lang.T("O que mudou"), 540);
            lc.SetBounds(10, 332, 680, 138); Controls.Add(lc);

            Button close = new GamerButton(); close.Text = Lang.T("Fechar"); close.SetBounds(590, 480, 100, 30);
            close.Click += delegate { Close(); };
            Controls.Add(close);
            Theme.Apply(this);
            Fill();
        }

        static string Arrow(int b, int a, string unit) { return b + " → " + a + unit; }

        void Fill()
        {
            List<GainResult> l = Gains.All();
            foreach (GainResult x in l)
            {
                ListViewItem li = new ListViewItem(x.Game);
                li.SubItems.Add(Arrow(x.FpsB, x.FpsA, "") + "  " + Gains.Pct(x.FpsPct));
                li.SubItems.Add(Arrow(x.LowB, x.LowA, ""));
                li.SubItems.Add(x.PingB > 0 || x.PingA > 0 ? Arrow(x.PingB, x.PingA, " ms") : "-");
                li.SubItems.Add(x.Change);
                lv.Items.Add(li);
            }
            List<ChangeItem> ch = Changes.Load();
            foreach (ChangeItem c in ch)
            {
                ListViewItem li = new ListViewItem(c.When.ToString("g", CultureInfo.CurrentCulture));
                li.SubItems.Add(c.Desc); lc.Items.Add(li);
            }
            if (ch.Count == 0) note.Text = Lang.T("Nenhuma otimização registrada ainda. Elas aparecem aqui quando você usa o Modo Foco, os perfis, o DNS, o Wi-Fi e as correções.");
            else if (l.Count == 0) note.Text = Lang.T("Ainda não há partidas antes e depois da mesma otimização para comparar.");
            else note.Text = string.Format(Lang.T("{0} jogo(s) com comparação."), l.Count);
        }
    }
}
