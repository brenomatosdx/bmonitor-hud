using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace PCMonitor
{
    // Aba Aparencia no estilo novo: previa do HUD com as cores de agora, nome e tamanho,
    // temas prontos, cores, transparencia e posicao.
    public partial class SettingsForm
    {
        void BuildVisual(Panel p)
        {
            TabStart(p);
            jgTips = jgTips ?? new ToolTip();
            List<Action> lay = new List<Action>();
            V2Head title = new V2Head(); title.Big = true; title.Text = Lang.T("Aparência"); title.Meta = Lang.T("Cores, tamanho e transparência do HUD"); p.Controls.Add(title);

            // ---------- previa ----------
            V2Card hero = new V2Card(); p.Controls.Add(hero); themeCards.Add(hero);
            TextBox name = new TextBox(); name.BorderStyle = BorderStyle.None; name.BackColor = Theme.Input; name.ForeColor = Theme.Text; name.Font = Fonts.Sans(9.5f);
            name.MaxLength = 18; name.Text = AppSettings.HudTitle; hero.Controls.Add(name);
            name.TextChanged += delegate { AppSettings.HudTitle = name.Text.Trim().Length == 0 ? "BMONITOR" : name.Text.Trim(); hud.ApplySettings(); hero.Invalidate(); };
            name.GotFocus += delegate { hero.Invalidate(); }; name.LostFocus += delegate { hero.Invalidate(); };
            refreshers.Add(delegate { if (name.Text != AppSettings.HudTitle) name.Text = AppSettings.HudTitle; });
            V2Slider zt = new V2Slider(); zt.Min = 80; zt.Max = 150; zt.Value = Math.Max(80, Math.Min(150, AppSettings.Zoom)); hero.Controls.Add(zt);
            zt.ValueChanged += delegate { AppSettings.Zoom = zt.Value; hud.ApplySettings(); hero.Invalidate(); };
            V2Slider bzt = new V2Slider(); bzt.Min = 80; bzt.Max = 180; bzt.Value = Math.Max(80, Math.Min(180, AppSettings.BarZoom)); hero.Controls.Add(bzt);
            bzt.ValueChanged += delegate { AppSettings.BarZoom = bzt.Value; hud.ApplySettings(); hero.Invalidate(); };
            refreshers.Add(delegate { zt.Value = Math.Max(80, Math.Min(150, AppSettings.Zoom)); bzt.Value = Math.Max(80, Math.Min(180, AppSettings.BarZoom)); zt.Invalidate(); bzt.Invalidate(); hero.Invalidate(); });
            const int PW = 300;
            hero.Draw = delegate(Graphics g)
            {
                // fundo "da tela" para a transparencia aparecer
                Rectangle desk = new Rectangle(20, 20, PW, hero.Height - 58);
                using (System.Drawing.Drawing2D.LinearGradientBrush lb = new System.Drawing.Drawing2D.LinearGradientBrush(desk, Color.FromArgb(44, 52, 62), Color.FromArgb(24, 28, 34), 60f))
                using (System.Drawing.Drawing2D.GraphicsPath gp = Theme.Round(desk, 10)) g.FillPath(lb, gp);
                Color[] c = AppSettings.Colors;
                Color bg = Color.FromArgb(Math.Max(0, Math.Min(255, AppSettings.OpacityFull * 255 / 100)), c[6]);
                Rectangle hb = new Rectangle(desk.X + 24, desk.Y + 20, desk.Width - 48, desk.Height - 40);
                V2.Box(g, hb, 8, bg, Color.FromArgb(30, 255, 255, 255));
                V2.T(g, AppSettings.HudTitle, Fonts.MonoSemi(8.5f), c[4], hb.X + 14, hb.Y + 10, hb.Width - 28, 16, V2.One);
                string[] lab = { "CPU", "GPU", "RAM", "TEMP" }; string[] val = { "24%", "61%", "82%", "92°" }; int[] pct = { 24, 61, 82, 92 };
                for (int i = 0; i < 4; i++)
                {
                    int ry = hb.Y + 36 + i * 26;
                    Color vc = AppSettings.SingleColor ? c[5] : c[i];
                    V2.T(g, lab[i], Fonts.Mono(8.5f), c[4], hb.X + 14, ry);
                    V2.T(g, val[i], Fonts.MonoSemi(10.5f), vc, hb.X + 60, ry - 2);
                    int bx = hb.X + 120, bw = hb.Right - 14 - bx;
                    V2.Box(g, new Rectangle(bx, ry + 5, bw, 4), 2, Color.FromArgb(40, 255, 255, 255), Color.Empty);
                    V2.Box(g, new Rectangle(bx, ry + 5, Math.Max(4, bw * pct[i] / 100), 4), 2, vc, Color.Empty);
                }
                int x = PW + 48, w = hero.Width - x - 24;
                V2.T(g, Lang.T("Prévia com as suas cores"), Fonts.Sans(8.5f), Theme.Muted, 20, hero.Height - 30, PW, 16, V2.One);
                V2.T(g, Lang.T("Nome no topo do HUD"), Fonts.Sans(9f), Theme.Text, x, 24);
                V2.Box(g, new Rectangle(name.Left - 10, name.Top - 8, name.Width + 20, name.Height + 16), 8, Theme.Input, name.Focused ? Theme.Accent : Theme.Line2);
                V2.T(g, Lang.T("Tamanho do HUD completo"), Fonts.Sans(9f), Theme.Text, x, 104);
                V2.T(g, zt.Value + "%", Fonts.MonoSemi(9f), Theme.Dim, x, 104, w, 18, V2.One | TextFormatFlags.Right);
                V2.T(g, Lang.T("Tamanho da barra compacta"), Fonts.Sans(9f), Theme.Text, x, 166);
                V2.T(g, bzt.Value + "%", Fonts.MonoSemi(9f), Theme.Dim, x, 166, w, 18, V2.One | TextFormatFlags.Right);
            };
            lay.Add(delegate
            {
                int x = PW + 48, w = hero.Width - x - 24;
                name.SetBounds(x + 10, 58, Math.Min(260, w) - 20, 20);
                zt.SetBounds(x - 8, 128, w + 16, 24);
                bzt.SetBounds(x - 8, 190, w + 16, 24);
            });

            // ---------- temas prontos ----------
            V2Head h1 = new V2Head(); h1.Text = Lang.T("Temas prontos"); h1.Meta = Lang.T("os três últimos são para daltonismo e alto contraste"); p.Controls.Add(h1);
            List<ThemeCard> cards = new List<ThemeCard>();
            for (int i = 0; i < PresetNames.Length; i++)
            {
                int idx = i;
                ThemeCard b = new ThemeCard(); b.Text = PresetNames[i]; b.Rgb = PresetRgb[i];
                b.IsCurrent = delegate { return IsPreset(idx); };
                b.Click += delegate { ApplyPreset(idx); hero.Invalidate(); };
                themeCards.Add(b); refreshers.Add(delegate { b.Invalidate(); });
                p.Controls.Add(b); cards.Add(b);
            }

            // ---------- cores ----------
            V2Head h2 = new V2Head(); h2.Text = Lang.T("Cores"); h2.Meta = Lang.T("clique numa cor para trocar"); p.Controls.Add(h2);
            V2Card col = new V2Card(); p.Controls.Add(col);
            string[] names = { Lang.T("Uso baixo"), Lang.T("Uso médio"), Lang.T("Uso alto (alerta)"), Lang.T("Uso crítico"), Lang.T("Rótulos (CPU, GPU, RAM...)"), Lang.T("Cor do fundo do HUD") };
            int[] slots = { 0, 1, 2, 3, 4, 6 };
            for (int i = 0; i < names.Length; i++) ColorRowAdd(col, names[i], slots[i], 0, 0, 100, 40);
            List<Control> rowsC = new List<Control>();
            foreach (Control k in col.Controls) rowsC.Add(k);
            CheckBox one = Chk(col, Lang.T("Usar uma única cor nos números"), 20, 0, 300, 24,
                delegate { return AppSettings.SingleColor; }, delegate(bool v) { AppSettings.SingleColor = v; }, true);
            one.CheckedChanged += delegate { foreach (Control k in themeCards) k.Invalidate(); };
            ColorRowAdd(col, Lang.T("Cor única (todos os números)"), 5, 0, 0, 100, 40);
            Control singleRow = col.Controls[col.Controls.Count - 1];
            col.Draw = delegate(Graphics g) { using (Pen pn = new Pen(Theme.Line)) g.DrawLine(pn, 20, one.Top - 14, col.Width - 20, one.Top - 14); };
            lay.Add(delegate
            {
                int w = col.Width - 40, cw = (w - 12) / 2;
                for (int i = 0; i < rowsC.Count; i++) rowsC[i].SetBounds(20 + (i % 2) * (cw + 12), 20 + (i / 2) * 52, cw, 40);
                int yy = 20 + ((rowsC.Count + 1) / 2) * 52 + 16;
                one.SetBounds(20, yy + 8, cw, 24);
                singleRow.SetBounds(20 + cw + 12, yy, cw, 40);
                col.Height = yy + 40 + 20;
            });

            // ---------- transparencia ----------
            V2Head h3 = new V2Head(); h3.Text = Lang.T("Transparência"); p.Controls.Add(h3);
            V2Card tr = new V2Card(); p.Controls.Add(tr);
            string[] tn = { Lang.T("Janela completa"), Lang.T("Fundo da barra compacta"), Lang.T("Números da barra compacta") };
            Func<int>[] tg = { delegate { return AppSettings.OpacityFull; }, delegate { return AppSettings.OpacityBar; }, delegate { return AppSettings.OpacityBarText; } };
            Action<int>[] ts = { delegate(int v) { AppSettings.OpacityFull = v; }, delegate(int v) { AppSettings.OpacityBar = v; }, delegate(int v) { AppSettings.OpacityBarText = v; } };
            int[] tmin = { 20, 0, 20 };
            V2Slider[] sl = new V2Slider[3];
            for (int i = 0; i < 3; i++)
            {
                int k = i;
                V2Slider s = new V2Slider(); s.Min = tmin[i]; s.Max = 100; s.Value = Math.Max(tmin[i], Math.Min(100, tg[i]())); tr.Controls.Add(s); sl[i] = s;
                s.ValueChanged += delegate { ts[k](s.Value); hud.ApplySettings(); tr.Invalidate(); hero.Invalidate(); };
                refreshers.Add(delegate { s.Value = Math.Max(tmin[k], Math.Min(100, tg[k]())); s.Invalidate(); tr.Invalidate(); });
            }
            jgTips.SetToolTip(tr, Lang.T("Quanto menor, mais dá para ver através do HUD."));
            tr.Draw = delegate(Graphics g)
            {
                for (int i = 0; i < 3; i++)
                {
                    int ry = 8 + i * 52;
                    if (i > 0) using (Pen pn = new Pen(Theme.Line)) g.DrawLine(pn, 20, ry, tr.Width - 20, ry);
                    V2.T(g, tn[i], Fonts.Sans(9f), Theme.Text, 20, ry + 8, sl[i].Left - 30, 36, V2.One | TextFormatFlags.VerticalCenter);
                    V2.T(g, sl[i].Value + "%", Fonts.MonoSemi(9f), Theme.Dim, tr.Width - 70, ry + 8, 50, 36, V2.One | TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
                }
            };
            lay.Add(delegate
            {
                int sx = Math.Max(240, tr.Width / 3);
                for (int i = 0; i < 3; i++) sl[i].SetBounds(sx, 8 + i * 52 + 14, tr.Width - sx - 90, 24);
                tr.Height = 8 + 3 * 52 + 4;
            });

            // ---------- posicao ----------
            V2Head h4 = new V2Head(); h4.Text = Lang.T("Posição e comportamento"); p.Controls.Add(h4);
            V2Card pos = new V2Card(); p.Controls.Add(pos);
            CheckBox lk = Chk(pos, Lang.T("Travar a posição do HUD"), 20, 14, 400, 24,
                delegate { return AppSettings.LockPos; }, delegate(bool v) { AppSettings.LockPos = v; hud.OnLockChanged(); }, false);
            jgTips.SetToolTip(lk, Lang.T("Não pode ser arrastado nem redimensionado, e a barra compacta deixa de receber cliques. Para destravar, use o ícone da bandeja."));
            CheckBox tn2 = Chk(pos, Lang.T("Mostrar a temperatura da placa de vídeo no ícone da bandeja"), 20, 66, 500, 24,
                delegate { return Prefs.On("tray_num"); }, delegate(bool v) { Prefs.Set("tray_num", v); }, false);
            pos.Draw = delegate(Graphics g) { using (Pen pn = new Pen(Theme.Line)) g.DrawLine(pn, 20, 52, pos.Width - 20, 52); };

            Action relayout = delegate
            {
                p.SuspendLayout();
                int w = p.ClientSize.Width - 2 * JX, sy = p.AutoScrollPosition.Y, y = 24;
                title.SetBounds(JX, y + sy, w, 52); y += 64;
                hero.SetBounds(JX, y + sy, w, 256); y += 256 + 32;
                h1.SetBounds(JX, y + sy, w, 24); y += 36;
                int n = Math.Max(2, (w + 12) / 172), cw = (w - (n - 1) * 12) / n;
                for (int i = 0; i < cards.Count; i++) cards[i].SetBounds(JX + (i % n) * (cw + 12), y + sy + (i / n) * 80, cw, 68);
                y += ((cards.Count + n - 1) / n) * 80 + 20;
                h2.SetBounds(JX, y + sy, w, 24); y += 36;
                col.SetBounds(JX, y + sy, w, col.Height);
                tr.SetBounds(JX, 0, w, tr.Height); pos.Width = w; tn2.Width = lk.Width = w - 40;
                foreach (Action a in lay) a();
                col.Top = y + sy; y += col.Height + 32;
                h3.SetBounds(JX, y + sy, w, 24); y += 36;
                tr.Top = y + sy; y += tr.Height + 32;
                h4.SetBounds(JX, y + sy, w, 24); y += 36;
                pos.SetBounds(JX, y + sy, w, 104); y += 104 + 32;
                p.AutoScrollMinSize = new Size(0, y);
                p.ResumeLayout();
            };
            int lastW = -1;
            p.Resize += delegate { if (p.ClientSize.Width != lastW && p.ClientSize.Width > 300) { lastW = p.ClientSize.Width; relayout(); } };
            p.VisibleChanged += delegate { if (p.Visible) relayout(); };
            relayout();
        }
    }
}
