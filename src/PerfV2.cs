using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace PCMonitor
{
    // Aba Desempenho no estilo novo: resumo dos ultimos 7 dias com grafico por dia, os jogos mais jogados
    // e cartoes para relatorios, testes e a ficha do PC.
    public partial class SettingsForm
    {
        internal static List<SessionInfo> FakeSessions;   // so para os prints de teste
        // cartao de atalho: icone, titulo, descricao curta e seta; o cartao inteiro abre a ferramenta
        V2Card LinkTile(Panel p, string icon, string title, Func<string> desc, Action act)
        {
            V2Card c = new V2Card(); c.Clickable = true; c.Text = title; p.Controls.Add(c);
            c.Draw = delegate(Graphics g)
            {
                V2.IconBox(g, icon, 18, (c.Height - 30) / 2);
                V2.T(g, title, Fonts.SansSemi(9.5f), Theme.Text, 60, 18, c.Width - 96, 20, V2.One);
                V2.T(g, desc(), Fonts.Sans(8.5f), Theme.Dim, 60, 40, c.Width - 96, 34, V2.Para | TextFormatFlags.EndEllipsis);
                V2.Icon(g, "chev", c.Width - 32, (c.Height - 14) / 2, 14, Theme.Muted);
            };
            c.Click += delegate { try { act(); } catch (Exception ex) { Log.Write("Ajustes: " + ex.Message); } };
            return c;
        }

        // linha de cartoes de mesma altura, dividindo a largura
        static void RowOf(Control[] cs, int x, int y, int w, int h)
        {
            int n = cs.Length, cw = (w - (n - 1) * JGap) / n;
            for (int i = 0; i < n; i++) cs[i].SetBounds(x + i * (cw + JGap), y, i == n - 1 ? w - (n - 1) * (cw + JGap) : cw, h);
        }

        void BuildPerf(Panel p)
        {
            TabStart(p);
            List<SessionInfo> ss = new List<SessionInfo>();
            try { ss = FakeSessions ?? SessionStore.Load(); } catch { }
            DateTime today = DateTime.Today, from = today.AddDays(-6);
            double[] hours = new double[7]; int n7 = 0, st7 = 0; double fpsW = 0, secs7 = 0;
            Dictionary<string, double[]> byGame = new Dictionary<string, double[]>();   // jogo -> segundos, soma fps*seg
            SessionInfo last = null;
            foreach (SessionInfo s in ss)
            {
                if (last == null || s.Start > last.Start) last = s;
                if (s.Start.Date < from || s.Start.Date > today) continue;
                n7++; st7 += s.Stutters; hours[(s.Start.Date - from).Days] += s.Seconds / 3600.0;
                secs7 += s.Seconds; fpsW += s.AvgFps * (double)s.Seconds;
                string k = (s.Name ?? "").ToLowerInvariant(); double[] a;
                if (!byGame.TryGetValue(k, out a)) { a = new double[2]; byGame[k] = a; }
                a[0] += s.Seconds; a[1] += s.AvgFps * (double)s.Seconds;
            }
            List<KeyValuePair<string, double[]>> top = new List<KeyValuePair<string, double[]>>(byGame);
            top.Sort(delegate(KeyValuePair<string, double[]> a, KeyValuePair<string, double[]> b) { return b.Value[0].CompareTo(a.Value[0]); });
            string[] dn = { Lang.T("dom"), Lang.T("seg"), Lang.T("ter"), Lang.T("qua"), Lang.T("qui"), Lang.T("sex"), Lang.T("sáb") };

            V2Head title = new V2Head(); title.Big = true; title.Text = Lang.T("Desempenho"); title.Meta = Lang.T("Suas partidas, testes e a ficha do PC"); p.Controls.Add(title);

            // ---------- resumo da semana ----------
            V2Card hero = new V2Card(); p.Controls.Add(hero);
            GamerButton rep = new GamerButton(); rep.Primary = true; rep.Text = Lang.T("Relatórios das partidas"); hero.Controls.Add(rep);
            rep.Click += delegate { hud.OpenReports(); };
            jgTips = jgTips ?? new ToolTip();
            jgTips.SetToolTip(rep, Lang.T("Todas as partidas gravadas: gráfico de FPS, o que limitou, comparação e recomendações."));
            hero.Draw = delegate(Graphics g)
            {
                int w = hero.Width, split = top.Count > 0 ? (int)(w * 0.6) : w;
                V2.T(g, Lang.T("Últimos 7 dias"), Fonts.SansSemi(10.5f), Theme.Text, 24, 22);
                if (n7 == 0)
                {
                    string msg = ss.Count == 0 ? Lang.T("Jogue uma partida com o app aberto: o resumo da semana aparece aqui.")
                        : string.Format(Lang.T("Nenhuma partida nesta semana. A última foi em {0}."), last.Start.ToString("d", System.Globalization.CultureInfo.CurrentCulture));
                    V2.T(g, msg, Fonts.Sans(9.5f), Theme.Dim, 24, 54, w - 48, 40, V2.Para);
                    return;
                }
                string[] v = { n7.ToString(), (secs7 / 3600.0).ToString(secs7 >= 36000 ? "0" : "0.0"), secs7 > 0 ? ((int)Math.Round(fpsW / secs7)).ToString() : "--", st7.ToString() };
                string[] c = { n7 == 1 ? Lang.T("partida") : Lang.T("partidas"), Lang.T("horas jogadas"), Lang.T("FPS médio"), Lang.T("travadas") };
                int x = 24;
                for (int i = 0; i < 4; i++)
                {
                    V2.T(g, v[i], Fonts.MonoSemi(17f), Theme.Text, x, 52);
                    V2.T(g, c[i], Fonts.Sans(8.5f), Theme.Dim, x, 86);
                    x += Math.Max(V2.W(v[i], Fonts.MonoSemi(17f)), V2.W(c[i], Fonts.Sans(8.5f))) + 32;
                }
                // horas por dia: hoje em verde, os outros em cinza
                Rectangle ch = new Rectangle(24, 124, split - 48 - (top.Count > 0 ? 8 : 0), 104);
                double mx = 0.5; foreach (double h in hours) mx = Math.Max(mx, h);
                int bw = Math.Min(36, (ch.Width - 6 * 10) / 7), gap = (ch.Width - 7 * bw) / 6;
                using (Pen gp = new Pen(Theme.Line)) g.DrawLine(gp, ch.X, ch.Bottom, ch.Right, ch.Bottom);
                Font fm = Fonts.Mono(7.5f);
                for (int i = 0; i < 7; i++)
                {
                    int bx = ch.X + i * (bw + gap); int bh = (int)Math.Round((ch.Height - 18) * hours[i] / mx);
                    if (hours[i] > 0) V2.Box(g, new Rectangle(bx, ch.Bottom - Math.Max(3, bh), bw, Math.Max(3, bh)), 3, i == 6 ? Theme.Accent : Theme.Line2, Color.Empty);
                    if (hours[i] > 0) V2.T(g, hours[i] < 1 ? ((int)Math.Round(hours[i] * 60)) + "m" : hours[i].ToString("0.#") + "h", fm, i == 6 ? Theme.Text : Theme.Muted, bx - 10, ch.Bottom - Math.Max(3, bh) - 16, bw + 20, 14, V2.One | TextFormatFlags.HorizontalCenter);
                    V2.T(g, i == 6 ? Lang.T("hoje") : dn[(int)from.AddDays(i).DayOfWeek], fm, i == 6 ? Theme.Text : Theme.Muted, bx - 10, ch.Bottom + 6, bw + 20, 14, V2.One | TextFormatFlags.HorizontalCenter);
                }
                if (top.Count == 0) return;
                // mais jogados
                int lx = split + 16, lw = w - lx - 24;
                using (Pen pn = new Pen(Theme.Line)) g.DrawLine(pn, split, 24, split, 244);
                V2.T(g, Lang.T("Mais jogados"), Fonts.Sans(9f), Theme.Dim, lx, 24, lw, 20, V2.One);
                double max0 = top[0].Value[0];
                for (int i = 0; i < Math.Min(4, top.Count); i++)
                {
                    int yy = 56 + i * 46; double[] a = top[i].Value;
                    V2.T(g, Cap(top[i].Key), Fonts.SansSemi(9f), Theme.Text, lx, yy, lw - 90, 18, V2.One);
                    V2.T(g, Dur((int)a[0]) + " · " + (int)Math.Round(a[1] / Math.Max(1, a[0])) + " FPS", Fonts.Mono(8f), Theme.Dim, lx + lw - 150, yy, 150, 18, V2.One | TextFormatFlags.Right);
                    V2.Box(g, new Rectangle(lx, yy + 24, lw, 4), 2, V2.Surface3, Color.Empty);
                    V2.Box(g, new Rectangle(lx, yy + 24, Math.Max(4, (int)(lw * a[0] / max0)), 4), 2, i == 0 ? Theme.Accent : Theme.Line2, Color.Empty);
                }
            };

            // ---------- analisar ----------
            V2Head anHead = new V2Head(); anHead.Text = Lang.T("Analisar"); p.Controls.Add(anHead);
            SessionInfo lastS = last;
            V2Card[] an = {
                LinkTile(p, "clock", Lang.T("Resumo do período"), delegate { return Lang.T("Semana ou mês, e o que mais limitou"); }, delegate { hud.OpenWeekly(); }),
                LinkTile(p, "chart", Lang.T("Tendência por jogo"), delegate { return Lang.T("Recordes e FPS ao longo das semanas"); }, delegate { hud.OpenTrend(); }),
                LinkTile(p, "search", Lang.T("Detetive de engasgos"), delegate { return lastS == null ? Lang.T("Quedas e travadas, com a causa") : string.Format(lastS.Stutters == 1 ? Lang.T("{0} travada na última partida") : Lang.T("{0} travadas na última partida"), lastS.Stutters); }, delegate { Detective.OpenLatest(this); }) };
            jgTips.SetToolTip(an[2], Lang.T("Cada queda de FPS, travada ou pico de ping da última partida, com a hora, a causa provável (programa, calor, memória, disco ou conexão) e o que fazer."));

            // ---------- medir o FPS ----------
            V2Head fpsHead = new V2Head(); fpsHead.Text = Lang.T("Medir o FPS"); p.Controls.Add(fpsHead);
            V2Card fps = new V2Card(); p.Controls.Add(fps);
            CheckBox stats = Chk(fps, Lang.T("Média e 1% low do FPS (últimos 5 minutos)"), 20, 20, 400, 24, delegate { return AppSettings.ShowFpsStats; }, delegate(bool v) { hud.SetFpsStats(v); }, false);
            jgTips.SetToolTip(stats, Lang.T("Sempre começa desligada quando o programa abre. Liga aqui, na bandeja ou pelo atalho (aba Geral) e conta os quadros dos últimos 5 minutos a partir do momento em que liga."));
            CheckBox weekly = Chk(fps, Lang.T("Aviso semanal na bandeja com o resumo das partidas"), 20, 76, 400, 24, delegate { return AppSettings.WeeklyNotice; }, delegate(bool v) { AppSettings.WeeklyNotice = v; }, false);
            fps.Draw = delegate(Graphics g) { using (Pen pn = new Pen(Theme.Line)) g.DrawLine(pn, 20, 60, fps.Width - 20, 60); };

            // ---------- testar ----------
            V2Head tHead = new V2Head(); tHead.Text = Lang.T("Testar"); p.Controls.Add(tHead);
            V2Card[] tests = {
                LinkTile(p, "activity", Lang.T("Modo benchmark"), delegate { return Lang.T("Grava um trecho para comparar antes e depois"); }, delegate { hud.OpenBenchmark(); }),
                LinkTile(p, "flame", Lang.T("Teste de estabilidade"), delegate { return Lang.T("CPU em 100%: temperatura e clock aguentam?"); }, delegate { hud.OpenStability(); }) };

            // ---------- ficha e suporte ----------
            V2Head fHead = new V2Head(); fHead.Text = Lang.T("Ficha e suporte"); p.Controls.Add(fHead);
            V2Card[] sup = {
                LinkTile(p, "doc", Lang.T("Ficha do PC"), delegate { return Lang.T("Imagem com peças, saúde e recordes"); }, delegate { ShareCards.Share(this, ShareCards.PcCard(), "ficha-do-pc"); }),
                LinkTile(p, "check", Lang.T("Estado do programa"), delegate { return Lang.T("De onde vem cada leitura; relatório de suporte"); }, delegate { hud.OpenSelfCheck(); }) };

            Action relayout = delegate
            {
                p.SuspendLayout();
                int w = p.ClientSize.Width - 2 * JX, sy = p.AutoScrollPosition.Y, y = 24;
                title.SetBounds(JX, y + sy, w, 52); y += 64;
                hero.SetBounds(JX, y + sy, w, n7 == 0 ? 172 : 324);
                rep.SetBounds(24, hero.Height - 60, Math.Max(180, V2.W(rep.Text, Fonts.Sans(9.5f)) + 40), 36);
                y += hero.Height + 32;
                anHead.SetBounds(JX, y + sy, w, 24); y += 36;
                RowOf(an, JX, y + sy, w, 84); y += 84 + 32;
                fpsHead.SetBounds(JX, y + sy, w, 24); y += 36;
                fps.SetBounds(JX, y + sy, w, 120); stats.SetBounds(20, 18, w - 40, 24); weekly.SetBounds(20, 78, w - 40, 24); y += 120 + 32;
                int half = (w - JGap) / 2;
                tHead.SetBounds(JX, y + sy, half, 24); fHead.SetBounds(JX + half + JGap, y + sy, w - half - JGap, 24); y += 36;
                if (w >= 900)
                {   // larga: testes e ficha lado a lado, dois cartoes em cada metade
                    RowOf(tests, JX, y + sy, half, 84); RowOf(sup, JX + half + JGap, y + sy, w - half - JGap, 84); y += 84 + 32;
                }
                else
                {
                    fHead.Visible = true;
                    RowOf(tests, JX, y + sy, w, 84);
                    tHead.Width = w; y += 84 + 32;
                    fHead.SetBounds(JX, y + sy, w, 24); y += 36;
                    RowOf(sup, JX, y + sy, w, 84); y += 84 + 32;
                }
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
