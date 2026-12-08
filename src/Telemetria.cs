using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Drawing.Text;
using System.IO;

namespace PCMonitor
{
    // Fontes do programa: sans limpa para rotulos e monoespacada para numeros que mudam.
    // Usa Geist e Geist Mono embutidas no programa; se algo falhar, cai para Segoe UI e Consolas.
    public static class Fonts
    {
        [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern IntPtr AddFontMemResourceEx(IntPtr pbFont, uint cbFont, IntPtr pdv, ref uint pcFonts);
        static PrivateFontCollection pfc;
        static string sans, mono, sansSemi, monoSemi;
        static readonly Dictionary<string, Font> cache = new Dictionary<string, Font>();

        static void Init()
        {
            if (sans != null) return;
            pfc = new PrivateFontCollection();
            // fontes embutidas no proprio programa (Geist e Geist Mono, licenca OFL)
            foreach (string res in new string[] { "Geist-Regular.ttf", "Geist-SemiBold.ttf", "Geist-Bold.ttf", "GeistMono-Regular.ttf", "GeistMono-SemiBold.ttf", "GeistMono-Bold.ttf" })
                try
                {
                    using (Stream s = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream(res))
                    {
                        if (s == null) continue;
                        byte[] data = new byte[s.Length]; int n = 0; while (n < data.Length) { int r = s.Read(data, n, data.Length - n); if (r <= 0) break; n += r; }
                        IntPtr mem = System.Runtime.InteropServices.Marshal.AllocCoTaskMem(data.Length);   // fica vivo ate o programa fechar
                        System.Runtime.InteropServices.Marshal.Copy(data, 0, mem, data.Length);
                        pfc.AddMemoryFont(mem, data.Length);
                        uint cnt = 0; AddFontMemResourceEx(mem, (uint)data.Length, IntPtr.Zero, ref cnt);
                    }
                }
                catch { }            sans = Pick(new string[] { "Geist", "Inter", "Segoe UI Variable Text", "Segoe UI" });
            mono = Pick(new string[] { "Geist Mono", "JetBrains Mono", "IBM Plex Mono", "Consolas" });
            sansSemi = HasFamily("Geist SemiBold") ? "Geist SemiBold" : null; monoSemi = HasFamily("Geist Mono SemiBold") ? "Geist Mono SemiBold" : null;
        }

        static string Pick(string[] names)
        {
            foreach (string n in names)
            {
                foreach (FontFamily ff in pfc.Families) if (string.Equals(ff.Name, n, StringComparison.OrdinalIgnoreCase)) return ff.Name;
                foreach (FontFamily ff in FontFamily.Families) if (string.Equals(ff.Name, n, StringComparison.OrdinalIgnoreCase)) return ff.Name;
            }
            return "Segoe UI";
        }

        static bool HasFamily(string n) { foreach (FontFamily ff in pfc.Families) if (ff.Name == n) return true; return false; }

        static FontFamily Family(string name)
        {
            foreach (FontFamily ff in pfc.Families) if (ff.Name == name) return ff;
            return new FontFamily(name);
        }

        static Font Get(string name, float size, FontStyle st)
        {
            string key = name + "|" + size + "|" + (int)st;
            Font f;
            lock (cache)
            {
                if (cache.TryGetValue(key, out f)) return f;
                try { f = new Font(Family(name), size, st, GraphicsUnit.Point); } catch { f = new Font("Segoe UI", size, st); }
                cache[key] = f; return f;
            }
        }

        public static string SansName { get { Init(); return sans; } }
        public static string MonoName { get { Init(); return mono; } }
        // rotulos, navegacao e texto corrido
        public static Font Sans(float size) { Init(); return Get(sans, size, FontStyle.Regular); }
        public static Font SansBold(float size) { Init(); return Get(sans, size, FontStyle.Bold); }
        // numeros de telemetria (FPS, %, graus, MHz, GB, ms): todos os algarismos tem a mesma largura
        public static Font Mono(float size) { Init(); return Get(mono, size, FontStyle.Regular); }
        public static Font MonoBold(float size) { Init(); return Get(mono, size, FontStyle.Bold); }
        // peso medio-forte (substitui o "Segoe UI Semibold")
        public static Font SansSemi(float size) { Init(); return sansSemi != null ? Get(sansSemi, size, FontStyle.Regular) : Get(sans, size, FontStyle.Bold); }
        public static Font MonoSemi(float size) { Init(); return monoSemi != null ? Get(monoSemi, size, FontStyle.Regular) : Get(mono, size, FontStyle.Bold); }

        // Troca a fonte de um controle por equivalente da familia nova (mesmo tamanho e estilo). Fontes de simbolo e decorativas ficam.
        public static void Restyle(System.Windows.Forms.Control c)
        {
            try
            {
                Font f = c.Font; if (f == null) return;
                string n = f.Name; Font r = null; float s = f.SizeInPoints; bool bold = (f.Style & FontStyle.Bold) != 0;
                if (n == "Segoe UI") r = bold ? SansBold(s) : Sans(s);
                else if (n == "Segoe UI Semibold") r = SansSemi(s);
                else if (n == "Consolas") r = bold ? MonoBold(s) : Mono(s);
                if (r != null && r != f) c.Font = r;
            }
            catch { }
        }
    }

