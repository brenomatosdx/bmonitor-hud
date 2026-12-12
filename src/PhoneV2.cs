using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace PCMonitor
{
    // Aba Segunda tela no estilo novo: painel remoto com QR, controle pelo aparelho com a lista de pareados
    // e o controle do OBS.
    public partial class SettingsForm
    {
        // caixa de texto sem borda; a moldura e desenhada pelo cartao (V2Frames)
        static TextBox V2Text(Control parent, string text, int max)
        {
            TextBox t = new TextBox(); t.BorderStyle = BorderStyle.None; t.BackColor = Theme.Input; t.ForeColor = Theme.Text; t.Font = Fonts.Sans(9.5f);
            t.MaxLength = max; t.Text = text; parent.Controls.Add(t);
            t.GotFocus += delegate { parent.Invalidate(); }; t.LostFocus += delegate { parent.Invalidate(); };
            return t;
        }
        static void V2Frames(Graphics g, IEnumerable<TextBox> boxes)
        {
            foreach (TextBox b in boxes) V2.Box(g, new Rectangle(b.Left - 10, b.Top - 8, b.Width + 20, b.Height + 16), 8, Theme.Input, b.Focused ? Theme.Accent : Theme.Line2);
        }

        void BuildPhone(Panel p)
        {
            TabStart(p);
            jgTips = jgTips ?? new ToolTip();
            V2Head title = new V2Head(); title.Big = true; title.Text = Lang.T("Segunda tela"); title.Meta = Lang.T("Os números do PC no celular, no tablet ou em outro monitor"); p.Controls.Add(title);

            // ---------- painel remoto ----------
            V2Card hero = new V2Card(); p.Controls.Add(hero);
            QrBox qr = new QrBox(); qr.Placeholder = Lang.T("O QR code aparece aqui quando o painel estiver ligado."); hero.Controls.Add(qr);
            Action refreshPhone = null;
            CheckBox on = Chk(hero, Lang.T("Mostrar os números do PC em outro aparelho ou tela"), 0, 0, 300, 24,
                delegate { return AppSettings.PhoneOn; }, delegate(bool v) { AppSettings.PhoneOn = v; hud.SyncPhone(); if (refreshPhone != null) refreshPhone(); }, false);
            jgTips.SetToolTip(on, Lang.T("Libera a porta 8765 no firewall só para a sua rede local e tira a liberação ao desligar. Quem tiver o link, na sua rede, vê os números do PC."));
            GamerButton copy = new GamerButton(); copy.Primary = true; copy.Text = Lang.T("Copiar endereço"); hero.Controls.Add(copy);
            copy.Click += delegate { try { if (PhoneServer.Running) { Clipboard.SetText(PhoneServer.LocalUrl()); copy.Text = Lang.T("Endereço copiado"); } } catch { } };
            GamerButton screen2 = new GamerButton(); screen2.Text = Lang.T("Abrir na segunda tela"); hero.Controls.Add(screen2);
            jgTips.SetToolTip(screen2, Lang.T("Abre o painel numa janela própria no outro monitor deste PC."));
            screen2.Click += delegate { if (!PhoneServer.OpenOnSecondScreen()) MessageBox.Show(this, Lang.T("Ligue o painel acima para abrir a segunda tela."), Lang.T("BMonitor HUD"), MessageBoxButtons.OK, MessageBoxIcon.Information); };
            GamerButton tut = new GamerButton(); tut.Text = Lang.T("Ver tutorial"); hero.Controls.Add(tut);
            jgTips.SetToolTip(tut, Lang.T("Vídeo curto mostrando como conectar o celular, o tablet ou um segundo monitor."));
            tut.Click += delegate { Tutorial.Open(this, Tutorial.Pairing); };

            // redes do PC: etiquetas lado a lado (so aparecem com mais de uma rede)
            List<string[]> nets = new List<string[]>();
            V2Paint netPick = new V2Paint(); netPick.Cursor = Cursors.Hand; hero.Controls.Add(netPick);
            jgTips.SetToolTip(netPick, Lang.T("O aparelho precisa estar na mesma rede do PC. Se o PC estiver em duas redes, escolha a certa na lista abaixo."));
            Func<int, Rectangle> netRect = delegate(int i)
            {
                int x = 0; Font f = Fonts.Sans(8.5f);
                for (int k = 0; k < i; k++) x += V2.W(nets[k][0], f) + 24 + 6;
                return new Rectangle(x, 0, V2.W(nets[i][0], f) + 24, 27);
            };
            netPick.Draw = delegate(Graphics g)
            {
                for (int i = 0; i < nets.Count; i++)
                {
                    Rectangle r = netRect(i); bool sel = i == PhoneServer.Pick;
                    V2.Box(g, r, 8, sel ? Color.FromArgb(28, Theme.Accent) : Theme.Input, sel ? Theme.Accent : Theme.Line2);
                    V2.T(g, nets[i][0], Fonts.Sans(8.5f), sel ? Theme.Accent : Theme.Dim, r.X, r.Y, r.Width, r.Height, V2.One | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                }
            };
            netPick.MouseClick += delegate(object s, MouseEventArgs e)
            {
                for (int i = 0; i < nets.Count; i++) if (netRect(i).Contains(e.Location) && i != PhoneServer.Pick) { PhoneServer.Pick = i; refreshPhone(); }
            };

            string statusLine = "", noteLine = "";
            bool shownNow = false;
            hero.Draw = delegate(Graphics g)
            {
                int x = qr.Right + 28, w = hero.Width - x - 24;
                bool running = AppSettings.PhoneOn && PhoneServer.Running;
                string st = running ? Lang.T("ligado") : Lang.T("desligado");
                Font fs = Fonts.SansSemi(8.5f); int sw = V2.W(st, fs) + 30;
                Rectangle pill = new Rectangle(x, 62, sw, 22);
                V2.Box(g, pill, 11, running ? Color.FromArgb(28, Theme.Accent) : V2.Surface3, Color.Empty);
                V2.Dot(g, pill.X + 11, pill.Y + 11, 6, running ? Theme.Accent : Theme.Muted);
                V2.T(g, st, fs, running ? Theme.Accent : Theme.Dim, pill.X + 20, pill.Y + 3);
                if (shownNow)
                {
                    V2.T(g, statusLine, Fonts.MonoSemi(12f), Theme.Text, x, 96, w, 24, V2.One);
                    V2.T(g, Lang.T("Aponte a câmera do celular para o código ou copie o endereço."), Fonts.Sans(8.5f), Theme.Dim, x, 124, w, 18, V2.One);
                }
                else V2.T(g, statusLine, Fonts.Sans(9f), statusLine.Length > 0 && AppSettings.PhoneOn ? Theme.Warn : Theme.Dim, x, 96, w, 40, V2.Para | TextFormatFlags.EndEllipsis);
                if (noteLine.Length > 0) V2.T(g, noteLine, Fonts.Sans(8f), Theme.Muted, x, 144, w, 16, V2.One);
                if (nets.Count > 1) V2.T(g, Lang.T("Rede"), Fonts.Sans(8.5f), Theme.Muted, x, netPick.Top - 18);
                using (Pen pn = new Pen(Theme.Line)) g.DrawLine(pn, 24, hero.Height - 44, hero.Width - 24, hero.Height - 44);
                V2.T(g, Lang.T("A Mesa e os widgets são editados no próprio celular, em Editar na Mesa."), Fonts.Sans(8.5f), Theme.Muted, 24, hero.Height - 31, hero.Width - 48, 18, V2.One);
            };
            refreshPhone = delegate
            {
                bool running = AppSettings.PhoneOn && PhoneServer.Running;
                nets = PhoneServer.Addresses();
                bool shown = running && !AppSettings.Streamer;
                qr.Placeholder = AppSettings.Streamer && running ? Lang.T("Oculto pelo modo streamer.") : Lang.T("O QR code aparece aqui quando o painel estiver ligado.");
                qr.Url = shown ? PhoneServer.LocalUrl() : "";
                shownNow = shown;
                statusLine = shown ? PhoneServer.LocalUrl() : (AppSettings.PhoneOn && !running ? Lang.T("Não foi possível iniciar: ") + PhoneServer.LastError : (AppSettings.Streamer && running ? Lang.T("Oculto pelo modo streamer.") : Lang.T("Ligue para ver o QR code e o endereço.")));
                noteLine = shown ? PhoneServer.FirewallNote : "";
                copy.Enabled = shown; copy.Invalidate();
                netPick.Visible = running && nets.Count > 1;
                if (nets.Count > 0) netPick.Width = netRect(nets.Count - 1).Right + 1;
                netPick.Invalidate(); qr.Invalidate(); hero.Invalidate();
            };
            phoneRefresh = refreshPhone;
            refreshers.Add(refreshPhone);

            // ---------- controle ----------
            V2Head h1 = new V2Head(); h1.Text = Lang.T("Controle pelo aparelho"); h1.Meta = Lang.T("use só em redes de confiança"); p.Controls.Add(h1);
            V2Card ctl = new V2Card(); p.Controls.Add(ctl);
            CheckBox rem = Chk(ctl, Lang.T("Permitir controlar o PC por esses aparelhos"), 20, 18, 300, 24,
                delegate { return AppSettings.RemoteOn; }, delegate(bool v) { AppSettings.RemoteOn = v; }, false);
            jgTips.SetToolTip(rem, Lang.T("Programas, volume, Mesa e energia. Neste PC o painel entra como Administrador. Em outro aparelho, Controlar entra na hora e avisa aqui, e Administrar pede o PIN. Desligar, reiniciar, suspender e forçar o fechamento sempre pedem o PIN. Use só em redes de confiança."));
            GamerButton pin = new GamerButton(); pin.Text = RemoteControl.HasPin ? Lang.T("Alterar PIN") : Lang.T("Definir PIN"); ctl.Controls.Add(pin);
            jgTips.SetToolTip(pin, Lang.T("O PIN protege as ações de Administrar e de energia."));
            pin.Click += delegate { if (PinForm.Ask(this)) pin.Text = Lang.T("Alterar PIN"); };
            string wakeMac = WakeInfo.Mac();
            GamerButton wake = null;
            if (wakeMac.Length > 0)
            {
                wake = new GamerButton(); wake.Text = Lang.T("Copiar o MAC"); ctl.Controls.Add(wake);
                jgTips.SetToolTip(wake, Lang.T("Ligar o PC de longe: ative o Wake-on-LAN na BIOS e na placa de rede e use este MAC num app de Wake-on-LAN no celular, na mesma rede.") + " (" + wakeMac + ")");
                wake.Click += delegate { try { Clipboard.SetText(wakeMac); wake.Text = Lang.T("Copiado"); } catch { } };
            }

            // lista de aparelhos pareados: uma linha por aparelho, com Mudar permissao e Remover
            V2Paint devs = new V2Paint(); devs.Cursor = Cursors.Default; ctl.Controls.Add(devs);
            GamerButton rmAll = new GamerButton(); rmAll.Text = Lang.T("Remover todos"); ctl.Controls.Add(rmAll);
            const int DR = 52;
            List<RemoteDevice> devList = new List<RemoteDevice>();
            Action relayout = null;
            Action refreshDevs = delegate
            {
                devList.Clear();
                lock (RemoteControl.Sync) devList.AddRange(RemoteControl.Devices);
                rmAll.Enabled = devList.Count > 0; rmAll.Invalidate();
                if (relayout != null) relayout();
                devs.Invalidate();
            };
            Font lf = Fonts.Sans(8.5f);
            string perm = Lang.T("Mudar permissão"), rmv = Lang.T("Remover");
            Func<int, Rectangle> permR = delegate(int i) { int ww = V2.W(perm, lf) + 24, rw = V2.W(rmv, lf) + 24; return new Rectangle(devs.Width - rw - 8 - ww, i * DR + 12, ww, 28); };
            Func<int, Rectangle> rmR = delegate(int i) { int rw = V2.W(rmv, lf) + 24; return new Rectangle(devs.Width - rw, i * DR + 12, rw, 28); };
            Point mouse = new Point(-1, -1);
            devs.Draw = delegate(Graphics g)
            {
                if (devList.Count == 0)
                {
                    V2.T(g, Lang.T("Nenhum aparelho pareado ainda. Ele aparece aqui quando abrir o QR code ou o link."), Fonts.Sans(9f), Theme.Muted, 0, 0, devs.Width, devs.Height, V2.One | TextFormatFlags.VerticalCenter);
                    return;
                }
                for (int i = 0; i < devList.Count; i++)
                {
                    RemoteDevice d = devList[i]; int ry = i * DR;
                    if (i > 0) using (Pen pn = new Pen(Theme.Line)) g.DrawLine(pn, 0, ry, devs.Width, ry);
                    V2.IconBox(g, "phone", 0, ry + 11);
                    int tx = 42, tw = permR(i).Left - tx - 12;
                    V2.T(g, d.Name, Fonts.SansSemi(9f), Theme.Text, tx, ry + 9, tw, 18, V2.One);
                    V2.T(g, d.LevelText + "  ·  " + Lang.T("último acesso ") + d.LastSeen.ToString("dd/MM HH:mm"), Fonts.Sans(8.5f), Theme.Dim, tx, ry + 28, tw, 16, V2.One);
                    foreach (Rectangle r in new Rectangle[] { permR(i), rmR(i) })
                    {
                        bool hot = r.Contains(mouse);
                        V2.Box(g, r, 8, hot ? V2.Surface3 : Theme.Input, Theme.Line2);
                        V2.T(g, r == rmR(i) ? rmv : perm, lf, hot ? Theme.Text : Theme.Dim, r.X, r.Y, r.Width, r.Height, V2.One | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                    }
                }
            };
            devs.MouseMove += delegate(object s, MouseEventArgs e)
            {
                mouse = e.Location; bool over = false;
                for (int i = 0; i < devList.Count; i++) if (permR(i).Contains(mouse) || rmR(i).Contains(mouse)) over = true;
                devs.Cursor = over ? Cursors.Hand : Cursors.Default; devs.Invalidate();
            };
            devs.MouseLeave += delegate { mouse = new Point(-1, -1); devs.Invalidate(); };
            devs.MouseClick += delegate(object s, MouseEventArgs e)
            {
                for (int i = 0; i < devList.Count; i++)
                {
                    RemoteDevice d = devList[i];
                    if (permR(i).Contains(e.Location))
                    {
                        int nl = PermForm.Ask(this, d); if (nl < 0 || nl == d.Level) return;
                        RemoteControl.SetLevel(d, nl); refreshDevs();
                        MessageBox.Show(this, string.Format(Lang.T("Permissão de {0} alterada para {1}."), d.Name, d.LevelText), Lang.T("BMonitor HUD"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return;
                    }
                    if (rmR(i).Contains(e.Location)) { RemoteControl.Remove(d); refreshDevs(); return; }
                }
            };
            rmAll.Click += delegate { if (RemoteControl.Devices.Count > 0 && MessageBox.Show(this, Lang.T("Remover todos os aparelhos pareados?"), Lang.T("BMonitor HUD"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes) { RemoteControl.RemoveAll(); refreshDevs(); } };
            ctl.Draw = delegate(Graphics g)
            {
                using (Pen pn = new Pen(Theme.Line)) g.DrawLine(pn, 20, 108, ctl.Width - 20, 108);
                V2.T(g, Lang.T("Aparelhos pareados"), Fonts.SansSemi(9.5f), Theme.Text, 20, 126);
                V2.T(g, devList.Count.ToString(), Fonts.Mono(8.5f), Theme.Muted, 24 + V2.W(Lang.T("Aparelhos pareados"), Fonts.SansSemi(9.5f)), 128);
            };
            int devCount = -1;
            System.Windows.Forms.Timer devT = new System.Windows.Forms.Timer(); devT.Interval = 2000;
            devT.Tick += delegate { int n = RemoteControl.Devices.Count; if (n != devCount) { devCount = n; refreshDevs(); } };
            devT.Start(); Disposed += delegate { devT.Stop(); devT.Dispose(); };

            // ---------- OBS ----------
            V2Head h2 = new V2Head(); h2.Text = Lang.T("Controle do OBS (aba Stream)"); p.Controls.Add(h2);
            V2Card obs = new V2Card(); p.Controls.Add(obs);
            CheckBox obsOn = new GamerCheck(); obsOn.Text = Lang.T("Ligar o controle do OBS pelo celular"); obsOn.Checked = ObsConfig.Enabled; obs.Controls.Add(obsOn);
            jgTips.SetToolTip(obsOn, Lang.T("No OBS, fica em Ferramentas > Configurações do servidor WebSocket. A senha fica guardada só neste PC."));
            TextBox obsHost = V2Text(obs, ObsConfig.Host, 64), obsPort = V2Text(obs, ObsConfig.Port.ToString(), 5), obsPass = V2Text(obs, ObsConfig.Password, 128);
            obsPass.UseSystemPasswordChar = true;
            GamerButton obsTest = new GamerButton(); obsTest.Text = Lang.T("Testar conexão"); obs.Controls.Add(obsTest);
            GamerButton obsSave = new GamerButton(); obsSave.Primary = true; obsSave.Text = Lang.T("Salvar e conectar"); obs.Controls.Add(obsSave);
            GamerButton obsEdit = new GamerButton(); obsEdit.Text = Lang.T("Editar os widgets da aba Stream..."); obsEdit.Enabled = ObsConfig.Enabled; obs.Controls.Add(obsEdit);
            string obsMsg = ""; bool obsBad = false;
            TextBox[] obsBoxes = { obsHost, obsPort, obsPass };
            obs.Draw = delegate(Graphics g)
            {
                V2.T(g, Lang.T("No OBS, ligue o servidor WebSocket e informe aqui o endereço, a porta e a senha."), Fonts.Sans(8.5f), Theme.Muted, 20, 46, obs.Width - 40, 18, V2.One);
                using (Pen pn = new Pen(Theme.Line)) g.DrawLine(pn, 20, 76, obs.Width - 20, 76);
                V2.T(g, Lang.T("Endereço"), Fonts.Sans(8.5f), Theme.Dim, obsHost.Left - 10, 90);
                V2.T(g, Lang.T("Porta"), Fonts.Sans(8.5f), Theme.Dim, obsPort.Left - 10, 90);
                V2.T(g, Lang.T("Senha"), Fonts.Sans(8.5f), Theme.Dim, obsPass.Left - 10, 90);
                V2Frames(g, obsBoxes);
                if (obsMsg.Length > 0) V2.T(g, obsMsg, Fonts.Sans(8.5f), obsBad ? Theme.Warn : Theme.Dim, obsSave.Right + 16, obsSave.Top, obs.Width - obsSave.Right - 36, obsSave.Height, V2.One | TextFormatFlags.VerticalCenter);
            };
            Func<int> obsReadPort = delegate { int v; return int.TryParse(obsPort.Text.Trim(), out v) && v >= 1 && v <= 65535 ? v : 0; };
            obsTest.Click += delegate
            {
                int pt = obsReadPort(); if (pt == 0) { obsMsg = Lang.T("Porta inválida."); obsBad = true; obs.Invalidate(); return; }
                obsMsg = Lang.T("Testando..."); obsBad = false; obs.Invalidate(); obs.Update();
                string r = ObsClient.Test(obsHost.Text.Trim().Length > 0 ? obsHost.Text.Trim() : "127.0.0.1", pt, obsPass.Text, 4000);
                obsMsg = r.Length == 0 ? Lang.T("Conectado ao OBS.") : r; obsBad = r.Length > 0; obs.Invalidate();
            };
            obsSave.Click += delegate
            {
                int pt = obsReadPort(); if (pt == 0) { obsMsg = Lang.T("Porta inválida."); obsBad = true; obs.Invalidate(); return; }
                ObsConfig.Enabled = obsOn.Checked; ObsConfig.Host = obsHost.Text.Trim().Length > 0 ? obsHost.Text.Trim() : "127.0.0.1"; ObsConfig.Port = pt; ObsConfig.Password = obsPass.Text;
                ObsConfig.Save(); ObsClient.Reload(); obsEdit.Enabled = ObsConfig.Enabled; obsEdit.Invalidate();
                obsMsg = ObsConfig.Enabled ? Lang.T("Salvo. Conectando ao OBS...") : Lang.T("Salvo. Controle do OBS desligado."); obsBad = false; obs.Invalidate();
            };
            obsEdit.Click += delegate { DeskForm.Open(this, Desk.Stream); };

            relayout = delegate
            {
                p.SuspendLayout();
                int w = p.ClientSize.Width - 2 * JX, sy = p.AutoScrollPosition.Y, y = 24;
                Font bf = Fonts.Sans(9.5f);
                title.SetBounds(JX, y + sy, w, 52); y += 64;

                hero.SetBounds(JX, y + sy, w, 300);
                qr.SetBounds(24, 24, 188, 188);
                int x = qr.Right + 28, rw = w - x - 24;
                on.SetBounds(x, 24, rw, 24);
                netPick.SetBounds(x, 168 - 6 + 18, netPick.Width, 28);
                int bx = x;
                foreach (GamerButton b in new GamerButton[] { copy, screen2, tut })
                {
                    int bw = Math.Max(120, V2.W(b.Text, bf) + 36);
                    if (bx + bw > w - 24) break;
                    b.SetBounds(bx, 212 - 36 + (netPick.Visible ? 36 : 0), bw, 36); bx += bw + 10;
                }
                if (!netPick.Visible) foreach (GamerButton b in new GamerButton[] { copy, screen2, tut }) b.Top = 176;
                y += hero.Height + 32;

                h1.SetBounds(JX, y + sy, w, 24); y += 36;
                rem.SetBounds(20, 18, w - 40, 24);
                pin.SetBounds(20, 56, Math.Max(130, V2.W(pin.Text, bf) + 40), 36);
                if (wake != null) wake.SetBounds(pin.Right + 10, 56, Math.Max(130, V2.W(wake.Text, bf) + 40), 36);
                int rmw = Math.Max(140, V2.W(rmAll.Text, bf) + 36);
                rmAll.SetBounds(w - 20 - rmw, 118, rmw, 32);
                int dh = Math.Max(48, devList.Count * DR);
                devs.SetBounds(20, 162, w - 40, dh);
                ctl.SetBounds(JX, y + sy, w, 162 + dh + 16); y += ctl.Height + 32;

                h2.SetBounds(JX, y + sy, w, 24); y += 36;
                obsOn.SetBounds(20, 16, w - 40, 24);
                int fx = 30, fy = 118;
                int hw = Math.Max(160, (w - 40) * 2 / 5), pw = 70, sw2 = w - 40 - hw - pw - 2 * 32;
                obsHost.SetBounds(fx, fy, hw - 20, 18);
                obsPort.SetBounds(fx + hw + 32, fy, pw - 20, 18);
                obsPass.SetBounds(fx + hw + 32 + pw + 32, fy, sw2 - 20, 18);
                obsTest.SetBounds(20, 162, Math.Max(140, V2.W(obsTest.Text, bf) + 36), 36);
                obsSave.SetBounds(obsTest.Right + 10, 162, Math.Max(160, V2.W(obsSave.Text, bf) + 36), 36);
                obsEdit.SetBounds(20, 214, Math.Max(240, V2.W(obsEdit.Text, bf) + 40), 36);
                obs.SetBounds(JX, y + sy, w, 270); y += 270 + 32;

                p.AutoScrollMinSize = new Size(0, y);
                p.ResumeLayout();
                hero.Invalidate(); ctl.Invalidate();
            };
            refreshPhone();
            refreshDevs();
            int lastW = -1;
            p.Resize += delegate { if (p.ClientSize.Width != lastW && p.ClientSize.Width > 300) { lastW = p.ClientSize.Width; relayout(); } };
            p.VisibleChanged += delegate { if (p.Visible) relayout(); };
            relayout();
        }
    }
}
