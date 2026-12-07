using System;
using System.Collections.Generic;

namespace PCMonitor
{
    // Um botao pronto da biblioteca (o usuario marca os que quer e eles viram botoes da lista)
    public class DeskPreset
    {
        public string Category = "", Name = "", Kind = "play", Target = "", Color = "";
        public DeskButton ToButton()
        {
            DeskButton b = new DeskButton(); b.Name = DeckStore.Clean(Name, 24); b.Kind = Kind; b.Target = DeckStore.Clean(Target, 260); b.Color = Color;
            return b;
        }
    }

    // Um perfil pronto da Mesa: nome, descricao e os botoes
    public class DeskProfile
    {
        public string Name = "", Desc = "";
        public List<DeskButton> Buttons = new List<DeskButton>();
    }

    // Bibliotecas de botoes prontos
    public static class DeskPresets
    {
        static DeskPreset P(string cat, string name, string kind, string target, string color)
        {
            DeskPreset p = new DeskPreset(); p.Category = cat; p.Name = name; p.Kind = kind; p.Target = target; p.Color = color;
            return p;
        }

        public static List<DeskPreset> Mesa()
        {
            string media = Lang.T("Mídia e volume"), sys = Lang.T("Janelas e sistema"), keys = Lang.T("Atalhos de teclado"), open = Lang.T("Abrir");
            string ind = Lang.T("Indicadores ao vivo"), tp = Lang.T("Tempo e produtividade"), cl = Lang.T("Clima e ambiente"), au = Lang.T("Automação e casa");
            Func<string, string> wcat = delegate(string k)
            {
                switch (k)
                {
                    case "nowplaying": case "mixer": case "sound": case "panic": return media;
                    case "weather": case "forecast": case "ambient": return cl;
                    case "battery": case "disks": case "netw": case "gpu": case "steam": return ind;
                    case "feed": case "inbox": case "ha": case "webpage": case "macro": case "snippet": case "typing": return au;
                    default: return tp;
                }
            };
            List<DeskPreset> l = new List<DeskPreset>();
            l.Add(P(media, Lang.T("Tocar / pausar"), "play", "", "")); l.Add(P(media, Lang.T("Anterior"), "prev", "", "")); l.Add(P(media, Lang.T("Próxima"), "next", "", ""));
            l.Add(P(media, Lang.T("Barra de volume"), "volume", "", "")); l.Add(P(media, Lang.T("Mudo"), "mute", "", "")); l.Add(P(media, Lang.T("Volume -"), "voldown", "", "")); l.Add(P(media, Lang.T("Volume +"), "volup", "", ""));
            foreach (string[] w in DeckStore.WK) if (wcat(w[0]) == media) l.Add(P(media, DeckStore.WkName(w), w[0], w[3], ""));
            l.Add(P(sys, Lang.T("Área de trabalho"), "hotkey", "win+d", "")); l.Add(P(sys, Lang.T("Captura de tela"), "hotkey", "win+shift+s", ""));
            l.Add(P(sys, Lang.T("Gerenciador de tarefas"), "open", "taskmgr.exe", "")); l.Add(P(sys, Lang.T("Calculadora"), "open", "calc.exe", ""));
            l.Add(P(sys, Lang.T("Bloquear"), "lock", "", "")); l.Add(P(sys, Lang.T("Modo Gamer"), "game", "", ""));
            l.Add(P(sys, Lang.T("Limpar RAM"), "clean", "", "")); l.Add(P(sys, Lang.T("Barra compacta"), "compact", "", ""));
            l.Add(P(keys, Lang.T("Alternar janela"), "hotkey", "alt+tab", "")); l.Add(P(keys, Lang.T("Desfazer"), "hotkey", "ctrl+z", ""));
            l.Add(P(keys, Lang.T("Copiar"), "hotkey", "ctrl+c", "")); l.Add(P(keys, Lang.T("Colar"), "hotkey", "ctrl+v", ""));
            l.Add(P(keys, Lang.T("Tela cheia"), "hotkey", "F11", "")); l.Add(P(keys, Lang.T("Gravar tela (Xbox)"), "hotkey", "win+alt+r", ""));
            l.Add(P(open, Lang.T("Explorador de arquivos"), "open", "explorer.exe", "")); l.Add(P(open, Lang.T("Bloco de notas"), "open", "notepad.exe", ""));
            l.Add(P(open, Lang.T("Configurações"), "open", "ms-settings:", "")); l.Add(P(open, "YouTube", "open", "https://www.youtube.com", ""));
            string dc = "Discord";
            l.Add(P(dc, Lang.T("Mutar mic"), "dc_mute", DeckStore.DiscordDefaultKey("dc_mute"), "")); l.Add(P(dc, Lang.T("Ensurdecer"), "dc_deaf", DeckStore.DiscordDefaultKey("dc_deaf"), ""));
            l.Add(P(dc, Lang.T("Volume do Discord"), "dc_vol", "", "")); l.Add(P(dc, Lang.T("Silenciar Discord"), "dc_appmute", "", ""));
            l.Add(P(dc, Lang.T("Discord -"), "dc_voldown", "", "")); l.Add(P(dc, Lang.T("Discord +"), "dc_volup", "", ""));
            l.Add(P(dc, Lang.T("Mic do Windows"), "mic_mute", "", ""));
            string perf = Lang.T("Desempenho");
            l.Add(P(perf, Lang.T("Modo Foco"), "focus", "", "")); l.Add(P(perf, Lang.T("Saúde do PC"), "health", "", "")); l.Add(P(perf, Lang.T("FPS (60 s)"), "fpsg", "", ""));
            foreach (string c in new string[] { tp, cl })   // o grupo "Automacao e casa" nao aparece na biblioteca
             foreach (string[] w in DeckStore.WK) if (wcat(w[0]) == c) l.Add(P(c, DeckStore.WkName(w), w[0], w[3], ""));
            string pw = Lang.T("Energia e processos");
            l.Add(P(pw, Lang.T("Apagar tela"), "pw_screen", "", "")); l.Add(P(pw, Lang.T("Suspender"), "pw_sleep", "", "")); l.Add(P(pw, Lang.T("Reiniciar"), "pw_restart", "", "")); l.Add(P(pw, Lang.T("Desligar"), "pw_shutdown", "", ""));
            l.Add(P(pw, Lang.T("Processos"), "procs", "", ""));
            l.Add(P(ind, Lang.T("Relógio"), "clock", "", "")); l.Add(P(ind, "CPU", "stat", "cpu", "")); l.Add(P(ind, "GPU", "stat", "gpu", "")); l.Add(P(ind, "RAM", "stat", "ram", ""));
            l.Add(P(ind, "FPS", "stat", "fps", "")); l.Add(P(ind, Lang.T("Temp. da GPU"), "stat", "gpuT", "")); l.Add(P(ind, Lang.T("Temp. da CPU"), "stat", "cpuT", "")); l.Add(P(ind, "Ping", "stat", "ping", ""));
            foreach (string[] w in DeckStore.WK) if (wcat(w[0]) == ind) l.Add(P(ind, DeckStore.WkName(w), w[0], w[3], ""));
            return l;
        }

