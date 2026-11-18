@echo off
rem Compila o PC Monitor HUD (nao testado no Windows - o pacote ja vem compilado).
rem Se der erro CS0012 (System.Runtime), compile pelo "Developer Command Prompt for Visual Studio".
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
set OUT=PCMonitorHUD
if not exist %OUT%\Driver mkdir %OUT%\Driver
"%CSC%" /target:winexe /optimize+ /win32manifest:app.manifest /win32icon:app.ico /out:%OUT%\PCMonitorHUD.exe ^
 /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Management.dll ^
 /r:lib\LibreHardwareMonitorLib.dll /r:lib\HidSharp.dll /r:lib\RAMSPDToolkit-NDD.dll /r:lib\DiskInfoToolkit.dll /r:lib\BlackSharp.Core.dll ^
 /r:lib\System.Memory.dll /r:lib\System.Buffers.dll /r:lib\System.Numerics.Vectors.dll /r:lib\System.Runtime.CompilerServices.Unsafe.dll ^
 PCMonitorHUD.cs
copy /y lib\*.dll %OUT%\ >nul
del /q %OUT%\PawnIO_setup.exe 2>nul
copy /y PCMonitorHUD.exe.config %OUT%\ >nul
copy /y lib\PawnIO_setup.exe %OUT%\Driver\ >nul
copy /y LICENCAS.txt %OUT%\ >nul
pause
