using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PCMonitor
{
    public class GameEntry
    {
        public string Name = "", Source = "";
        public List<string> Procs = new List<string>();   // nomes de processo (sem .exe, minusculos)
        public bool Checked;
    }

    // Procura jogos instalados (Steam, Epic, GOG, Riot) e programas abertos agora, para o usuario so marcar.
    public static class GameScanner
    {
        static readonly string[] SkipWords = { "unins", "crash", "redist", "vcredist", "vc_redist", "dxsetup", "dxwebsetup", "dotnet", "oalinst", "prereq",
            "easyanticheat", "beservice", "eac_", "updater", "helper", "cefsubprocess", "notification", "setup", "install", "benchmark", "eosoverlay", "ndp", "webhelper", "service", "launcher" };
        // programas comuns com janela que nao sao jogos (nao aparecem em "Aberto agora")
        public static readonly string[] NotGames = { "claude", "discord", "chrome", "msedge", "firefox", "brave", "opera", "spotify", "code", "steam", "steamwebhelper", "epicgameslauncher",
            "galaxyclient", "battle.net", "riotclientservices", "riotclientux", "obs64", "obs32", "whatsapp", "telegram", "slack", "teams", "ms-teams", "outlook", "winword", "excel", "powerpnt",
            "notepad", "notepad++", "powershell", "cmd", "windowsterminal", "wt", "devenv", "onedrive", Lang.T("nvidia overlay"), Lang.T("nvidia app"), "nvcplui", "gamebar", "microsoftedge" };
        static readonly string[] SkipTitles = { "redistributable", "steamworks", "runtime", "proton", "soundtrack", Lang.T("dedicated server"), "sdk", Lang.T("unreal engine") };

        static bool Skip(string file)
        {
            string n = Path.GetFileNameWithoutExtension(file).ToLowerInvariant();
            foreach (string w in SkipWords) if (n.Contains(w)) return true;
            return ProgramTools.IsProtected(n);
        }

        // .exe grandes (programa do jogo) ate 4 niveis de pasta; devolve os 2 maiores
        static List<string> FindExes(string dir)
        {
            List<FileInfo> found = new List<FileInfo>();
            Walk(dir, 0, found);
            found.Sort(delegate(FileInfo a, FileInfo b) { return b.Length.CompareTo(a.Length); });
            List<string> r = new List<string>();
            foreach (FileInfo f in found)
            {
                string n = Path.GetFileNameWithoutExtension(f.Name).ToLowerInvariant();
                if (!r.Contains(n)) r.Add(n);
                if (r.Count >= 2) break;
            }
            return r;
        }

        static void Walk(string dir, int depth, List<FileInfo> found)
        {
            try
            {
                foreach (string f in Directory.GetFiles(dir, "*.exe"))
                {
                    if (Skip(f)) continue;
                    FileInfo fi = new FileInfo(f);
                    if (fi.Length >= 8L * 1024 * 1024) found.Add(fi);
                }
                if (depth >= 4) return;
                foreach (string d in Directory.GetDirectories(dir))
                {
                    string n = Path.GetFileName(d).ToLowerInvariant();
                    if (n == "_commonredist" || n == "redist" || n == "directx" || n == "__installer" || n == "engine" && depth > 0) continue;
                    Walk(d, depth + 1, found);
                }
            }
            catch { }
        }

        static string Unescape(string s) { return s.Replace("\\\\", "\\").Replace("\\/", "/"); }

        static void Add(Dictionary<string, GameEntry> byProc, List<GameEntry> list, string name, string source, List<string> procs)
        {
            if (procs.Count == 0 || name.Length == 0) return;
            foreach (string t in SkipTitles) if (name.ToLowerInvariant().Contains(t)) return;
            foreach (string p in procs) if (byProc.ContainsKey(p)) return;   // ja listado por outra loja
            GameEntry e = new GameEntry(); e.Name = name; e.Source = source; e.Procs = procs;
            list.Add(e);
            foreach (string p in procs) byProc[p] = e;
        }

        static void Steam(Dictionary<string, GameEntry> byProc, List<GameEntry> list)
        {
            string steam = null;
            try { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")) { if (k != null) steam = (k.GetValue("SteamPath") as string); } } catch { }
            if (string.IsNullOrEmpty(steam))
                steam = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam");
            steam = steam.Replace('/', '\\');
            if (!Directory.Exists(steam)) return;

            List<string> libs = new List<string>(); libs.Add(steam);
            try
            {
                string vdf = Path.Combine(steam, @"steamapps\libraryfolders.vdf");
                if (File.Exists(vdf))
                    foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                    {
                        string l = Unescape(m.Groups[1].Value);
                        if (Directory.Exists(l) && !libs.Contains(l)) libs.Add(l);
                    }
            }
            catch { }

            foreach (string lib in libs)
            {
                string apps = Path.Combine(lib, "steamapps");
                string[] acfs; try { acfs = Directory.GetFiles(apps, "appmanifest_*.acf"); } catch { continue; }
                foreach (string acf in acfs)
                {
                    try
                    {
                        string t = File.ReadAllText(acf);
                        Match n = Regex.Match(t, "\"name\"\\s+\"([^\"]*)\""), d = Regex.Match(t, "\"installdir\"\\s+\"([^\"]*)\"");
                        if (!n.Success || !d.Success) continue;
                        string dir = Path.Combine(apps, "common", d.Groups[1].Value);
                        if (!Directory.Exists(dir)) continue;
                        Add(byProc, list, Unescape(n.Groups[1].Value), "Steam", FindExes(dir));
                    }
                    catch { }
                }
            }
        }

        static void Epic(Dictionary<string, GameEntry> byProc, List<GameEntry> list)
        {
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Epic\EpicGamesLauncher\Data\Manifests");
                if (!Directory.Exists(dir)) return;
                foreach (string f in Directory.GetFiles(dir, "*.item"))
                {
                    try
                    {
                        string t = File.ReadAllText(f);
                        Match n = Regex.Match(t, "\"DisplayName\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\""), l = Regex.Match(t, "\"InstallLocation\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
                        if (!n.Success || !l.Success) continue;
                        string loc = Unescape(l.Groups[1].Value);
                        if (!Directory.Exists(loc)) continue;
                        Add(byProc, list, Unescape(n.Groups[1].Value), "Epic", FindExes(loc));
                    }
                    catch { }
                }
            }
            catch { }
        }

        static void Gog(Dictionary<string, GameEntry> byProc, List<GameEntry> list)
        {
            try
            {
                using (RegistryKey root = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\GOG.com\Games"))
                {
                    if (root == null) return;
                    foreach (string sub in root.GetSubKeyNames())
                        using (RegistryKey k = root.OpenSubKey(sub))
                        {
                            if (k == null) continue;
                            string name = k.GetValue("gameName") as string, exe = k.GetValue("exe") as string;
                            if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(exe)) continue;
                            List<string> p = new List<string>(); p.Add(Path.GetFileNameWithoutExtension(exe).ToLowerInvariant());
                            Add(byProc, list, name, "GOG", p);
                        }
                }
            }
            catch { }
        }

        static void Riot(Dictionary<string, GameEntry> byProc, List<GameEntry> list)
        {
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Riot Games\Metadata");
                if (!Directory.Exists(dir)) return;
                foreach (string f in Directory.GetFiles(dir, "*.product_settings.yaml", SearchOption.AllDirectories))
                {
                    try
                    {
                        Match m = Regex.Match(File.ReadAllText(f), "product_install_full_path:\\s*\"?([^\"\\r\\n]+?)\"?\\s*$", RegexOptions.Multiline);
                        if (!m.Success) continue;
                        string path = m.Groups[1].Value.Trim();
                        if (!Directory.Exists(path)) continue;
                        string id = Path.GetFileName(Path.GetDirectoryName(f)); int dot = id.IndexOf('.'); if (dot > 0) id = id.Substring(0, dot);
                        if (id.ToLowerInvariant().Contains("riot_client")) continue;
                        string name = id.Replace('_', ' ');
                        name = id.ToLowerInvariant() == "valorant" ? "VALORANT" : System.Globalization.CultureInfo.CurrentCulture.TextInfo.ToTitleCase(name);
                        Add(byProc, list, name, "Riot", FindExes(path));
                    }
                    catch { }
                }
            }
            catch { }
        }

        static void Rockstar(Dictionary<string, GameEntry> byProc, List<GameEntry> list)
        {
            try
            {
                foreach (Environment.SpecialFolder sf in new Environment.SpecialFolder[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
                {
                    string root = Path.Combine(Environment.GetFolderPath(sf), "Rockstar Games");
                    if (!Directory.Exists(root)) continue;
                    foreach (string d in Directory.GetDirectories(root))
                    {
                        string n = Path.GetFileName(d);
                        if (n.ToLowerInvariant().Contains("launcher") || n.ToLowerInvariant().Contains("social club")) continue;
                        Add(byProc, list, n, "Rockstar", FindExes(d));
                    }
                }
            }
            catch { }
        }

        // Jogos do app Xbox / Game Pass instalados em <disco>:\XboxGames\<jogo>\Content
        static void Xbox(Dictionary<string, GameEntry> byProc, List<GameEntry> list)
        {
            try
            {
                foreach (DriveInfo di in DriveInfo.GetDrives())
                {
                    if (!di.IsReady || di.DriveType != DriveType.Fixed) continue;
                    string root = Path.Combine(di.RootDirectory.FullName, "XboxGames");
                    if (!Directory.Exists(root)) continue;
                    foreach (string d in Directory.GetDirectories(root))
                    {
                        string c = Path.Combine(d, "Content");
                        if (!Directory.Exists(c)) c = d;
                        Add(byProc, list, Path.GetFileName(d), "Xbox", FindExes(c));
                    }
                }
            }
            catch { }
        }

        // Soma os jogos instalados que ainda nao estao na lista do Modo Gamer; devolve quantos nomes novos entraram
        public static int AutoAdd(List<string> target, out List<string> names)
        {
            names = new List<string>(); int n = 0;
            Dictionary<string, GameEntry> byProc = new Dictionary<string, GameEntry>(); List<GameEntry> list = new List<GameEntry>();
            Steam(byProc, list); Epic(byProc, list); Gog(byProc, list); Riot(byProc, list); Rockstar(byProc, list); Xbox(byProc, list);
            foreach (GameEntry e in list)
            {
                bool any = false;
                foreach (string p in e.Procs) if (!target.Contains(p)) { target.Add(p); any = true; }
                if (any) { n++; names.Add(e.Name); }
            }
            return n;
        }

        public static void Running(Dictionary<string, GameEntry> byProc, List<GameEntry> list)
        {
            int me = Process.GetCurrentProcess().Id;
            foreach (Process p in Process.GetProcesses())
            {
                try
                {
                    if (p.Id == me || p.MainWindowHandle == IntPtr.Zero) continue;
                    string n = p.ProcessName.ToLowerInvariant();
                    if (ProgramTools.IsProtected(n) || byProc.ContainsKey(n) || Array.IndexOf(NotGames, n) >= 0 || n.Contains("overlay")) continue;
                    string path = ""; try { path = p.MainModule.FileName; } catch { }
                    if (path.Length == 0 || path.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows), StringComparison.OrdinalIgnoreCase)) continue;
                    List<string> procs = new List<string>(); procs.Add(n);
                    string title = p.ProcessName;
                    try { string pn = p.MainModule.FileVersionInfo.ProductName; if (!string.IsNullOrEmpty(pn) && pn.Length < 50) title = pn; } catch { }
                    Add(byProc, list, title, Lang.T("Aberto agora"), procs);
                }
                catch { }
                finally { p.Dispose(); }
            }
        }

        public static List<GameEntry> Scan()
        {
            Dictionary<string, GameEntry> byProc = new Dictionary<string, GameEntry>();
            List<GameEntry> list = new List<GameEntry>();
            Steam(byProc, list); Epic(byProc, list); Gog(byProc, list); Riot(byProc, list); Rockstar(byProc, list); Xbox(byProc, list); Running(byProc, list);
            list.Sort(delegate(GameEntry a, GameEntry b)
            {
                int ra = a.Source == "Aberto agora" ? 1 : 0, rb = b.Source == "Aberto agora" ? 1 : 0;
                return ra != rb ? ra.CompareTo(rb) : string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
            });
            return list;
        }
    }

    // Janela: escolher quais jogos ligam o Modo Gamer sozinhos.
    public class GamePickerForm : Form
    {
        ListView lv; TextBox search; Label status;
        List<GameEntry> all = new List<GameEntry>();
        bool filling;

        public GamePickerForm()
        {
            Text = Lang.T("Escolher jogos");
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = true;
            Font = new Font(Lang.T("Segoe UI"), 9);
            ClientSize = new Size(600, 520);
            MinimizeBox = false; MaximizeBox = false;
            FormBorderStyle = FormBorderStyle.FixedDialog;

            Label top = new Label();
            top.Text = Lang.T("Marque os jogos que devem ligar o Modo Gamer quando abrirem (e desligar quando fecharem). A lista vem das suas lojas instaladas (Steam, Epic, GOG, Riot) e dos programas abertos agora.");
            top.SetBounds(10, 8, 580, 38); Controls.Add(top);

            search = new TextBox(); search.SetBounds(10, 52, 580, 24); Controls.Add(search);
            search.TextChanged += delegate { Fill(); };

            lv = new ListView();
            lv.View = View.Details; lv.CheckBoxes = true; lv.FullRowSelect = true; lv.HideSelection = false;
            lv.Columns.Add("Jogo", 270); lv.Columns.Add(Lang.T("Origem"), 85); lv.Columns.Add(Lang.T("Programa"), 205);
            lv.SetBounds(10, 82, 580, 340);
            lv.ItemChecked += delegate(object s, ItemCheckedEventArgs e)
            {
                if (filling) return;
                GameEntry g = e.Item.Tag as GameEntry; if (g != null) g.Checked = e.Item.Checked;
                UpdateStatus();
            };
            Controls.Add(lv);

            status = new Label(); status.SetBounds(10, 428, 580, 34); status.ForeColor = Theme.Dim; Controls.Add(status);

            Button browse = new GamerButton(); browse.Text = "Procurar .exe..."; browse.SetBounds(10, 474, 130, 30);
            browse.Click += delegate { Browse(); };
            Button rescan = new GamerButton(); rescan.Text = Lang.T("Atualizar lista"); rescan.SetBounds(148, 474, 120, 30);
            rescan.Click += delegate { LoadGames(); };
            Button ok = new GamerButton(); ok.Text = Lang.T("Salvar"); ok.SetBounds(404, 474, 90, 30);
            ok.Click += delegate { Save(); DialogResult = DialogResult.OK; Close(); };
            Button cancel = new GamerButton(); cancel.Text = Lang.T("Cancelar"); cancel.SetBounds(500, 474, 90, 30);
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(browse); Controls.Add(rescan); Controls.Add(ok); Controls.Add(cancel);
            AcceptButton = null; CancelButton = cancel;

            Theme.Apply(this);
            Shown += delegate { LoadGames(); };
        }

        void LoadGames()
        {
            status.Text = Lang.T("Procurando jogos instalados...");
            Cursor = Cursors.WaitCursor;
            Thread t = new Thread(delegate()
            {
                List<GameEntry> found = null;
                try { found = GameScanner.Scan(); } catch (Exception ex) { Log.Write("GameScanner: " + ex.Message); found = new List<GameEntry>(); }
                try { BeginInvoke(new MethodInvoker(delegate { Loaded(found); })); } catch { }
            });
            t.IsBackground = true; t.Start();
        }

        void Loaded(List<GameEntry> found)
        {
            Cursor = Cursors.Default;
            // mantem o que ja estava marcado nesta janela e o que esta salvo nas configuracoes
            List<string> sel = new List<string>(AppSettings.GameList);
            foreach (GameEntry e in all) if (e.Checked) foreach (string p in e.Procs) if (!sel.Contains(p)) sel.Add(p);
            all = found;
            Dictionary<string, bool> known = new Dictionary<string, bool>();
            foreach (GameEntry e in all)
            {
                bool allIn = e.Procs.Count > 0; foreach (string p in e.Procs) { known[p] = true; if (!sel.Contains(p)) allIn = false; }
                e.Checked = allIn;
            }
            foreach (string name in sel)   // marcados que a busca nao achou (digitados antes ou jogos fora das lojas)
            {
                if (known.ContainsKey(name)) continue;
                GameEntry m = new GameEntry(); m.Name = name; m.Source = Lang.T("Manual"); m.Procs.Add(name); m.Checked = true;
                all.Insert(0, m);
            }
            Fill();
            if (all.Count == 0) status.Text = Lang.T("Nenhum jogo encontrado. Use \"Procurar .exe...\" para escolher o programa do jogo.");
        }

        void Fill()
        {
            filling = true;
            lv.BeginUpdate(); lv.Items.Clear();
            string q = search.Text.Trim().ToLowerInvariant();
            foreach (GameEntry e in all)
            {
                if (q.Length > 0 && e.Name.ToLowerInvariant().IndexOf(q) < 0 && string.Join(",", e.Procs.ToArray()).IndexOf(q) < 0) continue;
                ListViewItem li = new ListViewItem(e.Name);
                li.SubItems.Add(e.Source); li.SubItems.Add(string.Join(", ", e.Procs.ToArray()));
                li.Tag = e; li.Checked = e.Checked;
                lv.Items.Add(li);
            }
            lv.EndUpdate();
            filling = false;
            UpdateStatus();
        }

        void UpdateStatus()
        {
            int n = 0; foreach (GameEntry e in all) if (e.Checked) n++;
            status.Text = n + Lang.T(" jogo(s) marcado(s). \"Aberto agora\" mostra programas com janela aberta; marque s\u00F3 os jogos.");
        }

        void Browse()
        {
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Filter = Lang.T("Programas (*.exe)|*.exe"); d.Title = Lang.T("Escolha o programa do jogo");
                if (d.ShowDialog(this) != DialogResult.OK) return;
                string n = Path.GetFileNameWithoutExtension(d.FileName).ToLowerInvariant();
                if (ProgramTools.IsProtected(n)) { MessageBox.Show(this, Lang.T("Esse programa \u00E9 do sistema ou do pr\u00F3prio HUD e n\u00E3o pode ser usado."), Lang.T("Jogos"), MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
                foreach (GameEntry e in all) if (e.Procs.Contains(n)) { e.Checked = true; Fill(); return; }
                GameEntry g = new GameEntry(); g.Name = Path.GetFileNameWithoutExtension(d.FileName); g.Source = Lang.T("Manual"); g.Procs.Add(n); g.Checked = true;
                all.Insert(0, g); search.Text = ""; Fill();
            }
        }

        void Save()
        {
            List<string> l = new List<string>();
            foreach (GameEntry e in all) if (e.Checked) foreach (string p in e.Procs) if (!l.Contains(p)) l.Add(p);
            AppSettings.GameList = l;
        }
    }
}
