using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace PCMonitor
{
    // Aba Geral no estilo novo: versao e atualizacoes, opcoes do programa, atalhos de teclado,
    // ferramentas e o cartao Sobre o projeto.
    public partial class SettingsForm
    {
        Label hkStatus;

        void BuildGeneral(Panel p)
        {
            TabStart(p);
            jgTips = jgTips ?? new ToolTip();
            V2Head title = new V2Head(); title.Big = true; title.Text = Lang.T("Geral"); title.Meta = Lang.T("Versão, idioma, atalhos e o programa no computador"); p.Controls.Add(title);

            // ---------- versao ----------
            V2Card hero = new V2Card(); p.Controls.Add(hero);
            GamerButton chk = new GamerButton(); chk.Primary = true; chk.Text = Lang.T("Verificar atualizações agora"); hero.Controls.Add(chk);
            chk.Click += delegate { hud.CheckUpdates(true); };
            CheckBox auto = Chk(hero, Lang.T("Verificar atualizações ao iniciar"), 24, 0, 300, 24,
                delegate { return AppSettings.AutoUpdateCheck; }, delegate(bool v) { AppSettings.AutoUpdateCheck = v; hud.SyncAutoUpdateMenu(); }, false);
            hero.Draw = delegate(Graphics g)
            {
                V2.IconBox(g, "monitor", 24, 24);
                V2.T(g, "BMonitor HUD", Fonts.Sans(9f), Theme.Dim, 66, 22);
                V2.T(g, Lang.T("versão") + " " + Updater.VersionText, Fonts.MonoSemi(15f), Theme.Text, 66, 40);
                string where = AppData.Portable ? Lang.T("modo portátil") : (Installer.IsInstalled ? Lang.T("instalado no computador") : Lang.T("rodando da pasta"));
                V2.T(g, where, Fonts.Sans(8.5f), Theme.Muted, 66, 70);
                using (Pen pn = new Pen(Theme.Line)) g.DrawLine(pn, 24, 100, hero.Width - 24, 100);
            };

            // ---------- programa ----------
            V2Head h1 = new V2Head(); h1.Text = Lang.T("Programa"); p.Controls.Add(h1);
            V2Card prog = new V2Card(); p.Controls.Add(prog);

            CheckBox cb = new GamerCheck(); cb.Text = Lang.T("Iniciar o BMonitor HUD com o Windows"); prog.Controls.Add(cb);
            cb.Checked = Autostart.IsEnabled();
            bool busy = false;
            cb.CheckedChanged += delegate
            {
                if (busy) return;
                busy = true;
                string err = cb.Checked ? Autostart.Enable() : Autostart.Disable();
                if (err != null)
                {
                    MessageBox.Show(this, Lang.T("Não foi possível alterar a inicialização com o Windows:\n") + err, Lang.T("Iniciar com o Windows"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    cb.Checked = Autostart.IsEnabled();
                }
                busy = false;
            };
            jgTips.SetToolTip(cb, Lang.T("Abre sozinho quando você entra no Windows, sem pedir confirmação de administrador. Se mover a pasta do programa, desligue e ligue de novo."));

            CheckBox tb = Chk(prog, Lang.T("Mostrar o botão na barra de tarefas"), 20, 0, 300, 24,
                delegate { return AppSettings.ShowTaskbar; }, delegate(bool v) { AppSettings.ShowTaskbar = v; }, true);
            jgTips.SetToolTip(tb, Lang.T("Desmarcado, o programa fica só na bandeja, perto do relógio."));

            CheckBox port = new GamerCheck(); port.Text = Lang.T("Modo portátil (guardar os dados ao lado do programa)"); prog.Controls.Add(port);
            port.Checked = AppData.Portable; bool portBusy = false;
            port.CheckedChanged += delegate
            {
                if (portBusy) return;
                string err = AppData.SetPortable(port.Checked);
                if (err != null)
                {
                    MessageBox.Show(this, Lang.T("Não foi possível alterar o modo portátil (a pasta do programa precisa aceitar gravação):\n") + err, Lang.T("Modo portátil"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    portBusy = true; port.Checked = AppData.Portable; portBusy = false; return;
                }
                MessageBox.Show(this, port.Checked ? Lang.T("Modo portátil ligado. O histórico atual foi copiado para a pasta Dados, ao lado do programa. Feche e abra o BMonitor HUD de novo para valer.") : Lang.T("Modo portátil desligado. Feche e abra o BMonitor HUD de novo; os dados voltam para a pasta do Windows (a pasta Dados fica onde está)."), Lang.T("Modo portátil"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                hero.Invalidate();
            };
            jgTips.SetToolTip(port, Lang.T("Para levar o programa num pen drive: copie a pasta inteira. O histórico, os relatórios e as configurações vão junto, sem deixar nada no computador onde você usar."));

            // idioma: botoes lado a lado (o escolhido fica destacado)
            string[] langCodes = { "", "pt", "en", "es" };
            string[] langNames = { Lang.T("Auto (Windows)"), "Português", "English", "Español" };
            V2Paint langC = new V2Paint(); langC.Cursor = Cursors.Hand; prog.Controls.Add(langC);
            int langHot = -1;
            Func<int, Rectangle> seg = delegate(int i)
            {
                int x = 0; Font f = Fonts.Sans(9f);
                for (int k = 0; k < i; k++) x += V2.W(langNames[k], f) + 28 + 6;
                return new Rectangle(x, 0, V2.W(langNames[i], f) + 28, langC.Height - 1);
            };
            langC.Draw = delegate(Graphics g)
            {
                int cur = Math.Max(0, Array.IndexOf(langCodes, AppSettings.Language));
                for (int i = 0; i < langNames.Length; i++)
                {
                    Rectangle r = seg(i); bool on = i == cur;
                    V2.Box(g, r, 8, on ? Color.FromArgb(28, Theme.Accent) : (i == langHot ? V2.Surface3 : Theme.Input), on ? Theme.Accent : Theme.Line2);
                    V2.T(g, langNames[i], Fonts.Sans(9f), on ? Theme.Accent : Theme.Text, r.X, r.Y, r.Width, r.Height, V2.One | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                }
            };
            langC.MouseMove += delegate(object o, MouseEventArgs e) { int h = -1; for (int i = 0; i < langNames.Length; i++) if (seg(i).Contains(e.Location)) h = i; if (h != langHot) { langHot = h; langC.Invalidate(); } };
            langC.MouseLeave += delegate { langHot = -1; langC.Invalidate(); };
            langC.MouseClick += delegate(object o, MouseEventArgs e)
            {
                for (int i = 0; i < langNames.Length; i++)
                {
                    if (!seg(i).Contains(e.Location) || langCodes[i] == AppSettings.Language) continue;
                    string newLang = langCodes[i];
                    ApplyBaselineChange(delegate { AppSettings.Language = newLang; });   // vale na hora e nao e desfeito por Cancelar
                    langC.Invalidate();
                    MessageBox.Show(this, Lang.T("Idioma alterado. Para aplicar em todo o programa (menu da bandeja e janelas abertas), feche e abra o BMonitor HUD de novo."), Lang.T("BMonitor HUD"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            };
            CheckBox[] rows = { cb, tb, port };
            prog.Draw = delegate(Graphics g)
            {
                using (Pen pn = new Pen(Theme.Line))
                    for (int i = 1; i <= rows.Length; i++) g.DrawLine(pn, 20, i * 52, prog.Width - 20, i * 52);
                V2.T(g, Lang.T("Idioma / Language:").TrimEnd(':'), Fonts.Sans(9f), Theme.Text, 20, rows.Length * 52 + 20);
            };

            // ---------- atalhos ----------
            V2Head h2 = new V2Head(); h2.Text = Lang.T("Atalhos de teclado"); h2.Meta = Lang.T("funcionam com o jogo aberto"); p.Controls.Add(h2);
            V2Card hk = new V2Card(); p.Controls.Add(hk);
            jgTips.SetToolTip(hk, Lang.T("Use Ctrl, Alt ou Shift + uma tecla. Evite combinações que o jogo já usa. O atalho funciona mesmo com o HUD oculto."));
            string[] names = { Lang.T("Ligar/desligar Modo Gamer"), Lang.T("Limpar memória RAM"), Lang.T("Mostrar/ocultar o HUD"), Lang.T("Barra compacta / janela completa"), Lang.T("Média e 1% low do FPS (ligar/desligar)") };
            List<HotkeyBox> boxes = new List<HotkeyBox>(); List<GamerButton> clears = new List<GamerButton>();
            for (int i = 0; i < names.Length; i++)
            {
                int idx = i;
                HotkeyBox hb = new HotkeyBox(); hb.BorderStyle = BorderStyle.None; hb.BackColor = Theme.Input; hb.ForeColor = Theme.Text; hb.Font = Fonts.Mono(9.5f); hb.TextAlign = HorizontalAlignment.Center;
                hb.SetKey(AppSettings.HkMods[i], AppSettings.HkKeys[i]);
                hb.Changed += delegate
                {
                    AppSettings.HkMods[idx] = hb.Mods; AppSettings.HkKeys[idx] = hb.Vk;
                    hud.RegisterHotkeys();
                    hkStatus.Text = hud.HotkeyStatus;
                };
                hb.GotFocus += delegate { hk.Invalidate(); }; hb.LostFocus += delegate { hk.Invalidate(); };
                refreshers.Add(delegate { hb.SetKey(AppSettings.HkMods[idx], AppSettings.HkKeys[idx]); });
                hk.Controls.Add(hb); boxes.Add(hb);
                GamerButton clr = new GamerButton(); clr.Text = Lang.T("Limpar"); hk.Controls.Add(clr); clears.Add(clr);
                clr.Click += delegate { hb.SetKey(0, 0); AppSettings.HkMods[idx] = 0; AppSettings.HkKeys[idx] = 0; hud.RegisterHotkeys(); hkStatus.Text = hud.HotkeyStatus; };
            }
            hkStatus = new Label(); hkStatus.ForeColor = Theme.Danger; hkStatus.BackColor = Theme.Panel; hkStatus.Font = Fonts.Sans(8.5f); hkStatus.Text = hud.HotkeyStatus; hk.Controls.Add(hkStatus);
            hk.Draw = delegate(Graphics g)
            {
                V2.T(g, Lang.T("Clique na caixa e pressione a combinação. Para apagar, use Limpar."), Fonts.Sans(8.5f), Theme.Muted, 20, 18, hk.Width - 40, 18, V2.One);
                for (int i = 0; i < names.Length; i++)
                {
                    int ry = 48 + i * 52;
                    using (Pen pn = new Pen(Theme.Line)) g.DrawLine(pn, 20, ry, hk.Width - 20, ry);
                    V2.T(g, names[i], Fonts.Sans(9f), Theme.Text, 20, ry + 8, boxes[i].Left - 50, 36, V2.One | TextFormatFlags.VerticalCenter);
                    HotkeyBox b = boxes[i];
                    V2.Box(g, new Rectangle(b.Left - 10, b.Top - 8, b.Width + 20, b.Height + 16), 8, Theme.Input, b.Focused ? Theme.Accent : Theme.Line2);
                }
            };

            // ---------- ferramentas ----------
            V2Head h3 = new V2Head(); h3.Text = Lang.T("Ferramentas"); p.Controls.Add(h3);
            V2Card[] tools = {
                LinkTile(p, "sliders", Lang.T("Regras de automação"), delegate { return Lang.T("Passou do limite, o programa age sozinho"); }, delegate { RulesForm.Open(this); }),
                LinkTile(p, "settings", Lang.T("Assistente de configuração"), delegate { return Lang.T("Refaz as perguntas do início"); }, delegate { hud.ShowWelcome(); }) };
            jgTips.SetToolTip(tools[0], Lang.T("Quando um número passar do limite, o programa faz uma ação sozinho, como limpar a memória ou abrir um programa."));
            jgTips.SetToolTip(tools[1], Lang.T("Refaz as perguntas iniciais e ajusta o programa ao seu jeito de jogar."));

            // ---------- sobre ----------
            ThanksCard card = new ThanksCard(); p.Controls.Add(card);
            card.SecretUnlocked += delegate(Point where)
            {
                ContextMenuStrip sm = new ContextMenuStrip(); Theme.StyleMenu(sm);
                sm.Items.Add(Lang.T("★ ProPrayer"), null, delegate { SecretThemes.Apply("proprayer"); refreshers.ForEach(delegate(Action a) { a(); }); hud.ApplySettings(); hud.ShowToast(Lang.T("ProPrayer ★ tema secreto")); });
                sm.Items.Add(Lang.T("⚔ Fatality"), null, delegate { SecretThemes.Apply("fatality"); refreshers.ForEach(delegate(Action a) { a(); }); hud.ApplySettings(); hud.ShowToast(Lang.T("FATALITY ⚔ tema secreto")); });
                sm.Items.Add("-");
                sm.Items.Add(Lang.T("Voltar ao normal"), null, delegate { SecretThemes.Apply(""); refreshers.ForEach(delegate(Action a) { a(); }); hud.ApplySettings(); });
                sm.Show(card, where);
            };
            List<GamerButton> aboutBtns = new List<GamerButton>();
            if (Updater.Configured)
            {
                GamerButton share = new GamerButton(); share.Text = Lang.T("Copiar link para compartilhar"); p.Controls.Add(share); aboutBtns.Add(share);
                share.Click += delegate
                {
                    try { Clipboard.SetText("https://github.com/" + Updater.Repo + "/releases/latest"); share.Text = Lang.T("Link copiado. Obrigado por divulgar"); }
                    catch { share.Text = Lang.T("Não consegui copiar"); }
                };
            }
            if (Installer.IsInstalled)
            {
                GamerButton un = new GamerButton(); un.Text = Lang.T("Desinstalar o programa..."); p.Controls.Add(un); aboutBtns.Add(un);
                un.Click += delegate { if (Installer.Uninstall(this)) hud.Close(); };
            }
            else if (Installer.CanInstall)
            {
                GamerButton inst2 = new GamerButton(); inst2.Primary = true; inst2.Text = Lang.T("Instalar no computador..."); p.Controls.Add(inst2); aboutBtns.Add(inst2);
                inst2.Click += delegate { if (Installer.OfferInstall(this, true)) hud.Close(); };
            }

            Action relayout = delegate
            {
                p.SuspendLayout();
                int w = p.ClientSize.Width - 2 * JX, sy = p.AutoScrollPosition.Y, y = 24;
                Font bf = Fonts.Sans(9.5f);
                title.SetBounds(JX, y + sy, w, 52); y += 64;
                hero.SetBounds(JX, y + sy, w, 152);
                int cw = Math.Max(220, V2.W(chk.Text, bf) + 40);
                chk.SetBounds(w - 24 - cw, 30, cw, 36);
                auto.SetBounds(24, 114, w - 48, 24);
                y += hero.Height + 32;

                h1.SetBounds(JX, y + sy, w, 24); y += 36;
                for (int i = 0; i < rows.Length; i++) rows[i].SetBounds(20, i * 52 + 14, w - 40, 24);
                int lw = seg(langNames.Length - 1).Right + 1; langC.SetBounds(w - 20 - lw, rows.Length * 52 + 10, lw, 32);
                prog.SetBounds(JX, y + sy, w, rows.Length * 52 + 52); y += prog.Height + 32;

                h2.SetBounds(JX, y + sy, w, 24); y += 36;
                for (int i = 0; i < boxes.Count; i++)
                {
                    int ry = 48 + i * 52;
                    clears[i].SetBounds(w - 20 - 76, ry + 10, 76, 32);
                    boxes[i].SetBounds(clears[i].Left - 12 - 10 - 170, ry + 18, 170, 18);
                }
                int hh = 48 + boxes.Count * 52 + 8;
                bool err = hkStatus.Text.Length > 0;
                hkStatus.SetBounds(20, hh, w - 40, err ? 36 : 0); hkStatus.Visible = err;
                hk.SetBounds(JX, y + sy, w, hh + (err ? 44 : 0)); y += hk.Height + 32;

                h3.SetBounds(JX, y + sy, w, 24); y += 36;
                RowOf(tools, JX, y + sy, w, 84); y += 84 + 32;

                card.SetBounds(JX, y + sy, w, 178); y += 178 + JGap;
                int bx = JX;
                foreach (GamerButton b in aboutBtns) { int bw = Math.Max(200, V2.W(b.Text, bf) + 40); b.SetBounds(bx, y + sy, bw, 36); bx += bw + 12; }
                if (aboutBtns.Count > 0) y += 36;
                y += 32;
                p.AutoScrollMinSize = new Size(0, y);
                p.ResumeLayout();
            };
            int lastW = -1;
            p.Resize += delegate { if (p.ClientSize.Width != lastW && p.ClientSize.Width > 300) { lastW = p.ClientSize.Width; relayout(); } };
            p.VisibleChanged += delegate { if (p.Visible) relayout(); };
            hkStatus.TextChanged += delegate { relayout(); };
            relayout();
        }
    }
}