    // Pecas de telemetria desenhadas em GDI+: valor com unidade, barra fina e sparkline.
    // Sem animacao: elas so desenham o que recebem, para o proprio monitor pesar o minimo.
    public static class Telemetry
    {
        static readonly StringFormat fmtLeft = Make(StringAlignment.Near), fmtRight = Make(StringAlignment.Far);
        static StringFormat Make(StringAlignment a)
        {
            StringFormat f = new StringFormat(StringFormat.GenericTypographic);
            f.Alignment = a; f.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces;
            return f;
        }

        // cor do nivel de uso: destaque normal, ambar em atencao, vermelho so no critico
        public static Color Level(double pct, double warn, double crit)
        {
            if (pct >= crit) return Theme.Danger;
            if (pct >= warn) return Theme.Warn;
            return Theme.Accent;
        }
        public static Color Level(double pct) { return Level(pct, 75, 90); }

        // largura reservada para um numero: a do texto mais largo que ele pode ter (ex.: "000")
        public static float Reserve(Graphics g, string widest, Font f) { return g.MeasureString(widest, f, 10000, fmtLeft).Width; }

        // Numero alinhado a direita numa coluna fixa + unidade pequena em caixa alta e cinza. Devolve a largura usada.
        public static float Value(Graphics g, string num, string unit, float x, float y, float numWidth, Font numFont, Font unitFont, Color numColor)
        {
            using (Brush b = new SolidBrush(numColor))
                g.DrawString(num, numFont, b, new RectangleF(x, y, numWidth, numFont.Height + 4), fmtRight);
            float w = numWidth;
            if (!string.IsNullOrEmpty(unit))
            {
                float uy = y + (numFont.GetHeight(g) - unitFont.GetHeight(g)) - 1f;
                using (Brush u = new SolidBrush(Theme.Dim)) g.DrawString(unit.ToUpperInvariant(), unitFont, u, x + numWidth + 3, uy, fmtLeft);
                w += 3 + g.MeasureString(unit.ToUpperInvariant(), unitFont, 10000, fmtLeft).Width;
            }
            return w;
        }

        // Rotulo pequeno em caixa alta e cinza (CPU, GPU, RAM...)
        public static void Label(Graphics g, string text, Font f, float x, float y, Color c)
        {
            using (Brush b = new SolidBrush(c)) g.DrawString(text.ToUpperInvariant(), f, b, x, y, fmtLeft);
        }

        // Barra fina de progresso (2 a 4 px): trilho neutro e preenchimento reto, sem brilho
        public static void Bar(Graphics g, RectangleF r, double frac, Color fill)
        {
            if (frac < 0) frac = 0; if (frac > 1) frac = 1;
            using (Brush t = new SolidBrush(Color.FromArgb(255, Theme.Line))) g.FillRectangle(t, r);
            float w = (float)(r.Width * frac);
            if (w >= 1f) using (Brush f = new SolidBrush(fill)) g.FillRectangle(f, r.X, r.Y, w, r.Height);
        }

        // Sparkline minimalista: uma linha de 1,25 px, sem preenchimento. max <= 0 escala pelo maior valor.
        public static void Sparkline(Graphics g, RectangleF r, IList<float> v, float max, Color c)
        {
            if (v == null || v.Count < 2) return;
            float hi = max;
            if (hi <= 0) { hi = 1; for (int i = 0; i < v.Count; i++) if (v[i] > hi) hi = v[i]; }
            PointF[] pts = new PointF[v.Count];
            for (int i = 0; i < v.Count; i++)
            {
                float t = Math.Max(0, Math.Min(1, v[i] / hi));
                pts[i] = new PointF(r.X + r.Width * i / (v.Count - 1), r.Bottom - 1 - t * (r.Height - 2));
            }
            SmoothingMode old = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Pen p = new Pen(c, 1.25f)) { p.LineJoin = LineJoin.Round; g.DrawLines(p, pts); }
            g.SmoothingMode = old;
        }
    }

