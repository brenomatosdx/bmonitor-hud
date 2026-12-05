using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace PCMonitor
{
    // Uma lista de botoes mostrada no celular (a Mesa e a aba Stream usam a mesma logica).
    // Quem define o que cada botao faz e o PC: o celular so pede "aperte o botao N". A classe DeskButton e a logica pura ficam em Deck.cs.
    public class DeckList
    {
        public readonly object Sync = new object();
        public List<DeskButton> Buttons = new List<DeskButton>();
        public readonly string[] Kinds;
        readonly string fileName; readonly Func<List<DeskButton>> defaults; bool loaded;

        public DeckList(string fileName, string[] kinds, Func<List<DeskButton>> defaults)
        {
            this.fileName = fileName; Kinds = kinds; this.defaults = defaults;
        }

        string FilePath() { string f = AppData.Combine(fileName); try { Directory.CreateDirectory(Path.GetDirectoryName(f)); } catch { } return f; }
        public bool FileExists() { try { return File.Exists(FilePath()); } catch { return false; } }
        public List<DeskButton> Defaults() { return defaults(); }
        // copia da lista atual (carrega do arquivo se ainda nao carregou)
        public List<DeskButton> Items() { lock (Sync) { if (!loaded) Load(); return new List<DeskButton>(Buttons); } }

        public void Load()
        {
            lock (Sync)
            {
                loaded = true; Buttons = new List<DeskButton>();
                try
                {
                    string f = FilePath();
                    if (File.Exists(f)) { Buttons = DeckStore.Parse(File.ReadAllLines(f, Encoding.UTF8), Kinds); return; }
                }
                catch (Exception ex) { Log.Write("Mesa: nao li os botoes: " + ex.Message); }
                Buttons = Defaults();
            }
        }

        public void Save()
        {
            try
            {
                string s; lock (Sync) s = DeckStore.Serialize(Buttons);
                File.WriteAllText(FilePath(), s, new UTF8Encoding(false));
            }
            catch (Exception ex) { Log.Write("Mesa: nao salvei os botoes: " + ex.Message); }
        }

        // ajustes feitos pelo celular: so ordem, nome e cor (o que o botao faz e o programa a abrir ficam so no PC)
        public bool Move(int i, int d)
        {
            lock (Sync)
            {
                if (!loaded) Load(); int n = i + d;
                if ((d != 1 && d != -1) || i < 0 || n < 0 || i >= Buttons.Count || n >= Buttons.Count) return false;
                DeskButton t = Buttons[i]; Buttons[i] = Buttons[n]; Buttons[n] = t;
            }
            Save(); return true;
        }
        // aplica um perfil pronto (pelo celular ou pelo PC)
        public bool ApplyProfile(int i, bool replace)
        {
            List<DeskProfile> ps = DeskPresets.Profiles(); if (i < 0 || i >= ps.Count) return false;
            lock (Sync) { if (!loaded) Load(); Buttons = DeskPresets.Merge(Buttons, ps[i], replace); }
            Save(); Log.Write("Mesa: perfil '" + ps[i].Name + "' aplicado (" + (replace ? "substituindo" : "adicionando") + ")"); return true;
        }
        // size: null mantem o tamanho atual
        public bool SetLook(int i, string name, string color, string size, string target)
        {
            lock (Sync)
            {
                if (!loaded) Load(); if (i < 0 || i >= Buttons.Count) return false;
                name = DeckStore.Clean(name, 24); if (name.Length > 0) Buttons[i].Name = name;
                Buttons[i].Color = DeckStore.ValidColor(color) ? color : "";
                int sz; if (size != null && int.TryParse(size, out sz) && DeckStore.ValidSize(sz)) Buttons[i].Size = sz;
                if (target != null && Array.IndexOf(DeckStore.PhoneTargetKinds, Buttons[i].Kind) >= 0) Buttons[i].Target = DeckStore.Clean(target, 240);
            }
            Save(); return true;
        }
        // arrastar e soltar no celular: a ordem inteira de uma vez (permutacao dos indices atuais)
        public bool Reorder(string order)
        {
            lock (Sync)
            {
                if (!loaded) Load();
                List<DeskButton> r = DeckStore.Reorder(Buttons, DeckStore.ParseOrder(order)); if (r == null) return false;
                Buttons = r;
            }
            Save(); return true;
        }
        public bool Remove(int i)
        {
            string n;
            lock (Sync) { if (!loaded) Load(); if (i < 0 || i >= Buttons.Count) return false; n = Buttons[i].Name; Buttons.RemoveAt(i); }
            Save(); Log.Write("Mesa: botao '" + n + "' removido pelo celular"); return true;
        }
        // adiciona um botao da biblioteca pelo indice (o celular nunca manda o programa ou o atalho: so qual pronto escolheu)
        public bool AddPreset(IList<DeskPreset> catalog, int idx)
        {
            if (catalog == null || idx < 0 || idx >= catalog.Count) return false;
            lock (Sync) { if (!loaded) Load(); if (Buttons.Count >= 24) return false; Buttons.Add(catalog[idx].ToButton()); }
            Save(); Log.Write("Mesa: botao '" + catalog[idx].Name + "' adicionado pelo celular"); return true;
        }

        // lista para o celular: nome, tipo e cor (o programa a abrir fica so no PC; so cenas e entradas do OBS mandam o nome de destino)
        public string Json()
        {
            if (!loaded) Load();
            StringBuilder s = new StringBuilder("{\"b\":[");
            lock (Sync) for (int i = 0; i < Buttons.Count; i++)
            {
                DeskButton b = Buttons[i];
                s.Append(i > 0 ? "," : "").Append("{\"n\":\"").Append(DeckStore.JsonEsc(b.Name)).Append("\",\"k\":\"").Append(b.Kind).Append("\",\"c\":\"").Append(b.Color).Append("\"");
                string tp = DeckStore.TargetForPhone(b); if (tp.Length > 0) s.Append(",\"t\":\"").Append(DeckStore.JsonEsc(tp)).Append("\""); string ik = DeckStore.IconKey(b); if (ik.Length > 0) s.Append(",\"i2\":\"").Append(ik).Append("\"");
                if (b.Size > 0) s.Append(",\"s\":").Append(b.Size);
                s.Append("}");
            }
            return s.Append("]}").ToString();
        }

        public bool Run(int i, string dev)
        {
            DeskButton b;
            lock (Sync) { if (!loaded) Load(); if (i < 0 || i >= Buttons.Count) return false; b = Buttons[i]; }
            Log.Write("Mesa (" + dev + "): botao '" + b.Name + "' (" + b.Kind + ")");
            return Desk.RunKind(b, dev);
        }
    }

    public static class Desk
    {
        public static readonly DeckList Mesa = new DeckList("mesa.txt", DeckStore.MesaKinds, MesaDefaults);
        public static readonly DeckList Stream = new DeckList("stream.txt", DeckStore.StreamKinds, delegate { return DeskPresets.StreamSeed(ObsClient.Scenes(), ObsClient.Inputs()); });
        // paginas extras da Mesa (comecam vazias; o celular oferece os perfis prontos para preencher)
        public static readonly DeckList Mesa2 = new DeckList("mesa2.txt", DeckStore.MesaKinds, delegate { return new List<DeskButton>(); });
        public static readonly DeckList Mesa3 = new DeckList("mesa3.txt", DeckStore.MesaKinds, delegate { return new List<DeskButton>(); });
        public static DeckList Get(string name) { return name == "stream" ? Stream : name == "m2" ? Mesa2 : name == "m3" ? Mesa3 : Mesa; }
        // biblioteca de prontos de cada lista (a da aba Stream depende das cenas e entradas que o OBS informou)
        public static List<DeskPreset> Catalog(string name) { return name == "stream" ? DeskPresets.Stream(ObsClient.Scenes(), ObsClient.Inputs()) : DeskPresets.Mesa(); }

        // tipo -> texto mostrado na lista
        public static string KindText(string k)
        {
            switch (k)
            {
                case "play": return Lang.T("Tocar / pausar a música");
                case "prev": return Lang.T("Faixa anterior");
                case "next": return Lang.T("Próxima faixa");
                case "mute": return Lang.T("Silenciar o som");
                case "voldown": return Lang.T("Volume -");
                case "volup": return Lang.T("Volume +");
                case "volume": return Lang.T("Barra de volume animada");
                case "stat": return Lang.T("Indicador ao vivo (CPU, GPU, RAM...)");
                case "clock": return Lang.T("Relógio");
                case "lock": return Lang.T("Bloquear o PC");
                case "game": return Lang.T("Ligar ou desligar o Modo Gamer");
                case "clean": return Lang.T("Limpar a RAM");
                case "compact": return Lang.T("Barra compacta");
                case "open": return Lang.T("Abrir programa, pasta ou site");
                case "hotkey": return Lang.T("Atalho de teclado");
                case "obs_live": return Lang.T("OBS: indicador AO VIVO");
                case "obs_rectime": return Lang.T("OBS: tempo de gravação");
                case "obs_scene": return Lang.T("OBS: trocar de cena");
                case "obs_curscene": return Lang.T("OBS: cena atual");
                case "obs_stream": return Lang.T("OBS: iniciar ou parar a transmissão");
                case "obs_record": return Lang.T("OBS: iniciar ou parar a gravação");
                case "obs_pause": return Lang.T("OBS: pausar a gravação");
                case "obs_replay": return Lang.T("OBS: salvar o replay");
                case "obs_mic": return Lang.T("OBS: mudo de uma entrada de áudio");
                case "dc_mute": return Lang.T("Discord: mutar o microfone (atalho)");
                case "dc_deaf": return Lang.T("Discord: ensurdecer (atalho)");
                case "dc_vol": return Lang.T("Discord: barra de volume");
                case "dc_appmute": return Lang.T("Discord: silenciar o som");
                case "dc_voldown": return Lang.T("Discord: volume -");
                case "dc_volup": return Lang.T("Discord: volume +");
                case "mic_mute": return Lang.T("Microfone do Windows: mudo");
                case "focus": return Lang.T("Modo Foco: escolher o perfil");
                case "health": return Lang.T("Nota da saúde do PC");
                case "fpsg": return Lang.T("Gráfico de FPS (60 s)");
                case "pw_screen": return Lang.T("Apagar a tela do monitor");
                case "pw_sleep": return Lang.T("Suspender o PC (segurar para confirmar)");
                case "pw_restart": return Lang.T("Reiniciar o PC (segurar para confirmar)");
                case "pw_shutdown": return Lang.T("Desligar o PC (segurar para confirmar)");
                case "procs": return Lang.T("Processos pesados (ver e encerrar)");
            }
            string[] wt = WkOf(k); if (wt != null) return Lang.T(wt[1]);
            return k;
        }

        // widgets novos: tipo, texto na lista, rotulo do destino, destino padrao ("" = nao usa destino)
        public static readonly string[][] WK = new string[][] {
            new string[] { "timer", Lang.T("Temporizador"), Lang.T("Minutos (ex.: 10):"), "10" }, new string[] { "pomo", Lang.T("Pomodoro (foco e pausa)"), Lang.T("Minutos de foco e de pausa (ex.: 25,5):"), "25,5" },
            new string[] { "stopw", Lang.T("Cronômetro"), "", "" }, new string[] { "world", Lang.T("Relógio de outro fuso"), Lang.T("Fuso (ex.: America/New_York ou Europe/Lisbon):"), "America/New_York" },
            new string[] { "weather", Lang.T("Clima e previsão"), Lang.T("Cidade (ex.: São Paulo):"), "São Paulo" }, new string[] { "counter", Lang.T("Contador"), Lang.T("Nome do contador:"), "Contador" },
            new string[] { "note", Lang.T("Nota rápida"), Lang.T("Título da nota:"), "Nota" }, new string[] { "ambient", Lang.T("Modo ambiente (relógio grande na tela)"), "", "" },
            new string[] { "battery", Lang.T("Bateria do celular"), "", "" }, new string[] { "disks", Lang.T("Discos do PC"), "", "" }, new string[] { "netw", Lang.T("Velocidade da rede"), "", "" },
            new string[] { "feed", Lang.T("Valor enviado por outro programa (webhook)"), Lang.T("Nome do valor (letras e números):"), "valor" }, new string[] { "steam", Lang.T("Jogo aberto na Steam"), "", "" },
            new string[] { "sound", Lang.T("Tocar um som (arquivo .wav)"), Lang.T("Arquivo .wav a tocar:"), "" }, new string[] { "macro", Lang.T("Macro (várias ações em sequência)"), Lang.T("Passos separados por ; (ex.: ctrl+c;espera:300;abrir:notepad.exe;texto:oi):"), "" },
            new string[] { "snippet", Lang.T("Digitar um texto pronto"), Lang.T("Texto a digitar:"), "" }, new string[] { "mixer", Lang.T("Mixer de áudio por programa e saída de som"), "", "" }, new string[] { "nowplaying", Lang.T("Player de música (capa, progresso e controles)"), "", "" },
            new string[] { "inbox", Lang.T("Caixa de avisos (scripts, Home Assistant, regras)"), "", "" }, new string[] { "agenda", Lang.T("Agenda: próximo compromisso"), Lang.T("Endereço do calendário .ics (Google, Outlook ou iCloud):"), "" },
            new string[] { "forecast", Lang.T("Previsão por hora e 7 dias, sol, lua e ar"), Lang.T("Cidade (ex.: São Paulo):"), "São Paulo" }, new string[] { "countdown", Lang.T("Contagem regressiva"), Lang.T("Data e nome (ex.: 2026-12-25=Natal):"), "2026-12-25=Natal" },
            new string[] { "dayprog", Lang.T("Progresso do dia, da semana e do ano"), "", "" }, new string[] { "quote", Lang.T("Frase do dia"), "", "" }, new string[] { "gpu", Lang.T("Placa de vídeo em detalhe"), "", "" },
            new string[] { "webpage", Lang.T("Página web própria (painel, Grafana, Home Assistant)"), Lang.T("Endereço da página (https://...):"), "https://" },
            new string[] { "panic", Lang.T("Silêncio de emergência (som e microfones)"), "", "" }, new string[] { "typing", Lang.T("Digitar no PC pelo celular"), "", "" } };
        static string[] WkOf(string k) { foreach (string[] w in WK) if (w[0] == k) return w; return null; }
        public static string WkDefault(string k) { string[] w = WkOf(k); return w == null ? "" : w[3]; }

        // tipos que usam o campo de destino (programa, combinacao de teclas, nome de cena ou de entrada)
        public static bool UsesTarget(string k) { string[] w = WkOf(k); if (w != null) return w[2].Length > 0; return k == "open" || k == "hotkey" || k == "dc_mute" || k == "dc_deaf" || k == "obs_scene" || k == "obs_mic" || k == "stat"; }
        public static string TargetLabel(string k)
        {
            string[] wl = WkOf(k); if (wl != null && wl[2].Length > 0) return Lang.T(wl[2]);
            switch (k)
            {
                case "hotkey": return Lang.T("Combinação de teclas (ex.: ctrl+shift+s):");
                case "dc_mute": case "dc_deaf": return Lang.T("Mesmo atalho cadastrado no Discord (Configurações > Atalhos de teclado):");
                case "obs_scene": return Lang.T("Nome da cena no OBS:");
                case "obs_mic": return Lang.T("Nome da entrada de áudio no OBS:");
                case "stat": return Lang.T("Indicador (cpu, gpu, ram, vram, cpuT, gpuT, fps, ping):");
            }
            return Lang.T("Programa, pasta ou endereço a abrir:");
        }

        // entradas de audio do OBS que a aba Stream acompanha (os botoes de mudo)
        public static string[] WatchedMics()
        {
            List<string> l = new List<string>();
            foreach (DeskButton b in Stream.Items()) if (b.Kind == "obs_mic" && b.Target.Length > 0 && !l.Contains(b.Target)) l.Add(b.Target);
            return l.ToArray();
        }

        // primeira vez que o OBS conecta: monta a lista sugerida da aba Stream (so se o arquivo ainda nao existe)
        public static void SeedStream()
        {
            if (Stream.FileExists()) return;
            for (int i = 0; i < 40 && ObsClient.Scenes().Length == 0; i++) System.Threading.Thread.Sleep(100);   // espera a lista de cenas chegar
            if (Stream.FileExists()) return;
            lock (Stream.Sync) Stream.Buttons = Stream.Defaults();
            Stream.Save();
            Log.Write("OBS: lista da aba Stream criada");
        }

        static DeskButton B(string name, string kind, string color) { DeskButton b = new DeskButton(); b.Name = name; b.Kind = kind; b.Color = color; return b; }

        static List<DeskButton> MesaDefaults()
        {
            // vem pronto com o perfil "Dia a dia" mais o Modo Gamer e a limpeza de RAM
            List<DeskButton> l = DeskPresets.Profiles()[0].Buttons;
            l.Insert(11, B(Lang.T("Modo Gamer"), "game", "")); l.Insert(12, B(Lang.T("Limpar RAM"), "clean", ""));
            return l;
        }
        [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
        static void Key(byte vk, int times) { for (int i = 0; i < times; i++) { keybd_event(vk, 0, 0, UIntPtr.Zero); keybd_event(vk, 0, 2, UIntPtr.Zero); } }

        [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint mapType);

        // aperta e solta uma tecla com o codigo fisico (scan code): o Discord e varios jogos so reconhecem atalhos globais assim
        static void KeyEv(byte vk, bool up)
        {
            byte sc = (byte)MapVirtualKey(vk, 0);   // 0 = tecla virtual -> scan code
            uint fl = up ? 2u : 0u;
            if (vk == 0x5B || vk == 0x2E || (vk >= 0x21 && vk <= 0x28) || vk == 0x2C) fl |= 1;   // teclas estendidas (Win, Del, setas, Home/End, PrintScreen)
            keybd_event(vk, sc, fl, UIntPtr.Zero);
        }

        static bool SendCombo(string combo)
        {
            byte[] ks = DeckStore.ParseHotkey(combo); if (ks == null) return false;
            // pequenas pausas entre as teclas: atalhos globais que leem o estado do teclado perdem teclas mandadas todas no mesmo instante
            for (int i = 0; i < ks.Length; i++) { KeyEv(ks[i], false); System.Threading.Thread.Sleep(15); }
            System.Threading.Thread.Sleep(40);
            for (int i = ks.Length - 1; i >= 0; i--) { KeyEv(ks[i], true); System.Threading.Thread.Sleep(10); }
            return true;
        }

        // atalhos padrao do Discord para mutar e ensurdecer (para funcionar com o jogo aberto, cadastre os mesmos como atalhos globais no Discord)
        public static string DiscordDefaultKey(string kind) { return DeckStore.DiscordDefaultKey(kind); }

        // botoes que pedem o estado do audio do Discord / do microfone no status do celular
        static List<DeskButton> AllMesaItems() { List<DeskButton> l = new List<DeskButton>(Mesa.Items()); l.AddRange(Mesa2.Items()); l.AddRange(Mesa3.Items()); return l; }
        public static void AudioNeeds(out bool discord, out bool mic)
        {
            discord = mic = false;
            foreach (DeskButton b in AllMesaItems())
            {
                if (b.Kind == "dc_vol" || b.Kind == "dc_appmute" || b.Kind == "dc_voldown" || b.Kind == "dc_volup") discord = true;
                else if (b.Kind == "mic_mute") mic = true;
            }
        }

        static bool PlaySound(string path)
        {
            try { if (string.IsNullOrEmpty(path) || !path.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) || !System.IO.File.Exists(path)) return false; new System.Media.SoundPlayer(path).Play(); return true; }
            catch { return false; }
        }
        // digita um texto no programa em foco: copia para a area de transferencia e cola (ctrl+v); a area de transferencia exige uma thread propria
        public static bool TypeText(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            bool ok = false;
            Thread t = new Thread(delegate() { try { Clipboard.SetText(text); ok = true; } catch { } });
            t.SetApartmentState(ApartmentState.STA); t.Start(); t.Join(2000);
            if (!ok) return false;
            Thread.Sleep(60); return SendCombo("ctrl+v");
        }
        // macro: passos separados por ;  (atalho, espera:ms, abrir:programa, texto:...)
        static bool RunMacro(string steps)
        {
            if (string.IsNullOrEmpty(steps)) return false;
            string[] parts = steps.Split(';'); if (parts.Length > 40) return false;
            ThreadPool.QueueUserWorkItem(delegate
            {
                foreach (string raw in parts)
                {
                    string s = raw.Trim(); if (s.Length == 0) continue;
                    try
                    {
                        int c = s.IndexOf(':'); string cmd = c > 0 ? s.Substring(0, c).Trim().ToLowerInvariant() : "", arg = c > 0 ? s.Substring(c + 1).Trim() : "";
                        if (cmd == "espera" || cmd == "wait") { int ms; if (int.TryParse(arg, out ms)) Thread.Sleep(Math.Max(0, Math.Min(ms, 10000))); }
                        else if (cmd == "abrir" || cmd == "open") { ProcessStartInfo psi = new ProcessStartInfo(arg); psi.UseShellExecute = true; Process.Start(psi); }
                        else if (cmd == "texto" || cmd == "text") TypeText(arg);
                        else SendCombo(s);
                    }
                    catch { }
                    Thread.Sleep(80);
                }
            });
            return true;
        }

        public static bool RunKind(DeskButton b, string dev)
        {
            switch (b.Kind)
            {
                case "play": Key(0xB3, 1); return true;
                case "prev": Key(0xB1, 1); return true;
                case "next": Key(0xB0, 1); return true;
                case "mute": Key(0xAD, 1); return true;
                case "voldown": Key(0xAE, 3); return true;
                case "volup": Key(0xAF, 3); return true;
                case "stat": case "clock": return true;   // so mostram informacao no celular
                case "volume": return true;   // so mostra o volume; quem muda e o /x/vol (arrastar a barra)
                case "lock": return RemoteControl.Power("lock", dev);
                case "game": case "clean": case "compact": return PhoneServer.OnAction != null && PhoneServer.OnAction(b.Kind);
                case "obs_scene": return ObsClient.SetScene(b.Target);
                case "obs_stream": return ObsClient.Toggle("stream");
                case "obs_record": return ObsClient.Toggle("record");
                case "obs_pause": return ObsClient.Toggle("pause");
                case "obs_replay": return ObsClient.Toggle("replay");
                case "obs_mic": return ObsClient.ToggleMute(b.Target);
                case "dc_mute": case "dc_deaf": return SendCombo(DeckStore.DiscordKey(b.Kind, b.Target));
                case "dc_appmute": return AppAudio.ToggleDiscordMute();
                case "dc_voldown": return AppAudio.StepDiscord(-10);
                case "dc_volup": return AppAudio.StepDiscord(10);
                case "dc_vol": return true;   // so mostra; quem muda e o /x/dcvol (arrastar a barra)
                case "mic_mute": return AppAudio.ToggleMic();
                case "pw_screen": return RemoteControl.Power("screen", dev);
                case "timer": case "pomo": case "stopw": case "world": case "weather": case "counter": case "note": case "ambient": case "battery": case "disks": case "netw": case "feed": case "steam": case "mixer": case "nowplaying": case "inbox": case "agenda": case "forecast": case "countdown": case "dayprog": case "quote": case "gpu": case "webpage": case "ha": case "panic": case "typing": return true;   // so o celular cuida
                case "sound": return PlaySound(b.Target);
                case "snippet": return TypeText(b.Target);
                case "macro": return RunMacro(b.Target);
                case "pw_sleep": case "pw_restart": case "pw_shutdown": case "procs": return true;   // o celular pede o PIN e usa as rotas de energia e processos
                case "focus": case "health": case "fpsg": return true;   // o celular cuida do toque (perfil e checagem tem rotas proprias)
                case "obs_live": case "obs_rectime": case "obs_curscene": return true;   // so mostram o estado
                case "hotkey": return SendCombo(b.Target);
                case "open":
                    if (b.Target.Length == 0) return false;
                    try { ProcessStartInfo psi = new ProcessStartInfo(b.Target); psi.UseShellExecute = true; Process.Start(psi); return true; }
                    catch (Exception ex) { Log.Write("Mesa: nao abri '" + b.Target + "': " + ex.Message); return false; }
            }
            return false;
        }
    }

    // Editor de uma lista de botoes (Ajustes > Ferramentas)
    public class DeskForm : Form
    {
        ListBox list; List<DeskButton> items; DeckList deck;
        DeskForm(DeckList deck)
        {
            this.deck = deck;
            Text = deck == Desk.Stream ? Lang.T("Widgets da aba Stream") : Lang.T("Mesa de botões do celular"); FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false; Font = new Font(Lang.T("Segoe UI"), 9); ClientSize = new Size(560, 400);
            lock (deck.Sync) { items = new List<DeskButton>(); foreach (DeskButton b in deck.Buttons) { DeskButton c = new DeskButton(); c.Name = b.Name; c.Kind = b.Kind; c.Target = b.Target; c.Color = b.Color; c.Size = b.Size; items.Add(c); } }
            Label h = new Label(); h.Text = deck == Desk.Stream ? Lang.T("Estes são os widgets da aba Stream do celular. Os de estado só mostram informação; os outros mandam o comando ao OBS.") : Lang.T("Estes são os botões que aparecem na aba Mesa do celular. O que cada um faz é definido aqui, no PC."); h.SetBounds(20, 14, 520, 34); Controls.Add(h);
            list = new ListBox(); list.SetBounds(20, 54, 400, 280); Controls.Add(list);
            GamerButton add = new GamerButton(); add.Primary = true; add.Text = Lang.T("Adicionar"); add.SetBounds(432, 54, 110, 30); Controls.Add(add);
            GamerButton pre = new GamerButton(); pre.Text = Lang.T("Adicionar pronto..."); pre.SetBounds(432, 92, 110, 30); Controls.Add(pre);
            GamerButton prf = new GamerButton(); prf.Text = Lang.T("Perfis prontos..."); prf.SetBounds(420, 292, 138, 30); prf.Visible = deck == Desk.Mesa; Controls.Add(prf);
            GamerButton edit = new GamerButton(); edit.Text = Lang.T("Editar"); edit.SetBounds(432, 130, 110, 30); Controls.Add(edit);
            GamerButton rem = new GamerButton(); rem.Text = Lang.T("Remover"); rem.SetBounds(432, 168, 110, 30); Controls.Add(rem);
            GamerButton up = new GamerButton(); up.Text = Lang.T("Subir"); up.SetBounds(432, 216, 110, 30); Controls.Add(up);
            GamerButton dn = new GamerButton(); dn.Text = Lang.T("Descer"); dn.SetBounds(432, 254, 110, 30); Controls.Add(dn);
            GamerButton def = new GamerButton(); def.Text = Lang.T("Restaurar o padrão"); def.SetBounds(20, 352, 190, 32); Controls.Add(def);
            GamerButton ok = new GamerButton(); ok.Primary = true; ok.Text = Lang.T("Salvar"); ok.SetBounds(342, 352, 100, 32); Controls.Add(ok);
            GamerButton cn = new GamerButton(); cn.Text = Lang.T("Cancelar"); cn.SetBounds(452, 352, 90, 32); Controls.Add(cn);
            CancelButton = cn; cn.Click += delegate { DialogResult = DialogResult.Cancel; };
            Refill(0);
            add.Click += delegate { if (items.Count >= 24) return; DeskButton b = DeskItemForm.Edit(this, null, deck.Kinds); if (b != null) { items.Add(b); Refill(items.Count - 1); } };
            pre.Click += delegate
            {
                List<DeskButton> got = PresetForm.Pick(this, PresetsFor(deck), 24 - items.Count);
                if (got == null || got.Count == 0) return;
                foreach (DeskButton g in got) items.Add(g);
                Refill(items.Count - 1);
            };
            prf.Click += delegate
            {
                ContextMenuStrip cm = new ContextMenuStrip(); Theme.StyleMenu(cm);
                foreach (DeskProfile f0 in DeskPresets.Profiles())
                {
                    DeskProfile f = f0;
                    ToolStripItem mi = cm.Items.Add(f.Name + "  (" + f.Buttons.Count + ")"); mi.ToolTipText = f.Desc;
                    mi.Click += delegate
                    {
                        DialogResult dr = MessageBox.Show(this, f.Desc + "\n\n" + Lang.T("Sim = substituir os botões atuais por este perfil. Não = adicionar ao que já existe."), f.Name, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                        if (dr == DialogResult.Cancel) return;
                        items = DeskPresets.Merge(items, f, dr == DialogResult.Yes);
                        Refill(0);
                    };
                }
                cm.Show(prf, new Point(0, prf.Height));
            };
            EventHandler doEdit = delegate { int ix = list.SelectedIndex; if (ix < 0) return; DeskButton b = DeskItemForm.Edit(this, items[ix], deck.Kinds); if (b != null) { items[ix] = b; Refill(ix); } };
            edit.Click += doEdit; list.DoubleClick += doEdit;
            rem.Click += delegate { int ix = list.SelectedIndex; if (ix < 0) return; items.RemoveAt(ix); Refill(Math.Min(ix, items.Count - 1)); };
            up.Click += delegate { int ix = list.SelectedIndex; if (ix <= 0) return; DeskButton t = items[ix]; items[ix] = items[ix - 1]; items[ix - 1] = t; Refill(ix - 1); };
            dn.Click += delegate { int ix = list.SelectedIndex; if (ix < 0 || ix >= items.Count - 1) return; DeskButton t = items[ix]; items[ix] = items[ix + 1]; items[ix + 1] = t; Refill(ix + 1); };
            def.Click += delegate { if (MessageBox.Show(this, Lang.T("Voltar aos botões padrão? Os seus botões serão perdidos."), Lang.T("BMonitor HUD"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes) { items = deck.Defaults(); Refill(0); } };
            ok.Click += delegate { lock (deck.Sync) deck.Buttons = items; deck.Save(); DialogResult = DialogResult.OK; };
            Theme.Apply(this);
        }
        static List<DeskPreset> PresetsFor(DeckList d)
        {
            if (d == Desk.Stream)
            {
                if (!ObsClient.Snapshot().Connected) MessageBox.Show(Lang.T("Conecte ao OBS para listar as cenas e as entradas de áudio. Por enquanto só aparecem os widgets fixos."), Lang.T("BMonitor HUD"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                return DeskPresets.Stream(ObsClient.Scenes(), ObsClient.Inputs());
            }
            return DeskPresets.Mesa();
        }
        void Refill(int select)
        {
            list.Items.Clear();
            foreach (DeskButton b in items) list.Items.Add(b.Name + "  ·  " + Desk.KindText(b.Kind) + (Desk.UsesTarget(b.Kind) && b.Target.Length > 0 ? "  ·  " + b.Target : ""));
            if (select >= 0 && select < list.Items.Count) list.SelectedIndex = select;
        }
        public static void Open(IWin32Window owner, DeckList deck) { using (DeskForm f = new DeskForm(deck)) f.ShowDialog(owner); }
    }

    // Um botao: nome, o que faz, programa (se for abrir) e cor
    public class DeskItemForm : Form
    {
        TextBox name; ComboBox target, kind; Button col; string color = ""; GamerButton browse; string[] kinds;
        DeskItemForm(DeskButton b, string[] kinds)
        {
            this.kinds = kinds;
            Text = b == null ? Lang.T("Novo botão") : Lang.T("Editar botão"); FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false; Font = new Font(Lang.T("Segoe UI"), 9); ClientSize = new Size(480, 250);
            Label l1 = new Label(); l1.Text = Lang.T("Nome no botão:"); l1.SetBounds(20, 18, 440, 18); Controls.Add(l1);
            name = new TextBox(); name.MaxLength = 24; name.SetBounds(20, 38, 440, 24); Controls.Add(name);
            Label l2 = new Label(); l2.Text = Lang.T("O que ele faz:"); l2.SetBounds(20, 74, 440, 18); Controls.Add(l2);
            kind = new ComboBox(); kind.DropDownStyle = ComboBoxStyle.DropDownList; kind.SetBounds(20, 94, 440, 24); Controls.Add(kind);
            foreach (string k in kinds) kind.Items.Add(Desk.KindText(k));
            Label l3 = new Label(); l3.Text = Lang.T("Programa, pasta ou endereço a abrir:"); l3.SetBounds(20, 130, 440, 18); Controls.Add(l3);
            target = new ComboBox(); target.DropDownStyle = ComboBoxStyle.DropDown; target.SetBounds(20, 150, 340, 24); Controls.Add(target);
            browse = new GamerButton(); browse.Text = Lang.T("Procurar..."); browse.SetBounds(370, 148, 90, 28); Controls.Add(browse);
            browse.Click += delegate { using (OpenFileDialog d = new OpenFileDialog()) { d.Filter = Lang.T("Todos os arquivos") + "|*.*"; if (d.ShowDialog(this) == DialogResult.OK) target.Text = d.FileName; } };
            Label l4 = new Label(); l4.Text = Lang.T("Cor do botão:"); l4.SetBounds(20, 190, 110, 20); Controls.Add(l4);
            col = new Button(); col.SetBounds(130, 186, 60, 26); col.FlatStyle = FlatStyle.Flat; Controls.Add(col);
            col.Click += delegate { using (ColorDialog d = new ColorDialog()) { if (d.ShowDialog(this) == DialogResult.OK) { color = "#" + d.Color.R.ToString("x2") + d.Color.G.ToString("x2") + d.Color.B.ToString("x2"); Swatch(); } } };
            GamerButton none = new GamerButton(); none.Text = Lang.T("Sem cor"); none.SetBounds(200, 184, 90, 28); Controls.Add(none); none.Click += delegate { color = ""; Swatch(); };
            GamerButton ok = new GamerButton(); ok.Primary = true; ok.Text = Lang.T("Salvar"); ok.SetBounds(270, 204, 90, 32); Controls.Add(ok);
            GamerButton cn = new GamerButton(); cn.Text = Lang.T("Cancelar"); cn.SetBounds(370, 204, 90, 32); Controls.Add(cn); CancelButton = cn; cn.Click += delegate { DialogResult = DialogResult.Cancel; };
            kind.SelectedIndexChanged += delegate { string kk = kinds[Math.Max(0, kind.SelectedIndex)]; target.Enabled = Desk.UsesTarget(kk); browse.Enabled = kk == "open"; l3.Text = Desk.TargetLabel(kk); target.Items.Clear(); if (kk == "obs_scene") target.Items.AddRange(ObsClient.Scenes()); else if (kk == "obs_mic") target.Items.AddRange(ObsClient.Inputs()); else if (kk == "stat") target.Items.AddRange(DeckStore.StatKeys); else if ((kk == "dc_mute" || kk == "dc_deaf") && target.Text.Trim().Length == 0) target.Text = DeckStore.DiscordDefaultKey(kk); };
            if (b != null) { name.Text = b.Name; kind.SelectedIndex = Math.Max(0, Array.IndexOf(kinds, b.Kind)); target.Text = b.Target; color = b.Color; } else kind.SelectedIndex = 0;
            Swatch();
            ok.Click += delegate
            {
                string k = kinds[kind.SelectedIndex];
                if (name.Text.Trim().Length == 0) { MessageBox.Show(this, Lang.T("Dê um nome ao botão."), Lang.T("BMonitor HUD"), MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
                if (Desk.UsesTarget(k) && target.Text.Trim().Length == 0) { MessageBox.Show(this, k == "hotkey" ? Lang.T("Digite a combinação de teclas, por exemplo ctrl+shift+s.") : k == "open" ? Lang.T("Escolha o programa, a pasta ou o endereço a abrir.") : k == "stat" ? Lang.T("Escolha o indicador na lista.") : Lang.T("Digite o nome no OBS."), Lang.T("BMonitor HUD"), MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
                if (k == "stat" && Array.IndexOf(DeckStore.StatKeys, target.Text.Trim()) < 0) { MessageBox.Show(this, Lang.T("Escolha o indicador na lista."), Lang.T("BMonitor HUD"), MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
                if (k == "hotkey" && DeckStore.ParseHotkey(target.Text) == null) { MessageBox.Show(this, Lang.T("Combinação de teclas inválida. Use nomes como ctrl, shift, alt, win, letras, números e F1 a F12, separados por +."), Lang.T("BMonitor HUD"), MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
                DialogResult = DialogResult.OK;
            };
            AcceptButton = ok;
            Theme.Apply(this);
            Swatch();
        }
        void Swatch()
        {
            try { Color c = color.Length == 7 ? ColorTranslator.FromHtml(color) : SystemColors.ControlDark; col.BackColor = c; col.Text = color.Length == 7 ? "" : "-"; } catch { }
        }
        public static DeskButton Edit(IWin32Window owner, DeskButton b, string[] kinds)
        {
            using (DeskItemForm f = new DeskItemForm(b, kinds))
            {
                if (f.ShowDialog(owner) != DialogResult.OK) return null;
                DeskButton r = new DeskButton(); r.Name = f.name.Text.Trim(); r.Kind = kinds[f.kind.SelectedIndex]; r.Target = Desk.UsesTarget(r.Kind) ? f.target.Text.Trim() : ""; r.Color = f.color;
                if (b != null && b.Kind == r.Kind) r.Size = b.Size;   // o tamanho escolhido no celular continua
                return r;
            }
        }
    }

    // Lista de botoes prontos: o usuario marca os que quer
    public class PresetForm : Form
    {
        CheckedListBox box; List<DeskPreset> presets;
        PresetForm(List<DeskPreset> presets, int room)
        {
            this.presets = presets;
            Text = Lang.T("Botões prontos"); FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false; Font = new Font(Lang.T("Segoe UI"), 9); ClientSize = new Size(520, 440);
            Label h = new Label(); h.Text = Lang.T("Marque os botões que quer adicionar. Depois você pode editar nome, cor e ordem."); h.SetBounds(20, 14, 480, 34); Controls.Add(h);
            box = new CheckedListBox(); box.CheckOnClick = true; box.SetBounds(20, 54, 480, 320); Controls.Add(box);
            foreach (DeskPreset p in presets) box.Items.Add(p.Category + "  ·  " + p.Name + (Desk.UsesTarget(p.Kind) && p.Target.Length > 0 && p.Kind != "obs_scene" && p.Kind != "obs_mic" ? "  ·  " + p.Target : ""));
            GamerButton ok = new GamerButton(); ok.Primary = true; ok.Text = Lang.T("Adicionar"); ok.SetBounds(312, 392, 100, 32); Controls.Add(ok);
            GamerButton cn = new GamerButton(); cn.Text = Lang.T("Cancelar"); cn.SetBounds(420, 392, 80, 32); Controls.Add(cn);
            CancelButton = cn; cn.Click += delegate { DialogResult = DialogResult.Cancel; };
            ok.Click += delegate
            {
                if (box.CheckedItems.Count > room) { MessageBox.Show(this, Lang.T("Cabem no máximo 24 botões. Desmarque alguns ou remova botões da lista."), Lang.T("BMonitor HUD"), MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
                DialogResult = DialogResult.OK;
            };
            Theme.Apply(this);
        }
        public static List<DeskButton> Pick(IWin32Window owner, List<DeskPreset> presets, int room)
        {
            using (PresetForm f = new PresetForm(presets, room))
            {
                if (f.ShowDialog(owner) != DialogResult.OK) return null;
                List<DeskButton> r = new List<DeskButton>();
                for (int i = 0; i < f.presets.Count; i++) if (f.box.GetItemChecked(i)) r.Add(f.presets[i].ToButton());
                return r;
            }
        }
    }
}