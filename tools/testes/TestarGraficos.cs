using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace PCMonitor
{
    // Graficos automaticos: decisao, leitura/gravacao dos arquivos (copias falsas) e o ciclo partida a partida.
    public static class TestarGraficos
    {
        static int falhas;
        static void Confere(bool ok, string oque) { Console.WriteLine((ok ? "OK    " : "FALHOU ") + oque); if (!ok) falhas++; }

        const string Ue = "[ScalabilityGroups]\r\nsg.ResolutionQuality=100.000000\r\nsg.ViewDistanceQuality=3\r\nsg.AntiAliasingQuality=3\r\nsg.ShadowQuality=3\r\nsg.GlobalIlluminationQuality=3\r\nsg.ReflectionQuality=3\r\nsg.PostProcessQuality=3\r\nsg.TextureQuality=3\r\nsg.EffectsQuality=3\r\nsg.FoliageQuality=3\r\nsg.ShadingQuality=3\r\n\r\n[/Script/Engine.GameUserSettings]\r\nbUseVSync=False\r\n";
        const string Gta = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\r\n<Settings>\r\n  <graphics>\r\n    <Tessellation value=\"3\" />\r\n    <LodScale value=\"1.000000\" />\r\n    <ShadowQuality value=\"3\" />\r\n    <ReflectionQuality value=\"3\" />\r\n    <GrassQuality value=\"3\" />\r\n    <TextureQuality value=\"2\" />\r\n  </graphics>\r\n</Settings>\r\n";

        static SessionInfo Partida(int avg, int low, double cpu, double gpu)
        {
            SessionInfo i = new SessionInfo(); i.Seconds = 900; i.AvgFps = avg; i.P1Fps = low; i.Pct[(int)Limit.Cpu] = cpu; i.Pct[(int)Limit.Gpu] = gpu; return i;
        }

        public static int Main()
        {
            // --- ler e gravar ---
            Dictionary<string, double> d = GfxTuner.Parse(0, Ue);
            Confere(d.Count == 11 && d["sg.ResolutionQuality"] == 100 && d["sg.ShadowQuality"] == 3, "Unreal: lê as 11 configurações");
            string u2 = GfxTuner.Apply(0, Ue, "sg.ShadowQuality", 2);
            Confere(u2.Contains("sg.ShadowQuality=2\r\n") && u2.Contains("bUseVSync=False") && u2.Length == Ue.Length, "Unreal: troca só a linha certa");
            string u3 = GfxTuner.Apply(0, Ue, "sg.ResolutionQuality", 90);
            Confere(u3.Contains("sg.ResolutionQuality=90.000000\r\n"), "Unreal: escala de resolução com casas decimais");
            Dictionary<string, double> g = GfxTuner.Parse(1, Gta);
            Confere(g.Count == 6 && g["LodScale"] == 1.0 && g["TextureQuality"] == 2, "GTA: lê as configurações do settings.xml");
            string g2 = GfxTuner.Apply(1, Gta, "LodScale", 0.75);
            Confere(g2.Contains("<LodScale value=\"0.750000\" />") && g2.Contains("<ShadowQuality value=\"3\" />"), "GTA: troca o valor mantendo o XML");

            // --- decisao ---
            string note; GfxState s = new GfxState();
            GfxChange c = GfxTuner.Plan(s, 0, d, 100, 70, 10, 80, 0, 0, 144, out note);
            Confere(c != null && c.Key == "sg.GlobalIlluminationQuality" && c.To == 2, "abaixo da meta, gargalo na placa: baixa iluminação global primeiro");
            s = new GfxState();
            c = GfxTuner.Plan(s, 0, d, 100, 70, 80, 10, 0, 0, 144, out note);
            Confere(c != null && c.Key == "sg.ViewDistanceQuality", "abaixo da meta, gargalo no processador: baixa distância de visão");
            s = new GfxState();
            c = GfxTuner.Plan(s, 0, d, 60, 55, 0, 10, 0, 90, 144, out note);
            Confere(c == null && note.Contains("V-Sync"), "preso no V-Sync: avisa em vez de mexer");
            s = new GfxState();
            c = GfxTuner.Plan(s, 0, d, 100, 40, 0, 80, 60, 0, 144, out note);
            Confere(c != null && c.Key == "sg.TextureQuality", "falta memória de vídeo: baixa texturas primeiro");
            s = new GfxState();
            c = GfxTuner.Plan(s, 0, d, 150, 70, 0, 80, 0, 0, 144, out note);
            Confere(c != null, "média boa mas 1% low abaixo de 60% da meta: também baixa");
            Dictionary<string, double> minimo = new Dictionary<string, double>(); minimo["sg.ShadowQuality"] = 0; minimo["sg.ResolutionQuality"] = 70;
            s = new GfxState();
            c = GfxTuner.Plan(s, 0, minimo, 50, 40, 0, 90, 0, 0, 144, out note);
            Confere(c == null && note.Contains("mínimo"), "tudo no mínimo (resolução no piso de 70%): não mexe e avisa");

            // subir de volta: so depois de 2 partidas com folga, na ordem inversa, ate o original
            s = new GfxState();
            Dictionary<string, double> cur = new Dictionary<string, double>(d);
            c = GfxTuner.Plan(s, 0, cur, 100, 70, 10, 80, 0, 0, 144, out note); cur[c.Key] = c.To;   // GI 3->2
            c = GfxTuner.Plan(s, 0, cur, 120, 80, 10, 80, 0, 0, 144, out note); cur[c.Key] = c.To;   // GI 2->1
            c = GfxTuner.Plan(s, 0, cur, 130, 90, 10, 80, 0, 0, 144, out note); string k3 = c.Key; cur[c.Key] = c.To;
            Confere(k3 == "sg.GlobalIlluminationQuality" && cur[k3] == 0, "continua baixando partida a partida enquanto não chega na meta");
            c = GfxTuner.Plan(s, 0, cur, 140, 100, 10, 80, 0, 0, 144, out note);
            Confere(c == null && note == "dentro da meta", "dentro da meta: não mexe");
            c = GfxTuner.Plan(s, 0, cur, 180, 120, 10, 80, 0, 0, 144, out note);
            Confere(c == null && s.Up == 1, "uma partida com folga: ainda espera");
            c = GfxTuner.Plan(s, 0, cur, 180, 120, 10, 80, 0, 0, 144, out note);
            Confere(c != null && c.Raise && c.Key == "sg.GlobalIlluminationQuality" && c.To == 1, "duas partidas com folga: sobe o último que baixou, um passo");
            cur[c.Key] = c.To;
            c = GfxTuner.Plan(s, 0, cur, 120, 90, 10, 80, 0, 0, 144, out note);
            Confere(c != null && c.Key == "sg.GlobalIlluminationQuality" && c.To == 0 && s.Locked.Contains(c.Key), "subir derrubou a meta: volta e trava esse ajuste");
            cur[c.Key] = c.To;
            GfxTuner.Plan(s, 0, cur, 180, 120, 10, 80, 0, 0, 144, out note);
            c = GfxTuner.Plan(s, 0, cur, 180, 120, 10, 80, 0, 0, 144, out note);
            Confere(c == null, "ajuste travado não sobe de novo");

            // --- ciclo completo com arquivo falso ---
            string pasta = Path.Combine(AppData.Combine(""), "jogo_falso"); Directory.CreateDirectory(pasta);
            GfxTarget t = new GfxTarget(); t.Kind = 0; t.Id = "ue:JogoFalsoXYZ"; t.Name = "Jogo falso"; t.File = Path.Combine(pasta, "GameUserSettings.ini");
            File.WriteAllText(t.File, Ue, new UTF8Encoding(false));
            GfxState st = GfxTuner.Load(t); st.On = true; st.Meta = 144; GfxTuner.Save(t, st);
            GfxTuner.Step(t, Partida(100, 70, 10, 80));
            Confere(GfxTuner.Read(t)["sg.GlobalIlluminationQuality"] == 2 && GfxTuner.HasBackup(t), "partida 1: gravou no arquivo e guardou o original");
            st = GfxTuner.Load(t);
            Confere(st.Hist.Count == 1 && st.Hist[0].Contains("Iluminação global Épico → Alto") && st.Hist[0].Contains("100 FPS"), "histórico: " + (st.Hist.Count > 0 ? st.Hist[0] : "(vazio)"));
            GfxTuner.Step(t, Partida(110, 80, 10, 80));
            Confere(GfxTuner.Read(t)["sg.GlobalIlluminationQuality"] == 1, "partida 2: mais um passo");
            // o jogo desfaz (nuvem): volta ao valor antigo duas vezes
            File.WriteAllText(t.File, Ue);
            GfxTuner.Step(t, Partida(110, 80, 10, 80));
            st = GfxTuner.Load(t);
            Confere(st.On && st.Revert == 1, "primeira vez que o jogo desfaz: recomeça a partir do arquivo");
            File.WriteAllText(t.File, Ue);
            GfxTuner.Step(t, Partida(110, 80, 10, 80));
            st = GfxTuner.Load(t);
            Confere(!st.On && st.Status.Contains("desfaz"), "segunda vez: desliga e avisa que o jogo não aceita");
            File.WriteAllText(t.File, GfxTuner.Apply(0, Ue, "sg.ShadowQuality", 0));
            string e = GfxTuner.RestoreOriginal(t);
            Confere(e == null && File.ReadAllText(t.File) == Ue && !GfxTuner.HasBackup(t), "voltar ao original restaura o arquivo de antes");

            // GTA tambem grava
            GfxTarget tg = new GfxTarget(); tg.Kind = 1; tg.Id = "gta:teste"; tg.Name = "GTA teste"; tg.File = Path.Combine(pasta, "settings.xml");
            File.WriteAllText(tg.File, Gta, new UTF8Encoding(false));
            st = GfxTuner.Load(tg); st.On = true; st.Meta = 60; GfxTuner.Save(tg, st);
            GfxTuner.Step(tg, Partida(40, 30, 80, 20));
            Confere(GfxTuner.Read(tg)["LodScale"] == 0.75, "GTA, gargalo no processador: distância de detalhes 100% → 75%");

            Confere(GfxTuner.Match(new List<GfxTarget> { t }, "Pal-Win64-Shipping", @"D:\Steam\steamapps\common\Palworld\JogoFalsoXYZ\Binaries\Win64\Pal-Win64-Shipping.exe") == t, "reconhece o jogo Unreal pelo caminho do .exe");
            Console.WriteLine("Taxa da tela: " + GfxTuner.ScreenHz() + " Hz");
            Console.WriteLine("Jogos encontrados neste PC:");
            foreach (GfxTarget x in GfxTuner.Find()) Console.WriteLine("   " + x.Name + "  " + x.File + "  (" + GfxTuner.Read(x).Count + " configurações)");

            Console.WriteLine(falhas == 0 ? "TUDO OK" : falhas + " FALHA(S)");
            return falhas == 0 ? 0 : 1;
        }
    }
}
