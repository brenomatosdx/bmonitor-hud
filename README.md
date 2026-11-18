# PC Monitor HUD

Monitor de desempenho do PC (CPU, GPU AMD/NVIDIA/Intel, RAM, rede, FPS) com overlay para jogos,
Modo Gamer, limpeza de RAM e atalhos de teclado. C# / .NET Framework 4.x (Windows).

- Codigo: `src/PCMonitorHUD.cs`
- Build: `build.sh` (Roslyn + referencias do .NET Framework) ou `Compilar.bat` (Windows, nao testado)
- Componentes de terceiros: ver `LICENCAS.txt`. Coloque `PawnIO_setup.exe` (de
  https://github.com/namazso/PawnIO.Setup/releases) em `lib/` antes de compilar.
- Proximo passo planejado: atualizacao automatica via GitHub Releases (`version.json` + zip com SHA-256).