    // Nota de 0 a 100: rotulo pequeno, numero grande em fonte de largura fixa, "/100" discreto, palavra de estado e barra fina.
    public class ScoreMeter : Control
    {
        public string Caption = "", Word = ""; public int Value = -1; public bool Busy;

        public ScoreMeter()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public void Set(int value, string word, bool busy) { Value = value; Word = word ?? ""; Busy = busy; Invalidate(); }

        public static Color LevelColor(int v) { return v >= 85 ? Theme.Accent : (v >= 60 ? Theme.Warn : Theme.Danger); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            TextRenderer.DrawText(g, Caption, Fonts.Sans(8.5f), new Point(0, 0), Theme.Dim, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            Font big = Fonts.MonoSemi(19f), sm = Fonts.Mono(9f);
            string num = Value < 0 ? "--" : Value.ToString();
            Size nb = TextRenderer.MeasureText(g, "000", big, Size.Empty, TextFormatFlags.NoPadding);
            Size nt = TextRenderer.MeasureText(g, num, big, Size.Empty, TextFormatFlags.NoPadding);
            int ny = 16;
            TextRenderer.DrawText(g, num, big, new Point(nb.Width - nt.Width, ny), Value < 0 ? Theme.Muted : Theme.Text, TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, "/100", sm, new Point(nb.Width + 4, ny + nb.Height - TextRenderer.MeasureText(g, "/100", sm, Size.Empty, TextFormatFlags.NoPadding).Height - 3), Theme.Muted, TextFormatFlags.NoPadding);
            string w = Busy ? Lang.T("Analisando...") : Word;
            if (!string.IsNullOrEmpty(w))
                TextRenderer.DrawText(g, w, Fonts.Sans(9f), new Rectangle(nb.Width + 52, ny + 4, Width - nb.Width - 52, nb.Height), Value < 0 || Busy ? Theme.Dim : LevelColor(Value),
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            RectangleF bar = new RectangleF(0, Height - 4, Width, 3);
            Telemetry.Bar(g, bar, Value < 0 ? 0 : Value / 100f, Value < 0 ? Theme.Muted : LevelColor(Value));
        }
    }

    // Ponto de estado (ok / atencao / problema), vetorial
    public class Dot : Control
    {
        public Color Fill = Theme.Muted;
        public Dot() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (Brush b = new SolidBrush(Fill)) e.Graphics.FillEllipse(b, (Width - 8) / 2f, (Height - 8) / 2f, 8, 8);
        }
    }