        // perfis da Mesa: conjuntos prontos de botoes montados a partir da biblioteca (por nome)
        public static List<DeskProfile> Profiles()
        {
            List<DeskPreset> all = Mesa(); List<DeskProfile> r = new List<DeskProfile>();
            r.Add(Prof(all, Lang.T("Dia a dia"), Lang.T("Mídia, volume e o essencial do Windows."),
                "Tocar / pausar", "Anterior", "Próxima", "Mudo", "Volume -", "Volume +", "Barra de volume", "Relógio", "CPU", "RAM", "Área de trabalho", "Captura de tela", "Alternar janela", "Gerenciador de tarefas", "Calculadora", "Bloquear"));
            r.Add(Prof(all, Lang.T("Trabalho"), Lang.T("Atalhos de edição, janelas e programas de escritório."),
                "Área de trabalho", "Alternar janela", "Copiar", "Colar", "Desfazer", "Captura de tela", "Explorador de arquivos", "Bloco de notas", "Calculadora", "Gerenciador de tarefas", "Configurações", "Relógio", "CPU", "RAM", "Barra de volume", "Mudo", "Volume -", "Volume +", "Bloquear"));
            r.Add(Prof(all, Lang.T("Jogos"), Lang.T("Modo Gamer, gravação de tela e controle rápido durante a partida."),
                "Modo Gamer", "Limpar RAM", "FPS", "CPU", "GPU", "Temp. da GPU", "Ping", "Barra compacta", "Gravar tela (Xbox)", "Captura de tela", "Alternar janela", "Tela cheia", "Barra de volume", "Mudo", "Volume -", "Volume +", "Gerenciador de tarefas", "Bloquear"));
            r.Add(Prof(all, Lang.T("Multimídia"), Lang.T("Controle de filmes, músicas e vídeos."),
                "Tocar / pausar", "Anterior", "Próxima", "Barra de volume", "Mudo", "Volume -", "Volume +", "Relógio", "Tela cheia", "YouTube", "Barra compacta", "Bloquear"));
            r.Add(Prof(all, Lang.T("Estudo e foco"), Lang.T("Pomodoro, temporizador, cronômetro, nota rápida, clima e relógio."),
                "Pomodoro (foco e pausa)", "Temporizador", "Cronômetro", "Nota rápida", "Contador", "Clima e previsão", "Relógio", "Modo ambiente (relógio grande na tela)", "Modo Foco", "Mudo", "Bloquear"));
            r.Add(Prof(all, Lang.T("Live e stream"), Lang.T("Mixer, microfone, sons, textos prontos e o PC sob controle."),
                "Mixer de áudio por programa e saída de som", "Mutar mic", "Tocar um som (arquivo .wav)", "Digitar um texto pronto", "Macro (várias ações em sequência)", "Jogo aberto na Steam", "CPU", "RAM", "FPS (60 s)", "Captura de tela", "Gravar tela (Xbox)", "Processos"));
            r.Add(Prof(all, Lang.T("Cabeceira"), Lang.T("Celular parado na mesa: relógio, clima, fusos, bateria e estado do PC."),
                "Modo ambiente (relógio grande na tela)", "Clima e previsão", "Relógio de outro fuso", "Bateria do celular", "Discos do PC", "Velocidade da rede", "CPU", "RAM", "Tocar / pausar", "Barra de volume", "Apagar tela"));
            r.Add(Prof(all, Lang.T("Completo"), Lang.T("Os botões prontos mais usados, até o limite de 24."), null));
            return r;
        }
        // aplica um perfil: replace = so os botoes do perfil; senao os atuais seguidos dos do perfil (no maximo 24). Devolve copias; a lista original nao muda
        public static List<DeskButton> Merge(IList<DeskButton> cur, DeskProfile f, bool replace)
        {
            List<DeskButton> r = new List<DeskButton>();
            if (!replace && cur != null) foreach (DeskButton b in cur) if (r.Count < 24) r.Add(Copy(b));
            foreach (DeskButton g in f.Buttons) if (r.Count < 24) r.Add(Copy(g));
            return r;
        }
        static DeskButton Copy(DeskButton b) { DeskButton c = new DeskButton(); c.Name = b.Name; c.Kind = b.Kind; c.Target = b.Target; c.Color = b.Color; c.Size = b.Size; return c; }

