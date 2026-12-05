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

        public static List<DeskButton> Parse(string[] lines, string[] kinds)
        {
            List<DeskButton> l = new List<DeskButton>();
            foreach (string ln in lines)
            {
                string[] p = ln.Split('\t');
                if (p[0] != "btn" || p.Length < 5 || Array.IndexOf(kinds, p[2]) < 0) continue;
                DeskButton b = new DeskButton();
                b.Name = Clean(p[1], 24); b.Kind = p[2]; b.Target = Clean(p[3], 260); b.Color = ValidColor(p[4]) ? p[4] : "";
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
            if (m.Success) { int f = int.Parse(m.Groups[1].Value); if (f >= 1 && f <= 12) return 0x70 + f - 1; }
            return -1;
        }
    }
}
