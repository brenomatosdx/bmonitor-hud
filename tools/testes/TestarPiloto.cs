using System;
using System.Collections.Generic;

namespace PCMonitor
{
    // Partidas simuladas para o Piloto automatico: trechos de 90 s alternando o ajuste, com ruido e variacao lenta da partida.
    // Confere se ele mantem um ajuste que ajuda de verdade e desfaz um que nao faz diferenca.
    public static class TestarPiloto
    {
        static int falhas;
        static void Confere(bool ok, string oque) { Console.WriteLine((ok ? "OK    " : "FALHOU ") + oque); if (!ok) falhas++; }

        // devolve 1 mantido, 2 desfeito, 0 sem decisao; n = medicoes usadas
        static int Simula(Random r, double ganhoLow, double ganhoAvg, double ruido, out int n)
        {
            List<double> low = new List<double>(), avg = new List<double>();
            List<double> bl = new List<double>(), ba = new List<double>(); List<bool> st = new List<bool>();
            bool on = r.Next(2) == 0; double cena = 0;
            for (int b = 0; b < 200; b++)
            {
                if (b % 12 == 0) { bl.Clear(); ba.Clear(); st.Clear(); cena = r.NextDouble() * 0.4 - 0.2; }   // partida nova: outro mapa
                cena += (r.NextDouble() - 0.5) * 0.04;                                                         // a partida muda devagar
                double fl = 80 * (1 + cena) * (1 + (on ? ganhoLow : 0)) * (1 + Gauss(r) * ruido);
                double fa = 140 * (1 + cena) * (1 + (on ? ganhoAvg : 0)) * (1 + Gauss(r) * ruido / 3);
                bl.Add(fl); ba.Add(fa); st.Add(on);
                int k = st.Count;
                if (k >= 3 && k % 2 == 1)
                {
                    low.Add(AutoPilot.MiddleDiff(bl[k - 3], bl[k - 2], bl[k - 1], st[k - 2]));
                    avg.Add(AutoPilot.MiddleDiff(ba[k - 3], ba[k - 2], ba[k - 1], st[k - 2]));
                    double gl, ga; int d = AutoPilot.Decide(low, avg, out gl, out ga);
                    if (d != 0) { n = low.Count; return d; }
                }
                on = !on;
            }
            n = low.Count; return 0;
        }
        static double Gauss(Random r) { double u = 1 - r.NextDouble(), v = r.NextDouble(); return Math.Sqrt(-2 * Math.Log(u)) * Math.Cos(2 * Math.PI * v); }

        static void Rodada(string nome, double gl, double ga, double ruido, int querido, double minimo)
        {
            Random r = new Random(1234); int certos = 0, total = 400; long soma = 0;
            for (int i = 0; i < total; i++) { int n; int d = Simula(r, gl, ga, ruido, out n); if (d == querido) certos++; soma += n; }
            double taxa = certos * 100.0 / total;
            Confere(taxa >= minimo, nome + ": " + taxa.ToString("0") + "% certo (mínimo " + minimo + "%), média de " + (soma / total) + " medições");
        }

        public static int Main()
        {
            Rodada("ajuste que dá +10% no 1% low e +3% na média é mantido", 0.10, 0.03, 0.06, 1, 85);
            Rodada("ajuste que dá +6% na média é mantido", 0.0, 0.06, 0.06, 1, 85);
            Rodada("ajuste que não muda nada é desfeito", 0.0, 0.0, 0.06, 2, 90);
            Rodada("ajuste que piora 8% é desfeito", -0.08, -0.03, 0.06, 2, 99);
            Rodada("ajuste sem efeito com 1% low muito instável é desfeito", 0.0, 0.0, 0.15, 2, 85);
            PilotLever p = new PilotLever(); p.Game = "jogo"; p.Lever = 2; p.Status = 1; p.GainLow = 0.071; p.GainAvg = 0.02; p.Low.Add(0.05); p.Low.Add(-0.01); p.Avg.Add(0.02);
            PilotLever q = PilotLever.Parse(p.Serialize());
            Confere(q != null && q.Lever == 2 && q.Status == 1 && Math.Abs(q.GainLow - 0.071) < 1e-6 && q.Low.Count == 2 && q.Avg.Count == 1, "grava e lê de volta o resultado");
            Console.WriteLine(falhas == 0 ? "TUDO OK" : falhas + " FALHA(S)");
            return falhas == 0 ? 0 : 1;
        }
    }
}
