using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PCMonitor
{
    public static class ColorUtil
    {
        public static Color FromHsv(double h, double s, double v)
        {
            h = ((h % 360) + 360) % 360;
            double c = v * s, x = c * (1 - Math.Abs((h / 60) % 2 - 1)), m = v - c, r = 0, g = 0, b = 0;
            if (h < 60) { r = c; g = x; }
            else if (h < 120) { r = x; g = c; }
            else if (h < 180) { g = c; b = x; }
            else if (h < 240) { g = x; b = c; }
            else if (h < 300) { r = x; b = c; }
            else { r = c; b = x; }
            return Color.FromArgb((int)Math.Round((r + m) * 255), (int)Math.Round((g + m) * 255), (int)Math.Round((b + m) * 255));
        }

        public static void ToHsv(Color c, out double h, out double s, out double v)
        {
            double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
            v = max; s = max <= 0 ? 0 : d / max;
            if (d <= 0) h = 0;
            else if (max == r) h = 60 * (((g - b) / d) % 6);
            else if (max == g) h = 60 * ((b - r) / d + 2);
            else h = 60 * ((r - g) / d + 4);
            if (h < 0) h += 360;
        }

        public static string Hex(Color c) { return "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2"); }

        public static bool TryParseHex(string t, out Color c)
        {
            c = Color.Empty;
            t = (t ?? "").Trim().TrimStart('#');
            int v;
            if (t.Length != 6 || !int.TryParse(t, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v)) return false;
            c = Color.FromArgb((v >> 16) & 255, (v >> 8) & 255, v & 255);
            return true;
        }
    }

    // Quadro de saturacao (esquerda-direita) e brilho (cima-baixo) para a matiz escolhida.
    public class SVBox : Control
    {
        public double H, S = 1, V = 1;
        public event EventHandler Changed;
        Bitmap bmp; double bmpH = -1;

        public SVBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Cross;
        }

        void Rebuild()
        {
            const int w = 130, h = 100;
            if (bmp == null) bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            int[] px = new int[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    px[y * w + x] = ColorUtil.FromHsv(H, x / (w - 1.0), 1 - y / (h - 1.0)).ToArgb();
            BitmapData d = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            Marshal.Copy(px, 0, d.Scan0, px.Length);
            bmp.UnlockBits(d);
            bmpH = H;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            if (bmpH != H) Rebuild();
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(bmp, new Rectangle(0, 0, Width, Height));
            using (Pen p = new Pen(Theme.Line2)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float cx = (float)(S * (Width - 1)), cy = (float)((1 - V) * (Height - 1));
            using (Pen p = new Pen(Color.Black, 3f)) g.DrawEllipse(p, cx - 7, cy - 7, 14, 14);
            using (Pen p = new Pen(Color.White, 1.6f)) g.DrawEllipse(p, cx - 7, cy - 7, 14, 14);
        }

        void Pick(MouseEventArgs e)
        {
            S = Math.Max(0, Math.Min(1, e.X / (double)(Width - 1)));
            V = 1 - Math.Max(0, Math.Min(1, e.Y / (double)(Height - 1)));
            Invalidate();
            if (Changed != null) Changed(this, EventArgs.Empty);
        }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) Pick(e); }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (e.Button == MouseButtons.Left) Pick(e); }
    }

    // Barra vertical de matiz (arco-iris).
    public class HueBar : Control
    {
        public double H;
        public event EventHandler Changed;

        public HueBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            for (int y = 0; y < Height; y++)
                using (Pen p = new Pen(ColorUtil.FromHsv(360.0 * y / Math.Max(1, Height - 1), 1, 1))) g.DrawLine(p, 0, y, Width, y);
            using (Pen p = new Pen(Theme.Line2)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            int my = (int)(H / 360.0 * (Height - 1));
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Point[] mark = new Point[] { new Point(0, my - 6), new Point(Width, my - 6), new Point(Width, my + 6), new Point(0, my + 6) };
            using (Pen p = new Pen(Color.Black, 3f)) g.DrawPolygon(p, mark);
            using (Pen p = new Pen(Color.White, 1.6f)) g.DrawPolygon(p, mark);
        }

        void Pick(MouseEventArgs e)
        {
            H = 360.0 * Math.Max(0, Math.Min(1, e.Y / (double)Math.Max(1, Height - 1)));
            if (H >= 360) H = 359.99;
            Invalidate();
            if (Changed != null) Changed(this, EventArgs.Empty);
        }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) Pick(e); }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (e.Button == MouseButtons.Left) Pick(e); }
    }

    // Cores rapidas (paleta pensada para HUD gamer).
    public class QuickColors : Control
    {
        static readonly string[] Hexes = new string[] {
            "00FF88", "8CFF00", "CCFF00", "FFE600", "FFB000", "FF7A00", "FF3D00", "FF2D3C", "FF2D95", "E040FF", "9B5CFF", "5C6BFF",
            "2D8CFF", "00C8FF", "00F0FF", "00FFD0", "FFFFFF", "D7E2EE", "8A9BB0", "4A5568", "1E293B", "0B0F14", "FF8A8A", "9EF0A8" };
        public event Action<Color> Picked;
        const int Cell = 28, Gap = 6, Cols = 12;
        int hot = -1;

        public QuickColors()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Cursor = Cursors.Hand;
        }

        Rectangle CellRect(int i) { return new Rectangle((i % Cols) * (Cell + Gap), (i / Cols) * (Cell + Gap), Cell, Cell); }

        int Hit(Point p)
        {
            for (int i = 0; i < Hexes.Length; i++) if (CellRect(i).Contains(p)) return i;
            return -1;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Panel);
            for (int i = 0; i < Hexes.Length; i++)
            {
                Rectangle r = CellRect(i);
                Color c; ColorUtil.TryParseHex(Hexes[i], out c);
                Point[] poly = new Point[] { new Point(r.Left + 6, r.Top), new Point(r.Right - 1, r.Top), new Point(r.Right - 1, r.Bottom - 7), new Point(r.Right - 7, r.Bottom - 1), new Point(r.Left, r.Bottom - 1), new Point(r.Left, r.Top + 6) };
                using (Brush b = new SolidBrush(c)) g.FillPolygon(b, poly);
                using (Pen p = new Pen(i == hot ? Color.White : Theme.Line2, i == hot ? 2f : 1f)) g.DrawPolygon(p, poly);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e) { int h = Hit(e.Location); if (h != hot) { hot = h; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { hot = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            int i = Hit(e.Location);
            Color c;
            if (i >= 0 && Picked != null && ColorUtil.TryParseHex(Hexes[i], out c)) Picked(c);
        }
    }

    // Amostra de cor com rotulo ("ATUAL" / "NOVA").
    public class ColorChip : Control
    {
        public Color Value = Color.White;
        public string Caption = "";
        public ColorChip() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Panel);
            int w = Width - 1, h = Height - 1, c = 8;
            Point[] poly = new Point[] { new Point(c, 0), new Point(w, 0), new Point(w, h - c), new Point(w - c, h), new Point(0, h), new Point(0, c) };
            using (Brush b = new SolidBrush(Value)) g.FillPolygon(b, poly);
            using (Pen p = new Pen(Theme.Line2)) g.DrawPolygon(p, poly);
            Color tc = (0.299 * Value.R + 0.587 * Value.G + 0.114 * Value.B > 140) ? Color.Black : Color.White;
            using (Font f = new Font(Lang.T("Segoe UI"), 7.5f, FontStyle.Bold))
                TextRenderer.DrawText(g, Caption, f, new Rectangle(0, 0, Width, Height), tc, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }

    // Seletor de cor no estilo do programa (substitui a caixa antiga do Windows).
    public class ColorPickerForm : Form
    {
        public Color Result;
        readonly Color original;
        readonly Action<Color> live;
        SVBox sv; HueBar hue; ColorChip cur, nw; TextBox hex; Label rgb;
        bool busy;

        public ColorPickerForm(string name, Color initial, Action<Color> livePreview)
        {
            original = initial; Result = initial; live = livePreview;
            Text = Lang.T("Escolher cor");
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false; TopMost = true;
            StartPosition = FormStartPosition.CenterParent;
            Font = new Font(Lang.T("Segoe UI"), 9);
            ClientSize = new Size(500, 432);

            HeaderPanel head = new HeaderPanel(); head.Title = Lang.T("Escolher cor"); head.Sub = name; head.RightText = "";
            head.SetBounds(0, 0, 500, 64); Controls.Add(head);

            double h, s, v; ColorUtil.ToHsv(initial, out h, out s, out v);
            sv = new SVBox(); sv.H = h; sv.S = s; sv.V = v; sv.SetBounds(20, 80, 260, 200); sv.Changed += delegate { Pull(); };
            hue = new HueBar(); hue.H = h; hue.SetBounds(292, 80, 26, 200); hue.Changed += delegate { sv.H = hue.H; sv.Invalidate(); Pull(); };
            Controls.Add(sv); Controls.Add(hue);

            cur = new ColorChip(); cur.Value = initial; cur.Caption = "ATUAL"; cur.SetBounds(340, 80, 70, 52);
            nw = new ColorChip(); nw.Value = initial; nw.Caption = "NOVA"; nw.SetBounds(418, 80, 70, 52);
            Controls.Add(cur); Controls.Add(nw);

            Label hl = new Label(); hl.Text = Lang.T("Código HEX"); hl.SetBounds(340, 148, 140, 18); Controls.Add(hl);
            hex = new TextBox(); hex.SetBounds(340, 168, 148, 26); hex.MaxLength = 7; hex.Font = new Font("Consolas", 11, FontStyle.Bold);
            hex.TextChanged += delegate
            {
                if (busy) return;
                Color c;
                if (ColorUtil.TryParseHex(hex.Text, out c)) { double hh, ss, vv; ColorUtil.ToHsv(c, out hh, out ss, out vv); if (ss > 0 && vv > 0) { hue.H = hh; sv.H = hh; } sv.S = ss; sv.V = vv; sv.Invalidate(); hue.Invalidate(); Pull(true); }
            };
            Controls.Add(hex);

            rgb = new Label(); rgb.SetBounds(340, 204, 148, 40); rgb.ForeColor = Theme.Dim; Controls.Add(rgb);

            Label ql = new Label(); ql.Text = Lang.T("Cores rápidas"); ql.SetBounds(20, 296, 200, 18); Controls.Add(ql);
            QuickColors qc = new QuickColors(); qc.SetBounds(20, 318, 468, 68);
            qc.Picked += delegate(Color c) { double hh, ss, vv; ColorUtil.ToHsv(c, out hh, out ss, out vv); if (ss > 0 && vv > 0) { hue.H = hh; sv.H = hh; } sv.S = ss; sv.V = vv; sv.Invalidate(); hue.Invalidate(); Pull(); };
            Controls.Add(qc);

            GamerButton ok = new GamerButton(); ok.Primary = true; ok.Text = Lang.T("Aplicar"); ok.SetBounds(290, 388, 96, 34);
            ok.Click += delegate { DialogResult = DialogResult.OK; Close(); };
            GamerButton cancel = new GamerButton(); cancel.Text = Lang.T("Cancelar"); cancel.SetBounds(394, 388, 94, 34);
            cancel.Click += delegate { Result = original; if (live != null) live(original); DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(ok); Controls.Add(cancel);
            AcceptButton = ok; CancelButton = cancel;

            Theme.Apply(this);
            hex.BackColor = Theme.Input; hex.ForeColor = Theme.Text;
            Pull(false);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (DialogResult != DialogResult.OK && live != null) live(original);   // fechou sem aplicar: desfaz a pre-visualizacao
            base.OnFormClosing(e);
        }

        // Atualiza o resultado a partir do quadro/barra; fromHex = veio do campo de texto (nao reescreve o texto).
        void Pull() { Pull(false); }
        void Pull(bool fromHex)
        {
            Color c = ColorUtil.FromHsv(sv.H, sv.S, sv.V);
            Result = Color.FromArgb(original.A, c);
            nw.Value = c; nw.Invalidate();
            busy = true;
            if (!fromHex) hex.Text = ColorUtil.Hex(c);
            busy = false;
            rgb.Text = "R " + c.R + "   G " + c.G + "   B " + c.B;
            if (live != null) live(Result);
        }
    }

    // Linha de cor: amostra em diagonal + nome + codigo HEX; clique abre o seletor.
    public class ColorRow : Control
    {
        readonly string label;
        readonly Func<Color> get;
        readonly Action<Color> set;
        bool hot;

        public ColorRow(string label, Func<Color> get, Action<Color> set)
        {
            this.label = label; this.get = get; this.set = set;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            Font = new Font(Lang.T("Segoe UI"), 9.5f);
        }

        protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Panel);
            Theme.RoundBox(g, new Rectangle(0, 0, Width - 1, Height - 1), 8, hot ? Theme.Panel2 : Theme.Input, hot ? Theme.Line2 : Theme.Line);
            Color col = get();
            // amostra: a cor de verdade, grande o bastante para ser julgada
            Theme.RoundBox(g, new Rectangle(8, 6, 48, Height - 13), 4, Color.FromArgb(255, col), Color.FromArgb(40, 255, 255, 255));
            TextRenderer.DrawText(g, label, Font, new Rectangle(68, 0, Width - 68 - 110, Height), Theme.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            using (Font f = new Font("Consolas", 9.5f))
                TextRenderer.DrawText(g, ColorUtil.Hex(col), f, new Rectangle(Width - 108, 0, 96, Height), hot ? Theme.Text : Theme.Dim, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        // 'preview' e chamado enquanto o usuario arrasta (para o HUD mudar ao vivo)
        public Action OnChanged;

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            Color orig = get();
            using (ColorPickerForm f = new ColorPickerForm(label, orig, delegate(Color c) { set(c); Invalidate(); if (OnChanged != null) OnChanged(); }))
            {
                f.ShowDialog(FindForm());
                if (f.DialogResult == DialogResult.OK) set(f.Result); else set(orig);
            }
            Invalidate();
            if (OnChanged != null) OnChanged();
        }
    }
}
