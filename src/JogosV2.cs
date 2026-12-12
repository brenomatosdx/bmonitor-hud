using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace PCMonitor
{
    // Aba Jogos no estilo novo (previa: mockups/ajustes-jogos-v2.html): cartao do Modo Gamer com a ultima partida,
    // cartoes do que roda no automatico, tabela dos jogos, memoria e programas, alertas e atalhos por jogo.
    public partial class SettingsForm
    {
        const int JX = 28, JGap = 12;
        SessionInfo jgLast; List<int> jgFps = new List<int>(); double jgPilotGain;
        List<PilotLever> jgPilot = new List<PilotLever>();
        List<GfxTarget> jgGfx = new List<GfxTarget>(); List<GfxState> jgGfxS = new List<GfxState>();
        Dictionary<string, GameEntry> jgStore = new Dictionary<string, GameEntry>();
        Dictionary<string, int> jgFpsBy = new Dictionary<string, int>();
        ToolTip jgTips;
        V2Drawer jgDrawer;

        static string Cap(string s) { if (string.IsNullOrEmpty(s)) return ""; return char.ToUpperInvariant(s[0]) + s.Substring(1); }

        static string Ago(DateTime t)
        {
            DateTime d = t.Date, now = DateTime.Today;
            if (d == now) return Lang.T("hoje");
            if (d == now.AddDays(-1)) return Lang.T("ontem");
            return t.ToString("d MMM", CultureInfo.CurrentCulture);
        }
        static string Dur(int secs)
        {
            int m = Math.Max(1, secs / 60);
            return m >= 60 ? (m / 60) + " h " + (m % 60) + " min" : m + " min";
        }

        void JgLoad()
        {
            jgLast = null; jgFps.Clear(); jgPilotGain = 0; jgFpsBy.Clear();
            try
            {
                List<SessionInfo> ss = SessionStore.Load();
                foreach (SessionInfo s in ss)
                {
                    if (jgLast == null || s.Start > jgLast.Start) jgLast = s;
                    string k = (s.Name ?? "").ToLowerInvariant(); int old;
                    if (s.AvgFps > 0 && (!jgFpsBy.TryGetValue(k, out old) || true)) jgFpsBy[k] = s.AvgFps;   // a lista vem em ordem: fica a mais recente
                }
                if (jgLast != null)
                {
                    string f = Path.Combine(SessionStore.Folder(), jgLast.File);
                    if (File.Exists(f))
                    {
                        string[] lines = File.ReadAllLines(f);
                        for (int i = 1; i < lines.Length; i++)
                        {
                            int c = lines[i].IndexOf(','); int v;
                            if (c > 0 && int.TryParse(lines[i].Substring(0, c), out v) && v > 0) jgFps.Add(v);
                        }
                    }
                }
            }
            catch { }
            try { jgPilot = AutoPilot.LoadAll(); } catch { jgPilot = new List<PilotLever>(); }
            if (jgLast != null)
                foreach (PilotLever l in jgPilot) if (l.Status == 1 && string.Equals(l.Game, jgLast.Name, StringComparison.OrdinalIgnoreCase)) jgPilotGain += l.GainAvg;
            jgGfx.Clear(); jgGfxS.Clear();
            try { foreach (GfxTarget t in GfxTuner.Find()) { jgGfx.Add(t); jgGfxS.Add(GfxTuner.Load(t)); } } catch { }
        }

        // o que o piloto achou num jogo: texto e se e ganho
        string PilotOf(string game, out bool good)
        {
            good = false; double gain = 0; int kept = 0, testing = 0, done = 0, total = 0;
            foreach (PilotLever l in jgPilot)
            {
                if (!string.Equals(l.Game, game, StringComparison.OrdinalIgnoreCase)) continue;
                total++;
                if (l.Status == 1) { kept++; gain += l.GainAvg; done++; }
                else if (l.Status == 0) testing++;
                else done++;
            }
            if (total == 0) return Lang.T("Ainda não testado");
            if (kept > 0) { good = true; int p = (int)Math.Round(gain * 100); return (p >= 0 ? "+" : "") + p + "% FPS"; }
            if (testing > 0) return string.Format(Lang.T("Testando, {0} de {1}"), done, total);
            return Lang.T("Sem ganho neste jogo");
        }

        void BuildGame(Panel p)
        {
            p.AutoScroll = true;
            p.MouseEnter += delegate { p.Focus(); };
            jgTips = new ToolTip(); jgTips.InitialDelay = 300; jgTips.AutoPopDelay = 12000;
            JgLoad();
            List<Action> lay = new List<Action>();   // cada bloco se posiciona de novo quando a aba muda de largura
            int total = 0;

            // ---------- titulo ----------
            V2Head title = new V2Head(); title.Big = true; title.Text = Lang.T("Jogos"); title.Meta = Lang.T("O que o programa faz enquanto você joga");
            p.Controls.Add(title);

            // ---------- Modo Gamer ----------
            V2Card hero = new V2Card(); p.Controls.Add(hero);
            GamerButton tg = new GamerButton(); tg.Primary = true; tg.Text = Lang.T("Ligar agora"); tg.SetBounds(24, 148, 132, 36);
            tg.Click += delegate { hud.ToggleGame(); };
            hero.Controls.Add(tg);
            CheckBox autoChk = Chk(hero, Lang.T("Ligar sozinho quando um jogo da lista abrir"), 24, 200, 340, 24,
                delegate { return AppSettings.GmAuto; }, delegate(bool v) { AppSettings.GmAuto = v; }, false);
            jgTips.SetToolTip(autoChk, Lang.T("O Modo Gamer liga quando um destes jogos abre e desliga quando ele fecha."));
            string[] chipT = { Lang.T("Plano Alto Desempenho"), Lang.T("Ventoinhas da GPU em 100%"), Lang.T("Ventoinhas da placa-mãe em 100%"), Lang.T("Limpa a RAM"),
                Lang.T("Fecha programas"), Lang.T("Para serviços"), Lang.T("Baixa a prioridade do resto"), Lang.T("Prioridade alta para o jogo") };
            string[] chipH = { Lang.T("A CPU fica a 100% e a tela e o PC não desligam enquanto o Modo Gamer estiver ligado."),
                Lang.T("Funciona se o driver da placa de vídeo permitir."),
                Lang.T("Precisa do driver de sensores (aba Sensores) e de uma placa compatível. Sem isso, as ventoinhas seguem a curva da BIOS."),
                Lang.T("A limpeza nunca mexe no programa em primeiro plano (o jogo). Liberar RAM é temporário: o Windows recarrega o que precisar."),
                Lang.T("Escolha quais em Programas e serviços, mais abaixo."),
                Lang.T("Escolha quais em Programas e serviços, mais abaixo."),
                Lang.T("Os programas pesados que não são o jogo ficam com prioridade menor. Tudo volta ao normal ao desligar."),
                Lang.T("Sobe a prioridade do jogo no Windows. Pode ajudar o FPS, mas jogos com anti-cheat rígido podem reclamar: nesses, deixe desligado.") };
            Func<bool>[] chipG = {
                delegate { return AppSettings.GmPowerPlan; }, delegate { return AppSettings.GmGpuFans; }, delegate { return AppSettings.GmBoardFans; },
                delegate { return AppSettings.GmCleanRam; }, delegate { return AppSettings.GmClosePrograms; }, delegate { return AppSettings.GmServices; },
                delegate { return AppSettings.GmBackground; }, delegate { return AppSettings.GmPriority; } };
            Action<bool>[] chipS = {
                delegate(bool v) { AppSettings.GmPowerPlan = v; }, delegate(bool v) { AppSettings.GmGpuFans = v; }, delegate(bool v) { AppSettings.GmBoardFans = v; },
                delegate(bool v) { AppSettings.GmCleanRam = v; }, delegate(bool v) { AppSettings.GmClosePrograms = v; }, delegate(bool v) { AppSettings.GmServices = v; },
                delegate(bool v) { AppSettings.GmBackground = v; }, delegate(bool v) { AppSettings.GmPriority = v; } };
            List<V2Chip> heroChips = new List<V2Chip>();
            for (int i = 0; i < chipT.Length; i++)
            {
                V2Chip c = new V2Chip(); c.Text = chipT[i]; c.Get = chipG[i]; c.Set = chipS[i];
                if (i == 4) c.Count = AppSettings.CloseList.Count.ToString();
                if (i == 5) c.Count = AppSettings.ServiceList.Count.ToString();
                jgTips.SetToolTip(c, chipH[i]); hero.Controls.Add(c); heroChips.Add(c);
            }
            int heroTop = 240;
            hero.Draw = delegate(Graphics g)
            {
                int cw = hero.Width, half = cw / 2;
                bool on = GameMode.On;
                string st = on ? Lang.T("Ligado") : Lang.T("Desligado");
                Font fp = Fonts.Sans(8.5f); int pw = V2.W(st, fp) + 34;
                V2.Box(g, new Rectangle(24, 24, pw, 24), 12, Theme.Panel2, Theme.Line);
                V2.Dot(g, 37, 36, 6, on ? Theme.Accent : Theme.Muted);
                V2.T(g, st, fp, on ? Theme.Text : Theme.Dim, 48, 24, pw - 22, 24, V2.One | TextFormatFlags.VerticalCenter);
                V2.T(g, Lang.T("Modo Gamer"), Fonts.SansSemi(17f), Theme.Text, 24, 60);
                V2.T(g, Lang.T("Deixa o PC pronto para jogar e volta tudo ao normal quando você desliga."), Fonts.Sans(9.5f), Theme.Dim, 24, 98, half - 56, 44, V2.Para);
                // atalho
                string hk = ""; try { if (AppSettings.HkKeys[1] != 0) hk = HotkeyUtil.Describe(AppSettings.HkMods[1], AppSettings.HkKeys[1]); } catch { }
                if (hk.Length > 0)
                {
                    int x = 24 + tg.Width + 18;
                    V2.T(g, Lang.T("Atalho"), Fonts.Sans(8.5f), Theme.Muted, x, 148, 60, 36, V2.One | TextFormatFlags.VerticalCenter);
                    x += V2.W(Lang.T("Atalho"), Fonts.Sans(8.5f)) + 8;
                    foreach (string k in hk.Split('+')) { string kk = k.Trim(); if (kk.Length == 0) continue; x += V2.Keycap(g, kk, x, 156) + 6; }
                }
                using (Pen pn = new Pen(Theme.Line)) { g.DrawLine(pn, half, 24, half, heroTop - 24); g.DrawLine(pn, 24, heroTop, cw - 24, heroTop); }
                V2.T(g, Lang.T("Ao ligar, o app"), Fonts.Sans(8.5f), Theme.Dim, 24, heroTop + 16, 130, 32, V2.One | TextFormatFlags.VerticalCenter);
                DrawLastMatch(g, new Rectangle(half + 32, 24, cw - half - 56, heroTop - 44));
            };
            lay.Add(delegate
            {
                int w = p.ClientSize.Width - 2 * JX;
                int x = 168, y = heroTop + 16, right = w - 24;
                foreach (V2Chip c in heroChips)
                {
                    int cw = c.PrefWidth();
                    if (x + cw > right && x > 168) { x = 168; y += 40; }
                    c.SetBounds(x, y, cw, 32); x += cw + 8;
                }
                autoChk.Width = Math.Min(w / 2 - 48, V2.W(autoChk.Text, autoChk.Font) + 48);
                hero.Size = new Size(w, y + 32 + 24);
            });

            // ---------- No automatico ----------
            V2Head autoHead = new V2Head(); autoHead.Text = Lang.T("No automático"); autoHead.Meta = Lang.T("Clique num cartão para ver os detalhes"); p.Controls.Add(autoHead);
            V2Card[] tiles = new V2Card[3];
            string[] tT = { Lang.T("Piloto de FPS"), Lang.T("Gráficos automáticos"), Lang.T("Escudo pré-partida") };
            string[] tI = { "aim", "monitor", "shield" };
            string[] tD = { Lang.T("Testa um ajuste por vez durante a partida e só mantém o que aumenta o FPS"),
                Lang.T("Você escolhe a meta de FPS e o programa ajusta os gráficos do jogo"),
                Lang.T("Prepara o PC quando um jogo abre: pausa atualizações e libera memória") };
            string[] tL = { Lang.T("Ver o que descobriu"), Lang.T("Escolher jogos e metas"), Lang.T("Ver proteções") };
            string[] shieldK = { "escudo_wu", "escudo_od", "escudo_ram", "escudo_avisos" };
            for (int i = 0; i < 3; i++)
            {
                int ti = i;
                V2Card t = new V2Card(); t.Clickable = true; tiles[i] = t; p.Controls.Add(t);
                CheckBox sw = null;
                if (i == 0) sw = Chk(t, "", 0, 0, 30, 20, delegate { return AutoPilot.Enabled; }, delegate(bool v) { Prefs.Set("piloto", v); t.Invalidate(); }, false);
                if (i == 2) sw = Chk(t, "", 0, 0, 30, 20, delegate { return Shield.Enabled; }, delegate(bool v) { Prefs.Set("escudo", v); t.Invalidate(); }, false);
                if (sw != null) { jgTips.SetToolTip(sw, i == 0 ? Lang.T("Testar sozinho o que melhora o FPS em cada jogo") : Lang.T("Preparar o PC sozinho quando um jogo abrir")); t.Resize += delegate { sw.Location = new Point(t.Width - 50, 25); }; }
                t.Draw = delegate(Graphics g)
                {
                    int w = t.Width;
                    V2.IconBox(g, tI[ti], 20, 20);
                    V2.T(g, tT[ti], Fonts.SansSemi(10f), Theme.Text, 62, 20, w - (ti == 1 ? 82 : 116), 30, V2.One | TextFormatFlags.VerticalCenter);
                    V2.T(g, tD[ti], Fonts.Sans(9f), Theme.Dim, 20, 62, w - 40, 52, V2.Para);
                    string left = "", right = ""; double pg = -1; int segs = 0, segOn = 0;
                    if (ti == 0)
                    {
                        string game = ""; int done = 0, tot = 0, kept = 0;
                        foreach (PilotLever l in jgPilot) if (l.Status == 0) { game = l.Game; break; }
                        if (game.Length > 0)
                        {
                            foreach (PilotLever l in jgPilot) if (l.Game == game) { tot++; if (l.Status != 0) done++; }
                            GameEntry ge; string nm = jgStore.TryGetValue(game, out ge) ? ge.Name : Cap(game);
                            left = Lang.T("Testando em") + " " + nm; right = done + " " + Lang.T("de") + " " + tot; pg = tot > 0 ? done / (double)tot : 0;
                        }
                        else
                        {
                            foreach (PilotLever l in jgPilot) if (l.Status == 1) kept++;
                            left = kept > 0 ? string.Format(Lang.T("{0} ajustes mantidos"), kept) : (AutoPilot.Enabled ? Lang.T("Esperando a próxima partida") : Lang.T("Desligado"));
                        }
                    }
                    else if (ti == 1)
                    {
                        int n = 0, meta = -1;
                        for (int k = 0; k < jgGfxS.Count; k++) if (jgGfxS[k].On) { n++; if (meta < 0) meta = jgGfxS[k].Meta; }
                        left = n == 0 ? (jgGfx.Count > 0 ? string.Format(Lang.T("{0} jogos compatíveis"), jgGfx.Count) : Lang.T("Nenhum jogo compatível achado"))
                            : (meta > 0 ? string.Format(Lang.T("Meta de {0} FPS"), meta) : Lang.T("Meta: taxa da tela"));
                        if (n > 0) right = n + " " + (n == 1 ? Lang.T("jogo") : Lang.T("jogos"));
                    }
                    else
                    {
                        segs = 4; foreach (string k in shieldK) if (Shield.Item(k)) segOn++;
                        left = string.Format(Lang.T("{0} de {1} proteções ligadas"), Shield.Enabled ? segOn : 0, 4);
                    }
                    V2.T(g, left, Fonts.Sans(9f), Theme.Text, 20, 122, w - 100, 20, V2.One);
                    if (right.Length > 0) V2.T(g, right, Fonts.Mono(8.5f), Theme.Dim, w - 100, 122, 80, 20, V2.One | TextFormatFlags.Right);
                    if (pg >= 0)
                    {
                        V2.Box(g, new Rectangle(20, 148, w - 40, 4), 2, V2.Surface3, Color.Empty);
                        if (pg > 0) V2.Box(g, new Rectangle(20, 148, Math.Max(4, (int)((w - 40) * pg)), 4), 2, Theme.Accent, Color.Empty);
                    }
                    if (segs > 0)
                    {
                        int sw2 = (w - 40 - 3 * 6) / 4;
                        for (int k = 0; k < 4; k++) V2.Box(g, new Rectangle(20 + k * (sw2 + 6), 148, sw2, 4), 2, Shield.Enabled && Shield.Item(shieldK[k]) ? Theme.Accent : V2.Surface3, Color.Empty);
                    }
                    Font fl = Fonts.Sans(8.5f); int lw = V2.W(tL[ti], fl);
                    V2.T(g, tL[ti], fl, Theme.Muted, 20, 166, lw + 2, 18, V2.One);
                    V2.Icon(g, "chev", 22 + lw, 168, 12, Theme.Muted);
                };
                t.Click += delegate { JgOpen(ti); };
            }
            lay.Add(delegate
            {
                int w = p.ClientSize.Width - 2 * JX, tw = (w - 2 * JGap) / 3;
                for (int i = 0; i < 3; i++) tiles[i].Size = new Size(i == 2 ? w - 2 * (tw + JGap) : tw, 198);
            });

            // ---------- Seus jogos ----------
            V2Head gamesHead = new V2Head(); gamesHead.Text = Lang.T("Seus jogos"); p.Controls.Add(gamesHead);
            CheckBox autoFind = Chk(p, Lang.T("Procurar jogos novos sozinho"), 0, 0, 220, 24,
                delegate { return Prefs.On("auto_jogos"); }, delegate(bool v) { Prefs.Set("auto_jogos", v); }, false);
            jgTips.SetToolTip(autoFind, Lang.T("Procura nas suas lojas (Steam, Epic, GOG, Riot, Rockstar, Xbox) e nos programas abertos. Depois é só marcar quais ligam o Modo Gamer."));
            GamerButton addG = new GamerButton(); addG.Text = "+  " + Lang.T("Adicionar jogo"); addG.Size = new Size(150, 32); p.Controls.Add(addG);
            V2Games table = new V2Games(); p.Controls.Add(table);
            table.Heads = new string[] { Lang.T("Jogo"), Lang.T("Loja"), Lang.T("Liga o Modo Gamer"), Lang.T("Piloto"), Lang.T("FPS médio") };
            table.Empty = Lang.T("Nenhum jogo na lista. Use Adicionar jogo para escolher entre os instalados.");
            Action fillGames = null;
            fillGames = delegate
            {
                table.Rows.Clear();
                foreach (string proc in AppSettings.GameList)
                {
                    V2Games.Row r = new V2Games.Row(); r.Proc = proc;
                    GameEntry ge; if (jgStore.TryGetValue(proc, out ge)) { r.Name = ge.Name; r.Store = ge.Source == "Aberto agora" ? "" : ge.Source; } else r.Name = Cap(proc);
                    GameProfile gp = AppSettings.FindProfile(proc); r.Auto = gp == null || gp.GmAuto;
                    r.Pilot = PilotOf(proc, out r.PilotGood);
                    int f; r.Fps = jgFpsBy.TryGetValue(proc.ToLowerInvariant(), out f) ? f : -1;
                    table.Rows.Add(r);
                }
                gamesHead.Meta = AppSettings.GameList.Count == 0 ? "" : string.Format(AppSettings.GameList.Count == 1 ? Lang.T("{0} jogo na lista") : Lang.T("{0} jogos na lista"), AppSettings.GameList.Count);
                gamesHead.Invalidate(); table.Invalidate();
            };
            table.ToggleAuto = delegate(V2Games.Row r)
            {
                GameProfile gp = AppSettings.FindProfile(r.Proc);
                if (gp == null) { gp = new GameProfile(); gp.Name = r.Proc; AppSettings.Profiles.Add(gp); }
                gp.GmAuto = !gp.GmAuto; r.Auto = gp.GmAuto; AppSettings.Save();
            };
            fillGames();
            refreshers.Add(delegate { fillGames(); });
            Action relayout = null;
            ContextMenuStrip addMenu = new ContextMenuStrip(); Theme.StyleMenu(addMenu);
            addMenu.Items.Add(Lang.T("Escolher entre os jogos instalados..."), null, delegate
            {
                using (GamePickerForm gp = new GamePickerForm()) { if (gp.ShowDialog(this) == DialogResult.OK) { AppSettings.Save(); fillGames(); relayout(); } }
            });
            addMenu.Items.Add(Lang.T("Adicionar o jogo em foco (em 5 s)"), null, delegate
            {
                int left = 5; addG.Enabled = false;
                System.Windows.Forms.Timer t = new System.Windows.Forms.Timer(); t.Interval = 1000;
                t.Tick += delegate
                {
                    left--;
                    if (left > 0) { addG.Text = Lang.T("Abra o jogo agora... ") + left; return; }
                    t.Stop(); t.Dispose(); addG.Enabled = true; addG.Text = "+  " + Lang.T("Adicionar jogo");
                    try
                    {
                        Process fg = Process.GetProcessById(ProgramTools.ForegroundPid());
                        string name = fg.ProcessName.ToLowerInvariant();
                        if (fg.Id == Process.GetCurrentProcess().Id || ProgramTools.IsProtected(name))
                        { MessageBox.Show(this, Lang.T("Esse programa não pode ser adicionado (é o próprio HUD ou do sistema). Deixe o jogo em primeiro plano."), Lang.T("Jogos"), MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
                        List<string> l = new List<string>(AppSettings.GameList); if (!l.Contains(name)) l.Add(name);
                        AppSettings.GameList = l; AppSettings.Save(); fillGames(); relayout();
                    }
                    catch { }
                };
                t.Start();
            });
            addG.Click += delegate { addMenu.Show(addG, new Point(0, addG.Height + 4)); };
            lay.Add(delegate { table.Size = new Size(p.ClientSize.Width - 2 * JX, table.PrefHeight); });

            // ---------- Memoria e programas ----------
            V2Head memHead = new V2Head(); memHead.Text = Lang.T("Memória e programas"); p.Controls.Add(memHead);
            V2Card ram = new V2Card(); p.Controls.Add(ram);
            CheckBox ramSw = Chk(ram, "", 0, 0, 30, 20, delegate { return AppSettings.AutoRam; }, delegate(bool v) { AppSettings.AutoRam = v; ram.Invalidate(); }, false);
            jgTips.SetToolTip(ramSw, Lang.T("Limpar sozinho quando a RAM passar do limite"));
            V2Slider sl = new V2Slider(); sl.Min = 50; sl.Max = 95; sl.Value = Math.Max(50, Math.Min(95, AppSettings.AutoRamLimit)); ram.Controls.Add(sl);
            sl.ValueChanged += delegate { AppSettings.AutoRamLimit = sl.Value; ram.Invalidate(); };
            V2Stepper stp = new V2Stepper(); stp.Min = 1; stp.Max = 60; stp.Suffix = " min"; stp.Value = Math.Max(1, Math.Min(60, AppSettings.AutoRamCooldown)); ram.Controls.Add(stp);
            stp.ValueChanged += delegate { AppSettings.AutoRamCooldown = stp.Value; };
            refreshers.Add(delegate { sl.Value = Math.Max(50, Math.Min(95, AppSettings.AutoRamLimit)); stp.Value = Math.Max(1, Math.Min(60, AppSettings.AutoRamCooldown)); sl.Invalidate(); stp.Invalidate(); });
            GamerButton ramNow = new GamerButton(); ramNow.Text = Lang.T("Limpar agora"); ramNow.SetBounds(20, 212, 124, 32); ram.Controls.Add(ramNow);
            ramNow.Click += delegate { try { hud.Mon.CleanRamAsync(); } catch { } };
            jgTips.SetToolTip(ramNow, Lang.T("A limpeza nunca mexe no programa em primeiro plano (o jogo). Liberar RAM é temporário: o Windows recarrega o que precisar."));
            ram.Draw = delegate(Graphics g)
            {
                int w = ram.Width;
                V2.IconBox(g, "ram", 20, 20);
                V2.T(g, Lang.T("Memória RAM"), Fonts.SansSemi(10.5f), Theme.Text, 62, 20, w - 124, 30, V2.One | TextFormatFlags.VerticalCenter);
                double used = 0, tot = 0, pct = 0;
                try { used = hud.Mon.RamUsedGB; tot = hud.Mon.RamTotalGB; pct = hud.Mon.RamPercent; } catch { }
                V2.T(g, Lang.T("Em uso agora"), Fonts.Sans(9f), Theme.Dim, 20, 72, w / 2, 20, V2.One);
                if (tot > 0) V2.T(g, used.ToString("0.0") + " " + Lang.T("de") + " " + Math.Round(tot) + " GB", Fonts.Mono(8.5f), Theme.Text, w / 2, 72, w / 2 - 20, 20, V2.One | TextFormatFlags.Right);
                V2.Box(g, new Rectangle(20, 96, w - 40, 6), 3, V2.Surface3, Color.Empty);
                if (pct > 0) V2.Box(g, new Rectangle(20, 96, Math.Max(6, (int)((w - 40) * Math.Min(100, pct) / 100)), 6), 3, pct >= sl.Value ? Theme.Warn : Theme.Line2, Color.Empty);
                int mx = 20 + (int)((w - 40) * sl.Value / 100.0);
                using (Pen pn = new Pen(AppSettings.AutoRam ? Theme.Accent : Theme.Dim, 2)) g.DrawLine(pn, mx, 92, mx, 106);
                V2.T(g, Lang.T("Limpar sozinho acima de"), Fonts.Sans(9f), Theme.Text, 20, 124, sl.Left - 32, 24, V2.One | TextFormatFlags.VerticalCenter);
                V2.T(g, sl.Value + "%", Fonts.MonoSemi(9f), Theme.Text, w - 64, 124, 44, 24, V2.One | TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
                V2.T(g, Lang.T("Esperar entre limpezas"), Fonts.Sans(9f), Theme.Text, 20, 164, w - 160, 32, V2.One | TextFormatFlags.VerticalCenter);
            };
            V2Card prog = new V2Card(); p.Controls.Add(prog);
            GamerButton pickP = new GamerButton(); pickP.Text = Lang.T("Escolher programas"); prog.Controls.Add(pickP);
            GamerButton pickS = new GamerButton(); pickS.Text = Lang.T("Escolher serviços"); prog.Controls.Add(pickS);
            pickP.Click += delegate { using (ProgramsForm f = new ProgramsForm()) f.ShowDialog(this); heroChips[4].Count = AppSettings.CloseList.Count.ToString(); heroChips[4].Invalidate(); prog.Invalidate(); relayout(); };
            pickS.Click += delegate { using (ServicesForm f = new ServicesForm()) f.ShowDialog(this); heroChips[5].Count = AppSettings.ServiceList.Count.ToString(); heroChips[5].Invalidate(); prog.Invalidate(); relayout(); };
            jgTips.SetToolTip(pickP, Lang.T("Navegador, chat, launchers... Programas do Windows, antivírus e anti-cheat ficam protegidos."));
            jgTips.SetToolTip(pickS, Lang.T("Serviços que não são do Windows (como no MSCONFIG): são parados no Modo Gamer e voltam ao desligar."));
            prog.Draw = delegate(Graphics g)
            {
                int w = prog.Width;
                V2.IconBox(g, "list", 20, 20);
                V2.T(g, Lang.T("Programas e serviços"), Fonts.SansSemi(10.5f), Theme.Text, 62, 20, w - 84, 30, V2.One | TextFormatFlags.VerticalCenter);
                TagRow(g, Lang.T("Fechar ao ligar o Modo Gamer"), AppSettings.CloseList, Lang.T("programas"), Lang.T("nenhum programa escolhido"), 20, 70, w - 40);
                TagRow(g, Lang.T("Parar ao ligar o Modo Gamer"), AppSettings.ServiceList, Lang.T("serviços"), Lang.T("nenhum serviço escolhido"), 20, 134, w - 40);
                V2.T(g, Lang.T("Windows, antivírus e anti-cheat ficam protegidos"), Fonts.Sans(8.5f), Theme.Muted, 20, 252, w - 40, 18, V2.One);
            };
            lay.Add(delegate
            {
                int w = p.ClientSize.Width - 2 * JX, cw = (w - JGap) / 2;
                ram.Size = new Size(cw, 284); prog.Size = new Size(w - cw - JGap, 284);
                ramSw.Location = new Point(cw - 50, 25);
                int sw3 = Math.Max(80, Math.Min(150, cw - 84 - 20 - V2.W(Lang.T("Limpar sozinho acima de"), Fonts.Sans(9f)) - 24)); sl.SetBounds(cw - 72 - sw3, 124, sw3, 24);
                stp.SetBounds(cw - 20 - 112, 164, 112, 32);
                pickP.SetBounds(20, 204, Math.Min(170, (prog.Width - 52) / 2), 32);
                pickS.SetBounds(pickP.Right + 12, 204, pickP.Width, 32);
            });

            // ---------- Alertas ----------
            V2Head alHead = new V2Head(); alHead.Text = Lang.T("Alertas durante o jogo"); p.Controls.Add(alHead);
            CheckBox alOn = Chk(p, Lang.T("Aviso discreto na tela"), 0, 0, 200, 24, delegate { return AppSettings.AlertsOn; }, delegate(bool v) { AppSettings.AlertsOn = v; }, false);
            jgTips.SetToolTip(alOn, Lang.T("Mostrar um aviso discreto na tela quando algo der problema"));
            V2Card alCard = new V2Card(); p.Controls.Add(alCard);
            List<V2Chip> alChips = new List<V2Chip>();
            string[] alN = { Lang.T("Temperatura alta"), Lang.T("Memória cheia (RAM ou vídeo)"), Lang.T("Ping alto"), Lang.T("Queda forte de FPS"), Lang.T("Travadas frequentes") };
            for (int ai = 0; ai < 5; ai++)
            {
                int bit = 1 << ai;
                V2Chip c = new V2Chip(); c.Text = alN[ai];
                c.Get = delegate { return (AppSettings.AlertMask & bit) != 0; };
                c.Set = delegate(bool v) { if (v) AppSettings.AlertMask |= bit; else AppSettings.AlertMask &= ~bit; };
                alCard.Controls.Add(c); alChips.Add(c);
            }
            V2Chip bat = new V2Chip(); bat.Text = Lang.T("Notebook na bateria"); bat.Get = delegate { return AppSettings.BatteryAlert; }; bat.Set = delegate(bool v) { AppSettings.BatteryAlert = v; };
            alCard.Controls.Add(bat); alChips.Add(bat);
            V2Chip osd = new V2Chip(); osd.Text = Lang.T("Aviso ao ligar ou desligar o Modo Gamer"); osd.Get = delegate { return AppSettings.GmOsd; }; osd.Set = delegate(bool v) { AppSettings.GmOsd = v; };
            alCard.Controls.Add(osd); alChips.Add(osd);
            lay.Add(delegate
            {
                int w = p.ClientSize.Width - 2 * JX, x = 20, y = 20;
                foreach (V2Chip c in alChips)
                {
                    int cw = c.PrefWidth();
                    if (x + cw > w - 20 && x > 20) { x = 20; y += 40; }
                    c.SetBounds(x, y, cw, 32); x += cw + 8;
                }
                alCard.Size = new Size(w, y + 32 + 20);
            });

            // ---------- Por jogo ----------
            V2Head perHead = new V2Head(); perHead.Text = Lang.T("Por jogo"); p.Controls.Add(perHead);
            string[] lT = { Lang.T("Perfis por jogo"), Lang.T("Prioridade por jogo"), Lang.T("Modo Foco") };
            string[] lD = { Lang.T("Barra e alertas por jogo"), Lang.T("Prioridade e núcleos"), Lang.T("Três perfis de desempenho") };
            string[] lI = { "gamepad", "activity", "focus" };
            Action[] lA = { delegate { new ProfilesForm().Show(); }, delegate { new GamePrioForm().Show(); }, delegate { new FocusForm(hud.Mon).Show(); } };
            V2Card[] links = new V2Card[3];
            for (int i = 0; i < 3; i++)
            {
                int li = i; V2Card c = new V2Card(); c.Clickable = true; links[i] = c; p.Controls.Add(c);
                c.Draw = delegate(Graphics g)
                {
                    V2.IconBox(g, lI[li], 18, 21);
                    V2.T(g, lT[li], Fonts.SansSemi(9.5f), Theme.Text, 60, 17, c.Width - 96, 20, V2.One);
                    V2.T(g, lD[li], Fonts.Sans(8.5f), Theme.Dim, 60, 38, c.Width - 96, 18, V2.One);
                    V2.Icon(g, "chev", c.Width - 32, 28, 14, Theme.Muted);
                };
                c.Click += delegate { try { lA[li](); } catch { } };
            }
            lay.Add(delegate
            {
                int w = p.ClientSize.Width - 2 * JX, tw = (w - 2 * JGap) / 3;
                for (int i = 0; i < 3; i++) links[i].Size = new Size(i == 2 ? w - 2 * (tw + JGap) : tw, 72);
            });

            // ---------- posicoes ----------
            relayout = delegate
            {
                p.SuspendLayout();
                foreach (Action a in lay) a();
                int w = p.ClientSize.Width - 2 * JX, sy = p.AutoScrollPosition.Y, y = 24;
                title.SetBounds(JX, y + sy, w, 52); y += 64;
                hero.Location = new Point(JX, y + sy); y += hero.Height + 32;
                autoHead.SetBounds(JX, y + sy, w, 24); y += 36;
                int tx = JX; foreach (V2Card t in tiles) { t.Location = new Point(tx, y + sy); tx += t.Width + JGap; } y += tiles[0].Height + 32;
                gamesHead.SetBounds(JX, y + sy, w / 2, 32);
                addG.Location = new Point(JX + w - addG.Width, y + sy);
                autoFind.Width = V2.W(autoFind.Text, autoFind.Font) + 48;
                autoFind.Location = new Point(addG.Left - 16 - autoFind.Width, y + 4 + sy); y += 44;
                table.Location = new Point(JX, y + sy); y += table.Height + 32;
                memHead.SetBounds(JX, y + sy, w, 24); y += 36;
                ram.Location = new Point(JX, y + sy); prog.Location = new Point(ram.Right + JGap, y + sy); y += ram.Height + 32;
                alHead.SetBounds(JX, y + sy, w / 2, 24);
                alOn.Width = V2.W(alOn.Text, alOn.Font) + 48;
                alOn.Location = new Point(JX + w - alOn.Width, y + sy); y += 36;
                alCard.Location = new Point(JX, y + sy); y += alCard.Height + 32;
                perHead.SetBounds(JX, y + sy, w, 24); y += 36;
                tx = JX; foreach (V2Card c in links) { c.Location = new Point(tx, y + sy); tx += c.Width + JGap; } y += links[0].Height + 32;
                total = y;
                p.AutoScrollMinSize = new Size(0, total);
                p.ResumeLayout();
                hero.Invalidate();
            };
            int lastW = -1;
            p.Resize += delegate { if (p.ClientSize.Width != lastW && p.ClientSize.Width > 300) { lastW = p.ClientSize.Width; relayout(); } };
            p.VisibleChanged += delegate { if (p.Visible) relayout(); };
            relayout();

            // estado ao vivo: Modo Gamer e memoria
            System.Windows.Forms.Timer live = new System.Windows.Forms.Timer(); live.Interval = 1000;
            bool lastOn = !GameMode.On;
            live.Tick += delegate
            {
                if (!p.Visible) return;
                bool on = GameMode.On;
                if (on != lastOn) { lastOn = on; tg.Text = on ? Lang.T("Desligar agora") : Lang.T("Ligar agora"); hero.Invalidate(); }
                ram.Invalidate();
            };
            live.Start();
            FormClosed += delegate { live.Stop(); live.Dispose(); };
            tg.Text = GameMode.On ? Lang.T("Desligar agora") : Lang.T("Ligar agora");

            // lojas dos jogos (Steam, Epic...): a procura demora, entao roda em segundo plano
            if (AppSettings.GameList.Count > 0)
                ThreadPool.QueueUserWorkItem(delegate
                {
                    Dictionary<string, GameEntry> d = new Dictionary<string, GameEntry>();
                    try { foreach (GameEntry e in GameScanner.Scan()) foreach (string pr in e.Procs) if (!d.ContainsKey(pr)) d[pr] = e; } catch { }
                    try { BeginInvoke(new MethodInvoker(delegate { jgStore = d; fillGames(); tiles[0].Invalidate(); })); } catch { }
                });
        }

        // linha de etiquetas (programas a fechar, servicos a parar)
        static void TagRow(Graphics g, string head, List<string> items, string unit, string none, int x, int y, int w)
        {
            V2.T(g, head, Fonts.SansSemi(9f), Theme.Text, x, y, w - 110, 20, V2.One);
            V2.T(g, items.Count + " " + unit, Fonts.Mono(8.5f), Theme.Muted, x + w - 110, y, 110, 20, V2.One | TextFormatFlags.Right);
            if (items.Count == 0) { V2.T(g, none, Fonts.Sans(8.5f), Theme.Muted, x, y + 28, w, 20, V2.One); return; }
            Font f = Fonts.Sans(8.5f); int tx = x;
            for (int i = 0; i < items.Count; i++)
            {
                string s = Cap(items[i]); int tw = V2.W(s, f) + 18;
                string more = "+" + (items.Count - i);
                if (tx + tw > x + w - (i < items.Count - 1 ? V2.W(more, f) + 26 : 0))
                {
                    V2.Box(g, new Rectangle(tx, y + 26, V2.W(more, f) + 18, 24), 6, Theme.Panel2, Theme.Line);
                    V2.T(g, more, f, Theme.Dim, tx, y + 26, V2.W(more, f) + 18, 24, V2.One | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                    break;
                }
                V2.Box(g, new Rectangle(tx, y + 26, tw, 24), 6, Theme.Panel2, Theme.Line);
                V2.T(g, s, f, Theme.Dim, tx, y + 26, tw, 24, V2.One | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                tx += tw + 6;
            }
        }

        // resumo e grafico de FPS da ultima partida
        void DrawLastMatch(Graphics g, Rectangle r)
        {
            V2.T(g, Lang.T("Última partida"), Fonts.Sans(9f), Theme.Dim, r.X, r.Y, r.Width / 2, 20, V2.One);
            if (jgLast == null)
            {
                V2.T(g, Lang.T("Jogue uma partida com o app aberto para ver aqui o FPS, o 1% low e as travadas."), Fonts.Sans(9f), Theme.Muted, r.X, r.Y + 40, r.Width, 60, V2.Para);
                return;
            }
            GameEntry ge; string nm = jgStore.TryGetValue(jgLast.Name ?? "", out ge) ? ge.Name : Cap(jgLast.Name);
            V2.T(g, nm + " · " + Ago(jgLast.Start) + ", " + Dur(jgLast.Seconds), Fonts.Sans(8.5f), Theme.Muted, r.X + r.Width / 3, r.Y, r.Width - r.Width / 3, 20, V2.One | TextFormatFlags.Right);
            bool hasG = jgPilotGain > 0.005;
            string[] v = { jgLast.AvgFps.ToString(), jgLast.P1Fps.ToString(), jgLast.Stutters.ToString(), hasG ? "+" + (int)Math.Round(jgPilotGain * 100) + "%" : "" };
            string[] c = { Lang.T("FPS médio"), Lang.T("1% low"), Lang.T("travadas"), Lang.T("com o piloto") };
            int x = r.X;
            for (int i = 0; i < (hasG ? 4 : 3); i++)
            {
                V2.T(g, v[i], Fonts.MonoSemi(17f), i == 3 ? Theme.Good : Theme.Text, x, r.Y + 24);
                V2.T(g, c[i], Fonts.Sans(8.5f), Theme.Dim, x, r.Y + 58);
                x += Math.Max(V2.W(v[i], Fonts.MonoSemi(17f)), V2.W(c[i], Fonts.Sans(8.5f))) + 28;
            }
            Rectangle ch = new Rectangle(r.X + 30, r.Y + 92, r.Width - 30, r.Height - 92 - 18);
            if (jgFps.Count < 4 || ch.Height < 30) return;
            // reduz para no maximo ~1 ponto a cada 3 px
            int n = Math.Max(2, Math.Min(jgFps.Count, ch.Width / 3));
            float[] pts = new float[n]; int mi = 0;
            for (int i = 0; i < n; i++)
            {
                int a = i * jgFps.Count / n, b = Math.Max(a + 1, (i + 1) * jgFps.Count / n); double s = 0;
                for (int k = a; k < b; k++) s += jgFps[k];
                pts[i] = (float)(s / (b - a)); if (pts[i] < pts[mi]) mi = i;
            }
            float lo = float.MaxValue, hi = 0; foreach (float f in pts) { lo = Math.Min(lo, f); hi = Math.Max(hi, f); }
            int step = hi - lo > 300 ? 100 : 50;
            int glo = (int)Math.Floor(lo / step) * step, ghi = (int)Math.Ceiling(hi / step) * step; if (ghi <= glo) ghi = glo + step;
            Func<float, float> Y = delegate(float f) { return ch.Bottom - (f - glo) * ch.Height / (ghi - glo); };
            Font fm = Fonts.Mono(7.5f);
            using (Pen gp = new Pen(Theme.Line))
                for (int gv = glo; gv <= ghi; gv += step)
                {
                    float yy = Y(gv); g.DrawLine(gp, ch.X, yy, ch.Right, yy);
                    V2.T(g, gv.ToString(), fm, Theme.Muted, r.X, (int)yy - 7, 28, 14, V2.One);
                }
            PointF[] line = new PointF[n];
            for (int i = 0; i < n; i++) line[i] = new PointF(ch.X + i * (ch.Width - 1) / (float)(n - 1), Y(pts[i]));
            SmoothingMode om = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath area = new GraphicsPath())
            {
                area.AddLines(line); area.AddLine(line[n - 1], new PointF(line[n - 1].X, ch.Bottom)); area.AddLine(new PointF(line[n - 1].X, ch.Bottom), new PointF(line[0].X, ch.Bottom));
                using (Brush ab = new LinearGradientBrush(new Rectangle(ch.X, ch.Y - 1, ch.Width, ch.Height + 2), Color.FromArgb(40, Theme.Accent), Color.FromArgb(0, Theme.Accent), 90f)) g.FillPath(ab, area);
            }
            float avgY = Y(jgLast.AvgFps);
            if (jgLast.AvgFps > glo && jgLast.AvgFps < ghi) using (Pen dp = new Pen(Theme.Line2)) { dp.DashPattern = new float[] { 3, 3 }; g.DrawLine(dp, ch.X, avgY, ch.Right, avgY); }
            using (Pen lp = new Pen(Theme.Accent, 1.6f)) { lp.LineJoin = LineJoin.Round; g.DrawLines(lp, line); }
            int ri = 0; for (int k = 1; k < jgFps.Count; k++) if (jgFps[k] < jgFps[ri]) ri = k;
            if (jgFps[ri] < jgLast.AvgFps * 0.75f)
            {
                int c0 = Math.Min(n - 1, ri * n / jgFps.Count); mi = c0;
                for (int k = Math.Max(0, c0 - 2); k <= Math.Min(n - 1, c0 + 2); k++) if (pts[k] < pts[mi]) mi = k;
                PointF d = line[mi];
                V2.Dot(g, d.X, d.Y, 9, Theme.Text); V2.Dot(g, d.X, d.Y, 5, Theme.Panel);
                string lbl = string.Format(Lang.T("{0} FPS aos {1} min"), jgFps[ri], ri / 60);
                int lw = V2.W(lbl, Fonts.Sans(8f));
                int lx = (int)d.X + 10; if (lx + lw > ch.Right) lx = (int)d.X - 10 - lw;
                int ly = ch.Bottom - 18;
                using (Pen lp2 = new Pen(Theme.Line2)) { lp2.DashPattern = new float[] { 2, 2 }; g.DrawLine(lp2, d.X, d.Y + 5, d.X, ly + 8); }
                V2.Box(g, new Rectangle(lx - 6, ly, lw + 12, 16), 4, Theme.Panel2, Theme.Line);
                V2.T(g, lbl, Fonts.Sans(8f), Theme.Dim, lx, ly, lw + 2, 16, V2.One | TextFormatFlags.VerticalCenter);
            }
            g.SmoothingMode = om;
            int mins = Math.Max(1, jgFps.Count / 60);
            V2.T(g, "0", fm, Theme.Muted, ch.X, ch.Bottom + 4);
            V2.T(g, (mins / 2) + " min", fm, Theme.Muted, ch.X + ch.Width / 2 - 20, ch.Bottom + 4, 40, 14, V2.One | TextFormatFlags.HorizontalCenter);
            V2.T(g, mins + " min", fm, Theme.Muted, ch.Right - 60, ch.Bottom + 4, 60, 14, V2.One | TextFormatFlags.Right);
        }

        // painel de detalhes dos cartoes do automatico
        void JgOpen(int which)
        {
            if (jgDrawer == null)
            {
                jgDrawer = new V2Drawer(); content.Controls.Add(jgDrawer);
                jgDrawer.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Right;
            }
            jgDrawer.SetBounds(content.ClientSize.Width - 420, 0, 420, content.ClientSize.Height);
            Panel b = jgDrawer.Body; b.Controls.Clear();
            int w = 420 - 40, y = 20;
            Func<string, Font, Color, int> para = delegate(string s, Font f, Color c)
            {
                Label l = new Label(); l.Text = s; l.Font = f; l.ForeColor = c; l.BackColor = Theme.Panel;
                int h = V2.H(s, f, w) + 4; l.SetBounds(20, y, w, h); b.Controls.Add(l); y += h + 10; return h;
            };
            if (which == 0)
            {
                jgDrawer.Title = Lang.T("Piloto de FPS"); jgDrawer.IconName = "aim";
                para(Lang.T("Durante a partida, testa um ajuste por vez (prioridade do jogo, núcleos da CPU, plano de energia) e compara o FPS. Só fica o que melhora de verdade, e passa a valer sozinho. Cada ajuste leva uns 20 a 30 minutos de jogo."), Fonts.Sans(9f), Theme.Dim);
                y += 6; para(Lang.T("O que já descobriu"), Fonts.SansSemi(10f), Theme.Text);
                if (jgPilot.Count == 0) para(Lang.T("Nada ainda. Jogue com o piloto ligado e os resultados aparecem aqui."), Fonts.Sans(9f), Theme.Muted);
                string last = null;
                foreach (PilotLever l in jgPilot)
                {
                    if (l.Game != last) { last = l.Game; GameEntry ge; y += 4; para(jgStore.TryGetValue(l.Game, out ge) ? ge.Name : Cap(l.Game), Fonts.SansSemi(9f), Theme.Text); }
                    para(AutoPilot.LeverName(l.Lever) + ": " + AutoPilot.StatusText(l), Fonts.Sans(9f), l.Status == 1 ? Theme.Good : Theme.Dim);
                }
                GamerButton more = new GamerButton(); more.Text = Lang.T("Ver o relatório completo"); more.SetBounds(20, y + 6, 200, 32); more.Click += delegate { AutoPilot.Open(this); }; b.Controls.Add(more);
            }
            else if (which == 1)
            {
                jgDrawer.Title = Lang.T("Gráficos automáticos"); jgDrawer.IconName = "monitor";
                para(Lang.T("Muda uma configuração por partida, com o jogo fechado. Funciona com GTA V e jogos da Unreal Engine (Palworld e outros)."), Fonts.Sans(9f), Theme.Dim);
                y += 6; para(Lang.T("Jogos compatíveis"), Fonts.SansSemi(10f), Theme.Text);
                if (jgGfx.Count == 0) para(Lang.T("Nenhum jogo compatível achado neste PC."), Fonts.Sans(9f), Theme.Muted);
                for (int i = 0; i < jgGfx.Count; i++)
                {
                    GfxState s = jgGfxS[i];
                    string st = !s.On ? Lang.T("desligado") : (s.Meta > 0 ? string.Format(Lang.T("meta de {0} FPS"), s.Meta) : Lang.T("meta: taxa da tela"));
                    if (s.On && s.Status.Length > 0) st += " · " + s.Status;
                    para(jgGfx[i].Name + ": " + st, Fonts.Sans(9f), s.On ? Theme.Text : Theme.Dim);
                }
                GamerButton more = new GamerButton(); more.Text = Lang.T("Escolher jogos e metas"); more.SetBounds(20, y + 6, 200, 32); more.Click += delegate { new GfxForm().Show(this); }; b.Controls.Add(more);
            }
            else
            {
                jgDrawer.Title = Lang.T("Escudo pré-partida"); jgDrawer.IconName = "shield";
                para(Lang.T("Quando o jogo abre, o escudo confere em poucos segundos o que costuma causar engasgos e já resolve. No fim da partida, tudo o que foi pausado volta a funcionar sozinho, até se o programa fechar de repente."), Fonts.Sans(9f), Theme.Dim);
                y += 6;
                string[] k = { "escudo_wu", "escudo_od", "escudo_ram", "escudo_avisos" };
                string[] t = { Lang.T("Pausar o Windows Update durante a partida"), Lang.T("Pausar o OneDrive durante a partida"), Lang.T("Limpar a memória RAM se estiver acima de 80%"), Lang.T("Avisar o que não dá para resolver sozinho") };
                for (int i = 0; i < 4; i++)
                {
                    string key = k[i];
                    CheckBox c = Chk(b, t[i], 20, y, w, 24, delegate { return Shield.Item(key); }, delegate(bool v) { Prefs.Set(key, v); foreach (Control x in pages[3].Controls) x.Invalidate(); }, false);
                    c.Font = Fonts.Sans(9f); y += 34;
                }
                y += 6; para(Lang.T("Disco cheio, calor, Wi-Fi fraco, antivírus e programas pesados. Também aponta o programa que mais causou engasgos nas últimas partidas daquele jogo."), Fonts.Sans(8.5f), Theme.Muted);
            }
            jgDrawer.Visible = true; jgDrawer.BringToFront(); jgDrawer.Invalidate();
        }
    }
}
