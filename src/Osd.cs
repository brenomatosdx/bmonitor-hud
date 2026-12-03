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
        const int W = 440, H = 76, Cut = 18;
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
            Region = new Region(Theme.Round(new Rectangle(0, 0, W, H), 10));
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
            // cartao fosco: superficie grafite, hairline de 1 px, um traco de 3 px no acento (ligado) ou cinza (desligado)
            Graphics g = e.Graphics;
            g.Clear(Theme.Panel);
            using (Brush b = new SolidBrush(on ? Theme.Accent : Theme.Muted)) g.FillRectangle(b, 16, 18, 3, H - 36);
            TextRenderer.DrawText(g, "BMonitor HUD", Fonts.Mono(8f), new Point(32, 15), Theme.Muted, TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, on ? Lang.T("Modo Gamer ligado") : Lang.T("Modo Gamer desligado"), Fonts.SansSemi(15f), new Point(31, 31), Theme.Text, TextFormatFlags.NoPadding);
            if (!string.IsNullOrEmpty(sub))
                TextRenderer.DrawText(g, sub, Fonts.Sans(8.5f), new Rectangle(W / 2, 17, W / 2 - 16, 16), Theme.Dim, TextFormatFlags.NoPadding | TextFormatFlags.Right | TextFormatFlags.EndEllipsis);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Pen p = new Pen(Theme.Line2)) g.DrawPath(p, Theme.Round(new Rectangle(0, 0, W - 1, H - 1), 10));
        }
    }
}
