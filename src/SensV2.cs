using System;
using System.Drawing;
using System.Windows.Forms;

namespace PCMonitor
{
    // Aba Sensores no estilo novo: estado da leitura (driver, sensores, temperatura da CPU, ventoinhas),
    // instalar ou tirar o driver e o modo compativel com anti-cheat.
    public partial class SettingsForm
    {
        void BuildSensors(Panel p)
        {
            TabStart(p);
            jgTips = jgTips ?? new ToolTip();
            V2Head title = new V2Head(); title.Big = true; title.Text = Lang.T("Sensores"); title.Meta = Lang.T("Temperatura da CPU e ventoinhas da placa-mãe"); p.Controls.Add(title);

            // ---------- leitura ----------
            V2Card hero = new V2Card(); p.Controls.Add(hero);
            CheckBox cbAdv = Chk(hero, Lang.T("Usar leitura avançada de sensores"), 24, 0, 400, 24,
                delegate { return AppSettings.UseSensors; },
                delegate(bool v) { AppSettings.UseSensors = v; if (v) hud.Mon.RestartSensors(); else hud.Mon.StopSensors(); }, false);
            jgTips.SetToolTip(cbAdv, Lang.T("O Windows só libera esses dados por um driver. O programa já traz tudo dentro dele (LibreHardwareMonitor e o driver PawnIO assinado). Basta instalar o driver uma vez."));
            GamerButton inst = new GamerButton(); inst.Text = Lang.T("Instalar driver de sensores"); hero.Controls.Add(inst);
            inst.Click += delegate
            {
                if (AppSettings.AntiCheat) { MessageBox.Show(this, Lang.T("O modo compatível com anti-cheat está ativo. Desative-o (mais abaixo) para instalar o driver."), Lang.T("Driver de sensores"), MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
                if (MessageBox.Show(this, Lang.T("Instalar o driver PawnIO agora?\n\nEle já está dentro do programa. Pode ser desinstalado aqui mesmo."),
                    Lang.T("Driver de sensores"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                    hud.InstallSensorDriver();
            };
            GamerButton un = new GamerButton(); un.Text = Lang.T("Desinstalar driver"); hero.Controls.Add(un);
            un.Click += delegate
            {
                if (MessageBox.Show(this, Lang.T("Desinstalar o driver PawnIO? A temperatura da CPU e o controle das ventoinhas da placa-mãe deixam de funcionar."),
                    Lang.T("Driver de sensores"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                    hud.UninstallSensorDriver();
            };
            bool drvCache = PawnIo.Installed();
            hero.Draw = delegate(Graphics g)
            {
                int w = hero.Width;
                Sampler m = hud.Mon;
                V2.T(g, Lang.T("Leitura dos sensores"), Fonts.SansSemi(10.5f), Theme.Text, 24, 22);
                string gpu = m.GpuName.Length > 0 ? m.GpuName + (m.GpuTemp >= 0 ? "  " + m.GpuTemp + " °C" : "") : Lang.T("GPU não detectada");
                V2.T(g, gpu, Fonts.Sans(8.5f), Theme.Muted, w / 3, 24, w - w / 3 - 24, 20, V2.One | TextFormatFlags.Right);
                bool ok = m.SensorsOk, full = m.SensorsFull;
                string[] cap = { Lang.T("Driver PawnIO"), Lang.T("Sensores"), Lang.T("Temperatura da CPU"), Lang.T("Ventoinhas controláveis") };
                string[] val = { drvCache ? Lang.T("instalado") : Lang.T("não instalado"),
                    ok ? (full ? Lang.T("completos") : Lang.T("só a GPU")) : Lang.T("desligados"),
                    m.CpuTemp >= 0 ? m.CpuTemp + " °C" : "--", ok ? m.FanControls.ToString() : "--" };
                string[] sub = { AppSettings.AntiCheat ? Lang.T("modo anti-cheat ativo") : (drvCache ? Lang.T("pronto para ler") : Lang.T("instale para ler a CPU")),
                    ok ? (full ? Lang.T("CPU, placa-mãe e GPU") : Lang.T("falta o driver")) : Lang.T("leitura avançada desligada"),
                    m.CpuTemp >= 0 ? Lang.T("agora") : Lang.T("sem leitura"), Lang.T("na placa-mãe") };
                bool[] good = { drvCache, ok && full, m.CpuTemp >= 0, ok && m.FanControls > 0 };
                int cw = (w - 48) / 4;
                for (int i = 0; i < 4; i++)
                {
                    int x = 24 + i * cw;
                    if (i > 0) using (Pen pn = new Pen(Theme.Line)) g.DrawLine(pn, x - 12, 62, x - 12, 132);
                    V2.T(g, cap[i], Fonts.Sans(8.5f), Theme.Dim, x, 62, cw - 24, 18, V2.One);
                    V2.Dot(g, x + 4, 96, 8, good[i] ? Theme.Good : Theme.Muted);
                    V2.T(g, val[i], i >= 2 ? Fonts.MonoSemi(15f) : Fonts.SansSemi(11.5f), Theme.Text, x + 16, i >= 2 ? 82 : 85, cw - 40, 28, V2.One);
                    V2.T(g, sub[i], Fonts.Sans(8.5f), AppSettings.AntiCheat && i == 0 ? Theme.Warn : Theme.Muted, x, 114, cw - 24, 18, V2.One);
                }
                using (Pen pn = new Pen(Theme.Line)) g.DrawLine(pn, 24, 152, w - 24, 152);
                V2.T(g, Lang.T("Se um jogo com anti-cheat não abrir, desinstale o driver."), Fonts.Sans(8.5f), Theme.Muted, 24, 226, w - 48, 18, V2.One);
            };

            // ---------- anti-cheat ----------
            V2Head h2 = new V2Head(); h2.Text = Lang.T("Modo compatível com anti-cheat"); p.Controls.Add(h2);
            V2Card ac = new V2Card(); p.Controls.Add(ac);
            GamerButton acBtn = new GamerButton(); ac.Controls.Add(acBtn);
            jgTips.SetToolTip(acBtn, Lang.T("Desinstala o driver e desliga a leitura avançada e a prioridade alta do jogo. O HUD segue mostrando GPU NVIDIA, RAM, rede e FPS; ficam sem leitura a temperatura da CPU e as ventoinhas da placa-mãe."));
            ac.Draw = delegate(Graphics g)
            {
                bool on = AppSettings.AntiCheat;
                V2.IconBox(g, "shield", 20, 22);
                V2.T(g, Lang.T("Para jogos com anti-cheat rígido (FACEIT, Vanguard...)."), Fonts.SansSemi(9.5f), Theme.Text, 62, 20, acBtn.Left - 80, 20, V2.One);
                V2.T(g, Lang.T("Tira o driver e a leitura avançada. GPU NVIDIA, RAM, rede e FPS continuam."), Fonts.Sans(8.5f), Theme.Dim, 62, 42, acBtn.Left - 80, 34, V2.Para | TextFormatFlags.EndEllipsis);
                string st = on ? Lang.T("ativado") : Lang.T("desativado");
                Font fs = Fonts.SansSemi(8.5f); int sw = V2.W(st, fs) + 26;
                Rectangle pill = new Rectangle(62, 84, sw + 4, 22);
                V2.Box(g, pill, 11, on ? Color.FromArgb(28, Theme.Accent) : V2.Surface3, Color.Empty);
                V2.Dot(g, pill.X + 11, pill.Y + 11, 6, on ? Theme.Accent : Theme.Muted);
                V2.T(g, st, fs, on ? Theme.Accent : Theme.Dim, pill.X + 20, pill.Y + 3);
            };
            Action refreshAc = delegate
            {
                string t = AppSettings.AntiCheat ? Lang.T("Desativar modo anti-cheat") : Lang.T("Ativar modo compatível com anti-cheat");
                if (acBtn.Text != t) { acBtn.Text = t; acBtn.Primary = !AppSettings.AntiCheat; acBtn.Invalidate(); ac.Invalidate(); }
                cbAdv.Enabled = !AppSettings.AntiCheat;
                if (AppSettings.AntiCheat) cbAdv.Checked = false;
                bool d = PawnIo.Installed();
                if (d != drvCache) drvCache = d;
                inst.Primary = !d && !AppSettings.AntiCheat; inst.Enabled = !d; un.Enabled = d;
                inst.Invalidate(); un.Invalidate();
            };
            acBtn.Click += delegate
            {
                bool turnOn = !AppSettings.AntiCheat;
                string q = turnOn
                    ? Lang.T("Ativar o modo compatível com anti-cheat?\n\nIsso vai desinstalar o driver de sensores (PawnIO), desligar a leitura avançada e a prioridade alta do jogo. Você pode reverter aqui quando quiser.\n\nSe o jogo já estiver aberto, feche-o e abra de novo depois.")
                    : Lang.T("Desativar o modo anti-cheat?\n\nA leitura avançada volta e o driver de sensores será instalado de novo. Não faça isso com um jogo de anti-cheat rígido aberto.");
                if (MessageBox.Show(this, q, Lang.T("Modo anti-cheat"), MessageBoxButtons.YesNo, turnOn ? MessageBoxIcon.Question : MessageBoxIcon.Warning) != DialogResult.Yes) return;
                ApplyBaselineChange(delegate
                {
                    AppSettings.AntiCheat = turnOn;
                    if (turnOn) { AppSettings.UseSensors = false; AppSettings.GmPriority = false; AppSettings.GmBoardFans = false; }
                    else { AppSettings.UseSensors = true; AppSettings.GmBoardFans = true; }
                });
                foreach (Action a in refreshers) a();
                refreshAc();
                hud.SetAntiCheatMode(turnOn);
            };
            refreshAc();

            V2Paint credits = new V2Paint(); p.Controls.Add(credits);
            credits.Draw = delegate(Graphics g) { V2.T(g, Lang.T("Créditos: LibreHardwareMonitor (MPL 2.0) e PawnIO. Detalhes no arquivo LICENCAS.txt."), Fonts.Sans(8.5f), Theme.Muted, 0, 0, credits.Width, 18, V2.One); };

            Action relayout = delegate
            {
                p.SuspendLayout();
                int w = p.ClientSize.Width - 2 * JX, sy = p.AutoScrollPosition.Y, y = 24;
                title.SetBounds(JX, y + sy, w, 52); y += 64;
                hero.SetBounds(JX, y + sy, w, 260);
                cbAdv.SetBounds(24, 170, w - 48, 24);
                int bw1 = Math.Max(200, V2.W(inst.Text, Fonts.Sans(9.5f)) + 40), bw2 = Math.Max(150, V2.W(un.Text, Fonts.Sans(9.5f)) + 40);
                un.SetBounds(w - 24 - bw2, 164, bw2, 36); inst.SetBounds(un.Left - 12 - bw1, 164, bw1, 36);
                cbAdv.Width = Math.Max(200, inst.Left - 36);
                y += hero.Height + 32;
                h2.SetBounds(JX, y + sy, w, 24); y += 36;
                ac.SetBounds(JX, y + sy, w, 126);
                int ab = Math.Max(240, V2.W(Lang.T("Ativar modo compatível com anti-cheat"), Fonts.Sans(9.5f)) + 40);
                acBtn.SetBounds(w - 20 - ab, 45, ab, 36);
                y += 126 + 24;
                credits.SetBounds(JX, y + sy, w, 20); y += 20 + 32;
                p.AutoScrollMinSize = new Size(0, y);
                p.ResumeLayout();
            };
            int lastW = -1;
            p.Resize += delegate { if (p.ClientSize.Width != lastW && p.ClientSize.Width > 300) { lastW = p.ClientSize.Width; relayout(); } };
            p.VisibleChanged += delegate { if (p.Visible) relayout(); };
            relayout();

            sensorTimer = new System.Windows.Forms.Timer();
            sensorTimer.Interval = 1000;
            sensorTimer.Tick += delegate { if (!p.Visible) return; refreshAc(); hero.Invalidate(); };
            sensorTimer.Start();
        }
    }
}
