using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace PCMonitor
{
    // Uma configuracao grafica que o programa pode mexer
    public class GfxKnob
    {
        public string Key, Label; public double Min, Step; public bool Float;
        public GfxKnob(string k, string l, double min, double step, bool f) { Key = k; Label = l; Min = min; Step = step; Float = f; }
    }

    // Um jogo encontrado no PC, com o arquivo de configuracao
    public class GfxTarget
    {
        public string Id = "", Name = "", File = "";
        public int Kind;   // 0 Unreal Engine (GameUserSettings.ini), 1 GTA V (settings.xml)
    }

    public class GfxChange { public string Key; public double From, To; public bool Raise; }

    // O que o programa sabe sobre um jogo: meta, mudancas feitas e historico
    public class GfxState
    {
        public bool On; public int Meta;           // Meta 0 = taxa da tela
        public List<KeyValuePair<string, double>> Stack = new List<KeyValuePair<string, double>>();   // ajustes baixados (chave, valor de antes), o ultimo no fim
        public List<string> Locked = new List<string>();      // subir de volta derrubou a meta: nao sobe mais
        public Dictionary<string, double> Last = new Dictionary<string, double>();   // valores que o programa gravou por ultimo
        public string LastRaise = "";
        public int Up, Revert;
        public string Status = "";
        public List<string> Hist = new List<string>();
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  Graficos automaticos: ajusta as configuracoes do jogo, partida a partida, ate a meta de FPS
    // ══════════════════════════════════════════════════════════════════════════
    public static class GfxTuner
    {
        // ---------- configuracoes conhecidas ----------
        public static readonly GfxKnob[] UeKnobs = {
            new GfxKnob("sg.ShadowQuality", "Sombras", 0, 1, false),
            new GfxKnob("sg.GlobalIlluminationQuality", "Iluminação global", 0, 1, false),
            new GfxKnob("sg.ReflectionQuality", "Reflexos", 0, 1, false),
            new GfxKnob("sg.PostProcessQuality", "Pós-processamento", 0, 1, false),
            new GfxKnob("sg.EffectsQuality", "Efeitos", 0, 1, false),
            new GfxKnob("sg.FoliageQuality", "Folhagem", 0, 1, false),
            new GfxKnob("sg.AntiAliasingQuality", "Anti-aliasing", 0, 1, false),
            new GfxKnob("sg.ShadingQuality", "Sombreamento", 0, 1, false),
            new GfxKnob("sg.ViewDistanceQuality", "Distância de visão", 0, 1, false),
            new GfxKnob("sg.ResolutionQuality", "Escala de resolução", 70, 10, true),
            new GfxKnob("sg.TextureQuality", "Texturas", 0, 1, false) };
        static readonly string[] UeGpu = { "sg.GlobalIlluminationQuality", "sg.ShadowQuality", "sg.ReflectionQuality", "sg.PostProcessQuality", "sg.EffectsQuality", "sg.FoliageQuality", "sg.AntiAliasingQuality", "sg.ShadingQuality", "sg.ResolutionQuality", "sg.TextureQuality" };
        static readonly string[] UeCpu = { "sg.ViewDistanceQuality", "sg.FoliageQuality", "sg.ShadowQuality", "sg.EffectsQuality" };

        public static readonly GfxKnob[] GtaKnobs = {
            new GfxKnob("Shadow_SoftShadows", "Sombras suaves", 0, 1, false),
            new GfxKnob("ShadowQuality", "Sombras", 0, 1, false),
            new GfxKnob("ReflectionQuality", "Reflexos", 0, 1, false),
            new GfxKnob("SSAOType", "Oclusão de ambiente", 0, 1, false),
            new GfxKnob("GrassQuality", "Grama", 0, 1, false),
            new GfxKnob("WaterQuality", "Água", 0, 1, false),
            new GfxKnob("ParticleQuality", "Partículas", 0, 1, false),
            new GfxKnob("Tessellation", "Tesselação", 0, 1, false),
            new GfxKnob("ShaderQuality", "Shaders", 0, 1, false),
            new GfxKnob("LodScale", "Distância de detalhes", 0.25, 0.25, true),
            new GfxKnob("TextureQuality", "Texturas", 0, 1, false) };
        static readonly string[] GtaGpu = { "Shadow_SoftShadows", "ShadowQuality", "ReflectionQuality", "SSAOType", "GrassQuality", "WaterQuality", "ParticleQuality", "Tessellation", "ShaderQuality", "TextureQuality" };
        static readonly string[] GtaCpu = { "LodScale", "GrassQuality", "ShadowQuality", "ParticleQuality" };

        // so para o SincronizarIdiomas achar os nomes acima (eles passam por Lang.T na hora de mostrar)
        internal static string[] LabelTexts()
        {
            return new string[] { Lang.T("Sombras"), Lang.T("Iluminação global"), Lang.T("Reflexos"), Lang.T("Pós-processamento"), Lang.T("Efeitos"), Lang.T("Folhagem"), Lang.T("Anti-aliasing"), Lang.T("Sombreamento"), Lang.T("Distância de visão"), Lang.T("Escala de resolução"), Lang.T("Texturas"),
                Lang.T("Sombras suaves"), Lang.T("Oclusão de ambiente"), Lang.T("Grama"), Lang.T("Água"), Lang.T("Partículas"), Lang.T("Tesselação"), Lang.T("Shaders"), Lang.T("Distância de detalhes") };
        }

        public static GfxKnob[] Knobs(int kind) { return kind == 1 ? GtaKnobs : UeKnobs; }
        static GfxKnob Knob(int kind, string key) { foreach (GfxKnob k in Knobs(kind)) if (k.Key == key) return k; return null; }

        // ---------- jogos no PC ----------
        static readonly Dictionary<string, string> UeNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "Pal", "Palworld" }, { "FortniteGame", "Fortnite" }, { "ShooterGame", "Valorant" }, { "TslGame", "PUBG" }, { "DeltaForce", "Delta Force" } };

        public static List<GfxTarget> Find()
        {
            List<GfxTarget> l = new List<GfxTarget>();
            try
            {
                string la = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                foreach (string d in Directory.GetDirectories(la))
                {
                    string cfg = Path.Combine(d, "Saved\\Config");
                    if (!Directory.Exists(cfg)) continue;
                    foreach (string sub in new string[] { "Windows", "WindowsClient", "WinGDK", "WindowsNoEditor" })
                    {
                        string f = Path.Combine(cfg, sub + "\\GameUserSettings.ini");
                        if (!System.IO.File.Exists(f)) continue;
                        GfxTarget t = new GfxTarget(); t.Kind = 0; t.File = f;
                        string folder = Path.GetFileName(d); t.Id = "ue:" + folder;
                        string nm; t.Name = UeNames.TryGetValue(folder, out nm) ? nm : folder;
                        if (Read(t).Count >= 3) { l.Add(t); break; }
                    }
                }
            }
            catch { }
            string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            foreach (string[] g in new string[][] { new string[] { "GTAV Enhanced", "GTA V Enhanced", "gta:enhanced" }, new string[] { "GTA V", "GTA V", "gta:legacy" } })
            {
                string f = Path.Combine(docs, "Rockstar Games\\" + g[0] + "\\settings.xml");
                if (!System.IO.File.Exists(f)) continue;
                GfxTarget t = new GfxTarget(); t.Kind = 1; t.File = f; t.Name = g[1]; t.Id = g[2];
                if (Read(t).Count >= 3) l.Add(t);
            }
            l.Sort(delegate(GfxTarget a, GfxTarget b) { return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase); });
            return l;
        }

        // qual jogo da lista e este processo: GTA pelo nome; Unreal pela pasta antes de \Binaries\ no caminho do .exe
        public static GfxTarget Match(List<GfxTarget> all, string proc, string exe)
        {
            proc = (proc ?? "").ToLowerInvariant();
            string id = null;
            if (proc == "gta5_enhanced") id = "gta:enhanced";
            else if (proc == "gta5") id = "gta:legacy";
            else if (!string.IsNullOrEmpty(exe))
            {
                int i = exe.IndexOf("\\Binaries\\", StringComparison.OrdinalIgnoreCase);
                if (i > 0) id = "ue:" + Path.GetFileName(exe.Substring(0, i));
            }
            if (id == null) return null;
            foreach (GfxTarget t in all) if (string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase)) return t;
            return null;
        }

        // ---------- ler e gravar o arquivo do jogo ----------
        static Regex Rx(GfxTarget t, string key)
        {
            return t.Kind == 1 ? new Regex("(<" + Regex.Escape(key) + "\\s+value=\")([^\"]*)(\")", RegexOptions.IgnoreCase)
                               : new Regex("(^\\s*" + Regex.Escape(key) + "\\s*=\\s*)([^\\r\\n]*)()", RegexOptions.Multiline | RegexOptions.IgnoreCase);
        }

        public static Dictionary<string, double> Read(GfxTarget t)
        {
            Dictionary<string, double> d = new Dictionary<string, double>();
            string txt; try { txt = System.IO.File.ReadAllText(t.File); } catch { return d; }
            return Parse(t.Kind, txt);
        }
        public static Dictionary<string, double> Parse(int kind, string txt)
        {
            Dictionary<string, double> d = new Dictionary<string, double>();
            GfxTarget t = new GfxTarget(); t.Kind = kind;
            foreach (GfxKnob k in Knobs(kind))
            {
                Match m = Rx(t, k.Key).Match(txt);
                double v;
                if (m.Success && double.TryParse(m.Groups[2].Value.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) d[k.Key] = v;
            }
            return d;
        }

        public static string Apply(int kind, string txt, string key, double v)
        {
            GfxTarget t = new GfxTarget(); t.Kind = kind;
            GfxKnob k = Knob(kind, key);
            string s = k != null && k.Float ? v.ToString("0.000000", CultureInfo.InvariantCulture) : ((int)Math.Round(v)).ToString(CultureInfo.InvariantCulture);
            return Rx(t, key).Replace(txt, delegate(Match m) { return m.Groups[1].Value + s + m.Groups[3].Value; }, 1);
        }

        static string Dir() { string d = AppData.Combine("Graficos"); Directory.CreateDirectory(d); return d; }
        static string Safe(string id) { return Regex.Replace(id, "[^A-Za-z0-9_.-]", "_"); }
        static string BackupPath(GfxTarget t) { return Path.Combine(Dir(), Safe(t.Id) + ".original"); }
        public static bool HasBackup(GfxTarget t) { return System.IO.File.Exists(BackupPath(t)); }

        // grava um valor no arquivo do jogo (guarda o original antes da primeira mudanca); devolve null ou o erro
        static string Write(GfxTarget t, string key, double v)
        {
            try
            {
                if (!HasBackup(t)) System.IO.File.Copy(t.File, BackupPath(t));
                FileAttributes a = System.IO.File.GetAttributes(t.File);
                bool ro = (a & FileAttributes.ReadOnly) != 0;
                if (ro) System.IO.File.SetAttributes(t.File, a & ~FileAttributes.ReadOnly);
                string txt = System.IO.File.ReadAllText(t.File);
                System.IO.File.WriteAllText(t.File, Apply(t.Kind, txt, key, v), new UTF8Encoding(t.Kind == 1 ? false : HasBom(t.File)));
                if (ro) System.IO.File.SetAttributes(t.File, a);
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }
        static bool HasBom(string f) { try { byte[] b = new byte[3]; using (FileStream s = System.IO.File.OpenRead(f)) s.Read(b, 0, 3); return b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF; } catch { return false; } }

        public static string RestoreOriginal(GfxTarget t)
        {
            try
            {
                if (!HasBackup(t)) return Lang.T("Não há cópia do original: o programa ainda não mexeu neste jogo.");
                if (GameRunning(t)) return Lang.T("Feche o jogo antes de voltar ao original.");
                System.IO.File.Copy(BackupPath(t), t.File, true);
                System.IO.File.Delete(BackupPath(t));
                GfxState s = Load(t); s.On = false; s.Stack.Clear(); s.Locked.Clear(); s.Last.Clear(); s.LastRaise = ""; s.Up = 0; s.Revert = 0;
                s.Status = Lang.T("de volta ao original");
                AddHist(s, Lang.T("Configurações originais restauradas"));
                Save(t, s);
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }

        // ---------- estado ----------
        static string StatePath(GfxTarget t) { return Path.Combine(Dir(), Safe(t.Id) + ".txt"); }
        static string D(double v) { return v.ToString("0.######", CultureInfo.InvariantCulture); }
        static double P(string s) { double v; double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v); return v; }

        public static GfxState Load(GfxTarget t)
        {
            GfxState s = new GfxState();
            try
            {
                if (!System.IO.File.Exists(StatePath(t))) return s;
                foreach (string line in System.IO.File.ReadAllLines(StatePath(t), Encoding.UTF8))
                {
                    int i = line.IndexOf('='); if (i < 0) continue;
                    string k = line.Substring(0, i), v = line.Substring(i + 1);
                    if (k == "on") s.On = v == "1";
                    else if (k == "meta") int.TryParse(v, out s.Meta);
                    else if (k == "up") int.TryParse(v, out s.Up);
                    else if (k == "revert") int.TryParse(v, out s.Revert);
                    else if (k == "status") s.Status = v;
                    else if (k == "lastraise") s.LastRaise = v;
                    else if (k == "locked") s.Locked = new List<string>(v.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries));
                    else if (k == "stack") foreach (string e in v.Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries)) { int j = e.LastIndexOf(':'); if (j > 0) s.Stack.Add(new KeyValuePair<string, double>(e.Substring(0, j), P(e.Substring(j + 1)))); }
                    else if (k == "last") foreach (string e in v.Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries)) { int j = e.LastIndexOf(':'); if (j > 0) s.Last[e.Substring(0, j)] = P(e.Substring(j + 1)); }
                    else if (k == "h") s.Hist.Add(v);
                }
            }
            catch { }
            return s;
        }

        public static void Save(GfxTarget t, GfxState s)
        {
            try
            {
                StringBuilder b = new StringBuilder();
                b.Append("on=").Append(s.On ? "1" : "0").Append("\r\nmeta=").Append(s.Meta).Append("\r\nup=").Append(s.Up).Append("\r\nrevert=").Append(s.Revert);
                b.Append("\r\nstatus=").Append((s.Status ?? "").Replace("\r", " ").Replace("\n", " ")).Append("\r\nlastraise=").Append(s.LastRaise ?? "");
                b.Append("\r\nlocked=").Append(string.Join(",", s.Locked.ToArray()));
                List<string> st = new List<string>(); foreach (KeyValuePair<string, double> kv in s.Stack) st.Add(kv.Key + ":" + D(kv.Value));
                b.Append("\r\nstack=").Append(string.Join(";", st.ToArray()));
                List<string> la = new List<string>(); foreach (KeyValuePair<string, double> kv in s.Last) la.Add(kv.Key + ":" + D(kv.Value));
                b.Append("\r\nlast=").Append(string.Join(";", la.ToArray())).Append("\r\n");
                int from = Math.Max(0, s.Hist.Count - 60);
                for (int i = from; i < s.Hist.Count; i++) b.Append("h=").Append(s.Hist[i]).Append("\r\n");
                System.IO.File.WriteAllText(StatePath(t), b.ToString(), Encoding.UTF8);
            }
            catch { }
        }
        static void AddHist(GfxState s, string text) { s.Hist.Add(DateTime.Now.ToString("dd/MM HH:mm", CultureInfo.InvariantCulture) + "  " + text); }

        // ---------- textos ----------
        public static string LevelText(int kind, string key, double v)
        {
            GfxKnob k = Knob(kind, key);
            if (k != null && k.Float) return key == "LodScale" ? (int)Math.Round(v * 100) + "%" : (int)Math.Round(v) + "%";
            int i = (int)Math.Round(v);
            string[] n = kind == 1 ? new string[] { Lang.T("Normal"), Lang.T("Alto"), Lang.T("Muito alto"), Lang.T("Ultra") }
                                   : new string[] { Lang.T("Baixo"), Lang.T("Médio"), Lang.T("Alto"), Lang.T("Épico"), Lang.T("Cinemático") };
            if (kind == 1 && (key == "Shadow_SoftShadows" || key == "SSAOType" || key == "Tessellation")) return i == 0 ? Lang.T("Desligado") : i.ToString();
            return i >= 0 && i < n.Length ? n[i] : i.ToString();
        }
        public static string KnobLabel(int kind, string key) { GfxKnob k = Knob(kind, key); return k == null ? key : Lang.T(k.Label); }

        public static int ScreenHz()
        {
            try { DEVMODE dm = new DEVMODE(); dm.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE)); if (EnumDisplaySettings(null, -1, ref dm) && dm.dmDisplayFrequency > 1) return dm.dmDisplayFrequency; } catch { }
            return 60;
        }
        public static int MetaOf(GfxState s) { return s.Meta > 0 ? s.Meta : ScreenHz(); }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra; public int dmFields;
            public int dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
            public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
            public short dmLogPixels; public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
            public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettings(string dev, int mode, ref DEVMODE dm);

        // ---------- decisao (sem efeitos colaterais: testavel) ----------
        // avg/low da partida; pct = % do tempo limitado por CPU, GPU, VRAM e por um limite de FPS (V-Sync)
        public static GfxChange Plan(GfxState s, int kind, Dictionary<string, double> cur, int avg, int low, double cpuPct, double gpuPct, double vramPct, double capPct, int meta, out string note)
        {
            note = "";
            bool below = avg < meta * 0.97 || low < meta * 0.6;
            bool above = avg >= meta * 1.15 && low >= meta * 0.75;
            if (below)
            {
                s.Up = 0;
                if (capPct >= 50 && avg < meta * 0.97) { note = string.Format(Lang.T("o FPS ficou preso em {0} por V-Sync ou pelo limitador do jogo: desligue para chegar a {1}"), avg, meta); return null; }
                if (s.LastRaise.Length > 0 && cur.ContainsKey(s.LastRaise))
                {
                    // a ultima subida derrubou a meta: volta um passo e nao sobe mais esse ajuste
                    string key = s.LastRaise; GfxKnob kb = Knob(kind, key); s.LastRaise = "";
                    if (kb != null && cur[key] - kb.Step >= kb.Min - 1e-9)
                    {
                        if (!s.Locked.Contains(key)) s.Locked.Add(key);
                        GfxChange c = new GfxChange(); c.Key = key; c.From = cur[key]; c.To = cur[key] - kb.Step;
                        s.Stack.Add(new KeyValuePair<string, double>(key, c.From));
                        return c;
                    }
                }
                s.LastRaise = "";
                List<string> order = new List<string>();
                string[] gpu = kind == 1 ? GtaGpu : UeGpu, cpu = kind == 1 ? GtaCpu : UeCpu;
                if (vramPct >= 30) order.Add(kind == 1 ? "TextureQuality" : "sg.TextureQuality");
                order.AddRange(cpuPct > gpuPct ? cpu : gpu);
                foreach (string k in gpu) if (!order.Contains(k)) order.Add(k);
                foreach (string k in cpu) if (!order.Contains(k)) order.Add(k);
                foreach (string key in order)
                {
                    GfxKnob kb = Knob(kind, key); double v;
                    if (kb == null || !cur.TryGetValue(key, out v)) continue;
                    if (v - kb.Step < kb.Min - 1e-9) continue;
                    GfxChange c = new GfxChange(); c.Key = key; c.From = v; c.To = Math.Round(v - kb.Step, 6);
                    s.Stack.Add(new KeyValuePair<string, double>(key, v));
                    return c;
                }
                note = Lang.T("tudo que o programa ajusta já está no mínimo: a meta é alta demais para este PC neste jogo");
                return null;
            }
            s.LastRaise = "";
            if (!above) { s.Up = 0; note = Lang.T("dentro da meta"); return null; }
            s.Up++;
            // sobe de volta o ultimo ajuste baixado (nunca passa do valor original)
            for (int i = s.Stack.Count - 1; i >= 0; i--)
            {
                string key = s.Stack[i].Key; double v;
                if (s.Locked.Contains(key) || !cur.TryGetValue(key, out v)) continue;
                if (s.Up < 2) { note = Lang.T("acima da meta: se continuar assim na próxima partida, a qualidade sobe"); return null; }
                GfxChange c = new GfxChange(); c.Key = key; c.From = v; c.To = s.Stack[i].Value; c.Raise = true;
                s.Stack.RemoveAt(i); s.Up = 0; s.LastRaise = key;
                return c;
            }
            note = Lang.T("acima da meta com a qualidade que você escolheu");
            return null;
        }

        // ---------- fim da partida ----------
        static readonly object L = new object();

        public static bool GameRunning(GfxTarget t)
        {
            string[] names = t.Id == "gta:enhanced" ? new string[] { "GTA5_Enhanced" } : (t.Id == "gta:legacy" ? new string[] { "GTA5" } : null);
            if (names != null) { foreach (string n in names) { Process[] p = Process.GetProcessesByName(n); bool r = p.Length > 0; foreach (Process x in p) x.Dispose(); if (r) return true; } return false; }
            // Unreal: qualquer processo cujo .exe esteja na pasta do jogo
            string folder = t.Id.Substring(3);
            foreach (Process p in Process.GetProcesses())
            {
                try { if (p.ProcessName.IndexOf("Shipping", StringComparison.OrdinalIgnoreCase) >= 0 || p.ProcessName.StartsWith(folder, StringComparison.OrdinalIgnoreCase)) { string f = p.MainModule.FileName; if (f.IndexOf("\\" + folder + "\\Binaries\\", StringComparison.OrdinalIgnoreCase) >= 0) return true; } }
                catch { }
                finally { p.Dispose(); }
            }
            return false;
        }

        public static void OnMatch(string proc, string exe, SessionInfo info)
        {
            if (info == null || info.Seconds < 180) return;   // partidas curtas medem pouco
            ThreadPool.QueueUserWorkItem(delegate
            {
                try { Handle(proc, exe, info); }
                catch (Exception ex) { Log.Write("Gráficos: " + ex.Message); }
            });
        }

        static void Handle(string proc, string exe, SessionInfo info)
        {
            GfxTarget t = Match(Find(), proc, exe);
            if (t == null) return;
            GfxState s = Load(t);
            if (!s.On) return;
            // espera o jogo fechar: ele grava as configuracoes ao sair e desfaria a mudanca
            DateTime until = DateTime.Now.AddHours(12);
            while (GameRunning(t)) { if (DateTime.Now > until) return; Thread.Sleep(5000); }
            Thread.Sleep(3000);
            Step(t, info);
        }

        // um passo depois de uma partida (jogo ja fechado)
        public static void Step(GfxTarget t, SessionInfo info)
        {
            lock (L)
            {
                GfxState s = Load(t);
                if (!s.On) return;
                Dictionary<string, double> cur = Read(t);
                if (cur.Count == 0) { s.Status = Lang.T("não consegui ler o arquivo de configuração do jogo"); Save(t, s); return; }
                // o jogo (ou voce) mudou o que o programa gravou?
                bool changed = false;
                foreach (KeyValuePair<string, double> kv in s.Last) { double v; if (cur.TryGetValue(kv.Key, out v) && Math.Abs(v - kv.Value) > 1e-6) changed = true; }
                if (changed)
                {
                    s.Revert++; s.Stack.Clear(); s.LastRaise = ""; s.Up = 0; s.Last.Clear();
                    if (s.Revert >= 2)
                    {
                        s.On = false; s.Status = Lang.T("desligado: este jogo desfaz as mudanças (guarda as configurações em outro lugar, como na nuvem)");
                        AddHist(s, s.Status); Save(t, s); return;
                    }
                    AddHist(s, Lang.T("As configurações mudaram por fora (no jogo ou pela nuvem): recomeço a partir delas"));
                }
                else if (s.Last.Count > 0) s.Revert = 0;

                int meta = MetaOf(s); string note;
                GfxChange c = Plan(s, t.Kind, cur, info.AvgFps, info.P1Fps, info.Pct[(int)Limit.Cpu], info.Pct[(int)Limit.Gpu], info.Pct[(int)Limit.Vram], info.Pct[(int)Limit.Cap], meta, out note);
                string head = string.Format(Lang.T("{0} FPS (1% low {1}, meta {2})"), info.AvgFps, info.P1Fps, meta);
                if (c == null) { s.Status = note; AddHist(s, head + ": " + note); Save(t, s); return; }
                string err = Write(t, c.Key, c.To);
                if (err != null) { s.Status = Lang.T("não consegui gravar: ") + err; AddHist(s, s.Status); Save(t, s); return; }
                s.Last = Read(t);
                string what = KnobLabel(t.Kind, c.Key) + " " + LevelText(t.Kind, c.Key, c.From) + " → " + LevelText(t.Kind, c.Key, c.To);
                s.Status = (c.Raise ? Lang.T("subiu: ") : Lang.T("baixou: ")) + what;
                AddHist(s, head + ": " + what);
                Save(t, s);
                LastNote = t.Name + ": " + what;
                Log.Write("Gráficos automáticos: " + LastNote);
                Boost.Say(Lang.T("Gráficos automáticos: ") + LastNote);
            }
        }
        public static string LastNote = "";
    }

    // Janela: jogos encontrados, meta de FPS e historico
    public class GfxForm : Form
    {
        readonly ListView lv = new ListView();
        readonly CheckBox on = new CheckBox();
        readonly NumericUpDown meta = new NumericUpDown();
        readonly CheckBox screen = new CheckBox();
        readonly TextBox hist = new TextBox();
        readonly Button restore;
        List<GfxTarget> games;
        bool loading;

        public GfxForm()
        {
            Text = Lang.T("Gráficos automáticos");
            StartPosition = FormStartPosition.CenterScreen; ShowInTaskbar = true;
            Font = new Font(Lang.T("Segoe UI"), 9);
            ClientSize = new Size(760, 560); MinimumSize = new Size(640, 480);
            Label top = new Label();
            top.Text = Lang.T("Escolha uma meta de FPS e o programa ajusta as configurações gráficas do jogo sozinho, uma por partida, até chegar nela: abaixo da meta, baixa o que mais pesa no seu PC; com folga, sobe a qualidade de volta. As mudanças são feitas com o jogo fechado e o arquivo original fica guardado.");
            top.SetBounds(10, 8, 740, 50); top.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right; Controls.Add(top);

            lv.View = View.Details; lv.FullRowSelect = true; lv.HideSelection = false; lv.MultiSelect = false; lv.SetBounds(10, 62, 740, 200);
            lv.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            lv.Columns.Add(Lang.T("Jogo"), 170); lv.Columns.Add(Lang.T("Meta"), 70); lv.Columns.Add(Lang.T("Situação"), 480);
            lv.SelectedIndexChanged += delegate { ShowSel(); };
            Controls.Add(lv);

            on.Text = Lang.T("Ajustar este jogo sozinho"); on.SetBounds(10, 272, 220, 24); Controls.Add(on);
            Label ml = new Label(); ml.Text = Lang.T("Meta de FPS:"); ml.SetBounds(240, 275, 90, 20); Controls.Add(ml);
            meta.Minimum = 30; meta.Maximum = 500; meta.SetBounds(332, 272, 70, 24); Controls.Add(meta);
            screen.Text = string.Format(Lang.T("usar a taxa da tela ({0} Hz)"), GfxTuner.ScreenHz()); screen.SetBounds(412, 272, 220, 24); Controls.Add(screen);
            on.CheckedChanged += delegate { SaveSel(); };
            meta.ValueChanged += delegate { SaveSel(); };
            screen.CheckedChanged += delegate { meta.Enabled = !screen.Checked; SaveSel(); };

            hist.Multiline = true; hist.ReadOnly = true; hist.ScrollBars = ScrollBars.Vertical; hist.SetBounds(10, 304, 740, 200);
            hist.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right; Controls.Add(hist);

            restore = new GamerButton(); restore.Text = Lang.T("Voltar ao original"); restore.SetBounds(10, 516, 170, 32); restore.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            restore.Click += delegate
            {
                GfxTarget t = Sel(); if (t == null) return;
                if (MessageBox.Show(this, string.Format(Lang.T("Voltar as configurações gráficas de {0} ao que eram antes do programa mexer? O ajuste automático deste jogo também é desligado."), t.Name), Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                string e = GfxTuner.RestoreOriginal(t);
                if (e != null) MessageBox.Show(this, e, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                Fill();
            };
            Controls.Add(restore);
            Button close = new GamerButton(); close.Text = Lang.T("Fechar"); close.SetBounds(670, 516, 80, 32); close.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            close.Click += delegate { Close(); }; Controls.Add(close);

            games = GfxTuner.Find();
            Fill();
            Theme.Apply(this);
        }

        GfxTarget Sel() { return lv.SelectedItems.Count == 0 ? null : (GfxTarget)lv.SelectedItems[0].Tag; }

        void Fill()
        {
            string keep = Sel() != null ? Sel().Id : null;
            lv.BeginUpdate(); lv.Items.Clear();
            foreach (GfxTarget t in games)
            {
                GfxState s = GfxTuner.Load(t);
                ListViewItem it = new ListViewItem(t.Name); it.Tag = t;
                it.SubItems.Add(s.On ? GfxTuner.MetaOf(s).ToString() : "-");
                it.SubItems.Add(s.On ? (s.Status.Length > 0 ? s.Status : Lang.T("esperando a próxima partida")) : (s.Status.Length > 0 ? Lang.T("desligado") + " · " + s.Status : Lang.T("desligado")));
                lv.Items.Add(it);
                if (t.Id == keep) it.Selected = true;
            }
            if (games.Count == 0) { ListViewItem it = new ListViewItem(Lang.T("(nenhum)")); it.SubItems.Add(""); it.SubItems.Add(Lang.T("Nenhum jogo compatível encontrado (Unreal Engine ou GTA V). Abra o jogo uma vez para ele criar o arquivo de configuração.")); lv.Items.Add(it); }
            lv.EndUpdate();
            if (lv.SelectedItems.Count == 0 && games.Count > 0) lv.Items[0].Selected = true;
            ShowSel();
        }

        void ShowSel()
        {
            GfxTarget t = Sel();
            loading = true;
            on.Enabled = meta.Enabled = screen.Enabled = restore.Enabled = t != null;
            if (t == null) { hist.Text = ""; loading = false; return; }
            GfxState s = GfxTuner.Load(t);
            on.Checked = s.On; screen.Checked = s.Meta == 0;
            meta.Value = Math.Max(meta.Minimum, Math.Min(meta.Maximum, GfxTuner.MetaOf(s)));
            meta.Enabled = !screen.Checked;
            restore.Enabled = GfxTuner.HasBackup(t);
            StringBuilder b = new StringBuilder();
            b.Append(Lang.T("Arquivo: ")).Append(t.File).Append("\r\n\r\n");
            Dictionary<string, double> cur = GfxTuner.Read(t);
            b.Append(Lang.T("Agora: "));
            List<string> parts = new List<string>();
            foreach (GfxKnob k in GfxTuner.Knobs(t.Kind)) { double v; if (cur.TryGetValue(k.Key, out v)) parts.Add(Lang.T(k.Label) + " " + GfxTuner.LevelText(t.Kind, k.Key, v)); }
            b.Append(string.Join(", ", parts.ToArray())).Append("\r\n\r\n");
            if (s.Hist.Count == 0) b.Append(Lang.T("Nenhuma partida ajustada ainda."));
            for (int i = s.Hist.Count - 1; i >= 0; i--) b.Append(s.Hist[i]).Append("\r\n");
            hist.Text = b.ToString();
            loading = false;
        }

        void SaveSel()
        {
            if (loading) return;
            GfxTarget t = Sel(); if (t == null) return;
            GfxState s = GfxTuner.Load(t);
            bool was = s.On;
            s.On = on.Checked; s.Meta = screen.Checked ? 0 : (int)meta.Value;
            if (s.On && !was) { s.Revert = 0; s.Last.Clear(); s.Status = ""; }
            GfxTuner.Save(t, s);
            ListViewItem it = lv.SelectedItems[0];
            it.SubItems[1].Text = s.On ? GfxTuner.MetaOf(s).ToString() : "-";
            it.SubItems[2].Text = s.On ? (s.Status.Length > 0 ? s.Status : Lang.T("esperando a próxima partida")) : Lang.T("desligado");
        }
    }
}
