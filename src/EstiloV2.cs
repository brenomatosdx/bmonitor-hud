using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PCMonitor
{
    // Estilo novo das abas de ajustes (previa: mockups/ajustes-jogos-v2.html).
    // Cartoes desenhados, chips que ligam e desligam, tabela, controle deslizante e contador no tema escuro.
    public static class V2
    {
        public const TextFormatFlags One = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
        public const TextFormatFlags Para = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak;
        public static readonly Color Surface3 = Color.FromArgb(30, 35, 40);
        public static readonly Color RowHot = Color.FromArgb(20, 24, 27);

        public static void T(Graphics g, string s, Font f, Color c, int x, int y, int w, int h, TextFormatFlags fl)
        { TextRenderer.DrawText(g, s ?? "", f, new Rectangle(x, y, Math.Max(1, w), Math.Max(1, h)), c, fl); }
        public static void T(Graphics g, string s, Font f, Color c, int x, int y)
        { TextRenderer.DrawText(g, s ?? "", f, new Point(x, y), c, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix); }
        public static int W(string s, Font f)
        { return TextRenderer.MeasureText(s ?? "", f, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width; }
        public static int H(string s, Font f, int w)
        { return TextRenderer.MeasureText(s ?? "", f, new Size(Math.Max(1, w), int.MaxValue), Para).Height; }

        public static void Box(Graphics g, Rectangle r, int rad, Color fill, Color border) { Theme.RoundBox(g, r, rad, fill, border); }

        public static void Dot(Graphics g, float cx, float cy, float d, Color c)
        {
            SmoothingMode o = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Brush b = new SolidBrush(c)) g.FillEllipse(b, cx - d / 2, cy - d / 2, d, d);
            g.SmoothingMode = o;
        }

        // tecla desenhada (atalhos): contorno fino com a base um pouco mais grossa
        public static int Keycap(Graphics g, string s, int x, int y)
        {
            Font f = Fonts.Mono(8f); int w = W(s, f) + 12;
            Box(g, new Rectangle(x, y, w, 20), 5, Theme.Panel2, Theme.Line2);
            using (Pen p = new Pen(Theme.Line2)) g.DrawLine(p, x + 3, y + 20, x + w - 3, y + 20);
            T(g, s, f, Theme.Dim, x, y, w, 20, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return w;
        }

        // chave igual a do GamerCheck (trilho 28x16)
        public static void Switch(Graphics g, int x, int y, bool on, bool hot, bool locked)
        {
            int s = 28, th = 16;
            Color track = locked ? Theme.Input : (on ? Theme.Accent : Theme.Input);
            Color border = locked ? Theme.Line : (on ? Theme.Accent : (hot ? Theme.Dim : Theme.Line2));
            Box(g, new Rectangle(x, y, s, th), th / 2, track, border);
            float kx = on && !locked ? x + s - th + 3 : x + 3;
            Dot(g, kx + (th - 6) / 2f, y + th / 2f, th - 6, locked ? Theme.Line2 : (on ? Theme.OnAccent : Theme.Dim));
        }

        // caixa de icone dos cartoes
        public static void IconBox(Graphics g, string icon, int x, int y)
        {
            Box(g, new Rectangle(x, y, 30, 30), 8, Theme.Panel2, Theme.Line);
            Icon(g, icon, x + 7, y + 7, 16, Theme.Dim);
        }

        // icones de linha que faltam no Glyph (mesma grade de 16 e traco de 1,5 px)
        public static void Icon(Graphics g, string name, float x, float y, float size, Color c)
        {
            if (name != "aim" && name != "shield" && name != "ram" && name != "list" && name != "chev" && name != "x" && name != "plus" && name != "bell" && name != "focus" && name != "clock" && name != "flame" && name != "doc")
            { Glyph.Draw(g, name, x, y, size, c); return; }
            GraphicsState st = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TranslateTransform(x, y); float k = size / 16f; g.ScaleTransform(k, k);
            using (Pen p = new Pen(c, 1.5f / k * k))
            using (Brush b = new SolidBrush(c))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                switch (name)
                {
                    case "aim":
                        g.DrawEllipse(p, 2.5f, 2.5f, 11, 11); g.DrawEllipse(p, 6, 6, 4, 4);
                        g.DrawLine(p, 8, 0.8f, 8, 3.5f); g.DrawLine(p, 8, 12.5f, 8, 15.2f); g.DrawLine(p, 0.8f, 8, 3.5f, 8); g.DrawLine(p, 12.5f, 8, 15.2f, 8);
                        break;
                    case "shield":
                        g.DrawLines(p, new PointF[] { new PointF(8, 1.5f), new PointF(2.5f, 3.6f), new PointF(2.5f, 8), new PointF(3.6f, 11.2f), new PointF(8, 14.5f), new PointF(12.4f, 11.2f), new PointF(13.5f, 8), new PointF(13.5f, 3.6f), new PointF(8, 1.5f) });
                        break;
                    case "ram":
                        g.DrawRectangle(p, 1.5f, 4.5f, 13, 6.5f);
                        for (int i = 0; i < 3; i++) { float xx = 4.5f + i * 3.5f; g.DrawLine(p, xx, 6.8f, xx, 8.8f); g.DrawLine(p, xx, 11, xx, 13.2f); }
                        break;
                    case "list":
                        for (int i = 0; i < 3; i++) { float yy = 3.5f + i * 4.5f; g.FillEllipse(b, 1.6f, yy - 0.9f, 1.8f, 1.8f); g.DrawLine(p, 5.5f, yy, 14.5f, yy); }
                        break;
                    case "chev": g.DrawLines(p, new PointF[] { new PointF(6, 3.5f), new PointF(10.5f, 8), new PointF(6, 12.5f) }); break;
                    case "x": g.DrawLine(p, 3.5f, 3.5f, 12.5f, 12.5f); g.DrawLine(p, 12.5f, 3.5f, 3.5f, 12.5f); break;
                    case "plus": g.DrawLine(p, 8, 3, 8, 13); g.DrawLine(p, 3, 8, 13, 8); break;
                    case "bell":
                        g.DrawLines(p, new PointF[] { new PointF(4, 11), new PointF(4, 7), new PointF(5.2f, 4), new PointF(8, 2.6f), new PointF(10.8f, 4), new PointF(12, 7), new PointF(12, 11), new PointF(13.2f, 12.3f), new PointF(2.8f, 12.3f), new PointF(4, 11) });
                        g.DrawLine(p, 6.8f, 14.5f, 9.2f, 14.5f);
                        break;
                    case "clock": g.DrawEllipse(p, 2, 2, 12, 12); g.DrawLines(p, new PointF[] { new PointF(8, 4.8f), new PointF(8, 8), new PointF(10.5f, 9.6f) }); break;
                    case "flame":
                        g.DrawLines(p, new PointF[] { new PointF(8, 1.5f), new PointF(11.2f, 5.2f), new PointF(12.8f, 8.6f), new PointF(12, 12), new PointF(8, 14.5f), new PointF(4, 12), new PointF(3.2f, 8.6f), new PointF(5, 6.4f), new PointF(6.4f, 8.2f), new PointF(8, 1.5f) });
                        break;
                    case "doc":
                        g.DrawLines(p, new PointF[] { new PointF(9.5f, 1.5f), new PointF(3.5f, 1.5f), new PointF(3.5f, 14.5f), new PointF(12.5f, 14.5f), new PointF(12.5f, 4.5f), new PointF(9.5f, 1.5f), new PointF(9.5f, 4.5f), new PointF(12.5f, 4.5f) });
                        g.DrawLine(p, 6, 8.5f, 10, 8.5f); g.DrawLine(p, 6, 11.2f, 10, 11.2f);
                        break;
                    case "focus":
                        g.DrawArc(p, 2, 2, 12, 12, 150, 240); g.DrawLine(p, 8, 8, 11, 5);
                        break;
                }
            }
            g.Restore(st);
        }
    }

    // Cartao: superficie um tom acima, borda fina e raio 12. O conteudo vem de Draw; Clickable acende a borda ao passar o mouse.
    public class V2Card : Panel
    {
        public Action<Graphics> Draw; public bool Clickable; bool hot;
        public V2Card()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Panel;
        }
        protected override void OnMouseEnter(EventArgs e) { if (Clickable) { hot = true; Cursor = Cursors.Hand; Invalidate(); } base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { if (Clickable) { hot = false; Invalidate(); } base.OnMouseLeave(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            V2.Box(g, new Rectangle(0, 0, Width - 1, Height - 1), 12, Theme.Panel, hot ? Theme.Line2 : Theme.Line);
            if (Draw != null) { try { Draw(g); } catch { } }
        }
    }

    // Titulo de secao (fora dos cartoes) com um texto discreto ao lado
    public class V2Head : Control
    {
        public string Meta = ""; public bool Big;
        public V2Head() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            if (Big)
            {
                V2.T(g, Text, Fonts.SansSemi(15f), Theme.Text, 0, 0);
                V2.T(g, Meta, Fonts.Sans(9.5f), Theme.Dim, 0, 30, Width, 20, V2.One);
                return;
            }
            Font f = Fonts.SansSemi(10.5f); int w = V2.W(Text, f);
            V2.T(g, Text, f, Theme.Text, 0, 0, w + 4, Height, V2.One | TextFormatFlags.VerticalCenter);
            if (Meta.Length > 0) V2.T(g, Meta, Fonts.Sans(8.5f), Theme.Muted, w + 12, 0, Width - w - 12, Height, V2.One | TextFormatFlags.VerticalCenter);
        }
    }

    // Chip: liga e desliga uma opcao com um clique. Ponto verde quando ligado; a explicacao fica na dica do mouse.
    public class V2Chip : Control
    {
        public Func<bool> Get; public Action<bool> Set; public string Count = ""; bool hot;
        public V2Chip()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand; Height = 32;
        }
        public int PrefWidth() { return 27 + V2.W(Text, Fonts.Sans(9f)) + (Count.Length > 0 ? 8 + V2.W(Count, Fonts.Mono(8f)) : 0) + 13; }
        protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnClick(EventArgs e) { if (Get != null && Set != null) Set(!Get()); Invalidate(); base.OnClick(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.Clear(Parent != null ? Parent.BackColor : Theme.Panel);
            bool on = Get != null && Get();
            V2.Box(g, new Rectangle(0, 0, Width - 1, Height - 1), 8, Theme.Panel2, on || hot ? Theme.Line2 : Theme.Line);
            V2.Dot(g, 15.5f, Height / 2f, 7, on ? Theme.Accent : Theme.Muted);
            Font f = Fonts.Sans(9f); int tw = V2.W(Text, f);
            V2.T(g, Text, f, on ? Theme.Text : Theme.Dim, 27, 0, tw + 2, Height, V2.One | TextFormatFlags.VerticalCenter);
            if (Count.Length > 0) V2.T(g, Count, Fonts.Mono(8f), Theme.Muted, 27 + tw + 8, 0, 40, Height, V2.One | TextFormatFlags.VerticalCenter);
        }
    }

    // Controle deslizante no tema: trilho fino, parte cheia em verde e botao claro
    public class V2Slider : Control
    {
        public int Min = 0, Max = 100, Value = 50; public event EventHandler ValueChanged; bool drag;
        public V2Slider() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); Cursor = Cursors.Hand; Height = 24; }
        float Px(int v) { return 8 + (Width - 16) * (v - Min) / (float)Math.Max(1, Max - Min); }
        void From(int x)
        {
            int v = Min + (int)Math.Round((x - 8) * (Max - Min) / (double)Math.Max(1, Width - 16));
            v = Math.Max(Min, Math.Min(Max, v));
            if (v != Value) { Value = v; Invalidate(); if (ValueChanged != null) ValueChanged(this, EventArgs.Empty); }
        }
        protected override void OnMouseDown(MouseEventArgs e) { drag = true; From(e.X); base.OnMouseDown(e); }
        protected override void OnMouseMove(MouseEventArgs e) { if (drag) From(e.X); base.OnMouseMove(e); }
        protected override void OnMouseUp(MouseEventArgs e) { drag = false; base.OnMouseUp(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.Clear(Parent != null ? Parent.BackColor : Theme.Panel);
            int cy = Height / 2; float px = Px(Value);
            V2.Box(g, new Rectangle(8, cy - 2, Width - 16, 4), 2, V2.Surface3, Color.Empty);
            if (px > 9) V2.Box(g, new Rectangle(8, cy - 2, (int)(px - 8), 4), 2, Theme.Accent, Color.Empty);
            V2.Dot(g, px, cy, 18, Theme.Line2);
            V2.Dot(g, px, cy, 16, Theme.Panel);
            V2.Dot(g, px, cy, 10, Theme.Text);
        }
    }

    // Contador: menos, valor e mais numa caixa so
    public class V2Stepper : Control
    {
        public int Min = 1, Max = 60, Value = 3; public string Suffix = ""; public event EventHandler ValueChanged; int hot = -1;
        public V2Stepper() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); Size = new Size(112, 32); }
        protected override void OnMouseMove(MouseEventArgs e) { int h = e.X < 30 ? 0 : e.X > Width - 30 ? 1 : -1; if (h != hot) { hot = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { hot = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            int v = Value;
            if (e.X < 30) v--; else if (e.X > Width - 30) v++;
            v = Math.Max(Min, Math.Min(Max, v));
            if (v != Value) { Value = v; Invalidate(); if (ValueChanged != null) ValueChanged(this, EventArgs.Empty); }
            base.OnMouseClick(e);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.Clear(Parent != null ? Parent.BackColor : Theme.Panel);
            V2.Box(g, new Rectangle(0, 0, Width - 1, Height - 1), 8, Theme.Panel, Theme.Line2);
            if (hot == 0) V2.Box(g, new Rectangle(1, 1, 29, Height - 3), 7, V2.Surface3, Color.Empty);
            if (hot == 1) V2.Box(g, new Rectangle(Width - 30, 1, 29, Height - 3), 7, V2.Surface3, Color.Empty);
            TextFormatFlags c = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter;
            V2.T(g, "−", Fonts.Sans(10f), hot == 0 ? Theme.Text : Theme.Dim, 0, 0, 30, Height, c);
            V2.T(g, "+", Fonts.Sans(10f), hot == 1 ? Theme.Text : Theme.Dim, Width - 30, 0, 30, Height, c);
            V2.T(g, Value + Suffix, Fonts.MonoSemi(9f), Theme.Text, 30, 0, Width - 60, Height, c);
        }
    }

    // Tabela de jogos: um jogo por linha, com a chave de ligar o Modo Gamer, o que o piloto achou e o FPS medio
    public class V2Games : Control
    {
        public class Row { public string Proc = "", Name = "", Store = "", Pilot = ""; public bool PilotGood, Auto; public int Fps = -1; }
        public List<Row> Rows = new List<Row>(); public Action<Row> ToggleAuto; public string Empty = "";
        public string[] Heads = new string[5];
        int hover = -1; bool hotSw;
        public const int HeadH = 40, RowH = 56;
        public V2Games() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); }
        public int PrefHeight { get { return HeadH + RowH * Math.Max(1, Rows.Count) + 1; } }
        int ColStore { get { return (int)(Width * 0.34); } }
        int ColAuto { get { return (int)(Width * 0.50); } }
        int ColPilot { get { return (int)(Width * 0.65); } }
        Rectangle Sw(int i) { return new Rectangle(ColAuto - 4, HeadH + i * RowH + RowH / 2 - 12, 36, 24); }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = e.Y < HeadH ? -1 : (e.Y - HeadH) / RowH; if (h >= Rows.Count) h = -1;
            bool sw = h >= 0 && Sw(h).Contains(e.Location);
            if (h != hover || sw != hotSw) { hover = h; hotSw = sw; Cursor = sw ? Cursors.Hand : Cursors.Default; Invalidate(); }
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { hover = -1; hotSw = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            for (int i = 0; i < Rows.Count; i++)
                if (Sw(i).Contains(e.Location)) { if (ToggleAuto != null) ToggleAuto(Rows[i]); Invalidate(); break; }
            base.OnMouseClick(e);
        }
        static string Initials(string n)
        {
            string s = ""; foreach (string w in (n ?? "").Split(new char[] { ' ', '-', '_', '.' }, StringSplitOptions.RemoveEmptyEntries)) { if (char.IsLetterOrDigit(w[0])) s += char.ToUpperInvariant(w[0]); if (s.Length >= 3) break; }
            if (s.Length < 2) { string t = (n ?? "").Replace(" ", ""); s = t.Length >= 3 ? t.Substring(0, 3).ToUpperInvariant() : t.ToUpperInvariant(); }
            return s;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            V2.Box(g, new Rectangle(0, 0, Width - 1, Height - 1), 12, Theme.Panel, Theme.Line);
            Font fh = Fonts.Sans(8.5f), fn = Fonts.SansSemi(9.5f), fm = Fonts.Mono(9f), fs = Fonts.Sans(9f);
            TextFormatFlags vc = V2.One | TextFormatFlags.VerticalCenter;
            V2.T(g, Heads[0], fh, Theme.Muted, 20, 0, ColStore - 30, HeadH, vc);
            V2.T(g, Heads[1], fh, Theme.Muted, ColStore, 0, ColAuto - ColStore - 8, HeadH, vc);
            V2.T(g, Heads[2], fh, Theme.Muted, ColAuto, 0, ColPilot - ColAuto - 8, HeadH, vc);
            V2.T(g, Heads[3], fh, Theme.Muted, ColPilot, 0, Width - ColPilot - 120, HeadH, vc);
            V2.T(g, Heads[4], fh, Theme.Muted, Width - 140, 0, 120, HeadH, vc | TextFormatFlags.Right);
            if (Rows.Count == 0)
            {
                using (Pen p = new Pen(Theme.Line)) g.DrawLine(p, 1, HeadH, Width - 2, HeadH);
                V2.T(g, Empty, fs, Theme.Dim, 20, HeadH, Width - 40, RowH, vc);
                return;
            }
            for (int i = 0; i < Rows.Count; i++)
            {
                Row r = Rows[i]; int y = HeadH + i * RowH;
                if (i == hover)
                {
                    GraphicsState st = g.Save();
                    if (i == Rows.Count - 1) using (GraphicsPath clip = Theme.Round(new Rectangle(0, 0, Width - 1, Height - 1), 12)) g.SetClip(clip);
                    using (Brush b = new SolidBrush(V2.RowHot)) g.FillRectangle(b, 1, y, Width - 2, RowH);
                    g.Restore(st);
                }
                using (Pen p = new Pen(Theme.Line)) g.DrawLine(p, 1, y, Width - 2, y);
                V2.Box(g, new Rectangle(20, y + 12, 32, 32), 8, V2.Surface3, Theme.Line2);
                V2.T(g, Initials(r.Name), Fonts.Mono(7.5f), Theme.Dim, 20, y + 12, 32, 32, V2.One | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                V2.T(g, r.Name, fn, Theme.Text, 64, y, ColStore - 76, RowH, vc);
                V2.T(g, r.Store, fs, Theme.Dim, ColStore, y, ColAuto - ColStore - 8, RowH, vc);
                V2.Switch(g, ColAuto, y + RowH / 2 - 8, r.Auto, hotSw && i == hover, false);
                V2.T(g, r.Pilot, fs, r.PilotGood ? Theme.Good : Theme.Dim, ColPilot, y, Width - ColPilot - 110, RowH, vc);
                if (r.Fps > 0) V2.T(g, r.Fps.ToString(), fm, Theme.Text, Width - 140, y, 120, RowH, vc | TextFormatFlags.Right);
                else V2.T(g, Lang.T("sem dados"), fm, Theme.Muted, Width - 160, y, 140, RowH, vc | TextFormatFlags.Right);
            }
        }
    }

    // Area de desenho livre, sem cartao (passos do piloto e afins)
    public class V2Paint : Control
    {
        public Action<Graphics> Draw;
        public V2Paint() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); }
        protected override void OnPaint(PaintEventArgs e) { e.Graphics.Clear(Parent != null ? Parent.BackColor : Theme.Panel); if (Draw != null) { try { Draw(e.Graphics); } catch { } } }
    }

    // Painel de detalhes que abre do lado direito da aba (cartoes do Piloto, Graficos e Escudo)
    public class V2Drawer : Panel
    {
        public string Title = "", IconName = ""; public Panel Body; public Action Closed; Rectangle closeR; bool hotX;
        public V2Drawer()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Panel;
            Body = new Panel(); Body.BackColor = Theme.Panel; Body.AutoScroll = true; Controls.Add(Body);
        }
        protected override void OnResize(EventArgs e) { Body.SetBounds(1, 71, Width - 1, Height - 71); closeR = new Rectangle(Width - 48, 22, 28, 28); base.OnResize(e); }
        protected override void OnMouseMove(MouseEventArgs e) { bool h = closeR.Contains(e.Location); if (h != hotX) { hotX = h; Cursor = h ? Cursors.Hand : Cursors.Default; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseClick(MouseEventArgs e) { if (closeR.Contains(e.Location)) { Visible = false; if (Closed != null) Closed(); } base.OnMouseClick(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.Clear(Theme.Panel);
            using (Pen p = new Pen(Theme.Line2)) g.DrawLine(p, 0, 0, 0, Height);
            using (Pen p = new Pen(Theme.Line)) g.DrawLine(p, 1, 70, Width, 70);
            V2.IconBox(g, IconName, 20, 20);
            V2.T(g, Title, Fonts.SansSemi(12f), Theme.Text, 62, 20, Width - 120, 30, V2.One | TextFormatFlags.VerticalCenter);
            if (hotX) V2.Box(g, closeR, 6, Theme.Panel2, Color.Empty);
            V2.Icon(g, "x", closeR.X + 6, closeR.Y + 6, 16, hotX ? Theme.Text : Theme.Dim);
        }
    }
}
