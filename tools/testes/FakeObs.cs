using System;
using System.Collections.Generic;
using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Threading;

namespace PCMonitor
{
    // Servidor falso do obs-websocket v5 para os testes (so o que o cliente usa)
    public class FakeObs
    {
        public int Port; public string Password;   // Password nulo = OBS sem autenticacao
        public List<string> Requests = new List<string>();   // "Tipo|dadosJson"
        public int Connections; public string LastScene = ""; public bool Streaming, Recording; public Dictionary<string, bool> Muted = new Dictionary<string, bool>();
        public string[] Scenes = new string[] { "Jogo", "Câmera", "Câmera \"1\" \\ 😀" };
        HttpListener l; Thread th; readonly object sync = new object(); WebSocket cur; volatile bool stop;

        public FakeObs(int port, string password)
        {
            Port = port; Password = password; Muted["Mic/Aux"] = false;
            l = new HttpListener(); l.Prefixes.Add("http://127.0.0.1:" + port + "/"); l.Start();
            th = new Thread(Accept); th.IsBackground = true; th.Start();
        }

        public static int FreePort()
        {
            System.Net.Sockets.TcpListener t = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0); t.Start();
            int p = ((IPEndPoint)t.LocalEndpoint).Port; t.Stop(); return p;
        }

        public bool Saw(string type, string dataContains)
        {
            lock (sync) foreach (string r in Requests) if (r.StartsWith(type + "|") && r.Contains(dataContains)) return true;
            return false;
        }

        void Accept()
        {
            while (!stop)
            {
                HttpListenerContext c;
                try { c = l.GetContext(); } catch { return; }
                if (!c.Request.IsWebSocketRequest) { c.Response.StatusCode = 400; c.Response.Close(); continue; }
                WebSocket ws;
                try { ws = c.AcceptWebSocketAsync(null).Result.WebSocket; } catch { continue; }
                Thread t = new Thread(delegate () { Serve(ws); }); t.IsBackground = true; t.Start();
            }
        }

        static string Receive(WebSocket ws)
        {
            byte[] buf = new byte[8192]; StringBuilder sb = new StringBuilder();
            while (true)
            {
                WebSocketReceiveResult r = ws.ReceiveAsync(new ArraySegment<byte>(buf), CancellationToken.None).Result;
                if (r.MessageType == WebSocketMessageType.Close) return null;
                sb.Append(Encoding.UTF8.GetString(buf, 0, r.Count));
                if (r.EndOfMessage) return sb.ToString();
            }
        }

        void Send(WebSocket ws, string json)
        {
            byte[] b = Encoding.UTF8.GetBytes(json);
            lock (ws) ws.SendAsync(new ArraySegment<byte>(b), WebSocketMessageType.Text, true, CancellationToken.None).Wait();
        }

        void Serve(WebSocket ws)
        {
            try
            {
                string hello = "{\"op\":0,\"d\":{\"obsWebSocketVersion\":\"5.0.0\",\"rpcVersion\":1" + (Password != null ? ",\"authentication\":{\"challenge\":\"chal1\",\"salt\":\"salt1\"}" : "") + "}}";
                Send(ws, hello);
                ObsMsg idf = ObsProto.Parse(Receive(ws));
                if (idf == null || idf.Op != 1) return;
                if (Password != null)
                {
                    string a = idf.Data != null && idf.Data.ContainsKey("authentication") ? (string)idf.Data["authentication"] : "";
                    if (a != ObsProto.Auth(Password, "salt1", "chal1")) { ws.CloseAsync((WebSocketCloseStatus)4009, "Authentication failed", CancellationToken.None).Wait(2000); return; }
                }
                Send(ws, "{\"op\":2,\"d\":{\"negotiatedRpcVersion\":1}}");
                lock (sync) { cur = ws; Connections++; }
                while (!stop && ws.State == WebSocketState.Open)
                {
                    string msg = Receive(ws); if (msg == null) break;
                    ObsMsg m = ObsProto.Parse(msg);
                    if (m == null || m.Op != 6) continue;
                    string data = null;
                    if (m.Data != null) data = new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(m.Data);
                    lock (sync) Requests.Add(m.Type + "|" + (data ?? ""));
                    Answer(ws, m);
                }
            }
            catch { }
        }

        void Reply(WebSocket ws, ObsMsg m, bool ok, int code, string respData)
        {
            Send(ws, "{\"op\":7,\"d\":{\"requestType\":" + ObsProto.Q(m.Type) + ",\"requestId\":" + ObsProto.Q(m.Id) + ",\"requestStatus\":{\"result\":" + (ok ? "true" : "false") + ",\"code\":" + code + "}" + (respData != null ? ",\"responseData\":" + respData : "") + "}}");
        }

