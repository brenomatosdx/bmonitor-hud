using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PCMonitor
{
    // Aviso na tela ao ligar/desligar o Modo Gamer (estilo notebook gamer): topo central, sem roubar o foco,
    // sem bloquear cliques, com entrada/saida suave. Aparece sobre jogos em janela/tela cheia sem bordas.
    public class GameOsd : Form
    {
        const int W = 580, H = 108, Cut = 18;
        static GameOsd current;
        readonly bool on;
        readonly string sub;
        readonly DateTime start = DateTime.Now;
        System.Windows.Forms.Timer tm;

        public static GameOsd ShowMessage(bool on, string sub)
        {
            if (current != null && !current.IsDisposed) { try { current.Close(); } catch { } }
            GameOsd f = new GameOsd(on, sub);
            current = f;
            f.Show();
            return f;
        }

        // Resumo do que o Modo Gamer fez, conforme as opcoes marcadas.
        public static string Summary(bool enabled)
        {
            if (!enabled) return Lang.T("Plano de energia, ventoinhas e serviços voltaram ao normal");
            System.Collections.Generic.List<string> l = new System.Collections.Generic.List<string>();
            if (AppSettings.GmPowerPlan) l.Add(Lang.T("CPU em desempenho máximo"));
            if (AppSettings.GmGpuFans || AppSettings.GmBoardFans) l.Add(Lang.T("Ventoinhas a 100%"));
            if (AppSettings.GmCleanRam) l.Add(Lang.T("RAM liberada"));
            if (AppSettings.GmClosePrograms && AppSettings.CloseList.Count > 0) l.Add(Lang.T("Programas fechados"));
            if (AppSettings.GmServices && AppSettings.ServiceList.Count > 0) l.Add(Lang.T("Serviços pausados"));
            return l.Count > 0 ? string.Join("   •   ", l.ToArray()) : Lang.T("Pronto para jogar");
        }

        GameOsd(bool on, string sub)
        {
            this.on = on; this.sub = sub;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
            BackColor = Theme.Header;
            Size = new Size(W, H);
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(wa.Left + (wa.Width - W) / 2, wa.Top + 56);
            Opacity = 0;
            GraphicsPath gp = new GraphicsPath();
            gp.AddPolygon(Poly(0));
            Region = new Region(gp);
            tm = new System.Windows.Forms.Timer();
            tm.Interval = 30;
            tm.Tick += OnTick;
            tm.Start();
        }

        Point[] Poly(int inset)
        {
            int w = W - inset, h = H - inset;
            return new Point[] { new Point(inset + Cut, inset), new Point(w, inset), new Point(w, h - Cut), new Point(w - Cut, h), new Point(inset, h), new Point(inset, inset + Cut) };
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x08000000 | 0x00000080 | 0x00000020;   // NOACTIVATE | TOOLWINDOW | TRANSPARENT (clique atravessa)
                return cp;
            }
        }

        void OnTick(object s, EventArgs e)
        {
            double ms = (DateTime.Now - start).TotalMilliseconds;
            const double inMs = 220, holdMs = 3200, outMs = 450;
            if (ms < inMs) Opacity = 0.96 * ms / inMs;
            else if (ms < holdMs) Opacity = 0.96;
            else if (ms < holdMs + outMs) Opacity = 0.96 * (1 - (ms - holdMs) / outMs);
            else { tm.Stop(); Close(); }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (tm != null) { tm.Stop(); tm.Dispose(); }
            if (current == this) current = null;
            base.OnFormClosed(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Color accent = on ? Theme.GameRed : Theme.Lime;
            g.Clear(Theme.Header);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            // faixa lateral inclinada
            using (Brush b = new SolidBrush(accent))
                g.FillPolygon(b, new Point[] { new Point(26, 18), new Point(44, 18), new Point(32, H - 18), new Point(14, H - 18) });
            using (Brush b = new SolidBrush(Theme.Accent2))
                g.FillPolygon(b, new Point[] { new Point(50, 18), new Point(58, 18), new Point(46, H - 18), new Point(38, H - 18) });
            // brilho suave atras do texto
            using (LinearGradientBrush lg = new LinearGradientBrush(new Rectangle(70, 0, W - 70, H), Color.FromArgb(on ? 60 : 36, accent), Color.FromArgb(0, accent), LinearGradientMode.Horizontal))
                g.FillRectangle(lg, 70, 6, W - 80, H - 12);
            g.SmoothingMode = SmoothingMode.None;
            using (Font f = new Font(Lang.T("Segoe UI"), 8.5f, FontStyle.Bold))
                TextRenderer.DrawText(g, Lang.T("BMONITOR HUD"), f, new Point(78, 14), Theme.Dim, TextFormatFlags.NoPadding);
            using (Font f = new Font(Lang.T("Segoe UI"), 23f, FontStyle.Bold))
                TextRenderer.DrawText(g, on ? Lang.T("MODO GAMER ATIVADO") : Lang.T("MODO GAMER DESATIVADO"), f, new Point(76, 28), on ? Color.White : Theme.Text, TextFormatFlags.NoPadding);
            using (Font f = new Font(Lang.T("Segoe UI"), 10f))
                TextRenderer.DrawText(g, sub, f, new Rectangle(78, 74, W - 96, 24), accent, TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            // contorno neon com cantos cortados
            using (Pen p = new Pen(accent, 2f)) g.DrawPolygon(p, Poly(1));
        }
    }
}
