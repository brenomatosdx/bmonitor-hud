using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace PCMonitor
{
    // Um botao de uma lista do celular (Mesa ou Stream). Quem define o que cada botao faz e o PC: o celular so pede "aperte o botao N".
    public class DeskButton
    {
        public string Name = "", Kind = "play", Target = "", Color = "";
        public int Size;   // 0 automatico (pelo tipo), 1 pequeno 1x1, 2 largo 2x1, 3 grande 2x2
    }

    // Logica pura das listas de botoes (sem Windows Forms), para poder ser testada por tools\testes
    public static class DeckStore
    {
        // widgets novos: tipo, texto na lista, rotulo do destino, destino padrao ("" = nao usa destino)
        // nome curto do widget pronto (o nome do widget tem no maximo 24 letras; a frase longa da lista WK vira a descricao)
        public static string WkName(string[] w)
        {
            switch (w[0])
            {
                case "ambient": return Lang.T("Modo ambiente");
                case "feed": return Lang.T("Valor de outro programa");
                case "sound": return Lang.T("Tocar um som");
                case "macro": return Lang.T("Macro");
                case "mixer": return Lang.T("Mixer de áudio");
                case "nowplaying": return Lang.T("Player de música");
                case "inbox": return Lang.T("Caixa de avisos");
                case "agenda": return Lang.T("Próximo compromisso");
                case "forecast": return Lang.T("Previsão do tempo");
                case "dayprog": return Lang.T("Progresso do dia");
                case "gpu": return Lang.T("Placa de vídeo");
                case "webpage": return Lang.T("Página web");
                case "panic": return Lang.T("Silêncio de emergência");
                case "typing": return Lang.T("Digitar no PC");
            }
            return Lang.T(w[1]);
        }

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
        // o que o widget faz, em uma frase (dica ao passar o mouse na lista de widgets do celular)
        public static string KindHelp(string k)
        {
            switch (k)
            {
                case "play": return Lang.T("Toca ou pausa a música ou o vídeo que está tocando no PC.");
                case "prev": return Lang.T("Volta para a faixa anterior no player do PC.");
                case "next": return Lang.T("Pula para a próxima faixa no player do PC.");
                case "mute": return Lang.T("Liga ou desliga o som do PC. Fica aceso quando está mudo.");
                case "voldown": return Lang.T("Abaixa o volume do PC. Segure para abaixar sem parar.");
                case "volup": return Lang.T("Aumenta o volume do PC. Segure para aumentar sem parar.");
                case "volume": return Lang.T("Barra do volume do PC: arraste o dedo para os lados para mudar.");
                case "stat": return Lang.T("Anel com um valor ao vivo do PC, como CPU, GPU, RAM, temperatura, FPS ou ping.");
                case "clock": return Lang.T("Relógio grande com a data de hoje.");
                case "lock": return Lang.T("Bloqueia o PC na hora, como Windows+L.");
                case "game": return Lang.T("Liga ou desliga o Modo Gamer do programa.");
                case "clean": return Lang.T("Libera memória RAM parada de programas abertos.");
                case "compact": return Lang.T("Mostra ou esconde a barra compacta do HUD no PC.");
                case "open": return Lang.T("Abre um programa, uma pasta ou um site no PC.");
                case "hotkey": return Lang.T("Aperta um atalho de teclado no PC, como Ctrl+C ou Alt+Tab.");
                case "obs_live": return Lang.T("Mostra se a transmissão do OBS está no ar e há quanto tempo.");
                case "obs_rectime": return Lang.T("Mostra o tempo da gravação do OBS.");
                case "obs_scene": return Lang.T("Troca para uma cena do OBS.");
                case "obs_curscene": return Lang.T("Mostra qual cena do OBS está no ar.");
                case "obs_stream": return Lang.T("Inicia ou para a transmissão no OBS.");
                case "obs_record": return Lang.T("Inicia ou para a gravação no OBS.");
                case "obs_pause": return Lang.T("Pausa ou continua a gravação do OBS.");
                case "obs_replay": return Lang.T("Salva os últimos segundos do buffer de replay do OBS.");
                case "obs_mic": return Lang.T("Muta ou desmuta uma entrada de áudio do OBS.");
                case "dc_mute": return Lang.T("Muta o seu microfone no Discord. Use o botão Configurar no Discord para o programa cadastrar o atalho sozinho.");
                case "dc_deaf": return Lang.T("Ensurdece no Discord. Use o botão Configurar no Discord para o programa cadastrar o atalho sozinho.");
                case "dc_vol": return Lang.T("Barra do volume do Discord no Windows: arraste para mudar só o som do Discord.");
                case "dc_appmute": return Lang.T("Silencia só o som do Discord, sem mexer no resto do PC.");
                case "dc_voldown": return Lang.T("Abaixa só o volume do Discord.");
                case "dc_volup": return Lang.T("Aumenta só o volume do Discord.");
                case "mic_mute": return Lang.T("Muta ou desmuta o microfone no Windows, para todos os programas.");
                case "focus": return Lang.T("Troca o perfil do Modo Foco: Economia, Equilibrado ou Máximo.");
                case "health": return Lang.T("Mostra a nota da saúde do PC. Toque para checar de novo.");
                case "fpsg": return Lang.T("Gráfico do FPS do último minuto, com o valor de agora.");
                case "pw_screen": return Lang.T("Apaga a tela do monitor; ela volta ao mexer o mouse.");
                case "pw_sleep": return Lang.T("Suspende o PC. Segure o botão para confirmar.");
                case "pw_restart": return Lang.T("Reinicia o PC. Segure o botão para confirmar.");
                case "pw_shutdown": return Lang.T("Desliga o PC. Segure o botão para confirmar.");
                case "procs": return Lang.T("Mostra os programas que mais pesam agora e deixa encerrar.");
                case "timer": return Lang.T("Temporizador que avisa quando o tempo acaba. Toque para iniciar ou pausar.");
                case "pomo": return Lang.T("Alterna blocos de foco e de pausa (ex.: 25 e 5 minutos).");
                case "stopw": return Lang.T("Cronômetro: toque para iniciar ou pausar; no lado esquerdo, zera.");
                case "world": return Lang.T("Mostra a hora em outra cidade ou fuso.");
                case "weather": return Lang.T("Temperatura de agora e o tempo na cidade escolhida.");
                case "counter": return Lang.T("Contador: toque para somar; no lado esquerdo, diminui.");
                case "note": return Lang.T("Uma nota curta que fica guardada no widget.");
                case "ambient": return Lang.T("Deixa a tela do celular com um relógio grande, bom para deixar na mesa.");
                case "battery": return Lang.T("Bateria do celular e se está carregando.");
                case "disks": return Lang.T("Espaço livre dos discos do PC.");
                case "netw": return Lang.T("Velocidade de download e upload do PC agora.");
                case "feed": return Lang.T("Mostra um valor que outro programa envia para o BMonitor.");
                case "steam": return Lang.T("Mostra o jogo aberto na Steam.");
                case "sound": return Lang.T("Toca um arquivo de som .wav no PC.");
                case "macro": return Lang.T("Faz várias ações em sequência no PC, como atalhos e esperas.");
                case "snippet": return Lang.T("Digita um texto pronto no PC, onde estiver o cursor.");
                case "mixer": return Lang.T("Volume de cada programa aberto e troca da saída de som.");
                case "nowplaying": return Lang.T("Mostra a música que está tocando no PC, com os controles.");
                case "inbox": return Lang.T("Recebe avisos de scripts e regras e mostra aqui.");
                case "agenda": return Lang.T("Mostra o próximo compromisso do seu calendário.");
                case "forecast": return Lang.T("Previsão por hora e dos próximos 7 dias, com sol, lua e qualidade do ar.");
                case "countdown": return Lang.T("Conta os dias até uma data, como um aniversário ou lançamento.");
                case "dayprog": return Lang.T("Quanto já passou do dia, da semana e do ano.");
                case "quote": return Lang.T("Uma frase diferente a cada dia.");
                case "gpu": return Lang.T("Uso, temperatura, clock e memória da placa de vídeo.");
                case "webpage": return Lang.T("Abre uma página da web sua dentro do painel.");
                case "panic": return Lang.T("Silencia de uma vez o som e os microfones do PC.");
                case "typing": return Lang.T("Abre um teclado no celular para digitar no PC.");
            }
            return "";
        }

        // tipos da Mesa (os 11 de sempre + atalho de teclado)
        public static readonly string[] MesaKinds = new string[] { "play", "prev", "next", "mute", "voldown", "volup", "lock", "game", "clean", "compact", "open", "hotkey", "volume", "stat", "clock", "dc_mute", "dc_deaf", "dc_vol", "dc_appmute", "dc_voldown", "dc_volup", "mic_mute", "focus", "health", "fpsg", "pw_screen", "pw_sleep", "pw_restart", "pw_shutdown", "procs",
            "timer", "pomo", "stopw", "world", "weather", "counter", "note", "ambient", "battery", "disks", "netw", "feed", "steam", "sound", "macro", "snippet", "mixer", "nowplaying", "inbox", "agenda", "forecast", "countdown", "dayprog", "quote", "gpu", "webpage", "ha", "panic", "typing" };
        // widgets do celular cujo destino (cidade, minutos, nome) pode ir ao aparelho; o dos que rodam no PC (som, macro, texto) nunca vai
        public static readonly string[] PhoneTargetKinds = new string[] { "timer", "pomo", "world", "weather", "counter", "note", "feed", "agenda", "forecast", "countdown", "webpage", "ha" };
        // tipos da aba Stream (OBS)
        public static readonly string[] StreamKinds = new string[] { "obs_live", "obs_rectime", "obs_scene", "obs_curscene", "obs_stream", "obs_record", "obs_pause", "obs_replay", "obs_mic" };

        // indicadores ao vivo que um widget "stat" pode mostrar (chaves do status enviado ao celular)
        public static readonly string[] StatKeys = new string[] { "cpu", "gpu", "ram", "vram", "cpuT", "gpuT", "fps", "ping" };

        // o que do destino de um botao pode ir ao celular: so cena/entrada do OBS e a chave de um indicador (nunca programa ou pasta)
        public static string TargetForPhone(DeskButton b)
        {
            if (b.Kind == "obs_scene" || b.Kind == "obs_mic") return b.Target ?? "";
            if (b.Kind == "stat" && Array.IndexOf(StatKeys, b.Target) >= 0) return b.Target;
            if (Array.IndexOf(PhoneTargetKinds, b.Kind) >= 0) return Clean(b.Target, 240);
            return "";
        }

        // so o NOME do icone vai ao celular (nunca o programa ou o atalho em si): deduzido do destino do botao
        public static string IconKey(DeskButton b)
        {
            if (b.Kind != "open" && b.Kind != "hotkey") return "";
            string t = (b.Target ?? "").ToLowerInvariant().Replace(" ", "");
            string[,] m = new string[,] {
                {"taskmgr","tasks"},{"calc","calc"},{"notepad","note2"},{"explorer","folder"},{"ms-settings","gear"},{"youtube","play2"},{"spotify","music"},{"discord","chat"},{"steam","gamepad"},{"chrome","globe"},{"firefox","globe"},{"msedge","globe"},{"http","globe"},{"cmd","term"},{"powershell","term"},{"wt","term"},{"code","code"},{"mspaint","brush"},{"snippingtool","snip"},
                {"win+shift+s","snip"},{"win+d","desktop"},{"alt+tab","switch"},{"ctrl+c","copy"},{"ctrl+v","paste"},{"ctrl+x","copy"},{"ctrl+z","undo"},{"ctrl+y","undo"},{"win+l","lock"},{"alt+f4","close"},{"f11","full"},{"win+tab","switch"},{"win+e","folder"},{"win+i","gear"},{"printscreen","snip"},{"ctrl+shift+esc","tasks"},{"win+g","gamepad"},{"win+alt+r","rec"}};
            for (int i = 0; i < m.GetLength(0); i++) if (t.Contains(m[i, 0])) return m[i, 1];
            return "";
        }

        public static string Clean(string s, int max)
        {
            if (s == null) return "";
            s = s.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();
            return s.Length > max ? s.Substring(0, max) : s;
        }

        public static bool ValidColor(string c)
        {
            return c != null && c.Length == 7 && Regex.IsMatch(c, "^#[0-9a-fA-F]{6}$");
        }

        // conserta texto acentuado que foi lido como Windows-1252 em vez de UTF-8 ("Ã¡udio" -> "áudio"), mesmo se aconteceu mais de uma vez
        public static string Unmangle(string t)
        {
            if (string.IsNullOrEmpty(t)) return t ?? "";
            for (int i = 0; i < 4 && (t.IndexOf('Ã') >= 0 || t.IndexOf('Â') >= 0); i++)
            {
                try
                {
                    byte[] b = System.Text.Encoding.GetEncoding(1252).GetBytes(t);
                    string u = new System.Text.UTF8Encoding(false, true).GetString(b);
                    if (u == t) break; t = u;
                }
                catch { break; }   // nao era texto estragado (bytes que nao formam UTF-8): fica como esta
            }
            return t;
        }

        public static List<DeskButton> Parse(string[] lines, string[] kinds)
        {
            List<DeskButton> l = new List<DeskButton>();
            foreach (string ln in lines)
            {
                string[] p = ln.Split('\t');
                if (p[0] != "btn" || p.Length < 5 || Array.IndexOf(kinds, p[2]) < 0) continue;
                DeskButton b = new DeskButton();
                b.Name = Clean(Unmangle(p[1]), 24); b.Kind = p[2]; b.Target = Clean(Unmangle(p[3]), 260); b.Color = ValidColor(p[4]) ? p[4] : "";
                int sz; if (p.Length >= 6 && int.TryParse(p[5], out sz) && ValidSize(sz)) b.Size = sz;
                l.Add(b);
            }
            return l;
        }

        // o tamanho so vai para o arquivo quando foi escolhido, assim um arquivo antigo continua igual e versoes antigas leem normalmente
        public static string Serialize(IList<DeskButton> items)
        {
            StringBuilder sb = new StringBuilder();
            foreach (DeskButton b in items)
            {
                sb.Append("btn\t").Append(Clean(b.Name, 24)).Append('\t').Append(b.Kind).Append('\t').Append(Clean(b.Target, 260)).Append('\t').Append(b.Color);
                if (b.Size > 0 && ValidSize(b.Size)) sb.Append('\t').Append(b.Size);
                sb.Append("\r\n");
            }
            return sb.ToString();
        }

        public static bool ValidSize(int s) { return s >= 0 && s <= 3; }

        // nova ordem inteira vinda do celular (arrastar e soltar): precisa ser uma permutacao de 0..n-1. Devolve uma lista nova ou null
        public static List<DeskButton> Reorder(IList<DeskButton> cur, int[] order)
        {
            if (cur == null || order == null || order.Length != cur.Count) return null;
            bool[] seen = new bool[cur.Count]; List<DeskButton> r = new List<DeskButton>();
            foreach (int i in order)
            {
                if (i < 0 || i >= cur.Count || seen[i]) return null;
                seen[i] = true; r.Add(cur[i]);
            }
            return r;
        }
        public static int[] ParseOrder(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length > 200) return null;
            string[] p = s.Split(','); int[] r = new int[p.Length];
            for (int i = 0; i < p.Length; i++) if (!int.TryParse(p[i], out r[i])) return null;
            return r;
        }

        public static string JsonEsc(string t)
        {
            if (t == null) return "";
            StringBuilder b = new StringBuilder();
            foreach (char ch in t) { if (ch == '\\' || ch == '"') b.Append('\\').Append(ch); else if (ch < ' ') b.Append(' '); else b.Append(ch); }
            return b.ToString();
        }

        // "ctrl+shift+s" -> codigos de tecla virtual na ordem em que devem ser apertadas; null se invalido (1 a 4 teclas)
        // atalhos padrao para mutar e ensurdecer no Discord: Ctrl+Alt+Shift, que nenhum navegador ou jogo comum usa
        // (Ctrl+Shift+M, o padrao do proprio Discord, abre o menu de perfil do Chrome quando ele esta na frente)
        public static string DiscordDefaultKey(string kind) { return kind == "dc_deaf" ? "ctrl+alt+shift+d" : "ctrl+alt+shift+m"; }

        // atalho que o botao do Discord manda: vazio ou o padrao antigo (Ctrl+Shift+M/D) viram o padrao novo
        public static string DiscordKey(string kind, string target)
        {
            string t = (target ?? "").Trim().ToLowerInvariant().Replace(" ", "");
            if (t.Length == 0 || t == "ctrl+shift+m" || t == "ctrl+shift+d") return DiscordDefaultKey(kind);
            return target.Trim();
        }

        public static byte[] ParseHotkey(string combo)
        {
            if (combo == null) return null;
            string[] parts = combo.Trim().ToLowerInvariant().Split('+');
            if (parts.Length < 1 || parts.Length > 4) return null;
            byte[] r = new byte[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                int v = KeyCode(parts[i].Trim());
                if (v < 0) return null;
                r[i] = (byte)v;
            }
            return r;
        }

        static int KeyCode(string n)
        {
            switch (n)
            {
                case "ctrl": case "control": return 0x11;
                case "shift": return 0x10;
                case "alt": return 0x12;
                case "win": case "windows": return 0x5B;
                case "tab": return 0x09;
                case "esc": case "escape": return 0x1B;
                case "enter": return 0x0D;
                case "space": return 0x20;
                case "left": return 0x25;
                case "up": return 0x26;
                case "right": return 0x27;
                case "down": return 0x28;
                case "printscreen": case "prtsc": return 0x2C;
                case "delete": case "del": return 0x2E;
            }
            if (n.Length == 1 && ((n[0] >= 'a' && n[0] <= 'z') || (n[0] >= '0' && n[0] <= '9'))) return char.ToUpperInvariant(n[0]);
            Match m = Regex.Match(n, "^f([0-9]{1,2})$");
            if (m.Success) { int f = int.Parse(m.Groups[1].Value); if (f >= 1 && f <= 24) return 0x70 + f - 1; }   // F13 a F24: teclas que nao existem no teclado (o robo do Discord usa F13/F14)
            return -1;
        }
    }
}