        void Event(WebSocket ws, string type, string data)
        {
            Send(ws, "{\"op\":5,\"d\":{\"eventType\":" + ObsProto.Q(type) + ",\"eventIntent\":64,\"eventData\":" + data + "}}");
        }

        void Answer(WebSocket ws, ObsMsg m)
        {
            switch (m.Type)
            {
                case "GetSceneList":
                    {
                        StringBuilder sb = new StringBuilder("{\"currentProgramSceneName\":" + ObsProto.Q(Scenes[0]) + ",\"scenes\":[");
                        for (int i = Scenes.Length - 1; i >= 0; i--) sb.Append(i < Scenes.Length - 1 ? "," : "").Append("{\"sceneIndex\":" + i + ",\"sceneName\":" + ObsProto.Q(Scenes[i]) + "}");
                        Reply(ws, m, true, 100, sb.Append("]}").ToString()); break;
                    }
                case "GetStreamStatus": Reply(ws, m, true, 100, "{\"outputActive\":" + (Streaming ? "true" : "false") + ",\"outputDuration\":" + (Streaming ? 5000 : 0) + "}"); break;
                case "GetRecordStatus": Reply(ws, m, true, 100, "{\"outputActive\":" + (Recording ? "true" : "false") + ",\"outputPaused\":false,\"outputDuration\":" + (Recording ? 65000 : 0) + "}"); break;
                case "GetInputList": Reply(ws, m, true, 100, "{\"inputs\":[{\"inputName\":\"Mic/Aux\",\"inputKind\":\"wasapi_input_capture\"},{\"inputName\":\"Webcam\",\"inputKind\":\"dshow_input\"}]}"); break;
                case "GetInputMute":
                    {
                        bool mu; string n = m.Data != null && m.Data.ContainsKey("inputName") ? (string)m.Data["inputName"] : "";
                        if (!Muted.TryGetValue(n, out mu)) { Reply(ws, m, false, 600, null); break; }
                        Reply(ws, m, true, 100, "{\"inputMuted\":" + (mu ? "true" : "false") + "}"); break;
                    }
                case "SetCurrentProgramScene":
                    {
                        string n = m.Data != null && m.Data.ContainsKey("sceneName") ? (string)m.Data["sceneName"] : "";
                        if (Array.IndexOf(Scenes, n) < 0) { Reply(ws, m, false, 600, null); break; }
                        LastScene = n;
                        Reply(ws, m, true, 100, null); Event(ws, "CurrentProgramSceneChanged", "{\"sceneName\":" + ObsProto.Q(n) + "}"); break;
                    }
                case "ToggleRecord":
                    Recording = !Recording; Reply(ws, m, true, 100, "{\"outputActive\":" + (Recording ? "true" : "false") + "}");
                    Event(ws, "RecordStateChanged", "{\"outputActive\":" + (Recording ? "true" : "false") + ",\"outputState\":\"" + (Recording ? "OBS_WEBSOCKET_OUTPUT_STARTED" : "OBS_WEBSOCKET_OUTPUT_STOPPED") + "\"}"); break;
                case "ToggleStream":
                    Streaming = !Streaming; Reply(ws, m, true, 100, "{\"outputActive\":" + (Streaming ? "true" : "false") + "}");
                    Event(ws, "StreamStateChanged", "{\"outputActive\":" + (Streaming ? "true" : "false") + ",\"outputState\":\"" + (Streaming ? "OBS_WEBSOCKET_OUTPUT_STARTED" : "OBS_WEBSOCKET_OUTPUT_STOPPED") + "\"}"); break;
                case "ToggleInputMute":
                    {
                        bool mu; string n = m.Data != null && m.Data.ContainsKey("inputName") ? (string)m.Data["inputName"] : "";
                        if (!Muted.TryGetValue(n, out mu)) { Reply(ws, m, false, 600, null); break; }
                        Muted[n] = !mu; Reply(ws, m, true, 100, "{\"inputMuted\":" + (!mu ? "true" : "false") + "}");
                        Event(ws, "InputMuteStateChanged", "{\"inputName\":" + ObsProto.Q(n) + ",\"inputMuted\":" + (!mu ? "true" : "false") + "}"); break;
                    }
                case "ToggleRecordPause": case "SaveReplayBuffer": Reply(ws, m, true, 100, null); break;
                default: Reply(ws, m, false, 204, null); break;
            }
        }

        // derruba so a conexao atual (o servidor continua aceitando novas)
        public void Drop()
        {
            WebSocket w; lock (sync) { w = cur; cur = null; }
            if (w != null) { try { w.Abort(); } catch { } }
        }

        public void Stop()
        {
            stop = true; Drop();
            try { l.Stop(); l.Close(); } catch { }
        }
    }
}
