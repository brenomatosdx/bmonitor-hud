using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace PCMonitor
{
    // Resultado de um ajuste testado pelo piloto automatico num jogo
    public class PilotLever
    {
        public string Game = "";
        public int Lever;
        public int Status;      // 0 testando/na fila, 1 mantido, 2 desfeito, 3 nao testado
        public int Reason;      // Status 3: 0 nao se aplica a este PC, 1 configurado por voce, 2 o jogo nao deixa mudar, 3 o plano ja e de alto desempenho
        public double GainLow, GainAvg;
        public List<double> Low = new List<double>(), Avg = new List<double>();

        static string Join(List<double> l) { List<string> s = new List<string>(); foreach (double d in l) s.Add(d.ToString("0.####", CultureInfo.InvariantCulture)); return string.Join(",", s.ToArray()); }
        static List<double> Split(string v) { List<double> l = new List<double>(); foreach (string s in v.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries)) { double d; if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) l.Add(d); } return l; }

        public string Serialize()
        {
            return Game + ";" + Lever + ";" + Status + ";" + Reason + ";" + GainLow.ToString("0.####", CultureInfo.InvariantCulture) + ";" + GainAvg.ToString("0.####", CultureInfo.InvariantCulture) + ";" + Join(Low) + ";" + Join(Avg);
        }
        public static PilotLever Parse(string line)
        {
            string[] f = line.Split(';');
            if (f.Length < 8 || f[0].Trim().Length == 0) return null;
            PilotLever p = new PilotLever(); p.Game = f[0].Trim().ToLowerInvariant();
            if (!int.TryParse(f[1], out p.Lever) || p.Lever < 0 || p.Lever >= AutoPilot.Levers) return null;
            int.TryParse(f[2], out p.Status); int.TryParse(f[3], out p.Reason);
            double.TryParse(f[4], NumberStyles.Float, CultureInfo.InvariantCulture, out p.GainLow);
            double.TryParse(f[5], NumberStyles.Float, CultureInfo.InvariantCulture, out p.GainAvg);
            p.Low = Split(f[6]); p.Avg = Split(f[7]);
            return p;
        }
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  Piloto automatico de FPS: dentro da partida, alterna um ajuste ligado/desligado a cada 90 s,
    //  mede o FPS medio e o 1% low de cada trecho e mantem so o que melhora de verdade.
    // ══════════════════════════════════════════════════════════════════════════
    public static class AutoPilot
    {
        public const int Levers = 4;            // 0 prioridade alta, 1 nucleo 0 livre, 2 so nucleos fisicos, 3 plano de alta performance
        public const int BlockSec = 90, SettleSec = 10, MinN = 6, MaxN = 10;
        public const double MinGain = 0.03;     // ganho minimo para manter um ajuste (3%)
        public const double Z = 2.5;            // margem de seguranca (desvios padrao) para decidir

        public static Func<int, long, long, int[]> Measure;   // (pid, de, ate em Stopwatch) -> { media, 1% low } ou null
        public static string LastSummary = "";
        public static bool Enabled { get { return Prefs.On("piloto"); } }

        static readonly object L = new object();
        static string F() { return AppData.Combine("piloto.txt"); }

        // estado da partida em andamento
        static string game = ""; static int pid; static bool running;
        static PilotLever cur; static bool on, pending, powerMine;
        static long blockStart, lastTick; static int blockGameSecs;
        static ProcessPriorityClass origPrio = ProcessPriorityClass.Normal; static long origAff;
        static readonly List<double> runLow = new List<double>(), runAvg = new List<double>(); static readonly List<bool> runOn = new List<bool>();
        static readonly List<string> notes = new List<string>();
        static readonly HashSet<int> skipNow = new HashSet<int>();   // ajustes que nao podem ser testados nesta partida
        static readonly long freq = Stopwatch.Frequency;

        // ---------- arquivo ----------
        public static List<PilotLever> LoadAll()
        {
            List<PilotLever> l = new List<PilotLever>();
            lock (L)
            {
                try { if (File.Exists(F())) foreach (string s in File.ReadAllLines(F(), Encoding.UTF8)) { PilotLever p = PilotLever.Parse(s); if (p != null) l.Add(p); } }
                catch { }
            }
            return l;
        }
        static void SaveGame(string g, List<PilotLever> mine)
        {
            lock (L)
            {
                try
                {
                    List<PilotLever> all = LoadAll();
                    all.RemoveAll(delegate(PilotLever x) { return x.Game == g; });
                    all.AddRange(mine);
                    StringBuilder sb = new StringBuilder();
                    foreach (PilotLever x in all) sb.Append(x.Serialize()).Append("\r\n");
                    Directory.CreateDirectory(Path.GetDirectoryName(F()));
                    File.WriteAllText(F(), sb.ToString(), Encoding.UTF8);
                }
                catch { }
            }
        }
        public static List<PilotLever> ForGame(string g)
        {
            g = (g ?? "").ToLowerInvariant();
            List<PilotLever> l = LoadAll().FindAll(delegate(PilotLever x) { return x.Game == g; });
            if (l.Count == Levers) { l.Sort(delegate(PilotLever a, PilotLever b) { return a.Lever.CompareTo(b.Lever); }); return l; }
            // primeira vez neste jogo: cria os ajustes; o que voce ja configurou a mao fica de fora
            bool userPrefs = GamePrefs.Load().Exists(delegate(GamePref x) { return x.Name == g; });
            List<PilotLever> n = new List<PilotLever>();
            for (int i = 0; i < Levers; i++)
            {
                PilotLever p = l.Find(delegate(PilotLever x) { return x.Lever == i; });
                if (p == null)
                {
                    p = new PilotLever(); p.Game = g; p.Lever = i;
                    if (userPrefs && i <= 2) { p.Status = 3; p.Reason = 1; }
                    else if ((i == 1 && Environment.ProcessorCount < 4) || (i == 2 && Environment.ProcessorCount < 8)) { p.Status = 3; p.Reason = 0; }
                }
                n.Add(p);
            }
            SaveGame(g, n);
            return n;
        }

        // Apaga o que o piloto aprendeu sobre um jogo (e a prioridade/nucleos que ele gravou), para testar de novo
        public static void Reset(string g)
        {
            List<PilotLever> l = ForGame(g);
            bool wrote = l.Exists(delegate(PilotLever x) { return x.Lever <= 2 && x.Status == 1; });
            if (wrote) { List<GamePref> gp = GamePrefs.Load(); gp.RemoveAll(delegate(GamePref x) { return x.Name == g; }); GamePrefs.Save(gp); }
            SaveGame(g, new List<PilotLever>());
        }

        // ---------- decisao ----------
        static void MeanSd(List<double> v, out double mean, out double sd)
        {
            mean = 0; sd = 0; if (v.Count == 0) return;
            foreach (double d in v) mean += d; mean /= v.Count;
            if (v.Count < 2) return;
            double s = 0; foreach (double d in v) s += (d - mean) * (d - mean);
            sd = Math.Sqrt(s / (v.Count - 1));
        }

        // Diferenca do trecho do meio contra a media dos vizinhos (que estao no estado oposto): cancela a variacao lenta da partida.
        // Positivo = o ajuste ligado foi melhor.
        public static double MiddleDiff(double before, double mid, double after, bool midOn)
        {
            double nb = (before + after) / 2;
            if (nb <= 0 || mid <= 0) return 0;
            return midOn ? (mid - nb) / nb : (nb - mid) / mid;
        }

        // 1 = manter, 2 = desfazer, 0 = continuar testando
        public static int Decide(List<double> low, List<double> avg, out double gainLow, out double gainAvg)
        {
            double sl, sa; MeanSd(low, out gainLow, out sl); MeanSd(avg, out gainAvg, out sa);
            int n = Math.Min(low.Count, avg.Count);
            if (n < MinN) return 0;
            double el = Z * sl / Math.Sqrt(n), ea = Z * sa / Math.Sqrt(n);
            bool lowUp = gainLow - el > 0 && gainLow >= MinGain, avgUp = gainAvg - ea > 0 && gainAvg >= MinGain;
            bool lowDown = gainLow + el < 0, avgDown = gainAvg + ea < 0;
            if ((lowUp && !avgDown) || (avgUp && !lowDown)) return 1;
            if (n >= MaxN || (gainLow + el < MinGain && gainAvg + ea < MinGain)) return 2;
            return 0;
        }

        // ---------- textos ----------
        public static string LeverName(int i)
        {
            switch (i)
            {
                case 0: return Lang.T("Prioridade alta para o jogo");
                case 1: return Lang.T("Deixar o núcleo 0 livre para o Windows");
                case 2: return Lang.T("Só núcleos físicos (sem Hyper-Threading)");
                default: return Lang.T("Plano de energia de alta performance");
            }
        }
        static string Pct(double v) { int p = (int)Math.Round(v * 100); return (p >= 0 ? "+" : "") + p + "%"; }
        public static string StatusText(PilotLever p)
        {
            if (p.Status == 1) return string.Format(Lang.T("mantido: {0} no 1% low e {1} no FPS médio"), Pct(p.GainLow), Pct(p.GainAvg));
            if (p.Status == 2) return p.GainLow < -0.02 || p.GainAvg < -0.02 ? string.Format(Lang.T("desfeito: piorou ({0} no 1% low, {1} no FPS médio)"), Pct(p.GainLow), Pct(p.GainAvg)) : Lang.T("desfeito: não fez diferença");
            if (p.Status == 3)
            {
                switch (p.Reason)
                {
                    case 1: return Lang.T("não testado: você já configurou prioridade e núcleos deste jogo");
                    case 2: return Lang.T("não testado: o jogo não deixa mudar isso");
                    case 3: return Lang.T("não testado: seu plano de energia já é de alto desempenho");
                    default: return Lang.T("não testado: não se aplica a este PC");
                }
            }
            if (p.Low.Count == 0) return Lang.T("na fila");
            return string.Format(Lang.T("testando ({0} de pelo menos {1} medições)"), p.Low.Count, MinN);
        }

        // ---------- aplicar ----------
        static long AffMask(int kind)
        {
            int n = Math.Min(Environment.ProcessorCount, 62);
            long all = n >= 63 ? -1L : (1L << n) - 1;
            if (origAff != 0) all &= origAff;
            if (kind == 1) return all & ~1L;
            if (kind == 2) { long m = 0; for (int i = 0; i < n; i += 2) m |= 1L << i; m &= all; return m == 0 ? all : m; }
            return origAff != 0 ? origAff : all;
        }

        static List<PilotLever> levers;
        static bool Kept(int i) { return levers != null && levers[i].Status == 1; }
        static int KeptAff() { bool a = Kept(1), b = Kept(2); if (a && b) return levers[1].GainLow + levers[1].GainAvg >= levers[2].GainLow + levers[2].GainAvg ? 1 : 2; return a ? 1 : (b ? 2 : 0); }

        // aplica o que ja foi aprovado + o ajuste em teste (se 'on'); devolve false se o jogo nao deixou
        static bool ApplyProcess()
        {
            try
            {
                using (Process p = Process.GetProcessById(pid))
                {
                    bool prio = Kept(0) || (cur != null && cur.Lever == 0 && on);
                    p.PriorityClass = prio ? ProcessPriorityClass.High : origPrio;
                    int aff = KeptAff();
                    if (cur != null && on && (cur.Lever == 1 || cur.Lever == 2)) aff = cur.Lever;
                    p.ProcessorAffinity = (IntPtr)AffMask(aff);
                }
                return true;
            }
            catch { return false; }
        }

        static void Bg(MethodInvoker a) { pending = true; ThreadPool.QueueUserWorkItem(delegate { try { a(); } catch (Exception ex) { Log.Write("Piloto: " + ex.Message); } pending = false; }); }

        // ---------- partida ----------
        public static void Begin(int gamePid, string gameName)
        {
            LastSummary = ""; notes.Clear(); skipNow.Clear(); running = false;
            if (!Enabled || gamePid == 0 || string.IsNullOrEmpty(gameName)) return;
            game = gameName.ToLowerInvariant(); pid = gamePid;
            try
            {
                using (Process p = Process.GetProcessById(pid)) { origPrio = p.PriorityClass; if (origPrio == ProcessPriorityClass.High || origPrio == ProcessPriorityClass.RealTime) origPrio = ProcessPriorityClass.Normal; origAff = (long)p.ProcessorAffinity; }
            }
            catch { origPrio = ProcessPriorityClass.Normal; origAff = 0; }
            levers = ForGame(game);
            running = true; powerMine = false; cur = null; lastTick = 0;
            on = (DateTime.Now.Second & 1) == 0;     // metade das partidas comeca ligado, metade desligado
            NextLever();
            Log.Write("Piloto automático: " + game + (cur != null ? ", testando " + cur.Lever : ", sem testes pendentes"));
        }

        static bool Excluded(int i)
        {
            if (skipNow.Contains(i)) return true;
            if (i == 0 && GameMode.On && AppSettings.GmPriority) return true;   // o Modo Gamer ja sobe a prioridade
            if (i == 3 && GameMode.On && AppSettings.GmPowerPlan) return true;  // o Modo Gamer ja troca o plano de energia
            return false;
        }

        static void NextLever()
        {
            BreakRun();
            cur = null;
            foreach (PilotLever p in levers) if (p.Status == 0 && !Excluded(p.Lever)) { cur = p; break; }
            bool wantPower = Kept(3) && !(GameMode.On && AppSettings.GmPowerPlan);
            if (cur != null && cur.Lever == 3)
            {
                PilotLever c = cur;
                Bg(delegate
                {
                    if (PerfPlan.IsOn()) { if (!powerMine) { skipNow.Add(3); c.Status = 3; c.Reason = 1; } }
                    else if (PerfPlan.ActiveIsHigh()) { c.Status = 3; c.Reason = 3; }
                    else if (PerfPlan.TurnOn() == null) powerMine = true;
                    else { c.Status = 3; c.Reason = 0; }
                    if (c.Status == 3) { SaveGame(game, levers); cur = null; NextLeverLater = true; return; }
                    PerfPlan.UseOurs(on);
                });
            }
            else if (wantPower) Bg(delegate { if (powerMine) PerfPlan.UseOurs(true); else if (!PerfPlan.IsOn() && !PerfPlan.ActiveIsHigh() && PerfPlan.TurnOn() == null) powerMine = true; });
            else if (!wantPower && powerMine) { Bg(delegate { PerfPlan.TurnOff(); }); powerMine = false; }
            if (!ApplyProcess() && cur != null && cur.Lever <= 2) { cur.Status = 3; cur.Reason = 2; SaveGame(game, levers); NextLever(); return; }
            blockStart = Stopwatch.GetTimestamp(); blockGameSecs = 0;
        }
        static volatile bool NextLeverLater;

        static void BreakRun() { runLow.Clear(); runAvg.Clear(); runOn.Clear(); }

        static void StartBlock(long now)
        {
            blockStart = now; blockGameSecs = 0;
            if (cur == null) return;
            if (cur.Lever == 3) { bool o = on; Bg(delegate { PerfPlan.UseOurs(o); }); }
            else if (!ApplyProcess() && cur.Lever <= 2) { cur.Status = 3; cur.Reason = 2; SaveGame(game, levers); NextLever(); }
        }

        // chamado 1x por segundo enquanto a partida e gravada e o jogo esta em foco
        public static void Tick()
        {
            if (!running) return;
            long now = Stopwatch.GetTimestamp();
            if (NextLeverLater) { NextLeverLater = false; NextLever(); }
            if (cur == null) return;
            if (Excluded(cur.Lever)) { skipNow.Add(cur.Lever); NextLever(); return; }   // o Modo Gamer ligou no meio
            if (lastTick != 0 && now - lastTick > 3 * freq) { BreakRun(); StartBlock(now); }   // saiu do jogo: o trecho nao vale
            lastTick = now;
            if (pending) { blockStart = now; blockGameSecs = 0; return; }   // esperando o plano de energia trocar
            blockGameSecs++;
            if (now - blockStart < BlockSec * freq) return;

            int[] r = Measure != null ? Measure(pid, blockStart + SettleSec * freq, now) : null;
            if (r == null || r[0] < 15 || r[1] <= 0 || blockGameSecs < BlockSec - 10) BreakRun();
            else
            {
                runAvg.Add(r[0]); runLow.Add(r[1]); runOn.Add(on);
                int k = runOn.Count;
                if (k >= 3 && k % 2 == 1)   // trios sem sobreposicao (1-2-3, 3-4-5...): cada medicao e independente
                {
                    cur.Low.Add(MiddleDiff(runLow[k - 3], runLow[k - 2], runLow[k - 1], runOn[k - 2]));
                    cur.Avg.Add(MiddleDiff(runAvg[k - 3], runAvg[k - 2], runAvg[k - 1], runOn[k - 2]));
                    double gl, ga; int d = Decide(cur.Low, cur.Avg, out gl, out ga);
                    cur.GainLow = gl; cur.GainAvg = ga;
                    if (d != 0)
                    {
                        cur.Status = d;
                        notes.Add(LeverName(cur.Lever) + ": " + StatusText(cur));
                        Log.Write("Piloto automático: " + game + " ajuste " + cur.Lever + " -> " + (d == 1 ? "mantido" : "desfeito") + " (1% low " + Pct(gl) + ", média " + Pct(ga) + ")");
                        SaveGame(game, levers);
                        if (AllDone()) WriteRecipe();
                        on = !on; NextLever(); return;
                    }
                    SaveGame(game, levers);
                }
            }
            on = !on;
            StartBlock(now);
        }

        static bool AllDone() { foreach (PilotLever p in levers) if (p.Status == 0) return false; return true; }

        // prioridade e nucleos aprovados passam a valer pelo mesmo caminho dos ajustes por jogo
        static void WriteRecipe()
        {
            int aff = KeptAff(); bool prio = Kept(0);
            if (!prio && aff == 0) return;
            List<GamePref> gp = GamePrefs.Load();
            gp.RemoveAll(delegate(GamePref x) { return x.Name == game; });
            GamePref g = new GamePref(); g.Name = game; g.Prio = prio ? 2 : 0; g.Aff = aff; gp.Add(g);
            GamePrefs.Save(gp);
            Changes.Add(Lang.T("Piloto automático: receita do jogo ") + game);
        }

        public static void End()
        {
            if (!running) return;
            running = false;
            if (cur != null && cur.Low.Count > 0 && cur.Status == 0) notes.Add(string.Format(Lang.T("testando {0} ({1} de {2})"), LeverName(cur.Lever).ToLowerInvariant(), cur.Low.Count, MinN));
            try { using (Process p = Process.GetProcessById(pid)) { if (!p.HasExited) { p.PriorityClass = Kept(0) ? ProcessPriorityClass.High : origPrio; p.ProcessorAffinity = (IntPtr)AffMask(KeptAff()); } } } catch { }
            if (powerMine) { powerMine = false; ThreadPool.QueueUserWorkItem(delegate { try { PerfPlan.TurnOff(); } catch { } }); }
            cur = null; BreakRun();
            LastSummary = notes.Count == 0 ? "" : Lang.T("Piloto automático: ") + string.Join("; ", notes.ToArray());
        }

        public static void Open(IWin32Window owner) { new PilotForm().Show(owner); }
    }

    // Janela com o que o piloto descobriu em cada jogo
    public class PilotForm : Form
    {
        readonly ListView lv = new ListView();

        public PilotForm()
        {
            Text = Lang.T("Piloto automático de FPS");
            StartPosition = FormStartPosition.CenterScreen; ShowInTaskbar = true;
            Font = new Font(Lang.T("Segoe UI"), 9);
            ClientSize = new Size(720, 460); MinimumSize = new Size(560, 360);
            Label top = new Label();
            top.Text = Lang.T("Com o piloto ligado, em cada partida o programa liga e desliga um ajuste a cada 90 segundos e compara o FPS médio e o 1% low dos trechos. Só fica o que melhora de verdade; o resto é desfeito sozinho. Cada ajuste precisa de uns 20 a 30 minutos de jogo, somando as partidas.");
            top.SetBounds(10, 8, 700, 50); top.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right; Controls.Add(top);
            lv.View = View.Details; lv.FullRowSelect = true; lv.HideSelection = false; lv.SetBounds(10, 62, 700, 340);
            lv.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            lv.Columns.Add(Lang.T("Jogo"), 130); lv.Columns.Add(Lang.T("Ajuste"), 250); lv.Columns.Add(Lang.T("Resultado"), 310);
            Controls.Add(lv);
            Button again = new GamerButton(); again.Text = Lang.T("Testar este jogo de novo"); again.SetBounds(10, 414, 200, 32); again.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            again.Click += delegate
            {
                if (lv.SelectedItems.Count == 0) { MessageBox.Show(this, Lang.T("Escolha um jogo na lista."), Text, MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
                string g = (string)lv.SelectedItems[0].Tag;
                if (MessageBox.Show(this, string.Format(Lang.T("Apagar o que o piloto aprendeu sobre {0} e testar tudo de novo nas próximas partidas?"), g), Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                AutoPilot.Reset(g); Fill();
            };
            Controls.Add(again);
            Button close = new GamerButton(); close.Text = Lang.T("Fechar"); close.SetBounds(630, 414, 80, 32); close.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            close.Click += delegate { Close(); }; Controls.Add(close);
            Fill();
            Theme.Apply(this);
        }

        void Fill()
        {
            lv.BeginUpdate(); lv.Items.Clear();
            List<PilotLever> all = AutoPilot.LoadAll();
            all.Sort(delegate(PilotLever a, PilotLever b) { int c = string.Compare(a.Game, b.Game, StringComparison.Ordinal); return c != 0 ? c : a.Lever.CompareTo(b.Lever); });
            string last = null;
            foreach (PilotLever p in all)
            {
                ListViewItem it = new ListViewItem(p.Game == last ? "" : p.Game); last = p.Game;
                it.SubItems.Add(AutoPilot.LeverName(p.Lever)); it.SubItems.Add(AutoPilot.StatusText(p)); it.Tag = p.Game;
                if (p.Status == 1) it.ForeColor = Color.FromArgb(90, 200, 120); else if (p.Status >= 2) it.ForeColor = Theme.Dim;
                lv.Items.Add(it);
            }
            if (all.Count == 0) { ListViewItem it = new ListViewItem(""); it.SubItems.Add(AutoPilot.Enabled ? Lang.T("Nenhuma partida testada ainda. Jogue com o piloto ligado.") : Lang.T("O piloto está desligado (Ajustes > Jogos).")); lv.Items.Add(it); }
            lv.EndUpdate();
        }
    }
}
