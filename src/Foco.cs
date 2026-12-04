using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace PCMonitor
{
    // ══════════════════════════════════════════════════════════════════════════
    //  Preferencias das melhorias (arquivo simples chave=valor)
    // ══════════════════════════════════════════════════════════════════════════
    public static class Prefs
    {
        static Dictionary<string, string> d; static readonly object L = new object();
        static string F() { return AppData.Combine("melhorias.ini"); }
        static void Load()
        {
            d = new Dictionary<string, string>();
            try
            {
                if (File.Exists(F()))
                    foreach (string line in File.ReadAllLines(F()))
                    {
                        int i = line.IndexOf('=');
                        if (i > 0) d[line.Substring(0, i)] = line.Substring(i + 1);
                    }
            }
            catch { }
        }
        public static string Get(string k, string def) { lock (L) { if (d == null) Load(); string v; return d.TryGetValue(k, out v) ? v : def; } }
        public static bool On(string k) { return Get(k, "0") == "1"; }
        public static void Set(string k, string v)
        {
            lock (L)
            {
                if (d == null) Load();
                d[k] = v;
                try
                {
                    StringBuilder sb = new StringBuilder();
                    foreach (KeyValuePair<string, string> kv in d) sb.AppendLine(kv.Key + "=" + kv.Value);
                    Directory.CreateDirectory(Path.GetDirectoryName(F()));
                    File.WriteAllText(F(), sb.ToString());
                }
                catch { }
            }
        }
        public static void Set(string k, bool v) { Set(k, v ? "1" : "0"); }
    }

    // prioridade e nucleos por jogo (aplicados sozinhos quando o jogo abre)
    public class GamePref { public string Name; public int Prio, Aff; }

    public static class GamePrefs
    {
        static string F() { return AppData.Combine("jogos_prio.txt"); }
        public static List<GamePref> Load()
        {
            List<GamePref> l = new List<GamePref>();
            try
            {
                if (File.Exists(F()))
                    foreach (string line in File.ReadAllLines(F()))
                    {
                        string[] f = line.Split('|');
                        if (f.Length < 3) continue;
                        GamePref g = new GamePref(); g.Name = f[0].Trim().ToLowerInvariant();
                        int.TryParse(f[1], out g.Prio); int.TryParse(f[2], out g.Aff);
                        if (g.Name.Length > 0) l.Add(g);
                    }
            }
            catch { }
            return l;
        }
        public static void Save(List<GamePref> l)
        {
            try
            {
                StringBuilder sb = new StringBuilder();
                foreach (GamePref g in l) sb.AppendLine(g.Name + "|" + g.Prio + "|" + g.Aff);
                Directory.CreateDirectory(Path.GetDirectoryName(F()));
                File.WriteAllText(F(), sb.ToString());
            }
            catch { }
        }
        public static string PrioName(int p) { return p == 2 ? Lang.T("Alta") : (p == 1 ? Lang.T("Acima do normal") : Lang.T("Normal")); }
        public static string AffName(int a) { return a == 2 ? Lang.T("Só núcleos físicos") : (a == 1 ? Lang.T("Evitar o núcleo 0") : Lang.T("Todos os núcleos")); }

        public static void Apply(Process p, GamePref g)
        {
            try { p.PriorityClass = g.Prio == 2 ? ProcessPriorityClass.High : (g.Prio == 1 ? ProcessPriorityClass.AboveNormal : ProcessPriorityClass.Normal); } catch { }
            try
            {
                int n = Math.Min(Environment.ProcessorCount, 62);
                long all = (1L << n) - 1, mask = all;
                if (g.Aff == 1) mask = all & ~1L;
                else if (g.Aff == 2) { mask = 0; for (int i = 0; i < n; i += 2) mask |= 1L << i; }
                if (g.Aff != 0 && mask != 0) p.ProcessorAffinity = (IntPtr)mask;
            }
            catch { }
        }
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  Modo Foco, perfis de desempenho, correcao automatica de gargalos e Wi-Fi vigiado
    // ══════════════════════════════════════════════════════════════════════════
    public static class Boost
    {
        public static event Action<string> Notice;
        public static bool Quiet;   // perfil aplicado sozinho por jogo: nao entra no registro de otimizacoes
        public static void Say(string m) { Action<string> n = Notice; if (n != null) { try { n(m); } catch { } } }

        static bool busy, wasGame, autoStarted; static int idle, tickN, sameN;
        static Limit lastLim = Limit.None; static DateTime lastAdvice = DateTime.MinValue, lastWifi = DateTime.MinValue;
        static readonly HashSet<int> done = new HashSet<int>();

        public static bool FocusActive { get { return Prefs.On("foco"); } }
        public static List<string> FocusApps()
        {
            List<string> l = new List<string>();
            foreach (string s in Prefs.Get("foco_apps", "").Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries)) l.Add(s.Trim());
            return l;
        }
        public static void SetFocusApps(List<string> l) { Prefs.Set("foco_apps", string.Join(",", l.ToArray())); }

        public static string FocusOn(Sampler m)
        {
            int closed = 0;
            foreach (string app in FocusApps()) { try { if (AppHogs.Kill(app) > 0) closed++; } catch { } }
            string e1 = PerfPlan.TurnOn(), e2 = VisualFx.TurnOn();
            try { if (m != null) m.CleanRamAsync(); } catch { }
            Prefs.Set("foco", true);
            string s = Lang.T("Modo Foco ligado: ") + closed + Lang.T(" programa(s) fechado(s), alta performance, efeitos reduzidos e memória limpa.");
            if (e1 != null) s += "\n" + e1;
            if (e2 != null) s += "\n" + e2;
            Log.Write("Modo Foco ligado");
            return s;
        }

        public static void FocusOff()
        {
            PerfPlan.TurnOff(); VisualFx.TurnOff();
            Prefs.Set("foco", false);
            Log.Write("Modo Foco desligado");
        }

        // 0 = Economia, 1 = Equilibrado, 2 = Máximo
        public static string SetProfile(int p, Sampler m)
        {
            string msg;
            if (p == 2) { msg = FocusOn(m); string e = NetBoost.On(false); if (e != null) msg += "\n" + e; }
            else
            {
                FocusOff(); NetBoost.Off();
                if (p == 0) msg = PerfPlan.SetSaver() ? Lang.T("Perfil Economia: plano de economia de energia ligado, tudo o mais voltou ao normal.") : Lang.T("Este PC não tem plano de economia de energia; o resto voltou ao normal.");
                else { PerfPlan.SetBalanced(); msg = Lang.T("Perfil Equilibrado: plano de energia equilibrado, tudo o mais voltou ao normal."); }
            }
            if (!Quiet && Prefs.Get("perfil", "1") != p.ToString()) Changes.Add(p == 2 ? Lang.T("Perfil Máximo") : (p == 0 ? Lang.T("Perfil Economia") : Lang.T("Perfil Equilibrado")), "perfil:" + Prefs.Get("perfil", "1"));
            Prefs.Set("perfil", p.ToString());
            return msg;
        }

        static void Bg(MethodInvoker a) { busy = true; ThreadPool.QueueUserWorkItem(delegate { try { a(); } catch { } busy = false; }); }

        // chamado 1 vez por segundo pelo Sampler
        public static void Tick(Sampler m, bool game)
        {
            tickN++;
            if (game && !wasGame)
            {
                idle = 0;
                if (Prefs.On("foco_auto") && !FocusActive && !busy)
                { autoStarted = true; Bg(delegate { string s = FocusOn(m); Say(s.Split('\n')[0]); }); }
            }
            if (!game)
            {
                idle++;
                if (autoStarted && idle >= 30 && !busy)
                { autoStarted = false; Bg(delegate { FocusOff(); Say(Lang.T("Modo Foco desligado: tudo voltou ao normal.")); }); }
            }
            else idle = 0;
            wasGame = game;

            if (game && Prefs.On("gargalo"))
            {
                Limit l = GameAnalyzer.Current;
                if (l == lastLim && l != Limit.None) sameN++; else { sameN = 0; lastLim = l; }
                if (sameN >= 25 && (DateTime.Now - lastAdvice).TotalMinutes >= 8) { lastAdvice = DateTime.Now; sameN = 0; Advise(m, l); }
            }
            else sameN = 0;

            if (tickN % 5 == 0) { try { ApplyGamePrefs(); } catch { } }
            if (tickN % 600 == 0) done.Clear();
            if (tickN % 60 == 0 && Prefs.On("wifi_guard") && !busy) Bg(WifiWatch);
        }

        static void Advise(Sampler m, Limit l)
        {
            if (l == Limit.Ram) { m.CleanRamAsync(); Say(Lang.T("Memória quase cheia: limpei a RAM para você.")); }
            else if (l == Limit.Cpu)
            {
                if (!FocusActive && !busy) { autoStarted = true; Bg(delegate { FocusOn(m); Say(Lang.T("Gargalo na CPU: liguei o Modo Foco (fecha apps de fundo e usa alta performance).")); }); }
                else Say(Lang.T("CPU no limite: baixe a distância de visão ou a simulação no jogo."));
            }
            else if (l == Limit.Gpu) Say(Lang.T("GPU no limite: baixe a resolução ou as sombras para ganhar FPS."));
            else if (l == Limit.Vram) Say(Lang.T("Memória de vídeo cheia: baixe a qualidade das texturas."));
        }

        static void WifiWatch()
        {
            int q = Wlan.Quality();
            if (q >= 0 && q < 40 && (DateTime.Now - lastWifi).TotalMinutes >= 10)
            { lastWifi = DateTime.Now; Say(Lang.T("Sinal Wi-Fi fraco (") + q + Lang.T("%): aproxime-se do roteador ou use a banda de 5 GHz.")); }
        }

        static void ApplyGamePrefs()
        {
            List<GamePref> l = GamePrefs.Load();
            if (l.Count == 0) return;
            foreach (GamePref g in l)
                foreach (Process p in Process.GetProcessesByName(g.Name))
                {
                    try { if (done.Add(p.Id)) GamePrefs.Apply(p, g); } catch { }
                    finally { p.Dispose(); }
                }
        }
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  Janela: Modo Foco e perfis de desempenho
    // ══════════════════════════════════════════════════════════════════════════
    public class FocusForm : Form
    {
        readonly Sampler mon; Label status, apps, prof; Button toggle;

        public FocusForm(Sampler m)
        {
            mon = m;
            Text = Lang.T("Modo Foco e perfis");
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = true;
            Font = new Font(Lang.T("Segoe UI"), 9);
            ClientSize = new Size(640, 520);
            MinimizeBox = false; MaximizeBox = false;
            FormBorderStyle = FormBorderStyle.FixedDialog;

            Label top = new Label();
            top.Text = Lang.T("O Modo Foco prepara o PC para jogar com um clique: fecha os programas que você escolher, liga a alta performance, reduz os efeitos do Windows e limpa a memória. Ao desligar, tudo volta ao que era antes.");
            top.SetBounds(10, 8, 620, 52); Controls.Add(top);

            status = new Label(); status.Font = Fonts.SansSemi(12f); status.SetBounds(10, 66, 620, 26); Controls.Add(status);
            toggle = new GamerButton(); toggle.SetBounds(10, 98, 240, 38);
            toggle.Click += delegate { Toggle(); };
            Controls.Add(toggle);

            apps = new Label(); apps.ForeColor = Theme.Dim; apps.SetBounds(10, 146, 620, 36); Controls.Add(apps);
            Button pick = new GamerButton(); pick.Text = Lang.T("Escolher programas a fechar..."); pick.SetBounds(10, 186, 270, 30);
            pick.Click += delegate { using (HogForm f = new HogForm(true)) f.ShowDialog(this); Refresh_(); };
            Button clear = new GamerButton(); clear.Text = Lang.T("Limpar a lista"); clear.SetBounds(290, 186, 150, 30);
            clear.Click += delegate { Boost.SetFocusApps(new List<string>()); Refresh_(); };
            Controls.Add(pick); Controls.Add(clear);

            CheckBox auto = new GamerCheck(); auto.Text = Lang.T("Ligar sozinho quando um jogo abrir e desligar quando fechar"); auto.SetBounds(10, 230, 620, 24); auto.Checked = Prefs.On("foco_auto");
            auto.CheckedChanged += delegate { Prefs.Set("foco_auto", auto.Checked); };
            CheckBox fix = new GamerCheck(); fix.Text = Lang.T("Corrigir gargalos sozinho durante o jogo (limpa a RAM; se a CPU for o limite, liga o Modo Foco)"); fix.SetBounds(10, 258, 620, 24); fix.Checked = Prefs.On("gargalo");
            fix.CheckedChanged += delegate { Prefs.Set("gargalo", fix.Checked); };
            Controls.Add(auto); Controls.Add(fix);

            Label ph = new Label(); ph.Text = Lang.T("Perfis de desempenho"); ph.Font = Fonts.SansSemi(10.5f); ph.SetBounds(10, 304, 620, 22); Controls.Add(ph);
            string[] pn = new string[] { Lang.T("Economia"), Lang.T("Equilibrado"), Lang.T("Máximo") };
            Segmented seg = new Segmented(); seg.Items = pn; seg.SetBounds(10, 332, 470, 38);
            int cur; seg.Selected = int.TryParse(Prefs.Get("perfil", "1"), out cur) && cur >= 0 && cur <= 2 ? cur : 1;
            seg.Picked += delegate(int p) { SetProfile(p); };
            Controls.Add(seg);
            Label pd = new Label(); pd.ForeColor = Theme.Dim;
            pd.Text = Lang.T("Economia: plano de energia econômico, para notebook na bateria. Equilibrado: o padrão do Windows. Máximo: Modo Foco + internet no máximo, para jogar.");
            pd.SetBounds(10, 374, 620, 40); Controls.Add(pd);
            prof = new Label(); prof.SetBounds(10, 418, 620, 60); Controls.Add(prof);

            Button close = new GamerButton(); close.Text = Lang.T("Fechar"); close.SetBounds(530, 480, 100, 32);
            close.Click += delegate { Close(); };
            Controls.Add(close);
            Theme.Apply(this);
            Refresh_();
        }

        void Refresh_()
        {
            bool on = Boost.FocusActive;
            status.Text = on ? Lang.T("Modo Foco: ligado") : Lang.T("Modo Foco: desligado");
            status.ForeColor = on ? Theme.Accent : Theme.Dim;
            toggle.Text = on ? Lang.T("Desligar o Modo Foco") : Lang.T("Ligar o Modo Foco");
            ((GamerButton)toggle).Primary = !on; toggle.Invalidate();
            List<string> a = Boost.FocusApps();
            apps.Text = a.Count == 0 ? Lang.T("Nenhum programa escolhido para fechar. Só a alta performance, os efeitos e a memória serão ajustados.") : Lang.T("Serão fechados: ") + string.Join(", ", a.ToArray());
        }

        void Toggle()
        {
            Cursor = Cursors.WaitCursor;
            string msg = Boost.FocusActive ? null : Boost.FocusOn(mon);
            if (msg != null) Changes.Add(Lang.T("Modo Foco ligado"), "foco");
            if (msg == null) { Boost.FocusOff(); msg = Lang.T("Modo Foco desligado: tudo voltou ao normal."); }
            Cursor = Cursors.Default;
            prof.Text = msg; Refresh_();
        }

        void SetProfile(int p)
        {
            Cursor = Cursors.WaitCursor;
            string msg = Boost.SetProfile(p, mon);
            Cursor = Cursors.Default;
            prof.Text = msg; Refresh_();
        }
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  Janela: prioridade e nucleos por jogo
    // ══════════════════════════════════════════════════════════════════════════
    public class GamePrioForm : Form
    {
        ListView lv; ComboBox name, prio, aff; List<GamePref> list;

        public GamePrioForm()
        {
            Text = Lang.T("Prioridade por jogo");
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = true;
            Font = new Font(Lang.T("Segoe UI"), 9);
            ClientSize = new Size(640, 440);
            MinimizeBox = false; MaximizeBox = false;
            FormBorderStyle = FormBorderStyle.FixedDialog;

            Label top = new Label();
            top.Text = Lang.T("Escolha um programa e como o Windows deve tratá-lo. A prioridade e os núcleos são aplicados sozinhos toda vez que ele abrir (enquanto o BMonitor HUD estiver rodando). Prioridade alta dá mais tempo de CPU ao jogo; evitar o núcleo 0 tira o jogo do núcleo mais usado pelo sistema.");
            top.SetBounds(10, 8, 620, 64); Controls.Add(top);

            lv = new ListView(); lv.View = View.Details; lv.FullRowSelect = true;
            lv.Columns.Add(Lang.T("Programa"), 220); lv.Columns.Add(Lang.T("Prioridade"), 160); lv.Columns.Add(Lang.T("Núcleos"), 220);
            lv.SetBounds(10, 78, 620, 190); Controls.Add(lv);
            lv.SelectedIndexChanged += delegate { if (lv.SelectedItems.Count > 0) { GamePref g = (GamePref)lv.SelectedItems[0].Tag; name.Text = g.Name; prio.SelectedIndex = g.Prio; aff.SelectedIndex = g.Aff; } };

            Label l1 = new Label(); l1.Text = Lang.T("Programa (nome do processo, sem .exe)"); l1.SetBounds(10, 278, 300, 18); Controls.Add(l1);
            name = new ComboBox(); name.SetBounds(10, 298, 300, 24); Controls.Add(name);
            Label l2 = new Label(); l2.Text = Lang.T("Prioridade"); l2.SetBounds(320, 278, 150, 18); Controls.Add(l2);
            prio = new ComboBox(); prio.DropDownStyle = ComboBoxStyle.DropDownList; prio.SetBounds(320, 298, 150, 24);
            prio.Items.AddRange(new object[] { GamePrefs.PrioName(0), GamePrefs.PrioName(1), GamePrefs.PrioName(2) }); prio.SelectedIndex = 2; Controls.Add(prio);
            Label l3 = new Label(); l3.Text = Lang.T("Núcleos"); l3.SetBounds(480, 278, 150, 18); Controls.Add(l3);
            aff = new ComboBox(); aff.DropDownStyle = ComboBoxStyle.DropDownList; aff.SetBounds(480, 298, 150, 24);
            aff.Items.AddRange(new object[] { GamePrefs.AffName(0), GamePrefs.AffName(1), GamePrefs.AffName(2) }); aff.SelectedIndex = 0; Controls.Add(aff);

            Button add = new GamerButton(); add.Text = Lang.T("Adicionar / atualizar"); add.SetBounds(10, 338, 190, 32);
            add.Click += delegate { AddOrUpdate(); };
            Button rem = new GamerButton(); rem.Text = Lang.T("Remover"); rem.SetBounds(210, 338, 120, 32);
            rem.Click += delegate { Remove(); };
            Button now = new GamerButton(); now.Text = Lang.T("Aplicar agora aos que estão abertos"); now.SetBounds(340, 338, 290, 32);
            now.Click += delegate { ApplyNow(); };
            Label msg = new Label(); msg.Name = "msg"; msg.ForeColor = Theme.Dim; msg.SetBounds(10, 378, 480, 36); Controls.Add(msg);
            Button close = new GamerButton(); close.Text = Lang.T("Fechar"); close.SetBounds(530, 400, 100, 32);
            close.Click += delegate { Close(); };
            Controls.Add(add); Controls.Add(rem); Controls.Add(now); Controls.Add(close);
            Theme.Apply(this);
            Reload();
            FillRunning();
        }

        void FillRunning()
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<string> n = new List<string>();
                try { foreach (HogItem h in AppHogs.Scan()) n.Add(h.Name); } catch { }
                try { BeginInvoke(new MethodInvoker(delegate { if (!IsDisposed) foreach (string s in n) name.Items.Add(s); })); } catch { }
            });
        }

        void Reload()
        {
            list = GamePrefs.Load(); lv.Items.Clear();
            foreach (GamePref g in list)
            {
                ListViewItem li = new ListViewItem(g.Name); li.SubItems.Add(GamePrefs.PrioName(g.Prio)); li.SubItems.Add(GamePrefs.AffName(g.Aff)); li.Tag = g; lv.Items.Add(li);
            }
        }

        void Say(string s) { foreach (Control c in Controls) if (c.Name == "msg") c.Text = s; }

        void AddOrUpdate()
        {
            string n = name.Text.Trim().ToLowerInvariant();
            if (n.EndsWith(".exe")) n = n.Substring(0, n.Length - 4);
            if (n.Length == 0) { Say(Lang.T("Digite ou escolha o nome do programa.")); return; }
            GamePref g = list.Find(delegate(GamePref x) { return x.Name == n; });
            if (g == null) { g = new GamePref(); g.Name = n; list.Add(g); }
            g.Prio = prio.SelectedIndex; g.Aff = aff.SelectedIndex;
            GamePrefs.Save(list); Reload(); Say(Lang.T("Salvo. Vale sempre que o programa abrir."));
        }

        void Remove()
        {
            if (lv.SelectedItems.Count == 0) return;
            list.Remove((GamePref)lv.SelectedItems[0].Tag); GamePrefs.Save(list); Reload();
        }

        void ApplyNow()
        {
            int n = 0;
            foreach (GamePref g in list)
                foreach (Process p in Process.GetProcessesByName(g.Name)) { try { GamePrefs.Apply(p, g); n++; } catch { } finally { p.Dispose(); } }
            Say(n + Lang.T(" processo(s) ajustado(s)."));
        }
    }
}
