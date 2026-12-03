using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PCMonitor
{
    // Bloco da tela Inicio: nome, valor e o historico curto em linha
    public class HomeTile : Control
    {
        public string Caption = "", Value = "--";
        public List<float> Hist = new List<float>();
        public float Max = 100;

        public HomeTile() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); }

        public void Push(float v, string text)
        {
            Value = text;
            if (v >= 0) { Hist.Add(v); while (Hist.Count > 60) Hist.RemoveAt(0); }
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Panel);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath p = Theme.Round(new Rectangle(0, 0, Width - 1, Height - 1), 10))
            {
                using (Brush b = new SolidBrush(Theme.Panel2)) g.FillPath(b, p);
                using (Pen pn = new Pen(Theme.Line)) g.DrawPath(pn, p);
            }
            TextRenderer.DrawText(g, Caption, Fonts.Sans(8.5f), new Point(12, 10), Theme.Dim, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, Value, Fonts.MonoSemi(15f), new Point(11, 28), Value == "--" ? Theme.Muted : Theme.Text, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            if (Hist.Count > 1)
            {
                float mx = Max; if (mx <= 0) { foreach (float f in Hist) mx = Math.Max(mx, f); mx = Math.Max(1, mx * 1.15f); }
                Telemetry.Sparkline(g, new RectangleF(12, Height - 24, Width - 24, 14), Hist, mx, Theme.Accent);
            }
        }
    }

    // Comando da busca rapida (Ctrl+K)
    public class PaletteCmd
    {
        public string Title = "", Where = ""; public Action Run; public string Key = "";
        public PaletteCmd(string title, string where, Action run) { Title = title ?? ""; Where = where ?? ""; Run = run; }
    }

    // Janela sem borda com uma caixa de busca e a lista de comandos filtrada
    public class CommandPalette : Form
    {
        readonly List<PaletteCmd> all; List<PaletteCmd> shown = new List<PaletteCmd>();
        TextBox box; ListBox list; Label hint;
        public static Func<string, string> Normalize;

        public CommandPalette(List<PaletteCmd> cmds)
        {
            all = cmds ?? new List<PaletteCmd>();
            foreach (PaletteCmd c in all) c.Key = N(c.Title + " " + c.Where);
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; KeyPreview = true;
            BackColor = Theme.Line2; Padding = new Padding(1);
            Size = new Size(520, 392);

            Panel inner = new Panel(); inner.Dock = DockStyle.Fill; inner.BackColor = Theme.Panel; Controls.Add(inner);
            box = new TextBox(); box.SetBounds(40, 14, 466, 26); box.BorderStyle = BorderStyle.None; box.Font = Fonts.Sans(11f);
            box.BackColor = Theme.Panel; box.ForeColor = Theme.Text; inner.Controls.Add(box);
            Label sep = new Label(); sep.SetBounds(0, 46, 518, 1); sep.BackColor = Theme.Line; inner.Controls.Add(sep);
            inner.Paint += delegate(object s, PaintEventArgs e) { Glyph.Draw(e.Graphics, "search", 14, 16, 16, Theme.Dim); };

            list = new ListBox(); list.SetBounds(8, 54, 502, 300); list.BorderStyle = BorderStyle.None; list.IntegralHeight = false;
            list.DrawMode = DrawMode.OwnerDrawFixed; list.ItemHeight = 34; list.BackColor = Theme.Panel;
            list.DrawItem += DrawRow;
            list.MouseClick += delegate { RunSel(); };
            inner.Controls.Add(list);

            hint = new Label(); hint.SetBounds(12, 360, 494, 22); hint.ForeColor = Theme.Muted; hint.Font = Fonts.Sans(8.5f);
            hint.Text = Lang.T("Enter abre  ·  ↑↓ escolhe  ·  Esc fecha"); inner.Controls.Add(hint);

            box.TextChanged += delegate { Filter(); };
            KeyDown += OnKeys;
            Deactivate += delegate { if (!IsDisposed) Close(); };
            Shown += delegate { box.Focus(); };
            Filter();
        }

        static string N(string s) { return Normalize != null ? Normalize(s) : (s ?? "").ToLowerInvariant(); }

        void Filter()
        {
            string[] words = N(box.Text.Trim()).Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            shown = new List<PaletteCmd>();
            List<PaletteCmd> rest = new List<PaletteCmd>();
            foreach (PaletteCmd c in all)
            {
                bool ok = true; foreach (string w in words) if (!c.Key.Contains(w)) { ok = false; break; }
                if (!ok) continue;
                // o titulo comecando com a busca vem primeiro
                if (words.Length > 0 && N(c.Title).StartsWith(words[0])) shown.Add(c); else rest.Add(c);
            }
            shown.AddRange(rest);
            list.BeginUpdate(); list.Items.Clear();
            foreach (PaletteCmd c in shown) list.Items.Add(c.Title);
            list.EndUpdate();
            if (list.Items.Count > 0) list.SelectedIndex = 0;
            hint.Text = shown.Count == 0 ? Lang.T("Nada encontrado") : Lang.T("Enter abre  ·  ↑↓ escolhe  ·  Esc fecha");
        }

        void DrawRow(object s, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= shown.Count) return;
            PaletteCmd c = shown[e.Index];
            bool sel = (e.State & DrawItemState.Selected) != 0;
            Graphics g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Brush bg = new SolidBrush(Theme.Panel)) g.FillRectangle(bg, e.Bounds);
            if (sel)
                using (GraphicsPath p = Theme.Round(new Rectangle(e.Bounds.X, e.Bounds.Y + 1, e.Bounds.Width - 1, e.Bounds.Height - 3), 6))
                using (Brush b = new SolidBrush(Theme.Input)) g.FillPath(b, p);
            Size ws = TextRenderer.MeasureText(g, c.Where, Fonts.Sans(8.5f), Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            int ww = Math.Min(ws.Width, 180);
            Rectangle tr = new Rectangle(e.Bounds.X + 12, e.Bounds.Y, e.Bounds.Width - 36 - ww, e.Bounds.Height);
            TextRenderer.DrawText(g, c.Title, Fonts.Sans(9.5f), tr, sel ? Theme.Text : Theme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            Rectangle wr = new Rectangle(e.Bounds.Right - 12 - ww, e.Bounds.Y, ww, e.Bounds.Height);
            TextRenderer.DrawText(g, c.Where, Fonts.Sans(8.5f), wr, sel ? Theme.Accent : Theme.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }

        void OnKeys(object s, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) { Close(); e.Handled = true; }
            else if (e.KeyCode == Keys.Enter) { RunSel(); e.Handled = true; e.SuppressKeyPress = true; }
            else if (e.KeyCode == Keys.Down && list.Items.Count > 0) { list.SelectedIndex = Math.Min(list.Items.Count - 1, list.SelectedIndex + 1); e.Handled = true; }
            else if (e.KeyCode == Keys.Up && list.Items.Count > 0) { list.SelectedIndex = Math.Max(0, list.SelectedIndex - 1); e.Handled = true; }
        }

        void RunSel()
        {
            int i = list.SelectedIndex; if (i < 0 || i >= shown.Count) return;
            Action a = shown[i].Run;
            Close();
            if (a != null) { try { a(); } catch (Exception ex) { Log.Write("Comando: " + ex.Message); } }
        }

        // centraliza perto do topo da janela dona
        public void ShowOver(Form owner)
        {
            Rectangle r = owner.Bounds;
            Location = new Point(r.X + (r.Width - Width) / 2, r.Y + 90);
            Show(owner);
        }
    }
}
