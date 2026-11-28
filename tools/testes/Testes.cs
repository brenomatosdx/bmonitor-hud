using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

// Testes automaticos da logica pura do BMonitor HUD. Rodar com tools\testes\Rodar.ps1
namespace PCMonitor
{
    // substitutos minimos das classes do programa (so o que a logica pura usa)
    public static class Log { public static void Write(string msg) { } }
    public static class Lang { public static string T(string pt) { return pt; } }
    public static class AppData
    {
        public static string Dir = Path.Combine(Path.GetTempPath(), "bmtests-appdata");
        public static string Combine(params string[] parts) { string p = Dir; foreach (string s in parts) p = Path.Combine(p, s); return p; }
    }

    public static class T
    {
        public static int Total, Falhas;
        public static void Check(bool ok, string nome)
        {
            Total++;
            if (!ok) { Falhas++; Console.WriteLine("FALHOU: " + nome); }
        }
        static int Main()
        {
            try
            {
                TestesDeck();
                TestesPresets();
                TestesObs();
                TestesClient();
                TestesAudio();
                TestesPerfis();
                TestesEdicao();
            }
            catch (Exception ex) { Falhas++; Console.WriteLine("EXCECAO: " + ex); }
            if (Falhas > 0) { Console.WriteLine(Falhas + " falha(s) em " + Total + " verificacoes"); return 1; }
            Console.WriteLine("OK " + Total + " verificacoes");
            return 0;
        }

