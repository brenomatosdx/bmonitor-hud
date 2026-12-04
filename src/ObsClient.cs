using System;
using System.Collections.Generic;
using System.IO;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace PCMonitor
{
    // Configuracao da ligacao com o OBS (obs.txt em %APPDATA%\BMonitorHUD). A senha fica protegida pelo Windows (DPAPI, usuario atual) e nunca vai para o celular nem para o log.
    public static class ObsConfig
    {
        public static bool Enabled;
        public static string Host = "127.0.0.1";
        public static int Port = 4455;
        public static string Password = "";
        public static string Dir;   // so os testes mudam

        static string FilePath() { return Dir != null ? Path.Combine(Dir, "obs.txt") : AppData.Combine("obs.txt"); }

        static string Protect(string pw)
        {
            if (string.IsNullOrEmpty(pw)) return "";
            return "dpapi:" + Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(pw), null, DataProtectionScope.CurrentUser));
        }
        static string Unprotect(string v)
        {
            if (!v.StartsWith("dpapi:")) return "";
            try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(v.Substring(6)), null, DataProtectionScope.CurrentUser)); }
            catch { return ""; }
        }

        public static void Load()
        {
            Enabled = false; Host = "127.0.0.1"; Port = 4455; Password = "";
            try
            {
                string f = FilePath(); if (!File.Exists(f)) return;
                foreach (string ln in File.ReadAllLines(f, Encoding.UTF8))
                {
                    int i = ln.IndexOf('='); if (i <= 0) continue;
                    string k = ln.Substring(0, i).Trim(), v = ln.Substring(i + 1).Trim();
                    if (k == "on") Enabled = v == "1";
                    else if (k == "host") { if (v.Length > 0) Host = v; }
                    else if (k == "port") { int p; if (int.TryParse(v, out p) && p >= 1 && p <= 65535) Port = p; }
                    else if (k == "pass") Password = Unprotect(v);
                }
            }
            catch (Exception ex) { Log.Write("OBS: nao li a configuracao: " + ex.Message); }
        }

        public static void Save()
        {
            try
            {
                string f = FilePath(); Directory.CreateDirectory(Path.GetDirectoryName(f));
                string host = Host != null && Host.Trim().Length > 0 ? Host.Trim().Replace('\r', ' ').Replace('\n', ' ') : "127.0.0.1";
                int port = Port >= 1 && Port <= 65535 ? Port : 4455;
                File.WriteAllText(f, "on=" + (Enabled ? "1" : "0") + "\r\nhost=" + host + "\r\nport=" + port + "\r\npass=" + Protect(Password) + "\r\n", new UTF8Encoding(false));
            }
            catch (Exception ex) { Log.Write("OBS: nao salvei a configuracao: " + ex.Message); }
        }
    }

    // Ligacao com o OBS (obs-websocket v5). Roda em threads proprias; quem le o estado so recebe uma copia.
    public static class ObsClient
    {
        public static int RetryMs = 5000;                 // tempo entre tentativas de conexao
        public static Func<string[]> WatchedInputs;      // entradas de audio a acompanhar (definido pelo HUD)
        public static Action OnFirstConnect;             // chamado na primeira conexao bem-sucedida

        class Pending { public ManualResetEvent Done = new ManualResetEvent(false); public ObsMsg Msg; }

        static readonly object stLock = new object();
        static readonly object sendLock = new object();
        static readonly Dictionary<string, Pending> pend = new Dictionary<string, Pending>();
        static ObsState state = new ObsState();
        static Thread th; static volatile bool stopFlag; static volatile ClientWebSocket cur;
        static int nextId; static bool firstDone; static string lastLogged = "";

        public static void Start()
        {
            if (!ObsConfig.Enabled) return;
            if (th != null && th.IsAlive) return;
            lock (stLock) state = new ObsState();
            stopFlag = false;
            th = new Thread(Run); th.IsBackground = true; th.Name = "OBS"; th.Start();
        }

        public static void Stop()
        {
            stopFlag = true;
            ClientWebSocket c = cur; if (c != null) { try { c.Abort(); } catch { } }
            Thread t = th; if (t != null) { try { t.Join(3000); } catch { } }
            th = null; cur = null; FailPending();
            lock (stLock) state.Connected = false;
        }

        public static void Reload() { Stop(); ObsConfig.Load(); Start(); }

        public static ObsState Snapshot() { lock (stLock) return state.Copy(); }

        static void FailPending()
        {
            lock (pend) foreach (Pending p in pend.Values) p.Done.Set();
        }

        static void Run()
        {
            while (!stopFlag)
            {
                string err = "";
                try { Session(out err); }
                catch (Exception ex) { if (!stopFlag) err = Lang.T("Não encontrei o OBS nesse endereço e porta."); Log.Write("OBS: " + ex.GetType().Name); }
                cur = null; FailPending();
                lock (stLock) { state.Connected = false; if (err.Length > 0) state.Error = err; }
                if (err.Length > 0 && err != lastLogged) { lastLogged = err; Log.Write("OBS: " + err); }
                for (int w = 0; w < RetryMs && !stopFlag; w += 50) Thread.Sleep(50);
            }
        }

        static void Session(out string err)
        {
            err = "";
            using (ClientWebSocket c = new ClientWebSocket())
            {
                string hs = Handshake(c, ObsConfig.Host, ObsConfig.Port, ObsConfig.Password, 5000);
                if (hs.Length > 0) { err = hs; return; }
                cur = c;
                lock (stLock) { state.Connected = true; state.Error = ""; }
                lastLogged = "";
                if (!firstDone) { firstDone = true; Action f = OnFirstConnect; if (f != null) ThreadPool.QueueUserWorkItem(delegate { try { f(); } catch (Exception ex) { Log.Write("OBS: " + ex.Message); } }); }
                Thread poll = new Thread(delegate () { Poll(c); }); poll.IsBackground = true; poll.Start();
                try
                {
                    while (!stopFlag && c.State == WebSocketState.Open)
                    {
                        string m = Receive(c, 0); if (m == null) break;
                        ObsMsg o = ObsProto.Parse(m); if (o == null) continue;
                        if (o.Op == 5) { lock (stLock) ObsProto.ApplyEvent(state, o); }
                        else if (o.Op == 7)
                        {
                            Pending p; lock (pend) pend.TryGetValue(o.Id, out p);
                            if (p != null) { p.Msg = o; p.Done.Set(); }
                        }
                    }
                }
                finally { cur = null; try { c.Abort(); } catch { } }
            }
        }

        static void Poll(ClientWebSocket c)
        {
            int n = 0;
            while (!stopFlag && cur == c)
            {
                try
                {
                    if (n % 5 == 0) Refresh("GetSceneList", null);
                    Refresh("GetStreamStatus", null); Refresh("GetRecordStatus", null);
                    string[] w = WatchedInputs != null ? WatchedInputs() : null;
                    if (w != null) foreach (string i in w) Refresh("GetInputMute", i);
                }
                catch (Exception ex) { Log.Write("OBS: " + ex.Message); }
                n++;
                for (int k = 0; k < 40 && !stopFlag && cur == c; k++) Thread.Sleep(50);
            }
        }

        static void Refresh(string type, string inputName)
        {
            ObsMsg r = Call(type, inputName == null ? null : "{\"inputName\":" + ObsProto.Q(inputName) + "}");
            if (r != null) lock (stLock) ObsProto.ApplyResponse(state, r, inputName);
        }

        // le uma mensagem inteira; null se a conexao fechou, falhou ou estourou o prazo (timeoutMs 0 = sem prazo)
        static string Receive(ClientWebSocket c, int timeoutMs)
        {
            try
            {
                byte[] buf = new byte[16384]; StringBuilder sb = new StringBuilder();
                using (CancellationTokenSource cts = timeoutMs > 0 ? new CancellationTokenSource(timeoutMs) : new CancellationTokenSource())
                {
                    while (true)
                    {
                        WebSocketReceiveResult r = c.ReceiveAsync(new ArraySegment<byte>(buf), cts.Token).Result;
                        if (r.MessageType == WebSocketMessageType.Close) return null;
                        sb.Append(Encoding.UTF8.GetString(buf, 0, r.Count));
                        if (r.EndOfMessage) return sb.ToString();
                    }
                }
            }
            catch { return null; }
        }

        static bool Send(ClientWebSocket c, string json)
        {
            try
            {
                byte[] b = Encoding.UTF8.GetBytes(json);
                lock (sendLock) return c.SendAsync(new ArraySegment<byte>(b), WebSocketMessageType.Text, true, CancellationToken.None).Wait(3000);
            }
            catch { return false; }
        }

        // conecta, le o Hello e se identifica; devolve "" se deu certo ou o aviso em portugues
        static string Handshake(ClientWebSocket c, string host, int port, string password, int timeoutMs)
        {
            try { using (CancellationTokenSource cts = new CancellationTokenSource(timeoutMs)) c.ConnectAsync(new Uri("ws://" + host + ":" + port), cts.Token).Wait(); }
            catch { return Lang.T("Não encontrei o OBS nesse endereço e porta."); }
            ObsMsg hello = ObsProto.Parse(Receive(c, timeoutMs));
            if (hello == null || hello.Op != 0) return Lang.T("O OBS não respondeu como esperado.");
            string salt, challenge, auth = null;
            if (ObsProto.HelloAuth(hello, out salt, out challenge))
            {
                if (string.IsNullOrEmpty(password)) return Lang.T("O OBS pede senha, mas nenhuma foi informada.");
                auth = ObsProto.Auth(password, salt, challenge);
            }
            if (!Send(c, ObsProto.Identify(auth))) return Lang.T("O OBS não respondeu como esperado.");
            ObsMsg ok = ObsProto.Parse(Receive(c, timeoutMs));
            if (ok == null) return auth != null ? Lang.T("Senha do OBS incorreta.") : Lang.T("O OBS recusou a conexão.");
            if (ok.Op != 2) return Lang.T("O OBS não respondeu como esperado.");
            return "";
        }

        // testa uma conexao sem mexer na ligacao atual; "" = ok
        public static string Test(string host, int port, string password, int timeoutMs)
        {
            using (ClientWebSocket c = new ClientWebSocket())
            {
                string r = Handshake(c, host, port, password, timeoutMs);
                try { c.Abort(); } catch { }
                return r;
            }
        }

        // um pedido ao OBS; null se fora do ar ou sem resposta em 3 s
        static ObsMsg Call(string type, string dataJson)
        {
            ClientWebSocket c = cur;
            if (c == null || c.State != WebSocketState.Open) return null;
            string id = Interlocked.Increment(ref nextId).ToString();
            Pending p = new Pending(); lock (pend) pend[id] = p;
            try
            {
                if (!Send(c, ObsProto.Request(type, id, dataJson))) return null;
                if (!p.Done.WaitOne(3000)) return null;
                return p.Msg;
            }
            finally { lock (pend) pend.Remove(id); }
        }

        // quadros pulados e total da transmissao atual (para avisar quando a live perde quadros)
        public static bool StreamStats(out long skipped, out long total)
        {
            skipped = total = 0;
            ObsMsg r = Call("GetStreamStatus", null);
            if (r == null || !r.Ok || r.Data == null) return false;
            object a, b;
            if (!r.Data.TryGetValue("outputSkippedFrames", out a) || !r.Data.TryGetValue("outputTotalFrames", out b)) return false;
            try { skipped = (long)Convert.ToDouble(a, System.Globalization.CultureInfo.InvariantCulture); total = (long)Convert.ToDouble(b, System.Globalization.CultureInfo.InvariantCulture); return total > 0; }
            catch { return false; }
        }

        static bool Do(string type, string dataJson) { ObsMsg r = Call(type, dataJson); return r != null && r.Ok; }

        public static bool Toggle(string what)
        {
            switch (what)
            {
                case "stream": return Do("ToggleStream", null);
                case "record": return Do("ToggleRecord", null);
                case "pause": return Do("ToggleRecordPause", null);
                case "replay": return Do("SaveReplayBuffer", null);
            }
            return false;
        }
        public static bool SetScene(string name) { return !string.IsNullOrEmpty(name) && Do("SetCurrentProgramScene", "{\"sceneName\":" + ObsProto.Q(name) + "}"); }
        public static bool ToggleMute(string input) { return !string.IsNullOrEmpty(input) && Do("ToggleInputMute", "{\"inputName\":" + ObsProto.Q(input) + "}"); }
        public static string[] Scenes() { return Snapshot().Scenes.ToArray(); }
        public static string[] Inputs()
        {
            ObsMsg r = Call("GetInputList", null);
            if (r == null || !r.Ok) return new string[0];
            return ObsProto.InputNames(r, true).ToArray();
        }
    }
}
