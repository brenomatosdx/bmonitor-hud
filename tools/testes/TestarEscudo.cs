using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

namespace PCMonitor
{
    // Escudo pre-partida em pasta portatil: so os avisos (nao pausa Windows Update nem OneDrive de verdade).
    public static class TestarEscudo
    {
        static int falhas;
        static void Confere(bool ok, string oque) { Console.WriteLine((ok ? "OK    " : "FALHOU ") + oque); if (!ok) falhas++; }

        public static int Main()
        {
            Prefs.Set("escudo", true); Prefs.Set("escudo_wu", false); Prefs.Set("escudo_od", false); Prefs.Set("escudo_ram", false); Prefs.Set("escudo_avisos", true);
            // 3 partidas antigas do jogo, cada uma com 2 engasgos culpando o explorer
            for (int i = 0; i < 3; i++)
            {
                SessionInfo s = new SessionInfo(); s.Name = "jogofalso"; s.Start = new DateTime(2026, 1, 1, 10, i, 0); s.Seconds = 120;
                List<string> rows = new List<string>(); for (int k = 0; k < 120; k++) rows.Add("100,30,90,50,60,65,30,2,0");
                SessionStore.Save(s, rows);
                StringBuilder b = new StringBuilder("# detetive 1\r\n");
                for (int k = 0; k < 2; k++) { StallEvent e = new StallEvent(); e.Sec = 30 + k * 40; e.Secs = 1; e.When = s.Start.AddSeconds(e.Sec); e.Kind = 0; e.FpsBefore = 100; e.FpsLow = 50; e.Cause = Detective.CProc; e.Proc = "explorer.exe"; e.ProcCpu = 20; b.Append(e.Serialize()).Append("\r\n"); }
                File.WriteAllText(Path.Combine(SessionStore.Folder(), s.Start.ToString("yyyyMMdd_HHmmss") + ".eventos.txt"), b.ToString(), Encoding.UTF8);
            }
            string proc; int n;
            Confere(Shield.Recurring("jogofalso", out proc, out n) && proc == "explorer" && n == 6, "culpado de sempre nas últimas partidas: " + proc + " (" + n + ")");
            Confere(!Shield.Recurring("outrojogo", out proc, out n), "outro jogo sem histórico não acusa ninguém");

            bool burn = true;
            for (int i = 0; i < 2; i++) { Thread t = new Thread(delegate() { while (burn) { double x = 0; for (int k = 0; k < 1000000; k++) x += Math.Sqrt(k); } }); t.IsBackground = true; t.Start(); }
            Sampler m = new Sampler(); m.CpuTemp = 90; m.GpuTemp = 60; m.RamPercent = 50;
            Shield.Begin(m, 999999, "jogofalso");
            for (int i = 0; i < 100 && Shield.LastSummary.Length == 0; i++) Thread.Sleep(100);
            burn = false;
            string r = Shield.LastSummary;
            Console.WriteLine("   " + r);
            Confere(r.StartsWith("Escudo: Atenção: "), "nada foi pausado (itens desligados), só avisos");
            Confere(r.Contains("processador já a 90 °C"), "avisa o processador quente");
            Confere(r.Contains("testeescudo.exe usando"), "aponta o programa pesando na CPU");
            Confere(r.Contains("explorer.exe causou 6 engasgos"), "aponta o culpado de sempre que está aberto");
            Confere(!File.Exists(AppData.Combine("escudo.txt")), "nada para soltar depois");
            Console.WriteLine(falhas == 0 ? "TUDO OK" : falhas + " FALHA(S)");
            return falhas == 0 ? 0 : 1;
        }
    }
}
