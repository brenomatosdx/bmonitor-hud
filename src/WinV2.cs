using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace PCMonitor
{
    // Aba Windows no estilo novo: como o Windows esta agora (disco, tempo ligado, temporarios, memoria)
    // e cartoes para deixar leve, corrigir e cuidar.
    public partial class SettingsForm
    {
        [DllImport("kernel32.dll")] static extern ulong GetTickCount64();

        static long FolderSize(string dir, DateTime until)
        {
            long t = 0;
            try
            {
                Stack<string> st = new Stack<string>(); st.Push(dir);
                while (st.Count > 0 && DateTime.Now < until)
                {
                    string d = st.Pop();
                    try { foreach (string f in Directory.GetFiles(d)) { try { t += new FileInfo(f).Length; } catch { } } } catch { }
                    try { foreach (string s in Directory.GetDirectories(d)) st.Push(s); } catch { }
                }
            }
            catch { }
            return t;
        }

        static string Gb(double bytes) { double g = bytes / 1073741824.0; return g >= 100 ? g.ToString("0") : g.ToString("0.0"); }

        void BuildWin(Panel p)
        {
            TabStart(p);
            V2Head title = new V2Head(); title.Big = true; title.Text = Lang.T("Windows"); title.Meta = Lang.T("Deixar o sistema leve, corrigir e cuidar"); p.Controls.Add(title);

            // ---------- como esta agora ----------
            long tempBytes = -1;
            V2Card hero = new V2Card(); p.Controls.Add(hero);
            GamerButton light = new GamerButton(); light.Primary = true; light.Text = Lang.T("Abrir o Modo leve"); hero.Controls.Add(light);
            light.Click += delegate { new LightForm().Show(); };
            GamerButton fix = new GamerButton(); fix.Text = Lang.T("Correções rápidas"); hero.Controls.Add(fix);
            fix.Click += delegate { hud.OpenQuickFix(); };
            jgTips = jgTips ?? new ToolTip();
            jgTips.SetToolTip(light, Lang.T("Windows mais enxuto, parecido com o LTSC: tira propaganda, Copilot, widgets, serviços e apps que vêm instalados. Tudo pode ser desfeito."));
            jgTips.SetToolTip(fix, Lang.T("Ajustes simples do Windows, com um clique e botão Desfazer."));
            hero.Draw = delegate(Graphics g)
            {
                int w = hero.Width;
                V2.T(g, Lang.T("Seu Windows agora"), Fonts.SansSemi(10.5f), Theme.Text, 24, 22);
                string sysDrive = Path.GetPathRoot(Environment.SystemDirectory);
                double free = 0, size = 0;
                try { DriveInfo di = new DriveInfo(sysDrive); free = di.AvailableFreeSpace; size = di.TotalSize; } catch { }
                ulong up = 0; try { up = GetTickCount64() / 1000; } catch { }
                double ramPct = 0, ramUsed = 0; try { ramPct = hud.Mon.RamPercent; ramUsed = hud.Mon.RamUsedGB; } catch { }
                string upTxt = up >= 86400 ? (up / 86400) + " d " + (up % 86400 / 3600) + " h" : (up / 3600) + " h " + (up % 3600 / 60) + " min";
                string[] cap = { string.Format(Lang.T("Livre no disco {0}"), sysDrive.TrimEnd('\\')), Lang.T("Ligado há"), Lang.T("Arquivos temporários"), Lang.T("Memória em uso") };
                string[] val = { size > 0 ? Gb(free) + " GB" : "--", upTxt, tempBytes < 0 ? "..." : Gb(tempBytes) + " GB", ramPct > 0 ? ((int)Math.Round(ramPct)) + "%" : "--" };
                string[] sub = { size > 0 ? string.Format(Lang.T("de {0} GB"), Gb(size)) : "", up >= 7 * 86400 ? Lang.T("vale reiniciar") : Lang.T("desde o último início"),
                    tempBytes < 0 ? Lang.T("medindo") : (tempBytes > 2147483648L ? Lang.T("dá para limpar") : Lang.T("tudo certo")), ramUsed > 0 ? ramUsed.ToString("0.0") + " GB" : "" };
                int cw = (w - 48) / 4;
                for (int i = 0; i < 4; i++)
                {
                    int x = 24 + i * cw;
                    if (i > 0) using (Pen pn = new Pen(Theme.Line)) g.DrawLine(pn, x - 12, 60, x - 12, 140);
                    V2.T(g, cap[i], Fonts.Sans(8.5f), Theme.Dim, x, 60, cw - 24, 18, V2.One);
                    bool warn = (i == 0 && size > 0 && free / size < 0.1) || (i == 1 && up >= 7 * 86400) || (i == 2 && tempBytes > 2147483648L);
                    V2.T(g, val[i], Fonts.MonoSemi(16f), Theme.Text, x, 82);
                    V2.T(g, sub[i], Fonts.Sans(8.5f), warn ? Theme.Warn : Theme.Muted, x, 112, cw - 24, 18, V2.One);
                    if (i == 0 && size > 0)
                    {
                        double used = 1 - free / size; int bw = cw - 36;
                        V2.Box(g, new Rectangle(x, 136, bw, 4), 2, V2.Surface3, Color.Empty);
                        V2.Box(g, new Rectangle(x, 136, Math.Max(4, (int)(bw * used)), 4), 2, warn ? Theme.Warn : Theme.Line2, Color.Empty);
                    }
                }
            };
            ThreadPool.QueueUserWorkItem(delegate
            {
                long t = FolderSize(Path.GetTempPath(), DateTime.Now.AddSeconds(4));
                try { t += FolderSize(Path.Combine(Environment.GetEnvironmentVariable("WINDIR") ?? "C:\\Windows", "Temp"), DateTime.Now.AddSeconds(2)); } catch { }
                try { BeginInvoke(new MethodInvoker(delegate { tempBytes = t; hero.Invalidate(); })); } catch { }
            });

            // ---------- deixar leve ----------
            V2Head h1 = new V2Head(); h1.Text = Lang.T("Deixar o Windows leve"); p.Controls.Add(h1);
            V2Card[] r1 = {
                LinkTile(p, "sliders", Lang.T("Modo leve"), delegate { return Lang.T("Tira propaganda, Copilot e apps de fábrica"); }, delegate { new LightForm().Show(); }),
                LinkTile(p, "activity", Lang.T("Programas pesados"), delegate { return Lang.T("O que mais gasta CPU e memória agora"); }, delegate { new HogForm().Show(); }),
                LinkTile(p, "clock", Lang.T("Iniciam com o Windows"), delegate { return Lang.T("Desligue o que abre sozinho sem precisar"); }, delegate { new StartupForm().Show(); }) };

            // ---------- corrigir e cuidar ----------
            V2Head h2 = new V2Head(); h2.Text = Lang.T("Corrigir e cuidar"); p.Controls.Add(h2);
            V2Card[] r2 = {
                LinkTile(p, "wrench", Lang.T("Correções rápidas"), delegate { return Lang.T("Ajustes de um clique, com Desfazer"); }, delegate { hud.OpenQuickFix(); }),
                LinkTile(p, "heart", Lang.T("Checagem de saúde"), delegate { return Lang.T("O que influencia os jogos, temperatura e disco"); }, delegate { hud.OpenHealth(); }),
                LinkTile(p, "settings", Lang.T("Manutenção e drivers"), delegate { return Lang.T("Discos, driver de vídeo e reparo do Windows"); }, delegate { new MaintForm().Show(); }) };
            jgTips.SetToolTip(r2[2], Lang.T("Saúde dos discos, driver da placa de vídeo, otimizar discos e reparar o Windows (SFC e DISM)."));

            V2Card auto = new V2Card(); p.Controls.Add(auto);
            CheckBox weekly = Chk(auto, Lang.T("Limpar os temporários toda semana e avisar na bandeja"), 20, 18, 400, 24,
                delegate { return Prefs.On("manut_semanal"); }, delegate(bool v) { Prefs.Set("manut_semanal", v); }, false);

            Action relayout = delegate
            {
                p.SuspendLayout();
                int w = p.ClientSize.Width - 2 * JX, sy = p.AutoScrollPosition.Y, y = 24;
                title.SetBounds(JX, y + sy, w, 52); y += 64;
                hero.SetBounds(JX, y + sy, w, 228);
                light.SetBounds(24, 168, Math.Max(150, V2.W(light.Text, Fonts.Sans(9.5f)) + 40), 36);
                fix.SetBounds(light.Right + 12, 168, Math.Max(150, V2.W(fix.Text, Fonts.Sans(9.5f)) + 40), 36);
                y += hero.Height + 32;
                h1.SetBounds(JX, y + sy, w, 24); y += 36;
                RowOf(r1, JX, y + sy, w, 84); y += 84 + 32;
                h2.SetBounds(JX, y + sy, w, 24); y += 36;
                RowOf(r2, JX, y + sy, w, 84); y += 84 + JGap;
                auto.SetBounds(JX, y + sy, w, 60); weekly.SetBounds(20, 18, w - 40, 24); y += 60 + 32;
                p.AutoScrollMinSize = new Size(0, y);
                p.ResumeLayout();
            };
            int lastW = -1;
            p.Resize += delegate { if (p.ClientSize.Width != lastW && p.ClientSize.Width > 300) { lastW = p.ClientSize.Width; relayout(); } };
            p.VisibleChanged += delegate { if (p.Visible) { relayout(); hero.Invalidate(); } };
            relayout();
            System.Windows.Forms.Timer live = new System.Windows.Forms.Timer(); live.Interval = 2000;
            live.Tick += delegate { if (p.Visible) hero.Invalidate(); };
            live.Start(); FormClosed += delegate { live.Stop(); live.Dispose(); };
        }
    }
}
