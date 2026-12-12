@echo off
rem Compila o PC Monitor HUD com o csc.exe do .NET Framework 4 (C# 5), sem precisar do Visual Studio.
rem Uso: Compilar.bat [nopause]
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
set OUT=dist\BMonitorHUD
if exist dist rmdir /s /q dist
mkdir %OUT%\Driver
"%CSC%" /nologo /target:winexe /optimize+ /win32manifest:src\app.manifest /win32icon:src\app.ico /out:%OUT%\BMonitorHUD.exe ^
 /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Management.dll /lib:"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\WPF" /r:UIAutomationClient.dll /r:UIAutomationTypes.dll /r:WindowsBase.dll ^
 /r:lib\LibreHardwareMonitorLib.dll /r:lib\HidSharp.dll /r:lib\RAMSPDToolkit-NDD.dll /r:lib\DiskInfoToolkit.dll /r:lib\BlackSharp.Core.dll ^
 /r:lib\System.Memory.dll /r:lib\System.Buffers.dll /r:lib\System.Numerics.Vectors.dll /r:lib\System.Runtime.CompilerServices.Unsafe.dll ^
 /r:System.Web.Extensions.dll /r:System.Security.dll /r:System.IO.Compression.dll /r:System.ServiceProcess.dll /r:System.IO.Compression.FileSystem.dll /resource:src\phone.html,phone.html /resource:src\precos.txt,precos.txt /resource:src\phone-icon.png,phone-icon.png /resource:src\tutorial-pareamento.mp4,tutorial-pareamento.mp4 /resource:assets\fonts\Geist-Regular.ttf,Geist-Regular.ttf /resource:assets\fonts\Geist-Bold.ttf,Geist-Bold.ttf /resource:assets\fonts\GeistMono-Regular.ttf,GeistMono-Regular.ttf /resource:assets\fonts\GeistMono-Bold.ttf,GeistMono-Bold.ttf /resource:assets\fonts\Geist-SemiBold.ttf,Geist-SemiBold.ttf /resource:assets\fonts\GeistMono-SemiBold.ttf,GeistMono-SemiBold.ttf ^
 src\BMonitorHUD.cs src\Updater.cs src\Autostart.cs src\Theme.cs src\Services.cs src\Osd.cs src\UpdateDialog.cs src\ColorPicker.cs src\Installer.cs src\GamePicker.cs src\Diagnostics.cs src\Extras.cs src\Ferramentas.cs src\Avancado.cs src\Qr.cs src\Lang.cs src\Controle.cs src\Mesa.cs src\Deck.cs src\Presets.cs src\Obs.cs src\ObsClient.cs src\SysVol.cs src\LangData.cs src\Tutorial.cs src\Limpeza.cs src\Energia.cs src\Otimizar.cs src\Foco.cs src\Rede.cs src\Manutencao.cs src\ModoLeve.cs src\Detetive.cs src\Piloto.cs src\Escudo.cs src\Graficos.cs src\Consultor.cs src\Cockpit.cs src\Telemetria.cs src\Movimento.cs src\Checagens.cs src\Ganhos.cs src\Inicio.cs src\Rotinas.cs src\Regras.cs src\Segunda.cs src\DiscordBot.cs src\EstiloV2.cs src\JogosV2.cs src\PerfV2.cs src\WinV2.cs src\NetV2.cs src\SensV2.cs src\GenV2.cs src\AparV2.cs src\ExibV2.cs src\PhoneV2.cs
if errorlevel 1 goto fim
copy /y lib\*.dll %OUT%\ >nul
copy /y src\App.config %OUT%\BMonitorHUD.exe.config >nul
copy /y LICENCAS.txt %OUT%\ >nul
copy /y LEIA-ME.txt %OUT%\ >nul
if exist lib\PawnIO_setup.exe (
  copy /y lib\PawnIO_setup.exe %OUT%\Driver\ >nul
) else (
  echo AVISO: lib\PawnIO_setup.exe nao encontrado - o pacote sai sem o instalador do driver de sensores.
)
rem copia o programa pronto para a pasta principal (uso direto); se estiver aberto, a copia dos arquivos em uso e ignorada
xcopy /y /e /q "%OUT%\*" "." >nul 2>&1
echo Compilado em %OUT% e copiado para a pasta principal
:fim
if /i not "%~1"=="nopause" pause
