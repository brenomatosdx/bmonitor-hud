# BMonitor HUD

**Monitor de desempenho para jogos no Windows**, com barra sobre a tela, diagnóstico do que limita o seu FPS e ferramentas para melhorar o desempenho. Criado por **Breno Matos**.

> English: a Windows performance monitor and game overlay (FPS, CPU/GPU/RAM, temperatures, ping) that tells you what is limiting your frame rate and helps you fix it. The interface is available in Portuguese, English and Spanish.

<p align="center"><img src="docs/img/hud-completo.png" alt="HUD completo" width="260"></p>

## O que ele faz

**Acompanha**
- FPS (média e 1% low), CPU, GPU, RAM, VRAM, temperaturas, consumo em watts, rede e ping até o servidor do jogo.
- Uma **barra fina no topo da tela** que não atrapalha o jogo (e o HUD completo quando você quiser ver tudo).
- Funciona com placas **NVIDIA, AMD e Intel**.

**Diagnostica**
- Diz **o que está limitando o desempenho agora**: CPU (ou um único núcleo), GPU, RAM, memória de vídeo, temperatura, ou FPS preso em V-Sync/limitador.
- **Grava cada partida** sozinho: gráfico de FPS, travadas, temperaturas e o gargalo de cada momento.
- **Compara** duas partidas (por exemplo, com e sem o Modo Gamer) e dá **recomendações por jogo**.
- **Alertas discretos** durante o jogo: calor, memória cheia, ping alto, queda de FPS e travadas.
- **Resumo da semana ou do mês**: quanto você jogou, em quais jogos e o que mais limitou.

**Ajuda a melhorar**
- **Modo Gamer**: plano de energia, ventoinhas, limpeza de RAM e prioridade dos programas em segundo plano, tudo revertido ao desligar.
- **Correções rápidas** com um clique e botão Desfazer (Modo de Jogo do Windows, gravação em segundo plano, plano de energia, programas de inicialização).
- **Diagnóstico de rede**: mostra se o problema está no Wi-Fi, no roteador, no provedor, no DNS ou no servidor do jogo.
- **Modo benchmark** e **teste de estabilidade da CPU** (temperatura e clock sob carga).
- **Checagem de saúde** para jogos e perfis por jogo.

## Capturas de tela

| Relatório de uma partida (exportável como imagem) | Modo benchmark |
|---|---|
| <img src="docs/img/relatorio-partida.png" alt="Relatório de partida" width="440"> | <img src="docs/img/benchmark.png" alt="Modo benchmark" width="330"> |

| Teste de estabilidade da CPU |
|---|
| <img src="docs/img/teste-estabilidade.png" alt="Teste de estabilidade" width="420"> |

## Instalação

1. Baixe o **`BMonitorHUD-Setup-<versão>.exe`** na página de [Releases](../../releases/latest) e execute. Ele instala em *Arquivos de Programas* e cria os atalhos.
   - Se preferir, baixe o `.zip`, extraia e execute o `BMonitorHUD.exe` (o programa oferece instalar na primeira abertura).
2. O Windows pode mostrar o aviso **"editor desconhecido"**, porque o programa ainda não é assinado digitalmente. Clique em **Mais informações → Executar assim mesmo**.
3. O programa abre sempre como **Administrador** (o Windows pede a confirmação), porque o **FPS** e o **ping do jogo** usam eventos do Windows que exigem isso. A **temperatura da CPU** precisa também do driver de sensores PawnIO, que o próprio programa instala se você aceitar. Com a opção "Iniciar com o Windows", ele abre sozinho sem pedir confirmação a cada vez.

**Requisitos:** Windows 10 ou 11 (64 bits). O .NET Framework 4.x já vem com o Windows.

## Privacidade

- Todos os dados (partidas, relatórios, benchmarks) ficam **no seu computador**, em `%APPDATA%\BMonitorHUD`.
- O programa só acessa a internet para **verificar atualizações no GitHub** (desligável) e para medir o ping/diagnóstico de rede.
- O relatório de suporte (**Estado do programa → Copiar relatório de suporte**) oculta endereços de rede e o seu nome de usuário, e só é copiado para a área de transferência se você pedir.

## Anti-cheat

O programa **não injeta nada nos jogos** e não lê a memória deles: o FPS vem dos eventos do próprio Windows. O driver de sensores é opcional, e há um **modo compatível com anti-cheat** que o desinstala e desliga a leitura avançada, para jogos com anti-cheat rígido.

## Idiomas

Português, English e Español (Configurações → Geral → Idioma). Por padrão usa o idioma do Windows. As traduções podem ter erros: sugestões são bem-vindas.

---

## Para desenvolvedores

C# / .NET Framework 4.x (Windows).

- Código: `src/BMonitorHUD.cs` (app), `src/Diagnostics.cs` (diagnóstico e relatórios), `src/Ferramentas.cs` (correções rápidas, rede, benchmark, resumo), `src/Extras.cs`, `src/Updater.cs` (atualização automática)
- Idiomas: textos escritos como `Lang.T("português")`; as traduções ficam em `src/lang/*.txt` (veja `tools/SincronizarIdiomas.ps1`, `tools/GerarIdiomas.ps1` e `tools/ConferirIdiomas.ps1`)
- Build: `Compilar.bat` (Windows, usa o csc.exe do .NET Framework; saída em `dist\BMonitorHUD`) ou `build.sh` (Roslyn)
- Componentes de terceiros: ver `LICENCAS.txt`. Coloque `PawnIO_setup.exe` (de
  https://github.com/namazso/PawnIO.Setup/releases) em `lib/` antes de compilar.

### Atualização automática (GitHub Releases)

1. Em `src/Updater.cs`, troque `Repo = "OWNER/REPO"` pelo seu repositório (até lá a função fica desativada).
2. Suba a versão em passos pequenos: `powershell -ExecutionPolicy Bypass -File tools\SubirVersao.ps1` (2.7.1 → ... → 2.9.9 → 3.0.0). Use `-Mostrar` para só ver a próxima.
3. Escreva as novidades em `tools\notas\<versão>.txt` e rode `powershell -ExecutionPolicy Bypass -File tools\Empacotar.ps1`: gera em `dist\release` o `BMonitorHUD-<versão>.zip`, o `version.json` (`{version, file, sha256, notes}`) e o `BMonitorHUD-Setup-<versão>.exe`.
4. Crie um release com a tag `v<versão>` (não pré-release) e anexe os três arquivos.

No app: ao iniciar (desligável) e em "Verificar atualizações..." na bandeja, ele lê `releases/latest/download/version.json`, baixa o zip, confere o SHA-256 e só então fecha, copia os arquivos por cima (sem tocar em `.ini`/`.log`) e reabre. Hash diferente = atualização descartada.
