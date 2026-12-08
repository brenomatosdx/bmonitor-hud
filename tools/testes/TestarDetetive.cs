using System;
using System.Collections.Generic;
using System.Threading;

namespace PCMonitor
{
    // Partida simulada para o Detetive de engasgos: confere se cada queda recebe a causa certa.
    public static class TestarDetetive
    {
        static volatile bool burn;
        static int falhas;

        static void Confere(bool ok, string oque) { Console.WriteLine((ok ? "OK    " : "FALHOU ") + oque); if (!ok) falhas++; }

        public static int Main()
        {
            for (int i = 0; i < 3; i++) { Thread t = new Thread(delegate() { while (true) { if (burn) { double x = 0; for (int k = 0; k < 2000000; k++) x += Math.Sqrt(k); } else Thread.Sleep(5); } }); t.IsBackground = true; t.Start(); }
            Sampler m = new Sampler();
            m.GamePid = 999999; m.GameName = "jogofalso"; m.RamPercent = 50; m.CpuTemp = 60; m.GpuTemp = 65; m.PingMs = 30;
            Detective.Begin();
            for (int sec = 0; sec < 60; sec++)
            {
                m.Fps = 120; m.StutterWorstMs = 0; m.PingMs = 30; m.GpuTemp = 65;
                burn = sec >= 19 && sec <= 22;
                if (sec >= 20 && sec <= 22) m.Fps = 50;            // queda com um programa pesando na CPU
                if (sec == 40) { m.Fps = 118; m.StutterWorstMs = 250; }   // travada sem culpado
                if (sec == 50 || sec == 51) m.PingMs = 220;         // pico de ping
                if (sec == 56) { m.Fps = 40; m.GpuTemp = 91; }      // queda por calor
                Thread.Sleep(sec >= 18 && sec <= 23 ? 600 : 120);
                Detective.Tick(m, sec, Limit.None, m.GameName);
            }
            Detective.End("20990101_000000.csv");
            SessionInfo s = new SessionInfo(); s.File = "20990101_000000.csv"; s.Start = DateTime.Now; s.Name = "jogofalso";
            List<StallEvent> ev = Detective.Load(s);
            Confere(ev != null, "arquivo de eventos gravado e lido de volta");
            if (ev == null) return 1;
            foreach (StallEvent e in ev) Console.WriteLine("   " + (e.Sec / 60) + ":" + (e.Sec % 60).ToString("00") + "  " + Detective.KindText(e) + "  |  " + Detective.CauseText(e));
            Confere(ev.Count == 4, "4 engasgos (queda, travada, ping, calor); achou " + ev.Count);
            StallEvent a = ev.Find(delegate(StallEvent e) { return e.Sec == 20; });
            Confere(a != null && a.Kind == 0 && a.Secs == 3, "queda de FPS no segundo 20 durando 3 s");
            Confere(a != null && a.Cause == Detective.CProc && a.Proc.ToLowerInvariant().Contains("testedetetive"), "culpado da queda = o programa que pesou na CPU (" + (a == null ? "-" : a.Proc) + ")");
            StallEvent b = ev.Find(delegate(StallEvent e) { return e.Sec == 40; });
            Confere(b != null && b.Kind == 1 && b.WorstMs == 250, "travada de 250 ms no segundo 40");
            StallEvent c = ev.Find(delegate(StallEvent e) { return e.Sec == 50; });
            Confere(c != null && c.Kind == 2 && c.Cause == Detective.CNet && c.Secs == 2, "pico de ping no segundo 50, causa conexao");
            StallEvent d = ev.Find(delegate(StallEvent e) { return e.Sec == 56; });
            Confere(d != null && d.Cause == Detective.CHeat && d.Temp == 91, "queda no segundo 56 por calor (91 C)");
            Console.WriteLine("Resumo: " + Detective.Summary(ev));
            Console.WriteLine(falhas == 0 ? "TUDO OK" : falhas + " FALHA(S)");
            return falhas == 0 ? 0 : 1;
        }
    }
}