    // Icones vetoriais de linha (traco de 1,5 px, grade de 16): sem emojis, na cor do texto
    public static class Glyph
    {
        public static void Draw(Graphics g, string name, float x, float y, float size, Color c)
        {
            GraphicsState st = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TranslateTransform(x, y); float k = size / 16f; g.ScaleTransform(k, k);
            using (Pen p = new Pen(c, 1.5f)) using (Brush b = new SolidBrush(c))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                switch (name)
                {
                    case "sliders":
                        {
                            float[] ys = { 4, 8, 12 }, cx = { 10, 5.5f, 11 };
                            for (int i = 0; i < 3; i++)
                            {
                                g.DrawLine(p, 2, ys[i], cx[i] - 2.4f, ys[i]); g.DrawLine(p, cx[i] + 2.4f, ys[i], 14, ys[i]);
                                g.DrawEllipse(p, cx[i] - 1.8f, ys[i] - 1.8f, 3.6f, 3.6f);
                            }
                            break;
                        }
                    case "monitor":
                        g.DrawPath(p, Theme.Round(new Rectangle(2, 3, 12, 8), 1)); g.DrawLine(p, 8, 11, 8, 13.5f); g.DrawLine(p, 5, 13.5f, 11, 13.5f); break;
                    case "gamepad":
                        g.DrawPath(p, Theme.Round(new Rectangle(1, 4, 14, 8), 4));
                        g.DrawLine(p, 5, 6.5f, 5, 9.5f); g.DrawLine(p, 3.5f, 8, 6.5f, 8);
                        g.FillEllipse(b, 9.6f, 6.6f, 1.6f, 1.6f); g.FillEllipse(b, 11.4f, 8.2f, 1.6f, 1.6f); break;
                    case "wrench":
                        g.DrawEllipse(p, 8.2f, 2f, 5.6f, 5.6f); g.DrawLine(p, 8.9f, 7f, 3f, 13f); g.DrawLine(p, 2.6f, 13.4f, 3.6f, 14.2f); break;
                    case "activity":
                        g.DrawLines(p, new PointF[] { new PointF(1.5f, 8), new PointF(4.5f, 8), new PointF(6.5f, 3.5f), new PointF(9.5f, 12.5f), new PointF(11.5f, 8), new PointF(14.5f, 8) }); break;
                    case "keyboard":
                        g.DrawPath(p, Theme.Round(new Rectangle(1, 3, 14, 10), 2));
                        for (int i = 0; i < 4; i++) g.FillEllipse(b, 3.4f + i * 2.6f, 6.1f, 1.4f, 1.4f);
                        g.DrawLine(p, 5, 10, 11, 10); break;
                    case "phone":
                        g.DrawPath(p, Theme.Round(new Rectangle(4, 1, 8, 14), 2)); g.DrawLine(p, 7, 12.5f, 9, 12.5f); break;
                    case "settings":
                        g.DrawEllipse(p, 5.6f, 5.6f, 4.8f, 4.8f); g.DrawEllipse(p, 3.2f, 3.2f, 9.6f, 9.6f);
                        for (int i = 0; i < 8; i++)
                        {
                            double a = i * Math.PI / 4; float c0 = (float)Math.Cos(a), s0 = (float)Math.Sin(a);
                            g.DrawLine(p, 8 + c0 * 4.8f, 8 + s0 * 4.8f, 8 + c0 * 7f, 8 + s0 * 7f);
                        }
                        break;
                    case "heart":
                        {
                            using (GraphicsPath hp = new GraphicsPath())
                            {
                                hp.AddBezier(8, 14, 1, 9, 2, 3, 8, 6); hp.AddBezier(8, 6, 14, 3, 15, 9, 8, 14);
                                g.FillPath(b, hp);
                            }
                            break;
                        }
                    case "home":
                        g.DrawLines(p, new PointF[] { new PointF(1.5f, 8), new PointF(8, 2), new PointF(14.5f, 8) });
                        g.DrawLines(p, new PointF[] { new PointF(3.5f, 6.5f), new PointF(3.5f, 14), new PointF(12.5f, 14), new PointF(12.5f, 6.5f) });
                        g.DrawLines(p, new PointF[] { new PointF(6.5f, 14), new PointF(6.5f, 10), new PointF(9.5f, 10), new PointF(9.5f, 14) }); break;
                    case "search":
                        g.DrawEllipse(p, 2, 2, 8.5f, 8.5f); g.DrawLine(p, 9.6f, 9.6f, 14, 14); break;
                    case "arrow-up":
                        g.DrawLine(p, 8, 13, 8, 3); g.DrawLine(p, 4, 7, 8, 3); g.DrawLine(p, 12, 7, 8, 3); break;
                    case "arrow-down":
                        g.DrawLine(p, 8, 3, 8, 13); g.DrawLine(p, 4, 9, 8, 13); g.DrawLine(p, 12, 9, 8, 13); break;
                    case "chevron-right":
                        g.DrawLines(p, new PointF[] { new PointF(6, 3.5f), new PointF(10.5f, 8), new PointF(6, 12.5f) }); break;
                    case "check":
                        g.DrawLines(p, new PointF[] { new PointF(3, 8.5f), new PointF(6.5f, 12), new PointF(13, 4.5f) }); break;
                    case "chart":
                        g.DrawLine(p, 2, 14, 14, 14); g.DrawLine(p, 4, 14, 4, 9); g.DrawLine(p, 8, 14, 8, 4); g.DrawLine(p, 12, 14, 12, 7); break;
                    case "windows":
                        g.DrawRectangle(p, 2, 2, 5.2f, 5.2f); g.DrawRectangle(p, 8.8f, 2, 5.2f, 5.2f);
                        g.DrawRectangle(p, 2, 8.8f, 5.2f, 5.2f); g.DrawRectangle(p, 8.8f, 8.8f, 5.2f, 5.2f); break;
                    case "wifi":
                        g.DrawArc(p, 1.5f, 4, 13, 13, 225, 90); g.DrawArc(p, 4.2f, 6.7f, 7.6f, 7.6f, 225, 90);
                        g.FillEllipse(b, 7, 12, 2, 2); break;
                }
            }
            g.Restore(st);
        }
    }}
