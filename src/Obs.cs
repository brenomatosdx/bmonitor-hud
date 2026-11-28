using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace PCMonitor
{
    // Estado do OBS que o painel mostra (copiado a cada leitura; nunca compartilhado entre threads)
    public class ObsState
    {
        public bool Connected, Streaming, Recording, Paused;
        public int RecSeconds, StreamSeconds;
        public string Scene = "", Error = "";
        public List<string> Scenes = new List<string>();
        public Dictionary<string, bool> Muted = new Dictionary<string, bool>();

        public ObsState Copy()
        {
            ObsState c = (ObsState)MemberwiseClone();
            c.Scenes = new List<string>(Scenes); c.Muted = new Dictionary<string, bool>(Muted);
            return c;
        }
    }

    // Uma mensagem do obs-websocket v5. Data: "d" no Hello/Identified, "eventData" no evento, "responseData" na resposta, "requestData" no pedido.
    public class ObsMsg
    {
        public int Op; public string Type = "", Id = ""; public bool Ok; public int Code; public Dictionary<string, object> Data;
    }

    // Protocolo do obs-websocket v5 (logica pura, sem rede)
    public static class ObsProto
    {
        public const int Subscriptions = 76;   // Cenas (4) + Entradas (8) + Saidas (64)

        public static string Q(string s) { return "\"" + DeckStore.JsonEsc(s) + "\""; }

        // base64(sha256(base64(sha256(senha + salt)) + desafio))
        public static string Auth(string password, string salt, string challenge)
        {
            using (SHA256 sha = SHA256.Create())
            {
                string secret = Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(password + salt)));
                return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(secret + challenge)));
            }
        }

        public static string Identify(string authOrNull)
        {
            return "{\"op\":1,\"d\":{\"rpcVersion\":1" + (authOrNull != null ? ",\"authentication\":" + Q(authOrNull) : "") + ",\"eventSubscriptions\":" + Subscriptions + "}}";
        }

        public static string Request(string type, string id, string dataJson)
        {
            return "{\"op\":6,\"d\":{\"requestType\":" + Q(type) + ",\"requestId\":" + Q(id) + (dataJson != null ? ",\"requestData\":" + dataJson : "") + "}}";
        }

        static Dictionary<string, object> Obj(object o) { return o as Dictionary<string, object>; }
        static string Str(Dictionary<string, object> d, string k) { object v; return d != null && d.TryGetValue(k, out v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : ""; }
        static bool Bool(Dictionary<string, object> d, string k) { object v; return d != null && d.TryGetValue(k, out v) && v is bool && (bool)v; }
        static long Num(Dictionary<string, object> d, string k) { object v; try { return d != null && d.TryGetValue(k, out v) && v != null ? Convert.ToInt64(v, CultureInfo.InvariantCulture) : 0; } catch { return 0; } }

        public static ObsMsg Parse(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            try
            {
                Dictionary<string, object> root = Obj(new JavaScriptSerializer().DeserializeObject(json));
                if (root == null || !root.ContainsKey("op")) return null;
                ObsMsg m = new ObsMsg(); m.Op = (int)Num(root, "op");
                Dictionary<string, object> d = Obj(root.ContainsKey("d") ? root["d"] : null);
                if (d == null) return m;
                switch (m.Op)
                {
                    case 5: m.Type = Str(d, "eventType"); m.Data = Obj(d.ContainsKey("eventData") ? d["eventData"] : null); m.Ok = true; break;
                    case 6: m.Type = Str(d, "requestType"); m.Id = Str(d, "requestId"); m.Data = Obj(d.ContainsKey("requestData") ? d["requestData"] : null); m.Ok = true; break;
                    case 7:
                        m.Type = Str(d, "requestType"); m.Id = Str(d, "requestId"); m.Data = Obj(d.ContainsKey("responseData") ? d["responseData"] : null);
                        Dictionary<string, object> st = Obj(d.ContainsKey("requestStatus") ? d["requestStatus"] : null);
                        m.Ok = Bool(st, "result"); m.Code = (int)Num(st, "code");
                        break;
                    default: m.Data = d; m.Ok = true; break;
                }
                return m;
            }
            catch { return null; }
        }

        // true quando o OBS exige senha (o Hello traz "authentication")
        public static bool HelloAuth(ObsMsg hello, out string salt, out string challenge)
        {
            salt = ""; challenge = "";
            if (hello == null || hello.Data == null || !hello.Data.ContainsKey("authentication")) return false;
            Dictionary<string, object> a = Obj(hello.Data["authentication"]);
            if (a == null) return false;
            salt = Str(a, "salt"); challenge = Str(a, "challenge");
            return true;
        }

        static List<string> SceneNames(Dictionary<string, object> data)
        {
            List<KeyValuePair<long, string>> l = new List<KeyValuePair<long, string>>();
            object arr; if (data == null || !data.TryGetValue("scenes", out arr)) return new List<string>();
            IEnumerable en = arr as IEnumerable; if (en == null) return new List<string>();
            int pos = 0;
            foreach (object o in en)
            {
                Dictionary<string, object> sc = Obj(o); if (sc == null) continue;
                string n = Str(sc, "sceneName"); if (n.Length == 0) continue;
                l.Add(new KeyValuePair<long, string>(sc.ContainsKey("sceneIndex") ? Num(sc, "sceneIndex") : pos, n)); pos++;
            }
            l.Sort(delegate (KeyValuePair<long, string> a, KeyValuePair<long, string> b) { return a.Key.CompareTo(b.Key); });
            List<string> r = new List<string>(); foreach (KeyValuePair<long, string> kv in l) r.Add(kv.Value);
            return r;
        }

        // nomes das entradas do OBS (resposta de GetInputList); audioOnly deixa so as de audio
        public static List<string> InputNames(ObsMsg m, bool audioOnly)
        {
            List<string> r = new List<string>();
            object arr; if (m == null || m.Data == null || !m.Data.TryGetValue("inputs", out arr)) return r;
            IEnumerable en = arr as IEnumerable; if (en == null) return r;
            foreach (object o in en)
            {
                Dictionary<string, object> i = Obj(o); if (i == null) continue;
                string n = Str(i, "inputName"), k = Str(i, "inputKind").ToLowerInvariant(); if (n.Length == 0) continue;
                bool audio = k.StartsWith("wasapi_") || k.StartsWith("pulse_") || k.StartsWith("alsa_") || k.StartsWith("coreaudio_") || k.StartsWith("jack_") || k.Contains("audio");
                if (!audioOnly || audio) r.Add(n);
            }
            return r;
        }
        public static void ApplyEvent(ObsState s, ObsMsg m)
        {
            if (s == null || m == null || m.Op != 5 || m.Data == null) return;
            switch (m.Type)
            {
                case "StreamStateChanged": s.Streaming = Bool(m.Data, "outputActive"); if (!s.Streaming) s.StreamSeconds = 0; break;
                case "RecordStateChanged":
                    s.Recording = Bool(m.Data, "outputActive"); s.Paused = s.Recording && Str(m.Data, "outputState") == "OBS_WEBSOCKET_OUTPUT_PAUSED";
                    if (!s.Recording) s.RecSeconds = 0;
                    break;
                case "CurrentProgramSceneChanged": s.Scene = Str(m.Data, "sceneName"); break;
                case "SceneListChanged": s.Scenes = SceneNames(m.Data); break;
                case "InputMuteStateChanged": { string n = Str(m.Data, "inputName"); if (n.Length > 0) s.Muted[n] = Bool(m.Data, "inputMuted"); break; }
            }
        }

        // resposta a um pedido de leitura; inputName so vale para GetInputMute
        public static void ApplyResponse(ObsState s, ObsMsg m, string inputName)
        {
            if (s == null || m == null || m.Op != 7 || !m.Ok || m.Data == null) return;
            switch (m.Type)
            {
                case "GetStreamStatus": s.Streaming = Bool(m.Data, "outputActive"); s.StreamSeconds = s.Streaming ? (int)(Num(m.Data, "outputDuration") / 1000) : 0; break;
                case "GetRecordStatus":
                    s.Recording = Bool(m.Data, "outputActive"); s.Paused = s.Recording && Bool(m.Data, "outputPaused");
                    s.RecSeconds = s.Recording ? (int)(Num(m.Data, "outputDuration") / 1000) : 0;
                    break;
                case "GetSceneList": s.Scenes = SceneNames(m.Data); s.Scene = Str(m.Data, "currentProgramSceneName"); break;
                case "GetInputMute": if (!string.IsNullOrEmpty(inputName)) s.Muted[inputName] = Bool(m.Data, "inputMuted"); break;
            }
        }

        // estado enviado ao celular: so o que ele precisa para desenhar os widgets
        public static string StateJson(ObsState s, IList<string> watchedInputs)
        {
            StringBuilder b = new StringBuilder("{\"on\":");
            b.Append(s.Connected ? 1 : 0).Append(",\"st\":").Append(s.Streaming ? 1 : 0).Append(",\"rc\":").Append(s.Recording ? 1 : 0).Append(",\"pa\":").Append(s.Paused ? 1 : 0)
             .Append(",\"rs\":").Append(s.RecSeconds).Append(",\"ss\":").Append(s.StreamSeconds).Append(",\"sc\":").Append(Q(s.Scene)).Append(",\"mu\":{");
            bool first = true;
            if (watchedInputs != null) foreach (string n in watchedInputs)
            {
                bool mu; s.Muted.TryGetValue(n, out mu);
                b.Append(first ? "" : ",").Append(Q(n)).Append(":").Append(mu ? 1 : 0); first = false;
            }
            return b.Append("}}").ToString();
        }
    }
}
