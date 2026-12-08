using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace PCMonitor
{
    // Consultor de upgrade: tabela de pecas, reconhecimento das pecas e sugestoes em PCs simulados.
    public static class TestarConsultor
    {
        static int falhas;
        static void Confere(bool ok, string oque) { Console.WriteLine((ok ? "OK    " : "FALHOU ") + oque); if (!ok) falhas++; }

        static List<SessionInfo> Partidas(string jogo, double cpu, double gpu, double ram, double cap, int n)
        {
            List<SessionInfo> l = new List<SessionInfo>();
            for (int i = 0; i < n; i++) { SessionInfo s = new SessionInfo(); s.Name = jogo; s.Seconds = 1200; s.Pct[(int)Limit.Cpu] = cpu; s.Pct[(int)Limit.Gpu] = gpu; s.Pct[(int)Limit.Ram] = ram; s.Pct[(int)Limit.Cap] = cap; l.Add(s); }
            return l;
        }
        static UpPc Pc(List<UpPart> cat, string cpu, string gpu, int gb, int mods, int type)
        {
            UpPc p = new UpPc(); p.CpuName = cpu; p.GpuName = gpu; p.Cpu = UpgradeConsultant.Find(cat, "cpu", cpu); p.Gpu = UpgradeConsultant.Find(cat, "gpu", gpu); p.RamGb = gb; p.RamModules = mods; p.RamType = type; return p;
        }
        static void Mostra(List<UpOption> l, string note)
        {
            foreach (UpOption o in l) Console.WriteLine("      " + o.Title + " | " + UpgradeConsultant.Line(o) + " | " + (o.Price > 0 ? UpgradeConsultant.Money(o.Price) : "grátis") + " | " + o.PerK.ToString("0.0") + "%/R$1000");
            if (note.Length > 0) Console.WriteLine("      nota: " + note);
        }

        public static int Main()
        {
            string txt = File.ReadAllText(Path.Combine(Environment.GetEnvironmentVariable("RAIZ"), "src\\precos.txt"), Encoding.UTF8);
            List<UpPart> cat = UpgradeConsultant.Parse(txt);
            int g = 0, c = 0, k = 0, r = 0; foreach (UpPart p in cat) { if (p.Kind == "gpu") g++; else if (p.Kind == "cpu") c++; else if (p.Kind == "kit") k++; else if (p.Kind == "ram") r++; }
            Confere(g >= 60 && c >= 50 && k == 3 && r == 4 && UpgradeConsultant.DataDate(txt).Length == 10, "tabela: " + g + " placas, " + c + " processadores, " + k + " conjuntos, " + r + " memórias, data " + UpgradeConsultant.DataDate(txt));

            string[,] nomes = {
                { "gpu", "NVIDIA GeForce RTX 4060 Ti", "RTX 4060 Ti" }, { "gpu", "NVIDIA GeForce RTX 4060", "RTX 4060" }, { "gpu", "AMD Radeon RX 6600 XT", "RX 6600 XT" },
                { "gpu", "AMD Radeon(TM) RX 9070 XT", "RX 9070 XT" }, { "gpu", "Intel(R) Arc(TM) B580 Graphics", "Arc B580" }, { "gpu", "NVIDIA GeForce GTX 1660 SUPER", "GTX 1660 Super" },
                { "cpu", "AMD Ryzen 7 9800X3D 8-Core Processor", "Ryzen 7 9800X3D" }, { "cpu", "AMD Ryzen 5 5600X 6-Core Processor", "Ryzen 5 5600X" }, { "cpu", "AMD Ryzen 5 5600 6-Core Processor", "Ryzen 5 5600" },
                { "cpu", "Intel(R) Core(TM) i5-12400 CPU @ 2.50GHz", "i5-12400F" }, { "cpu", "Intel(R) Core(TM) i5-9400F CPU @ 2.90GHz", "i5-9400F" }, { "cpu", "Intel(R) Core(TM) Ultra 7 265K", "Core Ultra 7 265K" } };
            for (int i = 0; i < nomes.GetLength(0); i++)
            {
                UpPart p = UpgradeConsultant.Find(cat, nomes[i, 0], nomes[i, 1]);
                Confere(p != null && p.Name == nomes[i, 2], "reconhece \"" + nomes[i, 1] + "\" como " + (p == null ? "(nada)" : p.Name));
            }
            Confere(UpgradeConsultant.Find(cat, "gpu", "AMD Radeon(TM) Graphics") == null, "vídeo integrado genérico não é confundido com placa");

            Confere(Math.Abs(UpgradeConsultant.Gain(1, 1.5) - 0.5) < 1e-9 && UpgradeConsultant.Gain(0, 2) == 0 && Math.Abs(UpgradeConsultant.Gain(0.5, 2) - 1 / 0.75 + 1) < 1e-9, "conta do ganho: só a parte limitada pela peça acelera");

            string note;
            // 1) GTX 1060 + Ryzen 5 3600, placa limitando 80%
            List<UpOption> l = UpgradeConsultant.Advise(cat, Pc(cat, "AMD Ryzen 5 3600", "NVIDIA GeForce GTX 1060 6GB", 16, 2, 4), Partidas("Palworld", 5, 80, 0, 0, 5), out note);
            Console.WriteLine("   PC 1 (GTX 1060, placa limita 80%):"); Mostra(l, note);
            Confere(l.Count > 0 && l[0].Title.StartsWith("Placa de vídeo") && l[0].Gain > 0.5, "placa limitando: a melhor compra é uma placa de vídeo, com ganho grande");
            UpOption cpu1 = l.Find(delegate(UpOption o) { return o.Title.StartsWith("Processador"); });
            Confere(cpu1 == null || cpu1.Gain < 0.06, "processador quase não muda nada quando ele limitou só 5%");

            // 2) i5-9400F (plataforma sem processador novo a venda), processador limitando 70%
            l = UpgradeConsultant.Advise(cat, Pc(cat, "Intel(R) Core(TM) i5-9400F CPU", "NVIDIA GeForce RTX 3070", 16, 2, 4), Partidas("Delta Force", 70, 15, 0, 0, 5), out note);
            Console.WriteLine("   PC 2 (i5-9400F, processador limita 70%):"); Mostra(l, note);
            Confere(l.Count > 0 && l[0].Title.Contains("placa-mãe"), "processador antigo: sugere o conjunto processador + placa-mãe + memória");
            Confere(l.Find(delegate(UpOption o) { return o.Title.StartsWith("Processador "); }) == null, "não sugere processador que não encaixa na placa-mãe");

            // 3) este PC: 9800X3D + 4060 Ti, placa limitando 60%
            l = UpgradeConsultant.Advise(cat, Pc(cat, "AMD Ryzen 7 9800X3D 8-Core Processor", "NVIDIA GeForce RTX 4060 Ti", 32, 2, 5), Partidas("Palworld", 10, 60, 0, 0, 4), out note);
            Console.WriteLine("   PC 3 (9800X3D + 4060 Ti, placa limita 60%):"); Mostra(l, note);
            Confere(l.Count > 0 && l.TrueForAll(delegate(UpOption o) { return !o.Title.StartsWith("Processador"); }), "já tem o processador mais rápido: só sugere placas");

            // 4) um pente so + XMP desligado + limite de FPS
            UpPc p4 = Pc(cat, "AMD Ryzen 5 5600 6-Core Processor", "AMD Radeon RX 6600", 8, 1, 4); p4.XmpOff = true;
            l = UpgradeConsultant.Advise(cat, p4, Partidas("CS2", 50, 20, 10, 30, 5), out note);
            Console.WriteLine("   PC 4 (um pente, XMP desligado, FPS limitado 30%):"); Mostra(l, note);
            Confere(l.Count > 0 && l[0].Title.Contains("XMP") && l[0].Free, "o que é de graça vem primeiro (XMP)");
            Confere(l.Exists(delegate(UpOption o) { return o.Title.Contains("limite de FPS"); }), "avisa do limite de FPS");
            UpOption dual = l.Find(delegate(UpOption o) { return o.Title.Contains("dois canais"); });
            Confere(dual != null && dual.Price == 130 && dual.Search.Contains("ddr4 8gb"), "segundo pente igual ao atual (8 GB DDR4, R$ 130)");

            // 5) peca desconhecida
            l = UpgradeConsultant.Advise(cat, Pc(cat, "Processador Misterioso", "Placa Misteriosa", 16, 2, 4), Partidas("Jogo", 40, 40, 0, 0, 3), out note);
            Confere(note.Contains("placa de vídeo") && note.Contains("processador"), "peças fora da tabela: explica por que não sugere");

            UpPc real = UpgradeConsultant.ReadPc(cat);
            Console.WriteLine("Este PC: " + real.CpuName + " -> " + (real.Cpu != null ? real.Cpu.Name : "?") + " | " + real.GpuName + " -> " + (real.Gpu != null ? real.Gpu.Name : "?") + " | " + real.RamGb + " GB DDR" + real.RamType + " em " + real.RamModules + " pente(s), XMP desligado: " + real.XmpOff);
            Confere(real.Cpu != null && real.Gpu != null && real.RamGb > 0, "lê as peças deste PC");

            Console.WriteLine(falhas == 0 ? "TUDO OK" : falhas + " FALHA(S)");
            return falhas == 0 ? 0 : 1;
        }
    }
}
