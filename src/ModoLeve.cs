using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PCMonitor
{
    // ══════════════════════════════════════════════════════════════════════════
    //  Modo leve: deixa o Windows mais enxuto (parecido com o LTSC) sem reinstalar.
    //  Propaganda e sugestoes (registro), servicos pouco usados e apps pre-instalados.
    //  Tudo tem como voltar: ajustes e servicos voltam ao valor guardado; app removido abre na Store para instalar de novo.
    // ══════════════════════════════════════════════════════════════════════════
    public class LightReg { public bool M; public string K, N; public int V; }

    public class LightItem
    {
        public string Id = "", Title = "", Why = "";
        public int Group;                 // 0 ajuste, 1 servicos, 2 app
        public LightReg[] Regs;
        public bool On;                   // ja esta no estado leve (ajuste aplicado, servicos desligados, app removido)
        public bool Suggested = true;     // entra no "Marcar sugeridos"
        public string Pfn = "", FullName = "";
    }

    public static class LightMode
    {
        const string Cdm = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";
        const string Adv = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
        const string Srch = @"Software\Microsoft\Windows\CurrentVersion\Search";

        static LightReg U(string k, string n, int v) { LightReg r = new LightReg(); r.M = false; r.K = k; r.N = n; r.V = v; return r; }
        static LightReg M(string k, string n, int v) { LightReg r = new LightReg(); r.M = true; r.K = k; r.N = n; r.V = v; return r; }

        // ── guarda os valores de antes (para desfazer) ──
        static string F() { return AppData.Combine("modoleve.txt"); }
        static Dictionary<string, string> Load()
        {
            Dictionary<string, string> d = new Dictionary<string, string>();
            try { if (File.Exists(F())) foreach (string l in File.ReadAllLines(F(), Encoding.UTF8)) { int i = l.IndexOf('='); if (i > 0) d[l.Substring(0, i)] = l.Substring(i + 1); } } catch { }
            return d;
        }
        static void Save(Dictionary<string, string> d)
        {
            try
            {
                List<string> l = new List<string>(); foreach (KeyValuePair<string, string> kv in d) l.Add(kv.Key + "=" + kv.Value);
                Directory.CreateDirectory(Path.GetDirectoryName(F())); File.WriteAllLines(F(), l.ToArray(), Encoding.UTF8);
            }
            catch { }
        }

        // ── registro ──
        static RegistryKey Base(bool m) { return RegistryKey.OpenBaseKey(m ? RegistryHive.LocalMachine : RegistryHive.CurrentUser, RegistryView.Registry64); }
        static object Get(LightReg r)
        {
            try { using (RegistryKey b = Base(r.M)) using (RegistryKey k = b.OpenSubKey(r.K)) return k == null ? null : k.GetValue(r.N); }
            catch { return null; }
        }
        static bool Put(LightReg r, object v)
        {
            try
            {
                using (RegistryKey b = Base(r.M))
                {
                    if (v == null) { using (RegistryKey k = b.OpenSubKey(r.K, true)) if (k != null) k.DeleteValue(r.N, false); }
                    else using (RegistryKey k = b.CreateSubKey(r.K)) k.SetValue(r.N, Convert.ToInt32(v), RegistryValueKind.DWord);
                }
                return true;
            }
            catch { return false; }
        }
        static bool Is(LightReg r) { object o = Get(r); try { return o != null && Convert.ToInt32(o) == r.V; } catch { return false; } }

        static LightItem T(string id, string title, string why, params LightReg[] regs)
        {
            LightItem it = new LightItem(); it.Id = id; it.Title = title; it.Why = why; it.Group = 0; it.Regs = regs;
            bool all = true; foreach (LightReg r in regs) if (!Is(r)) { all = false; break; }
            it.On = all; return it;
        }

        public static List<LightItem> Tweaks()
        {
            List<LightItem> l = new List<LightItem>();
            l.Add(T("ads", Lang.T("Sugestões e apps instalados sozinhos"), Lang.T("Para de instalar apps de propaganda e de mostrar sugestões no Iniciar e nas Configurações."),
                U(Cdm, "SilentInstalledAppsEnabled", 0), U(Cdm, "SystemPaneSuggestionsEnabled", 0), U(Cdm, "SoftLandingEnabled", 0),
                U(Cdm, "PreInstalledAppsEnabled", 0), U(Cdm, "OemPreInstalledAppsEnabled", 0),
                U(Cdm, "SubscribedContent-338388Enabled", 0), U(Cdm, "SubscribedContent-338389Enabled", 0),
                U(Cdm, "SubscribedContent-353694Enabled", 0), U(Cdm, "SubscribedContent-353696Enabled", 0),
                U(Adv, "Start_IrisRecommendations", 0)));
            l.Add(T("lock", Lang.T("Propaganda na tela de bloqueio"), Lang.T("Tira as dicas e curiosidades que aparecem na tela de bloqueio."),
                U(Cdm, "RotatingLockScreenOverlayEnabled", 0), U(Cdm, "SubscribedContent-338387Enabled", 0)));
            l.Add(T("tips", Lang.T("Dicas e avisos de boas-vindas"), Lang.T("Para os avisos de \"aproveite ao máximo o Windows\" e as dicas depois das atualizações."),
                U(Cdm, "SubscribedContent-310093Enabled", 0), U(Cdm, "SubscribedContent-338393Enabled", 0),
                U(@"Software\Microsoft\Windows\CurrentVersion\UserProfileEngagement", "ScoobeSystemSettingEnabled", 0)));
            l.Add(T("web", Lang.T("Busca na web no menu Iniciar"), Lang.T("A busca do Iniciar procura só no PC, sem resultados do Bing."),
                U(@"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions", 1), U(Srch, "BingSearchEnabled", 0)));
            l.Add(T("widgets", Lang.T("Widgets e notícias"), Lang.T("Desliga o painel de widgets e o processo que fica baixando notícias."),
                M(@"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests", 0)));
            l.Add(T("copilot", Lang.T("Copilot"), Lang.T("Desliga o assistente de IA da Microsoft e tira o botão da barra de tarefas."),
                U(@"Software\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", 1),
                M(@"SOFTWARE\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", 1), U(Adv, "ShowCopilotButton", 0)));
            l.Add(T("adid", Lang.T("ID de propaganda"), Lang.T("Os apps deixam de usar um identificador seu para mostrar anúncios personalizados."),
                U(@"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled", 0)));
            LightItem bg = T("bgapps", Lang.T("Apps da Store em segundo plano"), Lang.T("Os apps da Store só rodam quando você os abre. Notificações de alguns apps (como WhatsApp da Store) podem parar."),
                U(@"Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications", "GlobalUserDisabled", 1), U(Srch, "BackgroundAppGlobalToggle", 0));
            bg.Suggested = false; l.Add(bg);
            return l;
        }

        // ── servicos (reaproveita a lista dos Servicos do Windows; os do Xbox ficam de fora) ──
        static List<TuneSvc> Svcs()
        {
            List<TuneSvc> l = new List<TuneSvc>();
            try { foreach (TuneSvc s in ServiceTuner.List()) if (!s.Id.StartsWith("Xbl") && s.Id != "XboxNetApiSvc") l.Add(s); } catch { }
            return l;
        }
        public static LightItem Services()
        {
            LightItem it = new LightItem(); it.Id = "svc"; it.Group = 1;
            it.Title = Lang.T("Serviços pouco usados");
            it.Why = Lang.T("Telemetria, mapas, localização, relatório de erros, fax e outros. Os do Xbox ficam ligados.");
            List<TuneSvc> l = Svcs(); bool all = l.Count > 0; foreach (TuneSvc s in l) if (s.Start != 4) { all = false; break; }
            it.On = all; return it;
        }

        // ── apps pre-instalados que podem sair sem quebrar o Windows ──
        static readonly string[][] KnownApps = new string[][] {
            new string[] { "Microsoft.BingNews", Lang.T("Notícias"), Lang.T("Feed de notícias da Microsoft.") },
            new string[] { "Microsoft.BingWeather", Lang.T("Clima"), Lang.T("Previsão do tempo da Microsoft.") },
            new string[] { "Microsoft.BingSearch", Lang.T("Pesquisa do Bing"), Lang.T("Busca do Bing separada do Windows.") },
            new string[] { "Microsoft.GetHelp", Lang.T("Obter Ajuda"), Lang.T("Suporte da Microsoft por chat.") },
            new string[] { "Microsoft.Getstarted", Lang.T("Dicas"), Lang.T("Dicas e tutoriais do Windows.") },
            new string[] { "Microsoft.MicrosoftSolitaireCollection", Lang.T("Solitaire Collection"), Lang.T("Jogos de cartas com propaganda.") },
            new string[] { "Microsoft.MicrosoftOfficeHub", Lang.T("Microsoft 365 (Office)"), Lang.T("Atalho que oferece a assinatura do Office.") },
            new string[] { "Microsoft.WindowsFeedbackHub", Lang.T("Hub de Comentários"), Lang.T("Envia opiniões à Microsoft.") },
            new string[] { "Microsoft.WindowsMaps", Lang.T("Mapas"), Lang.T("Mapas da Microsoft.") },
            new string[] { "Microsoft.ZuneVideo", Lang.T("Filmes e TV"), Lang.T("Player de vídeo antigo.") },
            new string[] { "Microsoft.People", Lang.T("Pessoas"), Lang.T("Contatos; pouco usado.") },
            new string[] { "Microsoft.Todos", Lang.T("Microsoft To Do"), Lang.T("Lista de tarefas.") },
            new string[] { "Microsoft.PowerAutomateDesktop", Lang.T("Power Automate"), Lang.T("Automação de tarefas; pouco usado em casa.") },
            new string[] { "Clipchamp.Clipchamp", Lang.T("Clipchamp"), Lang.T("Editor de vídeo.") },
            new string[] { "Microsoft.549981C3F5F10", Lang.T("Cortana"), Lang.T("Assistente antigo, descontinuado.") },
            new string[] { "Microsoft.SkypeApp", Lang.T("Skype"), Lang.T("Descontinuado.") },
            new string[] { "Microsoft.MixedReality.Portal", Lang.T("Portal de Realidade Misturada"), Lang.T("Só para óculos de realidade virtual.") },
            new string[] { "Microsoft.Microsoft3DViewer", Lang.T("Visualizador 3D"), Lang.T("Abre modelos 3D.") },
            new string[] { "Microsoft.YourPhone", Lang.T("Vincular ao Celular"), Lang.T("Liga o celular ao PC; tire se não usa.") },
            new string[] { "Microsoft.OutlookForWindows", Lang.T("Outlook (novo)"), Lang.T("E-mail; tire se usa outro.") },
            new string[] { "Microsoft.Windows.DevHome", Lang.T("Dev Home"), Lang.T("Ferramenta para programadores.") },
            new string[] { "MSTeams", Lang.T("Microsoft Teams"), Lang.T("Chat e reuniões; tire se não usa.") },
            new string[] { "MicrosoftTeams", Lang.T("Microsoft Teams (pessoal)"), Lang.T("Chat; tire se não usa.") },
            new string[] { "Microsoft.Copilot", Lang.T("Copilot (app)"), Lang.T("Assistente de IA da Microsoft.") },
            new string[] { "Microsoft.WindowsAlarms", Lang.T("Alarmes e Relógio"), Lang.T("Alarmes, timer e cronômetro.") },
            new string[] { "Microsoft.WindowsSoundRecorder", Lang.T("Gravador de Som"), Lang.T("Grava áudio do microfone.") },
            new string[] { "MicrosoftCorporationII.QuickAssist", Lang.T("Assistência Rápida"), Lang.T("Acesso remoto de suporte.") },
            new string[] { "Microsoft.MicrosoftStickyNotes", Lang.T("Notas Autoadesivas"), Lang.T("Lembretes na tela.") },
            new string[] { "king.com.", Lang.T("Jogos da King (Candy Crush)"), Lang.T("Jogos instalados por propaganda.") },
            new string[] { "Disney.", Lang.T("Disney+"), Lang.T("Instalado por propaganda; tire se não usa.") },
            new string[] { "SpotifyAB.SpotifyMusic", Lang.T("Spotify"), Lang.T("Tire só se não usa.") },
            new string[] { "Facebook.", Lang.T("Facebook / Instagram"), Lang.T("Instalado por propaganda; tire se não usa.") },
            new string[] { "BytedancePte.Ltd.TikTok", Lang.T("TikTok"), Lang.T("Instalado por propaganda; tire se não usa.") },
            new string[] { "AmazonVideo.PrimeVideo", Lang.T("Prime Video"), Lang.T("Tire só se não usa.") },
            new string[] { "5A894077.McAfeeSecurity", Lang.T("McAfee"), Lang.T("Antivírus de teste que vem com o PC; o Windows já tem o Defender.") }
        };

        static string[] Known(string name)
        {
            foreach (string[] k in KnownApps)
                if (k[0].EndsWith(".") ? name.StartsWith(k[0], StringComparison.OrdinalIgnoreCase) : string.Equals(name, k[0], StringComparison.OrdinalIgnoreCase)) return k;
            return null;
        }

        static string PsExe()
        {
            string win = Environment.GetEnvironmentVariable("SystemRoot") ?? @"C:\Windows";
            string dir = (!Environment.Is64BitProcess && Environment.Is64BitOperatingSystem) ? "sysnative" : "System32";
            return Path.Combine(win, dir, @"WindowsPowerShell\v1.0\powershell.exe");
        }
        static string Ps(string script, int timeoutMs)
        {
            string enc = Convert.ToBase64String(Encoding.Unicode.GetBytes("[Console]::OutputEncoding=[Text.Encoding]::UTF8;" + script));
            ProcessStartInfo si = new ProcessStartInfo(PsExe(), "-NoProfile -ExecutionPolicy Bypass -EncodedCommand " + enc);
            si.UseShellExecute = false; si.CreateNoWindow = true; si.RedirectStandardOutput = true; si.RedirectStandardError = true; si.StandardOutputEncoding = Encoding.UTF8;
            using (Process p = Process.Start(si))
            {
                string o = p.StandardOutput.ReadToEnd(); p.StandardError.ReadToEnd();
                p.WaitForExit(timeoutMs); return o;
            }
        }

        // apps conhecidos instalados agora + os que o Modo leve ja removeu (para poder reinstalar)
        public static List<LightItem> Apps()
        {
            List<LightItem> l = new List<LightItem>(); HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string o = Ps("Get-AppxPackage | Where-Object { -not $_.NonRemovable -and -not $_.IsFramework } | ForEach-Object { $_.Name + '|' + $_.PackageFullName + '|' + $_.PackageFamilyName }", 60000);
                foreach (string line in o.Split('\n'))
                {
                    string[] f = line.Trim().Split('|'); if (f.Length < 3) continue;
                    string[] k = Known(f[0]); if (k == null || seen.Contains(f[0])) continue;
                    seen.Add(f[0]);
                    LightItem it = new LightItem(); it.Id = "app:" + f[0]; it.Group = 2; it.Title = k[1]; it.Why = k[2];
                    it.FullName = f[1]; it.Pfn = f[2]; it.On = false; it.Suggested = false; l.Add(it);
                }
            }
            catch (Exception ex) { Log.Write("Modo leve: falha ao listar apps: " + ex.Message); }
            foreach (KeyValuePair<string, string> kv in Load())
            {
                if (!kv.Key.StartsWith("app:")) continue;
                string name = kv.Key.Substring(4); if (seen.Contains(name)) continue;
                string[] k = Known(name);
                LightItem it = new LightItem(); it.Id = kv.Key; it.Group = 2; it.Title = k != null ? k[1] : name; it.Why = k != null ? k[2] : "";
                it.Pfn = kv.Value; it.On = true; it.Suggested = false; l.Add(it);
            }
            l.Sort(delegate(LightItem a, LightItem b) { return string.Compare(a.Title, b.Title, StringComparison.CurrentCultureIgnoreCase); });
            return l;
        }

        // ── aplicar / desfazer um item. Devolve null se deu certo, ou o motivo do erro ──
        public static string Apply(LightItem it)
        {
            Dictionary<string, string> d = Load();
            if (it.Group == 0)
            {
                if (!d.ContainsKey(it.Id))
                {
                    List<string> olds = new List<string>();
                    foreach (LightReg r in it.Regs) { object o = Get(r); olds.Add(o == null ? "-" : Convert.ToString(o)); }
                    d[it.Id] = string.Join(";", olds.ToArray());
                }
                bool ok = true; foreach (LightReg r in it.Regs) ok &= Put(r, r.V);
                Save(d); Log.Write("Modo leve aplicado: " + it.Id);
                return ok ? null : Lang.T("Parte do ajuste não pôde ser gravada.");
            }
            if (it.Group == 1)
            {
                List<string> changed = new List<string>(); string prev; if (d.TryGetValue("svc", out prev) && prev.Length > 0) changed.AddRange(prev.Split(','));
                int fail = 0;
                foreach (TuneSvc s in Svcs()) { if (s.Start == 4) continue; if (ServiceTuner.Set(s, true)) { if (!changed.Contains(s.Id)) changed.Add(s.Id); } else fail++; }
                d["svc"] = string.Join(",", changed.ToArray()); Save(d);
                return fail > 0 ? string.Format(Lang.T("{0} serviço(s) não puderam ser desligados."), fail) : null;
            }
            return null;   // apps sao removidos em lote por RemoveApps
        }

        public static string Undo(LightItem it)
        {
            Dictionary<string, string> d = Load();
            if (it.Group == 0)
            {
                string saved; string[] olds = d.TryGetValue(it.Id, out saved) ? saved.Split(';') : new string[0];
                bool ok = true;
                for (int i = 0; i < it.Regs.Length; i++)
                {
                    string o = i < olds.Length ? olds[i] : "-"; int v;
                    ok &= Put(it.Regs[i], (o == "-" || !int.TryParse(o, out v)) ? (object)null : v);
                }
                d.Remove(it.Id); Save(d); Log.Write("Modo leve desfeito: " + it.Id);
                return ok ? null : Lang.T("Parte do ajuste não pôde ser gravada.");
            }
            if (it.Group == 1)
            {
                string prev; List<string> ids = new List<string>();
                if (d.TryGetValue("svc", out prev) && prev.Length > 0) ids.AddRange(prev.Split(','));
                int fail = 0;
                foreach (TuneSvc s in Svcs()) if ((ids.Count == 0 || ids.Contains(s.Id)) && s.Start == 4 && !ServiceTuner.Set(s, false)) fail++;
                d.Remove("svc"); Save(d);
                return fail > 0 ? string.Format(Lang.T("{0} serviço(s) não puderam ser religados."), fail) : null;
            }
            // app: abre a pagina dele na Microsoft Store para instalar de novo
            try { if (it.Pfn.Length > 0) Process.Start("ms-windows-store://pdp/?PFN=" + it.Pfn); } catch { }
            d.Remove(it.Id); Save(d);
            return null;
        }

        // remove varios apps de uma vez (para o usuario atual). Devolve os que falharam.
        public static List<string> RemoveApps(List<LightItem> apps)
        {
            List<string> fail = new List<string>(); if (apps.Count == 0) return fail;
            StringBuilder sb = new StringBuilder("$l=@(");
            for (int i = 0; i < apps.Count; i++) sb.Append((i > 0 ? "," : "") + "'" + apps[i].FullName.Replace("'", "''") + "'");
            sb.Append("); foreach($p in $l){ try { Remove-AppxPackage -Package $p -ErrorAction Stop; 'OK|'+$p } catch { 'ERR|'+$p } }");
            string o = "";
            try { o = Ps(sb.ToString(), 600000); } catch (Exception ex) { Log.Write("Modo leve: remover apps: " + ex.Message); }
            Dictionary<string, string> d = Load();
            foreach (LightItem it in apps)
            {
                if (o.Contains("OK|" + it.FullName)) { d[it.Id] = it.Pfn; Log.Write("Modo leve: app removido " + it.Id); }
                else fail.Add(it.Title);
            }
            Save(d);
            return fail;
        }

        public static void RestartExplorer()
        {
            try { foreach (Process p in Process.GetProcessesByName("explorer")) try { p.Kill(); } catch { } } catch { }
            // o Windows abre o Explorer de novo sozinho; se nao abrir em 3 s, abre aqui
            ThreadPool.QueueUserWorkItem(delegate { Thread.Sleep(3000); try { if (Process.GetProcessesByName("explorer").Length == 0) Process.Start("explorer.exe"); } catch { } });
        }
    }

    public class LightForm : Form
    {
        ListView lv; Label status; CheckBox rp; Button apply, sugg;
        bool busy;

        public LightForm()
        {
            Text = Lang.T("Modo leve");
            StartPosition = FormStartPosition.CenterScreen; ShowInTaskbar = true;
            Font = new Font(Lang.T("Segoe UI"), 9); ClientSize = new Size(780, 610);
            MinimizeBox = false; MaximizeBox = false; FormBorderStyle = FormBorderStyle.FixedDialog;

            Label top = new Label();
            top.Text = Lang.T("Deixa o Windows mais enxuto, parecido com a versão LTSC: menos propaganda, menos coisa rodando e menos apps instalados. Marcado = no modo leve. Desmarque e clique em Aplicar para voltar ao que era; app removido abre na Microsoft Store para instalar de novo. Windows Update, Defender, Store e Edge não são mexidos.");
            top.SetBounds(10, 8, 760, 54); Controls.Add(top);

            lv = new ListView(); lv.View = View.Details; lv.CheckBoxes = true; lv.FullRowSelect = true; lv.ShowGroups = true;
            lv.Columns.Add(Lang.T("Item"), 220); lv.Columns.Add(Lang.T("O que faz"), 410); lv.Columns.Add(Lang.T("Estado"), 110);
            lv.Groups.Add(new ListViewGroup("g0", Lang.T("Propaganda e sugestões")));
            lv.Groups.Add(new ListViewGroup("g1", Lang.T("Serviços do Windows")));
            lv.Groups.Add(new ListViewGroup("g2", Lang.T("Apps pré-instalados (marcado = remover)")));
            lv.SetBounds(10, 66, 760, 420); Controls.Add(lv);

            rp = new CheckBox(); rp.Text = Lang.T("Criar um ponto de restauração do Windows antes de aplicar"); rp.Checked = true; rp.SetBounds(10, 494, 500, 22); Controls.Add(rp);
            status = new Label(); status.ForeColor = Theme.Dim; status.SetBounds(10, 518, 760, 34); Controls.Add(status);

            sugg = new GamerButton(); sugg.Text = Lang.T("Marcar sugeridos"); sugg.SetBounds(10, 562, 160, 34);
            sugg.Click += delegate { foreach (ListViewItem li in lv.Items) { LightItem it = li.Tag as LightItem; if (it != null && it.Group != 2 && it.Suggested) li.Checked = true; } status.Text = Lang.T("Ajustes e serviços sugeridos marcados. Os apps você escolhe um por um."); };
            apply = new GamerButton(); apply.Text = Lang.T("Aplicar"); apply.SetBounds(180, 562, 120, 34); apply.Click += delegate { Apply(); };
            Button start = new GamerButton(); start.Text = Lang.T("Iniciam com o Windows..."); start.SetBounds(310, 562, 210, 34);
            start.Click += delegate { using (StartupForm f = new StartupForm()) f.ShowDialog(this); };
            Button close = new GamerButton(); close.Text = Lang.T("Fechar"); close.SetBounds(670, 562, 100, 34); close.Click += delegate { Close(); };
            Controls.Add(sugg); Controls.Add(apply); Controls.Add(start); Controls.Add(close);
            Theme.Apply(this);
            Reload();
        }

        ListViewItem Row(LightItem it)
        {
            ListViewItem li = new ListViewItem(it.Title); li.SubItems.Add(it.Why);
            string st = it.Group == 2 ? (it.On ? Lang.T("Removido") : Lang.T("Instalado")) : (it.On ? Lang.T("Leve") : Lang.T("Padrão"));
            li.SubItems.Add(st); li.Tag = it; li.Checked = it.On; li.Group = lv.Groups[it.Group];
            return li;
        }

        void Reload()
        {
            lv.BeginUpdate(); lv.Items.Clear();
            foreach (LightItem it in LightMode.Tweaks()) lv.Items.Add(Row(it));
            lv.Items.Add(Row(LightMode.Services()));
            ListViewItem wait = new ListViewItem(Lang.T("Lendo os apps instalados...")); wait.SubItems.Add(""); wait.SubItems.Add(""); wait.Group = lv.Groups[2]; lv.Items.Add(wait);
            lv.EndUpdate();
            apply.Enabled = false;
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<LightItem> apps = LightMode.Apps();
                try
                {
                    BeginInvoke(new MethodInvoker(delegate
                    {
                        if (IsDisposed) return;
                        lv.BeginUpdate(); lv.Items.Remove(wait);
                        foreach (LightItem it in apps) lv.Items.Add(Row(it));
                        if (apps.Count == 0) { ListViewItem none = new ListViewItem(Lang.T("Nenhum app da lista está instalado.")); none.SubItems.Add(""); none.SubItems.Add(""); none.Group = lv.Groups[2]; lv.Items.Add(none); }
                        lv.EndUpdate(); apply.Enabled = !busy;
                    }));
                }
                catch { }
            });
        }

        void Apply()
        {
            if (busy) return;
            List<LightItem> on = new List<LightItem>(), off = new List<LightItem>(), rem = new List<LightItem>();
            foreach (ListViewItem li in lv.Items)
            {
                LightItem it = li.Tag as LightItem; if (it == null || li.Checked == it.On) continue;
                if (it.Group == 2 && li.Checked) rem.Add(it); else if (li.Checked) on.Add(it); else off.Add(it);
            }
            if (on.Count + off.Count + rem.Count == 0) { status.Text = Lang.T("Nada mudou."); return; }
            if (rem.Count > 0)
            {
                StringBuilder names = new StringBuilder(); foreach (LightItem it in rem) names.Append("\n• " + it.Title);
                if (MessageBox.Show(this, Lang.T("Remover estes apps?") + names + "\n\n" + Lang.T("Para ter de volta, desmarque aqui e instale pela Microsoft Store. Dados guardados dentro do app podem se perder."),
                    Lang.T("Modo leve"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            }
            bool wantRp = rp.Checked;
            busy = true; apply.Enabled = false; sugg.Enabled = false; Cursor = Cursors.WaitCursor;
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<string> errs = new List<string>(); string rpErr = null; bool tweaked = false;
                if (wantRp && on.Count + rem.Count > 0) { Say(Lang.T("Criando o ponto de restauração (pode levar um minuto)...")); rpErr = Changes.RestorePoint(); }
                foreach (LightItem it in on) { Say(Lang.T("Aplicando: ") + it.Title); string e = LightMode.Apply(it); if (e != null) errs.Add(it.Title + ": " + e); if (it.Group == 0) tweaked = true; }
                foreach (LightItem it in off) { Say(Lang.T("Voltando ao que era: ") + it.Title); string e = LightMode.Undo(it); if (e != null) errs.Add(it.Title + ": " + e); if (it.Group == 0) tweaked = true; }
                if (rem.Count > 0) { Say(Lang.T("Removendo apps...")); foreach (string f in LightMode.RemoveApps(rem)) errs.Add(f + ": " + Lang.T("não foi possível remover")); }
                int n = on.Count + off.Count + rem.Count - errs.Count;
                if (n > 0) Changes.Add(string.Format(Lang.T("Modo leve: {0} item(ns) alterado(s)"), n), "leve");
                try
                {
                    BeginInvoke(new MethodInvoker(delegate
                    {
                        if (IsDisposed) return;
                        busy = false; sugg.Enabled = true; Cursor = Cursors.Default;
                        string msg = string.Format(Lang.T("{0} item(ns) alterado(s)."), n);
                        if (rpErr != null) msg += "\n\n" + Lang.T("Ponto de restauração não criado: ") + rpErr;
                        if (errs.Count > 0) msg += "\n\n" + string.Join("\n", errs.ToArray());
                        status.Text = string.Format(Lang.T("{0} item(ns) alterado(s)."), n);
                        if (tweaked)
                        {
                            msg += "\n\n" + Lang.T("Algumas mudanças (Copilot, widgets, busca, Iniciar) só aparecem depois de reiniciar o Explorer. Reiniciar agora? A barra de tarefas some por alguns segundos.");
                            if (MessageBox.Show(this, msg, Lang.T("Modo leve"), MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes) LightMode.RestartExplorer();
                        }
                        else MessageBox.Show(this, msg, Lang.T("Modo leve"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                        Reload();
                    }));
                }
                catch { }
            });
        }

        void Say(string s) { try { BeginInvoke(new MethodInvoker(delegate { if (!IsDisposed) status.Text = s; })); } catch { } }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (busy) { e.Cancel = true; status.Text = Lang.T("Espere terminar antes de fechar."); return; }
            base.OnFormClosing(e);
        }
    }
}
