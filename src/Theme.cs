using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PCMonitor
{
    // Visual das janelas: neutros grafite, linhas finas, cantos arredondados e uma so cor de destaque (o verde do HUD),
    // usada com parcimonia: botao principal, item selecionado e caixa marcada.
    public static class Theme
    {
        public static readonly Color Bg = Color.FromArgb(17, 18, 21);
        public static readonly Color Header = Color.FromArgb(13, 14, 16);
        public static readonly Color Panel = Color.FromArgb(22, 23, 27);
        public static readonly Color Panel2 = Color.FromArgb(33, 35, 40);
        public static readonly Color Input = Color.FromArgb(15, 16, 19);
        public static readonly Color Line = Color.FromArgb(42, 44, 50);
        public static readonly Color Line2 = Color.FromArgb(66, 69, 77);
        public static readonly Color Lime = Color.FromArgb(140, 255, 0);
        public static readonly Color GameRed = Color.FromArgb(255, 45, 60);
        // Cor de destaque: verde-limão normalmente; vermelho enquanto o Modo Gamer está ligado.
        public static Color Accent { get { return GameMode.On ? GameRed : Lime; } }
        public static Color AccentHot { get { return GameMode.On ? Color.FromArgb(255, 95, 105) : Color.FromArgb(170, 255, 50); } }
        public static Color AccentDown { get { return GameMode.On ? Color.FromArgb(190, 25, 40) : Color.FromArgb(110, 210, 0); } }
        public static Color OnAccent { get { return GameMode.On ? Color.White : Color.FromArgb(8, 12, 4); } }
        public static readonly Color Accent2 = Color.FromArgb(0, 230, 255);
        public static readonly Color Text = Color.FromArgb(232, 234, 238);
        public static readonly Color Dim = Color.FromArgb(148, 152, 161);
        public static readonly Color Warn = Color.FromArgb(255, 170, 0);
        public static readonly Color Danger = Color.FromArgb(255, 70, 90);
        // cores de estado suaves (icones de ok / atencao nas janelas)
        public static readonly Color Good = Color.FromArgb(124, 204, 98);
        public static readonly Color Caution = Color.FromArgb(230, 172, 60);

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr hwnd, string subAppName, string subIdList);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        // Barra de título escura (Windows 10 20H1+ / 11); em versões antigas simplesmente não tem efeito.
        public static void DarkTitleBar(Form f)
        {
            EventHandler h = delegate
            {
                try
                {
                    int one = 1, cap = Header.R | (Header.G << 8) | (Header.B << 16), txt = Text.R | (Text.G << 8) | (Text.B << 16);
                    DwmSetWindowAttribute(f.Handle, 20, ref one, 4);    // modo escuro
                    DwmSetWindowAttribute(f.Handle, 35, ref cap, 4);    // cor da barra (Windows 11)
                    DwmSetWindowAttribute(f.Handle, 36, ref txt, 4);    // cor do texto da barra
                    UpdateBorder(f);
                }
                catch { }
            };
            if (f.IsHandleCreated) h(f, EventArgs.Empty); else f.HandleCreated += h;
        }

        // Borda da janela: linha neutra e discreta (o destaque fica so nos controles que importam).
        public static void UpdateBorder(Form f)
        {
            try
            {
                if (!f.IsHandleCreated) return;
                Color a = Line2;
                int brd = a.R | (a.G << 8) | (a.B << 16);
                DwmSetWindowAttribute(f.Handle, 34, ref brd, 4);
            }
            catch { }
        }

        // Retangulo de cantos arredondados (raio em pixels)
        public static GraphicsPath Round(Rectangle r, int rad)
        {
            GraphicsPath gp = new GraphicsPath();
            int d = Math.Max(1, Math.Min(rad * 2, Math.Min(r.Width, r.Height)));
            gp.AddArc(r.X, r.Y, d, d, 180, 90);
            gp.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            gp.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            gp.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            gp.CloseFigure();
            return gp;
        }

        // Preenche e contorna um retangulo arredondado (border = Color.Empty: sem contorno)
        public static void RoundBox(Graphics g, Rectangle r, int rad, Color fill, Color border)
        {
            SmoothingMode old = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath gp = Round(r, rad))
            {
                using (Brush b = new SolidBrush(fill)) g.FillPath(b, gp);
                if (border != Color.Empty) using (Pen p = new Pen(border)) g.DrawPath(p, gp);
            }
            g.SmoothingMode = old;
        }

        // Menu de contexto no tema das janelas
        public static void StyleMenu(ToolStrip m)
        {
            m.Renderer = new MenuRenderer();
            m.BackColor = Panel; m.ForeColor = Text;
        }

        // Barra de rolagem no tema escuro do Windows (10 1809+ / 11); em versoes antigas fica a padrao.
        public static void DarkScroll(Control c)
        {
            EventHandler h = delegate { try { SetWindowTheme(c.Handle, "DarkMode_Explorer", null); } catch { } };
            if (c.IsHandleCreated) h(c, EventArgs.Empty); else c.HandleCreated += h;
        }

        // Pinta recursivamente os controles padrão; os controles "Gamer*" se desenham sozinhos.
        public static void Apply(Control root)
        {
            Form form = root as Form;
            if (form != null) { form.BackColor = Bg; form.ForeColor = Text; DarkTitleBar(form); }
            foreach (Control c in root.Controls) ApplyTo(c);
        }

        static void ApplyTo(Control c)
        {
            if (c is TabPage) { c.BackColor = Panel; c.ForeColor = Text; }
            else if (c is Label)
            {
                Label l = (Label)c;
                if (l.ForeColor == SystemColors.ControlText) l.ForeColor = Text;
                if (l.BorderStyle != BorderStyle.None) { l.BackColor = Input; l.ForeColor = Text; }
            }
            else if (c is TextBox) { TextBox t = (TextBox)c; t.BackColor = Input; t.ForeColor = Text; t.BorderStyle = BorderStyle.FixedSingle; }
            else if (c is NumericUpDown) { NumericUpDown n = (NumericUpDown)c; n.BackColor = Input; n.ForeColor = Text; n.BorderStyle = BorderStyle.FixedSingle; }
            else if (c is TrackBar) { c.BackColor = Panel; }
            else if (c is ListView) StyleList((ListView)c);
            else if (c is GamerButton || c is ThemeCard || c is StatusIcon || c is GamerCheck || c is GamerTabControl || c is HeaderPanel || c is ThanksCard) { }
            else if (c is Button)
            {   // botão comum (ex.: amostras de cor): só o contorno
                Button b = (Button)c; b.FlatStyle = FlatStyle.Flat; b.FlatAppearance.BorderColor = Line2; b.FlatAppearance.BorderSize = 1;
            }
            else if (c is CheckBox) { c.ForeColor = Text; }
            else { c.BackColor = Panel; c.ForeColor = Text; }
            foreach (Control ch in c.Controls) ApplyTo(ch);
        }

        static void StyleList(ListView lv)
        {
            lv.BackColor = Input; lv.ForeColor = Text; lv.BorderStyle = BorderStyle.FixedSingle;
            lv.OwnerDraw = true; lv.GridLines = false;
            lv.DrawColumnHeader += delegate(object s, DrawListViewColumnHeaderEventArgs e)
            {
                using (Brush b = new SolidBrush(Panel2)) e.Graphics.FillRectangle(b, e.Bounds);
                using (Pen p = new Pen(Line2)) e.Graphics.DrawLine(p, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
                Rectangle r = new Rectangle(e.Bounds.X + 6, e.Bounds.Y, e.Bounds.Width - 8, e.Bounds.Height);
                TextRenderer.DrawText(e.Graphics, e.Header.Text, lv.Font, r, Text, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
            };
            lv.DrawItem += delegate(object s, DrawListViewItemEventArgs e) { if (lv.View != View.Details) e.DrawDefault = true; };
            lv.DrawSubItem += delegate(object s, DrawListViewSubItemEventArgs e)
            {
                bool sel = e.Item.Selected;
                using (Brush b = new SolidBrush(sel ? Panel2 : Input)) e.Graphics.FillRectangle(b, e.Bounds);
                int x = e.Bounds.X + 4;
                if (e.ColumnIndex == 0 && lv.CheckBoxes)
                {
                    Rectangle box = new Rectangle(e.Bounds.X + 4, e.Bounds.Y + (e.Bounds.Height - 14) / 2, 14, 14);
                    using (Pen p = new Pen(e.Item.Checked ? Accent : Line2)) e.Graphics.DrawRectangle(p, box);
                    if (e.Item.Checked) using (Brush b = new SolidBrush(Accent)) e.Graphics.FillRectangle(b, box.X + 3, box.Y + 3, 9, 9);
                    x = box.Right + 6;
                }
                Color fc = e.Item.ForeColor == SystemColors.WindowText ? Text : e.Item.ForeColor;
                TextRenderer.DrawText(e.Graphics, e.SubItem.Text, lv.Font, new Rectangle(x, e.Bounds.Y, e.Bounds.Right - x, e.Bounds.Height), fc,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            };
        }
    }

    // Botao de cantos arredondados. Primary = preenchido com a cor de destaque (o unico botao colorido da janela).
    public class GamerButton : Button
    {
        public bool Primary, Highlight;   // Highlight: resultado da busca nas configuracoes
        bool hot, down;
        static Font semi;

        public GamerButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Font = new Font("Segoe UI", 9);
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hot = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Panel);
            Color fill, border, text;
            if (!Enabled) { fill = Theme.Panel; border = Theme.Line; text = Theme.Line2; }
            else if (Primary) { fill = down ? Theme.AccentDown : (hot ? Theme.AccentHot : Theme.Accent); border = fill; text = Theme.OnAccent; }
            else { fill = down ? Theme.Line : (hot ? Color.FromArgb(40, 42, 48) : Theme.Panel2); border = hot ? Theme.Line2 : Theme.Line; text = Theme.Text; }
            if (Highlight && !Primary) { border = Theme.Accent; text = Theme.Accent; }
            if (Focused && ShowFocusCues && Enabled && !Primary) border = Theme.Dim;
            Theme.RoundBox(g, new Rectangle(0, 0, Width - 1, Height - 1), 6, fill, border);
            Font f = Font;
            if (Primary) { if (semi == null || semi.Size != Font.Size) semi = new Font("Segoe UI Semibold", Font.Size); f = semi; }
            TextRenderer.DrawText(g, Text, f, new Rectangle(0, 0, Width, Height), text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
    }

    // Caixa de selecao de cantos arredondados; marcada = preenchida com a cor de destaque.
    public class GamerCheck : CheckBox
    {
        bool hot; public bool Highlight;

        public GamerCheck()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Panel);
            int s = 16, x = 0, y = Math.Min(3, Math.Max(0, (Height - s) / 2));
            bool on = Checked && Enabled;
            Color border = !Enabled ? Theme.Line : (on ? Theme.Accent : (hot || Focused ? Theme.Dim : Theme.Line2));
            Theme.RoundBox(g, new Rectangle(x, y, s, s), 4, on ? Theme.Accent : Theme.Input, border);
            if (Checked)
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (Pen p = new Pen(Enabled ? Theme.OnAccent : Theme.Line2, 2f))
                {
                    p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                    g.DrawLines(p, new PointF[] { new PointF(x + 4f, y + 8.5f), new PointF(x + 7f, y + 11.5f), new PointF(x + 12.5f, y + 5f) });
                }
            }
            Color tc = Enabled ? Theme.Text : Theme.Line2;
            if (Highlight) tc = Theme.Accent;
            TextRenderer.DrawText(g, Text, Font, new Rectangle(s + 8, 0, Width - s - 8, Height), tc,
                TextFormatFlags.Left | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | (Height > 30 ? TextFormatFlags.Top : TextFormatFlags.VerticalCenter));
        }
    }

    // Abas retas: a ativa fica na cor do painel com um traco fino da cor de destaque embaixo do texto.
    public class GamerTabControl : TabControl
    {
        public GamerTabControl()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SizeMode = TabSizeMode.Fixed;
            ItemSize = new Size(76, 32);
            Font = new Font("Segoe UI", 9f);
            Cursor = Cursors.Hand;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Bg);
            int top = ItemSize.Height + 1;
            using (Pen p = new Pen(Theme.Line)) g.DrawRectangle(p, 0, top, Width - 1, Height - top - 1);
            for (int i = 0; i < TabCount; i++)
            {
                Rectangle r = GetTabRect(i);
                bool sel = i == SelectedIndex;
                if (sel)
                {
                    using (Brush b = new SolidBrush(Theme.Panel)) g.FillRectangle(b, r.Left, r.Top + 2, r.Width, r.Height);
                    using (Pen p = new Pen(Theme.Line)) { g.DrawLine(p, r.Left, r.Top + 2, r.Right - 1, r.Top + 2); g.DrawLine(p, r.Left, r.Top + 2, r.Left, top); g.DrawLine(p, r.Right - 1, r.Top + 2, r.Right - 1, top); }
                    using (Pen p = new Pen(Theme.Panel, 2f)) g.DrawLine(p, r.Left + 1, top, r.Right - 2, top);   // une a aba ao painel
                    using (Brush b = new SolidBrush(Theme.Accent)) g.FillRectangle(b, r.Left + 14, r.Bottom - 4, r.Width - 28, 2);
                }
                Rectangle tr = new Rectangle(r.Left + 3, r.Top + 2, r.Width - 6, r.Height - 4);
                TextRenderer.DrawText(g, TabPages[i].Text, Font, tr, sel ? Theme.Text : Theme.Dim, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            }
        }
    }

    // Cartao de agradecimento (aba Geral): cartao discreto com o texto do projeto e os creditos.
    public class ThanksCard : Control
    {
        public ThanksCard()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        // Segredo: 5 cliques seguidos (em ate 3 s) no nome do criador abrem o menu de temas especiais.
        public event Action<Point> SecretUnlocked;
        int secretClicks; DateTime secretFirst = DateTime.MinValue;
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            if (!new Rectangle(78, Height - 34, 110, 28).Contains(e.Location)) { secretClicks = 0; return; }
            DateTime now = DateTime.Now;
            if (secretClicks == 0 || (now - secretFirst).TotalSeconds > 3) { secretClicks = 0; secretFirst = now; }
            if (++secretClicks >= 5)
            {
                secretClicks = 0;
                if (SecretUnlocked != null) SecretUnlocked(e.Location);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Panel);
            Theme.RoundBox(g, new Rectangle(0, 0, Width - 1, Height - 1), 10, Theme.Input, Theme.Line);
            using (Font f = new Font("Segoe UI", 9f))
                TextRenderer.DrawText(g, Lang.T("Sobre o projeto"), f, new Point(20, 16), Theme.Dim, TextFormatFlags.NoPadding);
            using (Font f = new Font("Segoe UI Semibold", 12.5f))
                TextRenderer.DrawText(g, Lang.T("Obrigado por usar o BMonitor HUD"), f, new Point(19, 34), Theme.Text, TextFormatFlags.NoPadding);
            using (Font f = new Font("Segoe UI", 9f))
                TextRenderer.DrawText(g,
                    Lang.T("Feito para quem leva o jogo a s\u00E9rio: mais FPS, menos distra\u00E7\u00E3o e o seu PC sob controle. ") +
                    Lang.T("Cada pessoa que usa e indica ajuda este projeto a crescer e a ficar ainda melhor."),
                    f, new Rectangle(20, 64, Width - 40, Height - 104), Theme.Dim, TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.Left | TextFormatFlags.Top);
            // creditos do criador
            using (Pen p = new Pen(Theme.Line)) g.DrawLine(p, 20, Height - 36, Width - 20, Height - 36);
            using (Font f = new Font("Segoe UI", 9f))
                TextRenderer.DrawText(g, Lang.T("Criado por"), f, new Point(20, Height - 27), Theme.Dim, TextFormatFlags.NoPadding);
            using (Font f = new Font("Segoe UI Semibold", 9.5f))
                TextRenderer.DrawText(g, "Breno Matos", f, new Point(84, Height - 28), Theme.Text, TextFormatFlags.NoPadding);
            using (Font f = new Font("Segoe UI", 9f))
                TextRenderer.DrawText(g, "\u00A9 2026", f, new Rectangle(0, Height - 27, Width - 20, 20), Theme.Dim, TextFormatFlags.Right | TextFormatFlags.NoPadding);
        }
    }
    // Cartao de tema pronto: uma amostra do HUD com as cores do tema (rotulo, numero e as quatro cores de uso) e o nome embaixo.
    // O tema em uso fica com o contorno na cor de destaque.
    public class ThemeCard : Button
    {
        public int[] Rgb;             // baixo, medio, alto, critico, rotulos, fundo (r,g,b cada)
        public Func<bool> IsCurrent;
        bool hot;
        static Font fig, lab;

        public ThemeCard()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Font = new Font("Segoe UI", 9);
            ForeColor = Theme.Text;
            Cursor = Cursors.Hand;
        }

        Color C(int k) { return Color.FromArgb(Rgb[k * 3], Rgb[k * 3 + 1], Rgb[k * 3 + 2]); }
        protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Panel);
            if (fig == null) { fig = new Font("Consolas", 9f, FontStyle.Bold); lab = new Font("Consolas", 8f); }
            bool cur = IsCurrent != null && IsCurrent();
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            Theme.RoundBox(g, r, 8, hot ? Color.FromArgb(40, 42, 48) : Theme.Panel2, Color.Empty);
            // amostra do HUD no fundo do proprio tema
            Rectangle pv = new Rectangle(5, 5, Width - 11, Height - 32);
            Theme.RoundBox(g, pv, 5, C(5), Color.Empty);
            TextRenderer.DrawText(g, "CPU", lab, new Point(pv.X + 8, pv.Y + (pv.Height - 13) / 2), C(4), TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, "38%", fig, new Point(pv.X + 36, pv.Y + (pv.Height - 14) / 2), C(0), TextFormatFlags.NoPadding);
            int bw = 6, gap = 3, bx = pv.Right - 8 - 4 * bw - 3 * gap, bot = pv.Bottom - 7;
            for (int k = 0; k < 4; k++)
            {
                int bh = 5 + k * 3;
                using (SolidBrush b = new SolidBrush(C(k))) g.FillRectangle(b, bx + k * (bw + gap), bot - bh, bw, bh);
            }
            TextRenderer.DrawText(g, Text, Font, new Rectangle(10, Height - 26, Width - 20, 22), ForeColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            Color border = cur ? Theme.Accent : (Focused && ShowFocusCues ? Theme.Dim : (hot ? Theme.Line2 : Theme.Line));
            SmoothingMode old = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
            using (System.Drawing.Drawing2D.GraphicsPath gp = Theme.Round(r, 8))
            using (Pen p = new Pen(border, cur ? 1.6f : 1f)) g.DrawPath(p, gp);
            g.SmoothingMode = old;
        }
    }
    // Icone de estado em linha (traco 1.5): 0 = ok (circulo com check), 1 = atencao (triangulo com !), 2 = informacao (circulo com i).
    // As cores de estado sao suaves, para conviver com o resto da janela.
    public class StatusIcon : Control
    {
        public int Kind;
        public StatusIcon(int kind)
        {
            Kind = kind;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            Size = new Size(28, 28);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Panel);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color c = Kind == 0 ? Theme.Good : (Kind == 1 ? Theme.Caution : Theme.Dim);
            float x = 5, y = 5, s = 18;
            using (Pen p = new Pen(c, 1.5f))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                if (Kind == 1)
                {
                    g.DrawPolygon(p, new PointF[] { new PointF(x + s / 2, y + 1.5f), new PointF(x + s - 1, y + s - 2), new PointF(x + 1, y + s - 2) });
                    g.DrawLine(p, x + s / 2, y + 7, x + s / 2, y + 10.5f);
                    using (Brush b = new SolidBrush(c)) g.FillEllipse(b, x + s / 2 - 1.1f, y + 12.6f, 2.2f, 2.2f);
                }
                else
                {
                    g.DrawEllipse(p, x + 0.75f, y + 0.75f, s - 1.5f, s - 1.5f);
                    if (Kind == 0) g.DrawLines(p, new PointF[] { new PointF(x + 5.5f, y + 9.2f), new PointF(x + 8f, y + 11.8f), new PointF(x + 12.8f, y + 6.6f) });
                    else
                    {
                        g.DrawLine(p, x + s / 2, y + 8.2f, x + s / 2, y + 12.8f);
                        using (Brush b = new SolidBrush(c)) g.FillEllipse(b, x + s / 2 - 1.1f, y + 4.6f, 2.2f, 2.2f);
                    }
                }
            }
        }
    }

    // Menus (bandeja, clique direito): fundo grafite, item sob o mouse um tom acima, separador em linha fina.
    public class MenuColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground { get { return Theme.Panel; } }
        public override Color ImageMarginGradientBegin { get { return Theme.Panel; } }
        public override Color ImageMarginGradientMiddle { get { return Theme.Panel; } }
        public override Color ImageMarginGradientEnd { get { return Theme.Panel; } }
        public override Color MenuBorder { get { return Theme.Line2; } }
        public override Color MenuItemBorder { get { return Theme.Panel2; } }
        public override Color MenuItemSelected { get { return Theme.Panel2; } }
        public override Color MenuItemSelectedGradientBegin { get { return Theme.Panel2; } }
        public override Color MenuItemSelectedGradientEnd { get { return Theme.Panel2; } }
        public override Color MenuItemPressedGradientBegin { get { return Theme.Panel2; } }
        public override Color MenuItemPressedGradientEnd { get { return Theme.Panel2; } }
        public override Color SeparatorDark { get { return Theme.Line; } }
        public override Color SeparatorLight { get { return Theme.Line; } }
        public override Color CheckBackground { get { return Theme.Panel2; } }
        public override Color CheckSelectedBackground { get { return Theme.Panel2; } }
        public override Color CheckPressedBackground { get { return Theme.Panel2; } }
        public override Color ButtonSelectedBorder { get { return Theme.Panel2; } }
    }

    public class MenuRenderer : ToolStripProfessionalRenderer
    {
        public MenuRenderer() : base(new MenuColors()) { RoundedEdges = false; }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? Theme.Text : Theme.Line2;
            base.OnRenderItemText(e);
        }
        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e) { e.ArrowColor = Theme.Dim; base.OnRenderArrow(e); }
        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            Graphics g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = e.ImageRectangle; float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
            using (Pen p = new Pen(Theme.Accent, 1.8f))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                g.DrawLines(p, new PointF[] { new PointF(cx - 4.5f, cy), new PointF(cx - 1.5f, cy + 3f), new PointF(cx + 4.5f, cy - 3.5f) });
            }
        }
    }

    // Temas secretos (easter egg): paleta propria, titulo com o apelido e nome em marca d'agua no topo do HUD.
    public static class SecretThemes
    {
        static string Nick(string id) { return id == "proprayer" ? "ProPrayer" : (id == "fatality" ? "Fatality" : ""); }

        // rgb: baixo, medio, alto, critico, rotulos, fundo
        static readonly int[] Prayer = { 255,140,0,    255,106,0,    255,200,30,   255,45,60,   235,185,135,  28,13,4 };
        static readonly int[] Fatal  = { 255,60,70,    255,35,55,    255,150,40,   255,255,255, 205,140,140,  14,5,8 };
        static readonly int[] Normal = { 140,255,0,    0,230,255,    255,170,0,    255,60,80,   140,155,175,  16,20,28 };

        public static void Apply(string id)
        {
            int[] c = id == "proprayer" ? Prayer : (id == "fatality" ? Fatal : Normal);
            for (int k = 0; k < 5; k++) AppSettings.Colors[k] = Color.FromArgb(k == 4 ? 180 : 255, c[k * 3], c[k * 3 + 1], c[k * 3 + 2]);
            AppSettings.Colors[6] = Color.FromArgb(235, c[15], c[16], c[17]);
            AppSettings.SingleColor = false;
            AppSettings.SecretTheme = id;
            AppSettings.HudTitle = id.Length == 0 ? "BMONITOR" : Nick(id).ToUpperInvariant();
            AppSettings.Save();
        }

        static Font mascotName, mascotHeart;

        // Homenagem (so no tema ProPrayer): uma garotinha de maria-chiquinha, o nome "Malau" discreto e um coracao. Devolve a largura usada.
        public static float PaintMascot(Graphics g, float x, float y)
        {
            if (AppSettings.SecretTheme != "proprayer") return 0;
            if (mascotName == null) { mascotName = new Font("Segoe UI", 7.5f, FontStyle.Italic); mascotHeart = new Font("Segoe UI Symbol", 7.5f); }
            SmoothingMode old = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Brush skin = new SolidBrush(Color.FromArgb(255, 226, 190)), hair = new SolidBrush(Color.FromArgb(120, 66, 24)),
                   dress = new SolidBrush(Color.FromArgb(255, 140, 0)), bow = new SolidBrush(Color.FromArgb(255, 105, 160)))
            {
                g.FillEllipse(hair, x + 0.5f, y + 3.5f, 3.6f, 3.6f);        // maria-chiquinhas
                g.FillEllipse(hair, x + 9.9f, y + 3.5f, 3.6f, 3.6f);
                g.FillEllipse(hair, x + 3.2f, y + 0.8f, 7.6f, 6.4f);        // cabelo
                g.FillEllipse(skin, x + 3.9f, y + 2.6f, 6.2f, 5.6f);        // rosto
                g.FillEllipse(bow, x + 0.2f, y + 2.6f, 2.4f, 2.0f);         // lacinhos
                g.FillEllipse(bow, x + 11.4f, y + 2.6f, 2.4f, 2.0f);
                g.FillPolygon(dress, new PointF[] { new PointF(x + 5.2f, y + 8.6f), new PointF(x + 8.8f, y + 8.6f), new PointF(x + 12, y + 15.5f), new PointF(x + 2, y + 15.5f) });
                g.FillRectangle(skin, x + 5.4f, y + 15.3f, 1.4f, 1.6f);     // perninhas
                g.FillRectangle(skin, x + 7.2f, y + 15.3f, 1.4f, 1.6f);
            }
            float tx = x + 15.5f;
            using (Brush nb = new SolidBrush(Color.FromArgb(190, 255, 175, 90)), hb = new SolidBrush(Color.FromArgb(255, 255, 90, 120)))
            {
                g.DrawString("Malau", mascotName, nb, tx, y + 1.5f);
                float w = g.MeasureString("Malau", mascotName).Width - 4;
                g.DrawString("♥", mascotHeart, hb, tx + w, y + 1f);
                g.SmoothingMode = old;
                return 15.5f + w + g.MeasureString("♥", mascotHeart).Width - 2;
            }
        }

        public static void PaintWatermark(Graphics g, float w, float h, bool compact)
        {
            string id = AppSettings.SecretTheme;
            if (id.Length == 0) return;
            bool pr = id == "proprayer";
            string text = pr ? "ProPrayer" : "FATALITY";
            Color c = pr ? Color.FromArgb(52, 255, 120, 0) : Color.FromArgb(52, 255, 40, 55);
            float clipH = compact ? h : Math.Min(h, 70);
            float px = compact ? h * 0.92f : 42f;
            if (compact) c = Color.FromArgb(c.A * 3 / 4, c);
            GraphicsState st = g.Save();
            try
            {
                g.SetClip(new RectangleF(2, 2, w - 4, clipH - 3));
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                using (Font f = new Font(pr ? "Segoe UI Black" : "Impact", px, pr ? FontStyle.Bold | FontStyle.Italic : FontStyle.Regular, GraphicsUnit.Pixel))
                using (Brush b = new SolidBrush(c))
                using (StringFormat sf = new StringFormat(StringFormat.GenericTypographic))
                {
                    sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center;
                    sf.FormatFlags |= StringFormatFlags.NoWrap;
                    g.DrawString(text, f, b, new RectangleF(0, 0, w, clipH), sf);
                }
            }
            finally { g.Restore(st); }
        }
    }
    // Cabecalho das janelas: a marca (duas faixas inclinadas), nome do produto, titulo e versao.
    public class HeaderPanel : Control
    {
        public string Title = "Configura\u00E7\u00F5es", Sub = "BMonitor HUD", RightText = "";

        public HeaderPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Header);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int h = Height;
            // marca: faixa larga na cor de destaque e faixa estreita neutra
            using (Brush b = new SolidBrush(Theme.Accent)) g.FillPolygon(b, new Point[] { new Point(28, 18), new Point(38, 18), new Point(30, h - 18), new Point(20, h - 18) });
            using (Brush b = new SolidBrush(Theme.Line2)) g.FillPolygon(b, new Point[] { new Point(42, 18), new Point(46, 18), new Point(38, h - 18), new Point(34, h - 18) });
            using (Font f = new Font("Segoe UI", 8.5f))
                TextRenderer.DrawText(g, Sub, f, new Point(60, 12), Theme.Dim, TextFormatFlags.NoPadding);
            using (Font f = new Font("Segoe UI Semibold", 14f))
                TextRenderer.DrawText(g, Title, f, new Point(59, 28), Theme.Text, TextFormatFlags.NoPadding);
            if (RightText.Length > 0)
                using (Font f = new Font("Consolas", 9.5f))
                    TextRenderer.DrawText(g, RightText, f, new Rectangle(0, 0, Width - 20, h), Theme.Dim, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            g.SmoothingMode = SmoothingMode.None;
            using (Pen p = new Pen(Theme.Line)) g.DrawLine(p, 0, h - 1, Width, h - 1);
        }
    }
}
