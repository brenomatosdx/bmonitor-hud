using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PCMonitor
{
    // Aba Rede no estilo novo: a conexao ao vivo (ping, variacao, perda, velocidade e o ping dos ultimos 2 minutos),
    // cartoes para as ferramentas e os ajustes do ping.
    public partial class SettingsForm
    {
        internal static List<int> FakePing;   // so para os prints de teste
        static string NetSpeed(double bytesPerSec)
        {
            double bits = bytesPerSec * 8;
            if (bits < 1000000) return (bits / 1000).ToString("0") + " Kb/s";
            if (bits < 1000000000) return (bits / 1000000).ToString("0.0") + " Mb/s";
            return (bits / 1000000000).ToString("0.00") + " Gb/s";
        }

        void BuildNet(Panel p)
        {
            TabStart(p);
            List<int> hist = FakePing ?? new List<int>();   // ping a cada segundo, ultimos 120 s (-1 = sem resposta, -2 = nao estava medindo)
            V2Head title = new V2Head(); title.Big = true; title.Text = Lang.T("Rede"); title.Meta = Lang.T("Ping, Wi-Fi, DNS e o que atrapalha a conexão"); p.Controls.Add(title);

            V2Card hero = new V2Card(); p.Controls.Add(hero);
            GamerButton doc = new GamerButton(); doc.Primary = true; doc.Text = Lang.T("Diagnóstico de rede"); hero.Controls.Add(doc);
            doc.Click += delegate { hud.OpenNetDoctor(); };
            jgTips = jgTips ?? new ToolTip();
            jgTips.SetToolTip(doc, Lang.T("Descobre se o problema está no Wi-Fi, no roteador, no provedor, no DNS ou no servidor do jogo."));
            hero.Draw = delegate(Graphics g)
            {
                int w = hero.Width;
                Sampler m = null; try { m = hud.Mon; } catch { }
                V2.T(g, Lang.T("Sua conexão agora"), Fonts.SansSemi(10.5f), Theme.Text, 24, 22);
                string tgt = m == null || string.IsNullOrEmpty(m.PingTarget) ? "" : (m.PingIsGame ? Lang.T("servidor do jogo") + " " + m.PingTarget : Lang.T("medindo até") + " " + m.PingTarget);
                V2.T(g, tgt, Fonts.Sans(8.5f), Theme.Muted, w / 3, 24, w - w / 3 - 24, 20, V2.One | TextFormatFlags.Right);
                bool has = m != null && m.PingMs >= 0;
                string[] v = { has ? m.PingMs.ToString() : "--", has && m.PingAvg >= 0 ? m.PingJitter.ToString() : "--", has ? m.PingLoss + "%" : "--", m != null ? NetSpeed(m.NetDown) : "--", m != null ? NetSpeed(m.NetUp) : "--" };
                string[] c = { Lang.T("ping (ms)"), Lang.T("variação (ms)"), Lang.T("perda"), Lang.T("download"), Lang.T("upload") };
                int x = 24;
                for (int i = 0; i < 5; i++)
                {
                    Color vc = Theme.Text;
                    if (i == 0 && has && m.PingMs >= 100) vc = Theme.Warn;
                    if (i == 2 && has && m.PingLoss > 0) vc = Theme.Warn;
                    Font fv = i < 3 ? Fonts.MonoSemi(17f) : Fonts.MonoSemi(12f);
                    V2.T(g, v[i], fv, vc, x, i < 3 ? 52 : 58);
                    V2.T(g, c[i], Fonts.Sans(8.5f), Theme.Dim, x, 86);
                    x += Math.Max(V2.W(v[i], fv), V2.W(c[i], Fonts.Sans(8.5f))) + 32;
                }
                // ping dos ultimos 2 minutos
                Rectangle ch = new Rectangle(70, 128, w - 94, 92);
                int mx = 50; foreach (int h in hist) mx = Math.Max(mx, h);
                int step = mx > 200 ? 100 : (mx > 100 ? 50 : 25), top = (int)Math.Ceiling(mx / (double)step) * step;
                Font fm = Fonts.Mono(7.5f);
                using (Pen gp = new Pen(Theme.Line))
                    for (int gv = 0; gv <= top; gv += step)
                    {
                        float yy = ch.Bottom - gv * ch.Height / (float)top; g.DrawLine(gp, ch.X, yy, ch.Right, yy);
                        V2.T(g, gv + " ms", fm, Theme.Muted, 20, (int)yy - 7, 44, 14, V2.One | TextFormatFlags.Right);
                    }
                V2.T(g, Lang.T("2 min atrás"), fm, Theme.Muted, ch.X, ch.Bottom + 6);
                V2.T(g, Lang.T("agora"), fm, Theme.Muted, ch.Right - 60, ch.Bottom + 6, 60, 14, V2.One | TextFormatFlags.Right);
                int valid = 0; foreach (int h in hist) if (h >= 0) valid++;
                if (valid < 2) { V2.T(g, Lang.T("Sem medições de ping agora"), Fonts.Sans(8.5f), Theme.Muted, ch.X + 8, ch.Y + 8, 300, 18, V2.One); return; }
                float dx = ch.Width / 119f; float x0 = ch.Right - (hist.Count - 1) * dx;
                SmoothingMode om = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
                using (Pen lp = new Pen(Theme.Accent, 1.6f))
                {
                    lp.LineJoin = LineJoin.Round;
                    List<PointF> seg = new List<PointF>();
                    for (int i = 0; i <= hist.Count; i++)
                    {
                        if (i < hist.Count && hist[i] >= 0) { seg.Add(new PointF(x0 + i * dx, ch.Bottom - hist[i] * ch.Height / (float)top)); continue; }
                        if (seg.Count > 1) g.DrawLines(lp, seg.ToArray());
                        if (i < hist.Count && hist[i] == -1) using (Brush lb = new SolidBrush(Color.FromArgb(60, Theme.Danger))) g.FillRectangle(lb, x0 + i * dx - dx / 2, ch.Y, Math.Max(2, dx), ch.Height);   // sem resposta
                        seg.Clear();
                    }
                }
                g.SmoothingMode = om;
            };

            // ---------- ferramentas ----------
            V2Head h1 = new V2Head(); h1.Text = Lang.T("Internet e Wi-Fi"); p.Controls.Add(h1);
            V2Card[] r1 = {
                LinkTile(p, "search", Lang.T("Diagnóstico de rede"), delegate { return Lang.T("Wi-Fi, roteador, provedor, DNS ou o jogo?"); }, delegate { hud.OpenNetDoctor(); }),
                LinkTile(p, "wifi", Lang.T("Wi-Fi e internet"), delegate { return Lang.T("Sinal, canal, ping e velocidade"); }, delegate { new WifiForm().Show(); }),
                LinkTile(p, "settings", Lang.T("Rede e DNS"), delegate { return Lang.T("Usa o DNS mais rápido e limpa o cache"); }, delegate { new NetForm().Show(); }) };

            // ---------- ping ----------
            V2Head h2 = new V2Head(); h2.Text = "Ping"; p.Controls.Add(h2);
            V2Card pc = new V2Card(); p.Controls.Add(pc);
            CheckBox pg = Chk(pc, Lang.T("Medir o ping até o servidor do jogo"), 20, 18, 400, 24, delegate { return AppSettings.PingGame; }, delegate(bool v) { AppSettings.PingGame = v; }, false);
            jgTips.SetToolTip(pg, Lang.T("Vale para o jogo da lista ou com o Modo Gamer ligado. O programa descobre o servidor pelo tráfego de rede do jogo em foco e mede o ping até ele. Sem jogo, mede até o endereço escolhido logo abaixo."));
            TextBox pingBox = new TextBox(); pingBox.BorderStyle = BorderStyle.None; pingBox.BackColor = Theme.Input; pingBox.ForeColor = Theme.Text; pingBox.Font = Fonts.Mono(9.5f); pingBox.Text = AppSettings.PingHost; pingBox.MaxLength = 64; pc.Controls.Add(pingBox);
            pingBox.TextChanged += delegate { string h = pingBox.Text.Trim(); AppSettings.PingHost = (h.Length == 0 || h.IndexOf(' ') >= 0) ? "1.1.1.1" : h; };
            refreshers.Add(delegate { pingBox.Text = AppSettings.PingHost; });
            pingBox.GotFocus += delegate { pc.Invalidate(); }; pingBox.LostFocus += delegate { pc.Invalidate(); };
            pc.Draw = delegate(Graphics g)
            {
                using (Pen pn = new Pen(Theme.Line)) g.DrawLine(pn, 20, 60, pc.Width - 20, 60);
                V2.Box(g, new Rectangle(pingBox.Left - 10, pingBox.Top - 8, pingBox.Width + 20, pingBox.Height + 16), 8, Theme.Input, pingBox.Focused ? Theme.Accent : Theme.Line2);
                V2.T(g, Lang.T("Sem jogo, medir até (IP ou endereço)"), Fonts.Sans(9f), Theme.Text, 20, 72, pc.Width - 280, 32, V2.One | TextFormatFlags.VerticalCenter);
            };

            Action relayout = delegate
            {
                p.SuspendLayout();
                int w = p.ClientSize.Width - 2 * JX, sy = p.AutoScrollPosition.Y, y = 24;
                title.SetBounds(JX, y + sy, w, 52); y += 64;
                hero.SetBounds(JX, y + sy, w, 312);
                doc.SetBounds(24, 252, Math.Max(170, V2.W(doc.Text, Fonts.Sans(9.5f)) + 40), 36);
                y += hero.Height + 32;
                h1.SetBounds(JX, y + sy, w, 24); y += 36;
                RowOf(r1, JX, y + sy, w, 84); y += 84 + 32;
                h2.SetBounds(JX, y + sy, w, 24); y += 36;
                pc.SetBounds(JX, y + sy, w, 116); pg.SetBounds(20, 18, w - 40, 24);
                pingBox.SetBounds(w - 30 - 200, 80, 200, 20);
                y += 116 + 32;
                p.AutoScrollMinSize = new Size(0, y);
                p.ResumeLayout();
            };
            int lastW = -1;
            p.Resize += delegate { if (p.ClientSize.Width != lastW && p.ClientSize.Width > 300) { lastW = p.ClientSize.Width; relayout(); } };
            p.VisibleChanged += delegate { if (p.Visible) relayout(); };
            relayout();

            // mede desde que a janela abre, para o grafico ja ter historia quando a aba aparece
            System.Windows.Forms.Timer live = new System.Windows.Forms.Timer(); live.Interval = 1000;
            live.Tick += delegate
            {
                int v = -2; try { v = string.IsNullOrEmpty(hud.Mon.PingTarget) ? -2 : hud.Mon.PingMs; } catch { }
                hist.Add(v); if (hist.Count > 120) hist.RemoveAt(0);
                if (p.Visible) hero.Invalidate();
            };
            live.Start(); FormClosed += delegate { live.Stop(); live.Dispose(); };
        }
    }
}