        // biblioteca para adicionar um widget pelo celular: categorias com nome, tipo e indice. O celular so devolve o indice;
        // o destino (programa, atalho) fica no PC, so a chave de um indicador e a cena/entrada do OBS vao junto
        public static string CatalogJson(IList<DeskPreset> l)
        {
            System.Text.StringBuilder s = new System.Text.StringBuilder("{\"c\":["); string cat = null; bool first = true;
            for (int i = 0; i < l.Count; i++)
            {
                DeskPreset p = l[i];
                if (p.Category != cat) { if (cat != null) s.Append("]},"); cat = p.Category; s.Append("{\"n\":\"").Append(DeckStore.JsonEsc(cat)).Append("\",\"p\":["); first = true; }
                s.Append(first ? "" : ",").Append("{\"i\":").Append(i).Append(",\"n\":\"").Append(DeckStore.JsonEsc(p.Name)).Append("\",\"k\":\"").Append(p.Kind).Append("\"");
                string tp = DeckStore.TargetForPhone(p.ToButton()); if (tp.Length > 0) s.Append(",\"t\":\"").Append(DeckStore.JsonEsc(tp)).Append("\""); string ik = DeckStore.IconKey(p.ToButton()); if (ik.Length > 0) s.Append(",\"i2\":\"").Append(ik).Append("\""); s.Append(",\"d\":\"").Append(DeckStore.JsonEsc(DeckStore.KindHelp(p.Kind))).Append("\"");
                s.Append("}"); first = false;
            }
            if (cat != null) s.Append("]}");
            return s.Append("]}").ToString();
        }

