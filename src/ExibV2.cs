using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace PCMonitor
{
    // Aba Exibicao no estilo novo: pontos de partida, a tabela do que aparece na barra compacta e no HUD,
    // a ordem dentro de cada grupo e o formato.
    public partial class SettingsForm
    {
        // ordem de GPU e CPU: tres etiquetas com setas para trocar de lugar
        V2Paint OrderPills(Control parent, Func<string> get, Action<string> set)
        {
            V2Paint op = new V2Paint(); op.Cursor = Cursors.Hand; parent.Controls.Add(op);
            const int PW2 = 132, GAP = 10;
            Func<int, Rectangle> pill = delegate(int i) { return new Rectangle(i * (PW2 + GAP), 0, PW2, op.Height - 1); };
            op.Draw = delegate(Graphics g)
            {
                string o = get();
                for (int i = 0; i < 3; i++)
                {
                    Rectangle r = pill(i);
                    V2.Box(g, r, 8, Theme.Input, Theme.Line2);
                    string name = o[i] == 'U' ? Lang.T("Uso") : (o[i] == 'T' ? Lang.T("Temp.") : "Watts");
                    V2.T(g, (i + 1).ToString(), Fonts.Mono(8f), Theme.Muted, r.X + 28, r.Y, 14, r.Height, V2.One | TextFormatFlags.VerticalCenter);
                    V2.T(g, name, Fonts.Sans(9f), Theme.Text, r.X + 42, r.Y, r.Width - 70, r.Height, V2.One | TextFormatFlags.VerticalCenter);
                    Color la = i > 0 ? Theme.Dim : Color.FromArgb(50, Theme.Dim), ra = i < 2 ? Theme.Dim : Color.FromArgb(50, Theme.Dim);
                    V2.T(g, "‹", Fonts.SansSemi(12f), la, r.X + 6, r.Y - 1, 18, r.Height, V2.One | TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
                    V2.T(g, "›", Fonts.SansSemi(12f), ra, r.Right - 24, r.Y - 1, 18, r.Height, V2.One | TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
                }
            };
            op.MouseClick += delegate(object s, MouseEventArgs e)
            {
                for (int i = 0; i < 3; i++)
                {
                    Rectangle r = pill(i);
                    int j = -1;
                    if (e.X >= r.X && e.X < r.X + 26 && i > 0) j = i - 1;
                    else if (e.X > r.Right - 26 && e.X <= r.Right && i < 2) j = i + 1;
                    if (j < 0) continue;
                    char[] c = get().ToCharArray(); char t = c[i]; c[i] = c[j]; c[j] = t; set(new string(c)); op.Invalidate(); return;
                }
            };
            refreshers.Add(delegate { op.Invalidate(); });
            op.Width = 3 * PW2 + 2 * GAP + 1;
            return op;
        }

        void BuildBar(Panel p)
        {
            TabStart(p);
            jgTips = jgTips ?? new ToolTip();
            V2Head title = new V2Head(); title.Big = true; title.Text = Lang.T("Exibição"); title.Meta = Lang.T("O que aparece na barra compacta e no HUD completo"); p.Controls.Add(title);

            // ---------- pontos de partida ----------
            V2Head h0 = new V2Head(); h0.Text = Lang.T("Pontos de partida"); h0.Meta = Lang.T("depois ajuste item por item"); p.Controls.Add(h0);
            string[] pn = { Lang.T("Só FPS"), Lang.T("Completo"), Lang.T("Para live") };
            string[] pd = { Lang.T("Só o FPS na barra, HUD sem seções"), Lang.T("Tudo na barra e no HUD"), Lang.T("FPS, CPU e GPU na barra, HUD enxuto") };
            string[] pi = { "gamepad", "chart", "monitor" };
            int[] pbar = { 1, 2047, 1 | 2 | 16 }, phide = { 127, 0, 122 };
            List<V2Card> presets = new List<V2Card>();
            for (int i = 0; i < 3; i++)
            {
                int k = i;
                V2Card c = new V2Card(); c.Clickable = true; c.Cursor = Cursors.Hand; p.Controls.Add(c); presets.Add(c);
                c.Draw = delegate(Graphics g)
                {
                    bool cur = AppSettings.BarMask == pbar[k] && AppSettings.HideMask == phide[k];
                    if (cur) V2.Box(g, new Rectangle(0, 0, c.Width - 1, c.Height - 1), 12, Color.Empty, Theme.Accent);
                    V2.IconBox(g, pi[k], 18, 21);
                    V2.T(g, pn[k], Fonts.SansSemi(9.5f), Theme.Text, 60, 18, c.Width - 80, 20, V2.One);
                    V2.T(g, pd[k], Fonts.Sans(8.5f), Theme.Dim, 60, 40, c.Width - 76, 34, V2.Para | TextFormatFlags.EndEllipsis);
                };
                c.Click += delegate { AppSettings.BarMask = pbar[k]; AppSettings.HideMask = phide[k]; foreach (Action a in refreshers) a(); hud.ApplySettings(); };
                refreshers.Add(delegate { c.Invalidate(); });
            }

            // ---------- o que mostrar ----------
            V2Head h1 = new V2Head(); h1.Text = Lang.T("O que mostrar"); h1.Meta = Lang.T("a barra compacta ajusta a largura sozinha"); p.Controls.Add(h1);
            V2Card tbl = new V2Card(); p.Controls.Add(tbl);
            List<string> rowNames = new List<string>();
            List<List<V2Chip>> rowChips = new List<List<V2Chip>>();
            List<CheckBox> rowHud = new List<CheckBox>();
            Action<string, int[], string[], int> row = delegate(string name, int[] barBits, string[] barTexts, int hudBit)
            {
                rowNames.Add(name);
                List<V2Chip> chips = new List<V2Chip>();
                for (int i = 0; i < barBits.Length; i++)
                {
                    int bit = barBits[i];
                    V2Chip ch = new V2Chip(); ch.Text = barTexts[i]; tbl.Controls.Add(ch); chips.Add(ch);
                    ch.Get = delegate { return (AppSettings.BarMask & bit) != 0; };
                    ch.Set = delegate(bool v) { if (v) AppSettings.BarMask |= bit; else AppSettings.BarMask &= ~bit; hud.ApplySettings(); foreach (V2Card c in presets) c.Invalidate(); };
                    refreshers.Add(delegate { ch.Invalidate(); });
                }
                rowChips.Add(chips);
                CheckBox hc = null;
                if (hudBit > 0)
                {
                    int hb = hudBit;
                    hc = Chk(tbl, Lang.T("mostrar"), 0, 0, 110, 24,
                        delegate { return (AppSettings.HideMask & hb) == 0; },
                        delegate(bool v) { if (v) AppSettings.HideMask &= ~hb; else AppSettings.HideMask |= hb; }, true);
                    hc.CheckedChanged += delegate { foreach (V2Card c in presets) c.Invalidate(); };
                }
                rowHud.Add(hc);
            };
            string use = Lang.T("uso"), temp = Lang.T("temp."), watts = Lang.T("watts");
            row("FPS", new int[] { 1 }, new string[] { "FPS" }, 128);
            row("CPU", new int[] { 16, 32, 256 }, new string[] { use, temp, watts }, 1);
            row("GPU", new int[] { 2, 4, 8 }, new string[] { use, temp, watts }, 4);
            row(Lang.T("Memória RAM"), new int[] { 64 }, new string[] { Lang.T("uso") }, 2);
            row(Lang.T("Rede"), new int[] { 128, 512 }, new string[] { Lang.T("download/upload"), "ping" }, 16);
            row(Lang.T("Gargalo (o que limita)"), new int[] { 1024 }, new string[] { Lang.T("mostrar") }, 0);
            row(Lang.T("Temperaturas"), new int[0], new string[0], 32);
            row(Lang.T("Armazenamento"), new int[0], new string[0], 8);
            row(Lang.T("Maiores processos"), new int[0], new string[0], 64);
            jgTips.SetToolTip(rowChips[1][2], Lang.T("O consumo da CPU (watts) precisa do driver de sensores (aba Sensores)."));
            const int RH = 48, TH = 40;
            Func<int> colBar = delegate { return Math.Max(190, tbl.Width / 4); };
            Func<int> colHud = delegate { return tbl.Width - 20 - 120; };
            tbl.Draw = delegate(Graphics g)
            {
                Font hf = Fonts.Sans(8.5f);
                V2.T(g, Lang.T("Item"), hf, Theme.Muted, 20, 14);
                V2.T(g, Lang.T("Barra compacta"), hf, Theme.Muted, colBar(), 14);
                V2.T(g, Lang.T("HUD completo"), hf, Theme.Muted, colHud(), 14);
                for (int i = 0; i < rowNames.Count; i++)
                {
                    int ry = TH + i * RH;
                    using (Pen pn2 = new Pen(Theme.Line)) g.DrawLine(pn2, 20, ry, tbl.Width - 20, ry);
                    V2.T(g, rowNames[i], Fonts.Sans(9f), Theme.Text, 20, ry, colBar() - 36, RH, V2.One | TextFormatFlags.VerticalCenter);
                    if (rowChips[i].Count == 0) V2.T(g, "—", Fonts.Sans(9f), Theme.Muted, colBar(), ry, 40, RH, V2.One | TextFormatFlags.VerticalCenter);
                    if (rowHud[i] == null) V2.T(g, Lang.T("sempre"), Fonts.Sans(9f), Theme.Dim, colHud(), ry, 110, RH, V2.One | TextFormatFlags.VerticalCenter);
                }
            };

            // ---------- ordem ----------
            V2Head h2 = new V2Head(); h2.Text = Lang.T("Ordem dentro de cada grupo"); h2.Meta = Lang.T("use as setas para trocar a posição"); p.Controls.Add(h2);
            V2Card ord = new V2Card(); p.Controls.Add(ord);
            V2Paint og = OrderPills(ord, delegate { return AppSettings.GpuOrder; }, delegate(string v) { AppSettings.GpuOrder = v; });
            V2Paint oc = OrderPills(ord, delegate { return AppSettings.CpuOrder; }, delegate(string v) { AppSettings.CpuOrder = v; });
            ord.Draw = delegate(Graphics g)
            {
                V2.T(g, "GPU", Fonts.MonoSemi(9f), Theme.Dim, 20, 18, 60, 36, V2.One | TextFormatFlags.VerticalCenter);
                using (Pen pn2 = new Pen(Theme.Line)) g.DrawLine(pn2, 20, 64, ord.Width - 20, 64);
                V2.T(g, "CPU", Fonts.MonoSemi(9f), Theme.Dim, 20, 74, 60, 36, V2.One | TextFormatFlags.VerticalCenter);
            };

            // ---------- formato ----------
            V2Head h3 = new V2Head(); h3.Text = Lang.T("Formato e privacidade"); p.Controls.Add(h3);
            V2Card fm = new V2Card(); p.Controls.Add(fm);
            CheckBox st = Chk(fm, Lang.T("Modo streamer: esconder o IP do servidor e o QR code do celular"), 20, 14, 400, 24, delegate { return AppSettings.Streamer; }, delegate(bool v) { AppSettings.Streamer = v; if (phoneRefresh != null) phoneRefresh(); }, true);
            jgTips.SetToolTip(st, Lang.T("Para transmitir ou gravar sem mostrar endereços de rede: o IP do servidor do jogo aparece como pontinhos no HUD e nos relatórios, e o QR code e o endereço do painel no celular ficam escondidos."));
            CheckBox ff = Chk(fm, Lang.T("Temperaturas em °F"), 20, 66, 230, 24, delegate { return AppSettings.Fahrenheit; }, delegate(bool v) { AppSettings.Fahrenheit = v; }, true);
            CheckBox ck = Chk(fm, Lang.T("Mostrar o relógio"), 20, 118, 230, 24, delegate { return AppSettings.ShowClock; }, delegate(bool v) { AppSettings.ShowClock = v; }, true);
            fm.Draw = delegate(Graphics g) { using (Pen pn2 = new Pen(Theme.Line)) { g.DrawLine(pn2, 20, 52, fm.Width - 20, 52); g.DrawLine(pn2, 20, 104, fm.Width - 20, 104); } };

            Action relayout = delegate
            {
                p.SuspendLayout();
                int w = p.ClientSize.Width - 2 * JX, sy = p.AutoScrollPosition.Y, y = 24;
                title.SetBounds(JX, y + sy, w, 52); y += 76;
                h0.SetBounds(JX, y + sy, w, 24); y += 36;
                RowOf(presets.ToArray(), JX, y + sy, w, 84); y += 84 + 32;

                h1.SetBounds(JX, y + sy, w, 24); y += 36;
                tbl.SetBounds(JX, y + sy, w, TH + rowNames.Count * RH + 4);
                for (int i = 0; i < rowNames.Count; i++)
                {
                    int ry = TH + i * RH, x = colBar();
                    foreach (V2Chip ch in rowChips[i]) { int cw = ch.PrefWidth(); ch.SetBounds(x, ry + 8, cw, 32); x += cw + 8; }
                    if (rowHud[i] != null) rowHud[i].SetBounds(colHud(), ry + 12, 120, 24);
                }
                y += tbl.Height + 32;

                h2.SetBounds(JX, y + sy, w, 24); y += 36;
                ord.SetBounds(JX, y + sy, w, 128);
                og.SetBounds(80, 18, og.Width, 36); oc.SetBounds(80, 74, oc.Width, 36);
                y += 128 + 32;

                h3.SetBounds(JX, y + sy, w, 24); y += 36;
                fm.SetBounds(JX, y + sy, w, 156); st.Width = ff.Width = ck.Width = w - 40;
                y += 156 + 32;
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