        static void TestesDeck()
        {
            string[] k = DeckStore.MesaKinds;
            List<DeskButton> l = DeckStore.Parse(new string[] { "btn\tTocar\tplay\t\t#00e6ff" }, k);
            Check(l.Count == 1 && l[0].Name == "Tocar" && l[0].Kind == "play" && l[0].Color == "#00e6ff", "parse de uma linha valida");
            Check(DeckStore.Parse(new string[] { "btn\tX\tzzz\t\t" }, k).Count == 0, "tipo desconhecido e descartado");
            Check(DeckStore.Parse(new string[] { "btn\tX\tplay" }, k).Count == 0, "linha curta e descartada");
            Check(DeckStore.Parse(new string[] { "outra\tX\tplay\t\t" }, k).Count == 0, "linha que nao e btn e descartada");
            Check(DeckStore.Parse(new string[] { "btn\tX\tplay\t\tred" }, k)[0].Color == "", "cor invalida vira vazia");
            Check(DeckStore.Parse(new string[] { "btn\t" + new string('a', 30) + "\tplay\t\t" }, k)[0].Name.Length == 24, "nome cortado em 24");
            string orig = "btn\tTocar\tplay\t\t#00e6ff\r\nbtn\tAbrir\topen\tC:\\x.exe\t\r\n";
            Check(DeckStore.Serialize(DeckStore.Parse(orig.Split(new string[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries), k)) == orig, "serializar devolve o texto original");
            DeskButton b = new DeskButton(); b.Name = "a\tb\r\nc"; b.Kind = "play";
            Check(DeckStore.Serialize(new DeskButton[] { b }).StartsWith("btn\ta b  c\tplay\t"), "tab e quebra de linha viram espaco");
            Check(DeckStore.JsonEsc("Câmera \"1\" \\ 😀") == "Câmera \\\"1\\\" \\\\ 😀", "escape JSON preserva acento e emoji");
            Check(DeckStore.ValidColor("#00e6ff") && !DeckStore.ValidColor("red") && !DeckStore.ValidColor("#00e6f") && !DeckStore.ValidColor(""), "cor valida");
            Check(Eq(DeckStore.ParseHotkey("ctrl+shift+s"), 0x11, 0x10, 0x53), "hotkey ctrl+shift+s");
            Check(Eq(DeckStore.ParseHotkey("win+d"), 0x5B, 0x44), "hotkey win+d");
            Check(Eq(DeckStore.ParseHotkey("F5"), 0x74), "hotkey F5");
            Check(DeckStore.ParseHotkey("ctrl+") == null, "hotkey incompleta");
            Check(DeckStore.ParseHotkey("foo") == null, "hotkey desconhecida");
            Check(DeckStore.ParseHotkey("") == null, "hotkey vazia");
            Check(DeckStore.ParseHotkey("ctrl+shift+alt+win+a") == null, "hotkey com 5 teclas");
        }

        static string Msg(string json) { return json; }
        static void TestesObs()
        {
            Check(ObsProto.Auth("senha123", "saltxyz", "desafio456") == "zQQMBgLwg8WFquwk2ba6LNVB0uadka1QXGvTuKlnKkY=", "autenticacao confere com o valor calculado a parte");
            Check(!ObsProto.Identify(null).Contains("authentication"), "identify sem senha nao tem authentication");
            string idf = ObsProto.Identify("abc");
            Check(idf.Contains("\"authentication\":\"abc\"") && idf.Contains("\"eventSubscriptions\":76") && idf.Contains("\"rpcVersion\":1") && idf.Contains("\"op\":1"), "identify com senha");

            string nome = "Câmera \"1\" \\ 😀";
            ObsMsg rq = ObsProto.Parse(ObsProto.Request("SetCurrentProgramScene", "r1", "{\"sceneName\":" + ObsProto.Q(nome) + "}"));
            Check(rq != null && rq.Op == 6 && rq.Id == "r1" && rq.Type == "SetCurrentProgramScene" && rq.Data != null && (string)rq.Data["sceneName"] == nome, "pedido com nome de cena dificil volta identico");
            Check(ObsProto.Parse("lixo") == null && ObsProto.Parse("") == null && ObsProto.Parse("[1,2]") == null, "json invalido vira null");
            Check(!ObsProto.Request("GetSceneList", "r2", null).Contains("requestData"), "pedido sem dados omite requestData");

            string salt, ch;
            ObsMsg h1 = ObsProto.Parse("{\"op\":0,\"d\":{\"obsWebSocketVersion\":\"5.0.0\",\"rpcVersion\":1,\"authentication\":{\"challenge\":\"c1\",\"salt\":\"s1\"}}}");
            Check(h1 != null && ObsProto.HelloAuth(h1, out salt, out ch) && salt == "s1" && ch == "c1", "hello com senha");
            ObsMsg h2 = ObsProto.Parse("{\"op\":0,\"d\":{\"obsWebSocketVersion\":\"5.0.0\",\"rpcVersion\":1}}");
            Check(h2 != null && !ObsProto.HelloAuth(h2, out salt, out ch), "hello sem senha");

            ObsState s = new ObsState();
            ObsProto.ApplyEvent(s, ObsProto.Parse("{\"op\":5,\"d\":{\"eventType\":\"StreamStateChanged\",\"eventData\":{\"outputActive\":true,\"outputState\":\"OBS_WEBSOCKET_OUTPUT_STARTED\"}}}"));
            Check(s.Streaming, "evento de transmissao ligada");
            ObsProto.ApplyEvent(s, ObsProto.Parse("{\"op\":5,\"d\":{\"eventType\":\"RecordStateChanged\",\"eventData\":{\"outputActive\":true,\"outputState\":\"OBS_WEBSOCKET_OUTPUT_PAUSED\"}}}"));
            Check(s.Recording && s.Paused, "evento de gravacao pausada");
            ObsProto.ApplyEvent(s, ObsProto.Parse("{\"op\":5,\"d\":{\"eventType\":\"RecordStateChanged\",\"eventData\":{\"outputActive\":true,\"outputState\":\"OBS_WEBSOCKET_OUTPUT_RESUMED\"}}}"));
            Check(s.Recording && !s.Paused, "evento de gravacao retomada");
            ObsProto.ApplyEvent(s, ObsProto.Parse("{\"op\":5,\"d\":{\"eventType\":\"RecordStateChanged\",\"eventData\":{\"outputActive\":false,\"outputState\":\"OBS_WEBSOCKET_OUTPUT_STOPPED\"}}}"));
            Check(!s.Recording && !s.Paused && s.RecSeconds == 0, "evento de gravacao parada");
            ObsProto.ApplyEvent(s, ObsProto.Parse("{\"op\":5,\"d\":{\"eventType\":\"CurrentProgramSceneChanged\",\"eventData\":{\"sceneName\":\"Jogo\"}}}"));
            Check(s.Scene == "Jogo", "evento de troca de cena");
            ObsProto.ApplyEvent(s, ObsProto.Parse("{\"op\":5,\"d\":{\"eventType\":\"InputMuteStateChanged\",\"eventData\":{\"inputName\":\"Mic/Aux\",\"inputMuted\":true}}}"));
            Check(s.Muted.ContainsKey("Mic/Aux") && s.Muted["Mic/Aux"], "evento de mudo do microfone");

            ObsProto.ApplyResponse(s, ObsProto.Parse("{\"op\":7,\"d\":{\"requestType\":\"GetRecordStatus\",\"requestId\":\"x\",\"requestStatus\":{\"result\":true,\"code\":100},\"responseData\":{\"outputActive\":true,\"outputPaused\":false,\"outputDuration\":65000}}}"), null);
            Check(s.Recording && s.RecSeconds == 65, "resposta de status da gravacao");
            ObsProto.ApplyResponse(s, ObsProto.Parse("{\"op\":7,\"d\":{\"requestType\":\"GetStreamStatus\",\"requestId\":\"x\",\"requestStatus\":{\"result\":true,\"code\":100},\"responseData\":{\"outputActive\":false,\"outputDuration\":0}}}"), null);
            Check(!s.Streaming && s.StreamSeconds == 0, "resposta de status da transmissao");
            ObsProto.ApplyResponse(s, ObsProto.Parse("{\"op\":7,\"d\":{\"requestType\":\"GetSceneList\",\"requestId\":\"x\",\"requestStatus\":{\"result\":true,\"code\":100},\"responseData\":{\"currentProgramSceneName\":\"Jogo\",\"scenes\":[{\"sceneIndex\":1,\"sceneName\":\"Jogo\"},{\"sceneIndex\":0,\"sceneName\":\"Câmera\"}]}}}"), null);
            Check(s.Scenes.Count == 2 && s.Scenes[0] == "Câmera" && s.Scenes[1] == "Jogo" && s.Scene == "Jogo", "resposta da lista de cenas em ordem de sceneIndex");
            ObsProto.ApplyResponse(s, ObsProto.Parse("{\"op\":7,\"d\":{\"requestType\":\"GetInputMute\",\"requestId\":\"x\",\"requestStatus\":{\"result\":true,\"code\":100},\"responseData\":{\"inputMuted\":false}}}"), "Mic/Aux");
            Check(s.Muted.ContainsKey("Mic/Aux") && !s.Muted["Mic/Aux"], "resposta do mudo de uma entrada");
            ObsMsg fail = ObsProto.Parse("{\"op\":7,\"d\":{\"requestType\":\"SetCurrentProgramScene\",\"requestId\":\"y\",\"requestStatus\":{\"result\":false,\"code\":600,\"comment\":\"No scene found\"}}}");
            Check(fail != null && !fail.Ok && fail.Code == 600, "resposta de falha traz codigo");

            ObsState j = new ObsState(); j.Connected = true; j.Streaming = true; j.Scene = nome; j.RecSeconds = 7; j.Muted["Mic/Aux"] = true; j.Muted["Outro \"x\""] = false;
            object parsed = new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(ObsProto.StateJson(j, new string[] { "Mic/Aux", "Outro \"x\"" }));
            Dictionary<string, object> d = parsed as Dictionary<string, object>;
            Check(d != null && (int)d["on"] == 1 && (int)d["st"] == 1 && (int)d["rc"] == 0 && (string)d["sc"] == nome && (int)d["rs"] == 7, "StateJson valido e com nome escapado");
            Dictionary<string, object> mu = d["mu"] as Dictionary<string, object>;
            Check(mu != null && (int)mu["Mic/Aux"] == 1 && (int)mu["Outro \"x\""] == 0, "StateJson com entradas vigiadas");
            ObsState off = new ObsState();
            Dictionary<string, object> d2 = new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(ObsProto.StateJson(off, new string[0])) as Dictionary<string, object>;
            Check(d2 != null && (int)d2["on"] == 0, "StateJson desconectado");
            ObsMsg il = ObsProto.Parse("{\"op\":7,\"d\":{\"requestType\":\"GetInputList\",\"requestId\":\"x\",\"requestStatus\":{\"result\":true,\"code\":100},\"responseData\":{\"inputs\":[{\"inputName\":\"Mic/Aux\",\"inputKind\":\"wasapi_input_capture\"},{\"inputName\":\"Webcam\",\"inputKind\":\"dshow_input\"},{\"inputName\":\"Desktop\",\"inputKind\":\"wasapi_output_capture\"}]}}}");
            List<string> au = ObsProto.InputNames(il, true), tod = ObsProto.InputNames(il, false);
            Check(au.Count == 2 && au[0] == "Mic/Aux" && au[1] == "Desktop" && tod.Count == 3, "lista de entradas: so audio ou todas");
            ObsState cp = j.Copy(); cp.Muted["Mic/Aux"] = false; cp.Scenes.Add("z");
            Check(j.Muted["Mic/Aux"] && j.Scenes.Count == 0, "Copy nao compartilha listas");
        }
        static bool WaitFor(Func<bool> f, int ms)
        {
            DateTime end = DateTime.UtcNow.AddMilliseconds(ms);
            while (DateTime.UtcNow < end) { if (f()) return true; Thread.Sleep(40); }
            return f();
        }
        static void Cfg(int port, string pass) { ObsConfig.Enabled = true; ObsConfig.Host = "127.0.0.1"; ObsConfig.Port = port; ObsConfig.Password = pass; }

        static void TestesClient()
        {
            string tmp = Path.Combine(Path.GetTempPath(), "bmtests-obs-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(tmp); ObsConfig.Dir = tmp;
            ObsClient.RetryMs = 300; ObsClient.WatchedInputs = delegate { return new string[] { "Mic/Aux" }; };
            string nasty = "Câmera \"1\" \\ 😀";

            int port = FakeObs.FreePort(); FakeObs fk = new FakeObs(port, null);
            Cfg(port, ""); ObsClient.Start();
            Check(WaitFor(delegate { return ObsClient.Snapshot().Connected; }, 5000), "cliente conecta ao OBS sem senha");
            Check(WaitFor(delegate { return ObsClient.Snapshot().Scenes.Count == 3; }, 3000), "lista de cenas chega do OBS");
            Check(WaitFor(delegate { return ObsClient.Snapshot().Muted.ContainsKey("Mic/Aux"); }, 4000), "mudo da entrada vigiada chega");
            Check(ObsClient.SetScene("Jogo") && fk.LastScene == "Jogo", "trocar de cena envia o nome");
            Check(ObsClient.SetScene(nasty) && fk.LastScene == nasty, "nome de cena com aspas, barra e emoji chega identico");
            Check(!ObsClient.SetScene("Cena apagada"), "cena que nao existe devolve falso sem excecao");
            Check(ObsClient.Toggle("record") && WaitFor(delegate { return ObsClient.Snapshot().Recording; }, 3000), "gravar liga e o evento atualiza o estado");
            Check(ObsClient.ToggleMute("Mic/Aux") && WaitFor(delegate { bool m; return ObsClient.Snapshot().Muted.TryGetValue("Mic/Aux", out m) && m; }, 3000), "mudo do microfone");
            Check(!ObsClient.ToggleMute("Entrada que nao existe"), "entrada que nao existe devolve falso");
            string[] ins = ObsClient.Inputs();
            Check(ins.Length == 1 && ins[0] == "Mic/Aux", "entradas de audio do OBS");
            int before = fk.Connections;
            fk.Drop();
            Check(WaitFor(delegate { return fk.Connections > before && ObsClient.Snapshot().Connected; }, 6000), "reconecta sozinho depois da queda");
            ObsClient.Stop();
            Check(!ObsClient.Snapshot().Connected, "Stop desconecta");
            fk.Stop();

            int p2 = FakeObs.FreePort(); FakeObs fk2 = new FakeObs(p2, "certa");
            Cfg(p2, "errada"); ObsClient.Start();
            Check(WaitFor(delegate { return ObsClient.Snapshot().Error.ToLowerInvariant().Contains("senha"); }, 5000) && !ObsClient.Snapshot().Connected, "senha errada mostra erro de senha");
            ObsClient.Stop();
            Check(ObsClient.Test("127.0.0.1", p2, "errada", 3000) == "Senha do OBS incorreta.", "Test com senha errada");
            Check(ObsClient.Test("127.0.0.1", p2, "", 3000) == "O OBS pede senha, mas nenhuma foi informada.", "Test com senha em branco");
            Check(ObsClient.Test("127.0.0.1", p2, "certa", 3000) == "", "Test com a senha certa");
            Cfg(p2, "certa"); ObsClient.Start();
            Check(WaitFor(delegate { return ObsClient.Snapshot().Connected; }, 5000), "conecta com a senha certa");
            ObsClient.Stop(); fk2.Stop();

            int p3 = FakeObs.FreePort(); FakeObs fk3 = new FakeObs(p3, null);
            Check(ObsClient.Test("127.0.0.1", p3, "qualquer", 3000) == "", "senha preenchida com OBS sem autenticacao conecta");
            fk3.Stop();

            int p4 = FakeObs.FreePort();
            Check(ObsClient.Test("127.0.0.1", p4, "", 1500) == "Não encontrei o OBS nesse endereço e porta.", "Test com porta sem OBS");
            Cfg(p4, ""); ObsClient.Start();
            Check(WaitFor(delegate { return ObsClient.Snapshot().Error.Length > 0; }, 5000) && !ObsClient.Snapshot().Connected, "OBS fechado: desconectado com aviso, sem excecao");
            Check(!ObsClient.SetScene("Jogo") && ObsClient.Scenes().Length == 0, "sem OBS: acoes falham e listas vem vazias");
            ObsClient.Stop();

            ObsConfig.Enabled = true; ObsConfig.Host = "meu-pc"; ObsConfig.Port = 4456; ObsConfig.Password = "segredo"; ObsConfig.Save();
            string txt = File.ReadAllText(Path.Combine(tmp, "obs.txt"));
            Check(!txt.Contains("segredo") && txt.Contains("host=meu-pc") && txt.Contains("port=4456"), "senha nao fica em texto puro no obs.txt");
            ObsConfig.Enabled = false; ObsConfig.Host = ""; ObsConfig.Port = 0; ObsConfig.Password = ""; ObsConfig.Load();
            Check(ObsConfig.Enabled && ObsConfig.Host == "meu-pc" && ObsConfig.Port == 4456 && ObsConfig.Password == "segredo", "configuracao volta igual ao carregar");
            File.WriteAllText(Path.Combine(tmp, "obs.txt"), "on=1\nhost=\nport=99999\n");
            ObsConfig.Load();
            Check(ObsConfig.Port == 4455 && ObsConfig.Host == "127.0.0.1" && ObsConfig.Password == "", "porta invalida e endereco vazio voltam ao padrao");
            try { Directory.Delete(tmp, true); } catch { }
        }
        static void TestesAudio()
        {
            Check(SysVol.ToPercent(0f) == 0 && SysVol.ToPercent(0.5f) == 50 && SysVol.ToPercent(1f) == 100 && SysVol.ToPercent(0.456f) == 46, "volume escalar vira percentual");
            Check(SysVol.ToPercent(1.7f) == 100 && SysVol.ToPercent(-0.2f) == 0, "percentual do volume fica entre 0 e 100");
            Check(SysVol.JsonOf(40, true, 7) == "{\"v\":40,\"m\":1,\"p\":7}" && SysVol.JsonOf(0, false, 0) == "{\"v\":0,\"m\":0,\"p\":0}", "json do audio");
            int p, l; bool m;
            if (SysVol.Read(out p, out m, out l))
            {
                Check(p >= 0 && p <= 100 && l >= 0 && l <= 100, "leitura real do volume dentro de 0 a 100");
                Check(SysVol.Json() != null && SysVol.Json().StartsWith("{\"v\":"), "json real do audio");
                int p2, l2; bool m2;
                Check(SysVol.SetPercent(p) && SysVol.Read(out p2, out m2, out l2) && Math.Abs(p2 - p) <= 1, "gravar o volume atual nao muda o volume");
            }
            else Check(SysVol.Json() == null, "sem dispositivo de audio o json e nulo");
            Check(Array.IndexOf(DeckStore.MesaKinds, "volume") >= 0, "volume e um tipo da Mesa");
            bool hasBar = false; foreach (DeskPreset q in DeskPresets.Mesa()) if (q.Kind == "volume") hasBar = true;
            Check(hasBar, "ha um pronto de barra de volume");
            foreach (DeskProfile f in DeskPresets.Profiles())
                if (f.Name == "Dia a dia" || f.Name == "Multimídia" || f.Name == "Jogos")
                {
                    bool has = false; foreach (DeskButton b in f.Buttons) if (b.Kind == "volume") has = true;
                    Check(has, "perfil " + f.Name + " traz a barra de volume");
                }
        }
        static void TestesPerfis()
        {
            List<DeskProfile> pf = DeskPresets.Profiles(); DeskProfile p0 = pf[0], full = pf[pf.Count - 1];
            List<DeskButton> cur = new List<DeskButton>();
            for (int i = 0; i < 3; i++) { DeskButton b = new DeskButton(); b.Name = "X" + i; b.Kind = "lock"; cur.Add(b); }
            List<DeskButton> r = DeskPresets.Merge(cur, p0, true);
            Check(r.Count == p0.Buttons.Count && r[0].Name == p0.Buttons[0].Name, "perfil substitui a lista");
            Check(!object.ReferenceEquals(r[0], p0.Buttons[0]), "perfil aplicado e copia, nao o objeto do perfil");
            List<DeskButton> a = DeskPresets.Merge(cur, p0, false);
            Check(a.Count == 3 + p0.Buttons.Count && a[0].Name == "X0" && a[3].Name == p0.Buttons[0].Name, "perfil adicionado depois dos botoes atuais");
            Check(DeskPresets.Merge(DeskPresets.Merge(cur, full, false), full, false).Count == 24, "lista nunca passa de 24 botoes");
            Check(cur.Count == 3, "a lista original nao e alterada");
            Check(Array.IndexOf(DeckStore.MesaKinds, "stat") >= 0 && Array.IndexOf(DeckStore.MesaKinds, "clock") >= 0, "stat e clock sao tipos da Mesa");
            bool statOk = true, hasClock = false; int nStat = 0;
            foreach (DeskPreset q in DeskPresets.Mesa()) { if (q.Kind == "stat") { nStat++; if (Array.IndexOf(DeckStore.StatKeys, q.Target) < 0) statOk = false; } if (q.Kind == "clock") hasClock = true; }
            Check(statOk && nStat >= 5 && hasClock, "prontos de indicadores usam chaves validas, ha 5 ou mais e um relogio");
            bool inJogos = false; foreach (DeskButton b in pf[2].Buttons) if (b.Kind == "stat") inJogos = true;
            Check(inJogos, "perfil Jogos traz indicadores");
            DeskButton sb = new DeskButton(); sb.Name = "CPU"; sb.Kind = "stat"; sb.Target = "cpu";
            Check(DeckStore.TargetForPhone(sb) == "cpu", "indicador envia a chave ao celular");
            sb.Target = "../../x"; Check(DeckStore.TargetForPhone(sb) == "", "indicador com chave invalida nao envia nada");
            DeskButton ob = new DeskButton(); ob.Kind = "open"; ob.Target = "C:\\x.exe"; Check(DeckStore.TargetForPhone(ob) == "", "programa a abrir nunca vai ao celular");
            Check(DeskPresets.ProfilesJson().StartsWith("{\"p\":[{\"n\":\"") && DeskPresets.ProfilesJson().Contains("\"c\":" + p0.Buttons.Count), "json dos perfis");
        }
        // edicao da Mesa pelo celular: tamanho do widget, nova ordem inteira e biblioteca para adicionar
        static void TestesEdicao()
        {
            string[] k = DeckStore.MesaKinds;
            List<DeskButton> l = DeckStore.Parse(new string[] { "btn\tA\tplay\t\t\t3", "btn\tB\tlock\t\t", "btn\tC\tmute\t\t\t9", "btn\tD\tnext\t\t\tx" }, k);
            Check(l.Count == 4 && l[0].Size == 3, "tamanho lido da 6a coluna");
            Check(l[1].Size == 0, "sem 6a coluna o tamanho e automatico (0)");
            Check(l[2].Size == 0 && l[3].Size == 0, "tamanho invalido vira automatico");
            Check(DeckStore.Serialize(l).StartsWith("btn\tA\tplay\t\t\t3\r\nbtn\tB\tlock\t\t\r\n"), "tamanho salvo so quando escolhido (arquivo antigo continua igual)");
            Check(DeckStore.ValidSize(0) && DeckStore.ValidSize(3) && !DeckStore.ValidSize(4) && !DeckStore.ValidSize(-1), "tamanhos validos 0 a 3");

            List<DeskButton> r = DeckStore.Reorder(l, new int[] { 3, 0, 2, 1 });
            Check(r != null && r[0].Name == "D" && r[1].Name == "A" && r[3].Name == "B", "nova ordem aplicada");
            Check(l[0].Name == "A", "reordenar nao altera a lista original");
            Check(DeckStore.Reorder(l, new int[] { 0, 0, 1, 2 }) == null, "ordem com repeticao e recusada");
            Check(DeckStore.Reorder(l, new int[] { 0, 1, 2 }) == null, "ordem incompleta e recusada");
            Check(DeckStore.Reorder(l, new int[] { 0, 1, 2, 4 }) == null, "ordem com indice fora e recusada");
            Check(DeckStore.ParseOrder("3,0,2,1") != null && DeckStore.ParseOrder("3,0,2,1").Length == 4 && DeckStore.ParseOrder("a,1") == null && DeckStore.ParseOrder("") == null, "ordem lida do texto");

            DeskPreset big = new DeskPreset(); big.Name = "Rel"; big.Kind = "clock";
            DeskButton cp = DeskPresets.Merge(l, new DeskProfile(), false)[0];
            Check(cp.Size == 3, "copia de um botao mantem o tamanho");
            Check(big.ToButton().Size == 0, "botao pronto entra com tamanho automatico");

            string cj = DeskPresets.CatalogJson(DeskPresets.Mesa());
            Check(cj.StartsWith("{\"c\":[{\"n\":\"") && cj.Contains("\"i\":0,") && cj.Contains("\"k\":\"clock\""), "json da biblioteca com categorias, indice e tipo");
            Check(!cj.Contains("calc.exe") && !cj.Contains("explorer.exe"), "biblioteca nunca envia o programa a abrir ao celular");
            Check(cj.Contains("\"t\":\"cpu\""), "biblioteca envia a chave do indicador");
        }
        static void TestesPresets()
        {
            List<DeskPreset> m = DeskPresets.Mesa();
            bool kindsOk = true, namesOk = true, colorOk = true, hotOk = true, openOk = true, dupOk = true;
            Dictionary<string, bool> seen = new Dictionary<string, bool>(); Dictionary<string, bool> cats = new Dictionary<string, bool>();
            foreach (DeskPreset p in m)
            {
                if (Array.IndexOf(DeckStore.MesaKinds, p.Kind) < 0) kindsOk = false;
                if (p.Name == null || p.Name.Length == 0 || p.Name.Length > 24) namesOk = false;
                if (p.Color != "" && !DeckStore.ValidColor(p.Color)) colorOk = false;
                if (p.Kind == "hotkey" && DeckStore.ParseHotkey(p.Target) == null) hotOk = false;
                if (p.Kind == "open" && (p.Target == null || p.Target.Length == 0)) openOk = false;
                string key = p.Kind + "|" + p.Target; if (seen.ContainsKey(key)) dupOk = false; seen[key] = true;
                cats[p.Category] = true;
            }
            Check(kindsOk, "prontos da Mesa usam so tipos da Mesa");
            Check(namesOk, "prontos da Mesa tem nome de 1 a 24 caracteres");
            Check(colorOk, "prontos da Mesa tem cor vazia ou valida");
            Check(hotOk, "prontos hotkey tem combinacao valida");
            Check(openOk, "prontos open tem destino");
            Check(dupOk, "prontos da Mesa sem repeticao de tipo e destino");
            Check(m.Count >= 20, "pelo menos 20 prontos na Mesa");
            Check(cats.Count >= 4, "pelo menos 4 categorias na Mesa");

            List<DeskProfile> pf = DeskPresets.Profiles();
            bool pfSize = true, pfKinds = true, pfDup = true, pfName = true;
            foreach (DeskProfile f in pf)
            {
                if (f.Name == null || f.Name.Length == 0 || f.Desc == null || f.Desc.Length == 0) pfName = false;
                if (f.Buttons.Count < 6 || f.Buttons.Count > 24) pfSize = false;
                Dictionary<string, bool> sn2 = new Dictionary<string, bool>();
                foreach (DeskButton b in f.Buttons)
                {
                    if (Array.IndexOf(DeckStore.MesaKinds, b.Kind) < 0) pfKinds = false;
                    string key = b.Kind + "|" + b.Target; if (sn2.ContainsKey(key)) pfDup = false; sn2[key] = true;
                }
            }
            Check(pf.Count >= 5, "pelo menos 5 perfis prontos da Mesa");
            Check(pfName, "perfis tem nome e descricao");
            Check(pfSize, "cada perfil tem de 6 a 24 botoes");
            Check(pfKinds, "perfis usam so tipos da Mesa");
            Check(pfDup, "perfil sem botoes repetidos");

            List<DeskPreset> s = DeskPresets.Stream(new string[] { "Jogo", "Câmera" }, new string[] { "Mic/Aux" });
            int sc = 0, mic = 0; Dictionary<string, bool> sk = new Dictionary<string, bool>(); bool sceneTargets = true;
            foreach (DeskPreset p in s)
            {
                sk[p.Kind] = true;
                if (p.Kind == "obs_scene") { sc++; if (p.Target != "Jogo" && p.Target != "Câmera") sceneTargets = false; }
                if (p.Kind == "obs_mic") { mic++; if (p.Target != "Mic/Aux") sceneTargets = false; }
            }
            Check(sc == 2 && mic == 1 && sceneTargets, "prontos da Stream: uma cena por cena e um mic por entrada, com destino");
            bool all = true; foreach (string k in DeckStore.StreamKinds) if (!sk.ContainsKey(k)) all = false;
            Check(all, "prontos da Stream cobrem todos os tipos");
            Check(DeskPresets.Stream(new string[0], new string[0]).Count > 0, "prontos da Stream sem OBS ainda tem os fixos");
            List<DeskButton> sd = DeskPresets.StreamSeed(new string[] { "Jogo", "Câmera" }, new string[] { "Desktop", "Mic/Aux" });
            Check(sd.Count == 7 && sd[0].Kind == "obs_live" && sd[1].Kind == "obs_rectime" && sd[2].Kind == "obs_stream" && sd[3].Kind == "obs_record" && sd[4].Kind == "obs_mic" && sd[4].Target == "Mic/Aux" && sd[5].Kind == "obs_scene" && sd[5].Target == "Jogo" && sd[6].Target == "Câmera", "semente da Stream: ordem e microfone Mic/Aux");
            Check(DeskPresets.StreamSeed(new string[] { "Jogo" }, new string[] { "Entrada 1", "Entrada 2" })[4].Target == "Entrada 1", "semente da Stream: sem Mic/Aux usa a primeira entrada");
            List<DeskButton> sn = DeskPresets.StreamSeed(new string[] { "Jogo" }, new string[0]);
            bool hasMic = false; foreach (DeskButton x in sn) if (x.Kind == "obs_mic") hasMic = true;
            Check(!hasMic && sn.Count == 5, "semente da Stream: sem entradas nao tem microfone");
            string[] muitas = new string[30]; for (int i = 0; i < 30; i++) muitas[i] = "Cena " + i;
            Check(DeskPresets.StreamSeed(muitas, new string[0]).Count == 24, "semente da Stream: no maximo 24 botoes");
            string longa = new string('x', 40);
            List<DeskButton> sl = DeskPresets.StreamSeed(new string[] { longa }, new string[0]);
            Check(sl[sl.Count - 1].Name.Length == 24 && sl[sl.Count - 1].Target == longa, "semente da Stream: nome cortado e destino inteiro");
        }

        public static bool Eq(byte[] a, params int[] b)
        {
            if (a == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }
    }
}