        // lista dos perfis para o celular escolher: nome, descricao e quantidade de botoes
        public static string ProfilesJson()
        {
            System.Text.StringBuilder s = new System.Text.StringBuilder("{\"p\":["); List<DeskProfile> l = Profiles();
            for (int i = 0; i < l.Count; i++)
                s.Append(i > 0 ? "," : "").Append("{\"n\":\"").Append(DeckStore.JsonEsc(l[i].Name)).Append("\",\"d\":\"").Append(DeckStore.JsonEsc(l[i].Desc)).Append("\",\"c\":").Append(l[i].Buttons.Count).Append("}");
            return s.Append("]}").ToString();
        }
        static DeskProfile Prof(List<DeskPreset> all, string name, string desc, params string[] names)
        {
            DeskProfile f = new DeskProfile(); f.Name = name; f.Desc = desc;
            if (names == null) { foreach (DeskPreset p in all) if (f.Buttons.Count < 24) f.Buttons.Add(p.ToButton()); return f; }
            foreach (string n in names) foreach (DeskPreset p in all) if (p.Name == Lang.T(n) || p.Name == n) { f.Buttons.Add(p.ToButton()); break; }
            return f;
        }

        // prontos da aba Stream: os fixos do OBS mais uma cena por cena e um microfone por entrada de audio que o OBS informou
        public static List<DeskPreset> Stream(IList<string> scenes, IList<string> inputs)
        {
            string st = Lang.T("Estado"), tx = Lang.T("Transmissão e gravação"), au = Lang.T("Áudio"), sc = Lang.T("Cenas");
            List<DeskPreset> l = new List<DeskPreset>();
            l.Add(P(st, Lang.T("Ao vivo"), "obs_live", "", "")); l.Add(P(st, Lang.T("Tempo de gravação"), "obs_rectime", "", "")); l.Add(P(st, Lang.T("Cena atual"), "obs_curscene", "", ""));
            l.Add(P(tx, Lang.T("Transmitir"), "obs_stream", "", "")); l.Add(P(tx, Lang.T("Gravar"), "obs_record", "", ""));
            l.Add(P(tx, Lang.T("Pausar gravação"), "obs_pause", "", "")); l.Add(P(tx, Lang.T("Salvar replay"), "obs_replay", "", ""));
            if (inputs != null) foreach (string i in inputs) if (i != null && i.Trim().Length > 0) l.Add(P(au, i, "obs_mic", i, ""));
            if (scenes != null) foreach (string s in scenes) if (s != null && s.Trim().Length > 0) l.Add(P(sc, s, "obs_scene", s, ""));
            return l;
        }
        // lista inicial da aba Stream: AO VIVO, tempo de gravacao, Transmitir, Gravar, um microfone (Mic/Aux se existir, senao a primeira entrada) e uma cena por botao; no maximo 24
        public static List<DeskButton> StreamSeed(IList<string> scenes, IList<string> inputs)
        {
            List<DeskPreset> all = Stream(new string[0], new string[0]);
            List<DeskPreset> pick = new List<DeskPreset>();
            foreach (string k in new string[] { "obs_live", "obs_rectime", "obs_stream", "obs_record" })
                foreach (DeskPreset p in all) if (p.Kind == k) { pick.Add(p); break; }
            string mic = null;
            if (inputs != null) foreach (string i in inputs) if (i != null && i.Trim().Length > 0) { if (mic == null) mic = i; if (i == "Mic/Aux") { mic = i; break; } }
            if (mic != null) pick.Add(P("", mic, "obs_mic", mic, ""));
            if (scenes != null) foreach (string s in scenes) if (s != null && s.Trim().Length > 0) pick.Add(P("", s, "obs_scene", s, ""));
            List<DeskButton> r = new List<DeskButton>();
            foreach (DeskPreset p in pick) { if (r.Count >= 24) break; r.Add(p.ToButton()); }
            return r;
        }
    }
}
