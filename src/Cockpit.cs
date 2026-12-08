using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PCMonitor
{
    // Cartao da tela Inicio (estilo Cockpit): superficie um tom acima, borda fina, titulo e um texto discreto a direita
    public class CockpitCard : Panel
    {
        public string Title = "", Meta = "";
        public CockpitCard()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Panel;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Panel);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Theme.RoundBox(g, new Rectangle(0, 0, Width - 1, Height - 1), 12, Theme.Panel, Theme.Line);
            if (Title.Length > 0)
                TextRenderer.DrawText(g, Title, Fonts.SansSemi(10f), new Point(16, 14), Theme.Text, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            if (Meta.Length > 0)
                TextRenderer.DrawText(g, Meta, Fonts.Mono(8.5f), new Rectangle(16, 14, Width - 32, 18), Theme.Muted, TextFormatFlags.Right | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }
    }

    // Faixa ao vivo: FPS, processador, placa de video, memoria e ping lado a lado, com divisorias finas
    public class LiveStrip : Control
    {
        readonly string[] caps = { "FPS", Lang.T("Processador"), Lang.T("Placa de vídeo"), Lang.T("Memória"), Lang.T("Ping") };
        readonly string[] vals = { "--", "--", "--", "--", "--" }, sufs = { "", "", "", "", "" };

        public LiveStrip() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); }

        public void Push(Sampler m, int hz)
        {
            if (m == null) return;
            vals[0] = m.Fps < 0 ? "--" : m.Fps.ToString(); sufs[0] = hz > 0 ? "/" + hz + " Hz" : "";
            string cpu = ((int)Math.Round(m.CpuTotal)).ToString();
            if (m.CpuTemp > 0) { vals[1] = m.CpuTemp.ToString(); sufs[1] = "°C · " + cpu + "%"; } else { vals[1] = cpu; sufs[1] = "%"; }
            if (m.GpuTemp > 0) { vals[2] = m.GpuTemp.ToString(); sufs[2] = "°C" + (m.GpuUsage >= 0 ? " · " + m.GpuUsage + "%" : ""); }
            else if (m.GpuUsage >= 0) { vals[2] = m.GpuUsage.ToString(); sufs[2] = "%"; }
            else { vals[2] = "--"; sufs[2] = ""; }
            vals[3] = ((int)Math.Round(m.RamPercent)).ToString(); sufs[3] = "% " + (m.RamTotalGB > 0 ? string.Format(Lang.T("de {0} GB"), Math.Round(m.RamTotalGB)) : "");
            vals[4] = m.PingMs < 0 ? "--" : m.PingMs.ToString(); sufs[4] = m.PingMs < 0 ? "" : "ms";
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Panel);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Theme.RoundBox(g, new Rectangle(0, 0, Width - 1, Height - 1), 12, Theme.Panel, Theme.Line);
            int n = caps.Length; float cw = (Width - 2) / (float)n;
            Font fc = Fonts.Sans(8.5f), fv = Fonts.MonoSemi(16f), fs = Fonts.Mono(8.5f);
            const TextFormatFlags tf = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
            using (Pen ln = new Pen(Theme.Line))
                for (int i = 0; i < n; i++)
                {
                    int x = (int)(1 + i * cw) + 16;
                    if (i > 0) g.DrawLine(ln, (int)(1 + i * cw), 14, (int)(1 + i * cw), Height - 14);
                    TextRenderer.DrawText(g, caps[i], fc, new Point(x, 17), Theme.Dim, tf);
                    Color vc = vals[i] == "--" ? Theme.Muted : (i == 0 ? Theme.Accent : Theme.Text);
                    TextRenderer.DrawText(g, vals[i], fv, new Point(x - 1, 38), vc, tf);
                    if (sufs[i].Length > 0)
                    {
                        int vw = TextRenderer.MeasureText(g, vals[i], fv, Size.Empty, tf).Width;
                        int maxw = (int)cw - 16 - vw - 6;
                        if (maxw > 12)
                            TextRenderer.DrawText(g, sufs[i], fs, new Rectangle(x - 1 + vw + 4, 49, maxw, 16), Theme.Dim, tf | TextFormatFlags.EndEllipsis);
                    }
                }
        }
    }

    // Barras de antes e depois por jogo: barra cinza larga = antes, barra verde fina por cima = depois, e a variacao do FPS medio
    public class GainBars : Control
    {
        public List<GainResult> Items = new List<GainResult>();
        public const int RowH = 30, LegendH = 30;
        public int Need { get { return Items.Count * RowH + LegendH; } }
        public GainBars() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Panel);
            int mx = 1; foreach (GainResult r in Items) mx = Math.Max(mx, Math.Max(r.FpsA, r.FpsB));
            const TextFormatFlags tf = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter;
            int nameW = Math.Min(150, Width / 3), pctW = 56, bx = nameW + 12, bw = Math.Max(20, Width - bx - pctW - 12);
            Color before = Color.FromArgb(38, 43, 48);
            for (int i = 0; i < Items.Count; i++)
            {
                GainResult r = Items[i]; int y = i * RowH, cy = y + RowH / 2;
                TextRenderer.DrawText(g, r.Game, Fonts.Sans(9f), new Rectangle(0, y, nameW, RowH), Theme.Text, tf);
                using (Brush b0 = new SolidBrush(before)) g.FillRectangle(b0, bx, cy - 5, Math.Max(2, bw * r.FpsB / mx), 10);
                using (Brush b1 = new SolidBrush(r.FpsA >= r.FpsB ? Theme.Accent : Theme.Danger)) g.FillRectangle(b1, bx, cy - 2, Math.Max(2, bw * r.FpsA / mx), 5);
                double pct = r.FpsPct;
                string ps = (pct >= 0 ? "+" : "") + pct.ToString("0") + "%";
                TextRenderer.DrawText(g, ps, Fonts.MonoSemi(9.5f), new Rectangle(Width - pctW, y, pctW, RowH), pct >= 0.5 ? Theme.Accent : (pct <= -0.5 ? Theme.Danger : Theme.Dim), tf | TextFormatFlags.Right);
            }
            // legenda
            int ly = Items.Count * RowH + LegendH / 2;
            using (Brush b0 = new SolidBrush(before)) g.FillRectangle(b0, 0, ly - 3, 10, 6);
            TextRenderer.DrawText(g, Lang.T("Antes"), Fonts.Sans(8.5f), new Rectangle(16, ly - 10, 80, 20), Theme.Dim, tf);
            int dx = 16 + TextRenderer.MeasureText(g, Lang.T("Antes"), Fonts.Sans(8.5f), Size.Empty, tf).Width + 18;
            using (Brush b1 = new SolidBrush(Theme.Accent)) g.FillRectangle(b1, dx, ly - 3, 10, 6);
            TextRenderer.DrawText(g, Lang.T("Depois"), Fonts.Sans(8.5f), new Rectangle(dx + 16, ly - 10, 90, 20), Theme.Dim, tf);
        }
    }

    // Linha clicavel de acao rapida: icone, nome e, se houver, o atalho em uma tecla desenhada
    public class ActionRow : Control
    {
        public string Icon = "", Key = ""; public bool TopLine; bool hot;
        public ActionRow() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true); Cursor = Cursors.Hand; TabStop = true; }
        protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) OnClick(EventArgs.Empty); base.OnKeyDown(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Panel);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            if (TopLine && !hot && !Focused) using (Pen ln = new Pen(Theme.Line)) g.DrawLine(ln, 8, 0, Width - 9, 0);
            if (hot || Focused) Theme.RoundBox(g, r, 8, Theme.Panel2, Focused ? Theme.Line2 : Color.Empty);
            int tx0 = 8;
            if (Icon.Length > 0) { Glyph.Draw(g, Icon, 10, (Height - 16) / 2f, 16, hot ? Theme.Text : Theme.Dim); tx0 = 36; }
            const TextFormatFlags tf = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
            int kw = 0;
            if (Key.Length > 0)
            {
                Font fk = Fonts.Mono(7.5f);
                kw = TextRenderer.MeasureText(g, Key, fk, Size.Empty, tf).Width + 12;
                Rectangle kr = new Rectangle(Width - 8 - kw, (Height - 20) / 2, kw, 20);
                Theme.RoundBox(g, kr, 5, Theme.Input, Theme.Line2);
                TextRenderer.DrawText(g, Key, fk, kr, Theme.Dim, tf | TextFormatFlags.HorizontalCenter);
                kw += 12;
            }
            TextRenderer.DrawText(g, Text, Fonts.Sans(9.5f), new Rectangle(tx0, 0, Width - tx0 - 8 - kw, Height), Theme.Text, tf);
        }
    }

    // Janela sem borda redimensionavel: perto da borda, os controles "deixam passar" o mouse para a janela (setas duplas do Windows)
    public static class EdgeHit
    {
        public const int Grip = 6;
        public static bool Near(Control c, IntPtr lp)
        {
            Form f = c.FindForm(); if (f == null || f.WindowState != FormWindowState.Normal || !(f is SettingsForm)) return false;
            int v = lp.ToInt32(); Point p = f.PointToClient(new Point((short)(v & 0xFFFF), (short)((v >> 16) & 0xFFFF)));
            return p.X < Grip || p.Y < Grip || p.X >= f.ClientSize.Width - Grip || p.Y >= f.ClientSize.Height - Grip;
        }
        public static bool Pass(Control c, ref Message m)
        {
            if (m.Msg != 0x84 || !Near(c, m.LParam)) return false;
            m.Result = (IntPtr)(-1); return true;   // HTTRANSPARENT: a janela de baixo (a de Ajustes) responde
        }
    }

    public class EdgePanel : Panel
    {
        protected override void WndProc(ref Message m) { if (EdgeHit.Pass(this, ref m)) return; base.WndProc(ref m); }
    }

    // Barra de titulo propria (janela sem borda do Windows): nome, minimizar, maximizar e fechar; arrastar move a janela
    public class TitleBar : Control
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool ReleaseCapture();
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [System.Runtime.InteropServices.DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        public string Caption = "";
        int hot = -1, down = -1; const int BW = 46;

        protected override void WndProc(ref Message m) { if (EdgeHit.Pass(this, ref m)) return; base.WndProc(ref m); }
        public TitleBar() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); }

        // cantos arredondados do Windows 11 tambem na janela sem borda
        public static void RoundCorners(Form f)
        {
            EventHandler h = delegate { try { int round = 2; DwmSetWindowAttribute(f.Handle, 33, ref round, 4); } catch { } };
            if (f.IsHandleCreated) h(f, EventArgs.Empty); else f.HandleCreated += h;
        }

        Rectangle Btn(int i) { return new Rectangle(Width - (3 - i) * BW, 0, BW, Height - 1); }
        int Hit(Point p) { for (int i = 0; i < 3; i++) if (Btn(i).Contains(p)) return i; return -1; }

        public Action MaxToggle;   // a janela decide como maximizar (MaximizedBounds e protegido)
        void ToggleMax(Form f) { if (MaxToggle != null) MaxToggle(); else f.WindowState = f.WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized; }

        protected override void OnMouseMove(MouseEventArgs e) { int h = Hit(e.Location); if (h != hot) { hot = h; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { hot = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Form f = FindForm(); if (f == null || e.Button != MouseButtons.Left) return;
            down = Hit(e.Location);
            if (down >= 0) return;
            if (e.Clicks == 2) { ToggleMax(f); return; }
            ReleaseCapture(); SendMessage(f.Handle, 0xA1, (IntPtr)2, IntPtr.Zero);   // WM_NCLBUTTONDOWN na legenda: o Windows move a janela
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            Form f = FindForm(); int h = Hit(e.Location);
            if (f != null && h >= 0 && h == down)
            {
                if (h == 0) f.WindowState = FormWindowState.Minimized;
                else if (h == 1) ToggleMax(f);
                else f.Close();
            }
            down = -1;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.Clear(Theme.Header);
            TextRenderer.DrawText(g, Caption, Fonts.Sans(8.5f), new Rectangle(14, 0, Width - 3 * BW - 20, Height - 1), Theme.Dim, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            Form f = FindForm(); bool max = f != null && f.WindowState == FormWindowState.Maximized;
            for (int i = 0; i < 3; i++)
            {
                Rectangle r = Btn(i);
                if (hot == i) using (Brush b = new SolidBrush(i == 2 ? Color.FromArgb(196, 43, 28) : Theme.Panel2)) g.FillRectangle(b, r);
                Color c = hot == i ? Theme.Text : Theme.Dim;
                int cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
                using (Pen p = new Pen(c, 1f))
                {
                    if (i == 0) g.DrawLine(p, cx - 5, cy, cx + 5, cy);
                    else if (i == 1)
                    {
                        if (max) { g.DrawRectangle(p, cx - 5, cy - 3, 8, 8); g.DrawLine(p, cx - 3, cy - 5, cx + 5, cy - 5); g.DrawLine(p, cx + 5, cy - 5, cx + 5, cy + 3); }
                        else g.DrawRectangle(p, cx - 5, cy - 5, 10, 10);
                    }
                    else
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.DrawLine(p, cx - 5, cy - 5, cx + 5, cy + 5); g.DrawLine(p, cx + 5, cy - 5, cx - 5, cy + 5);
                        g.SmoothingMode = SmoothingMode.None;
                    }
                }
            }
            using (Pen p = new Pen(Theme.Line)) g.DrawLine(p, 0, Height - 1, Width, Height - 1);
        }
    }
}
