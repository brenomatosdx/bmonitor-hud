#!/bin/bash
# Compila com o compilador Roslyn (o mesmo do Visual Studio) usando as referências do .NET Framework.
cd "$(dirname "$0")"
CSC=$(ls /usr/lib/dotnet/sdk/*/Roslyn/bincore/csc.dll | head -1)
R=/usr/lib/mono/4.5-api; F=$R/Facades; OUT=dist/BMonitorHUD
rm -rf dist; mkdir -p $OUT/Driver
REFS=""; for d in lib/*.dll; do REFS="$REFS -r:$d"; done
dotnet $CSC -nologo -target:winexe -optimize+ -langversion:5 -nostdlib -noconfig -warn:1 \
  -win32manifest:app.manifest -win32icon:app.ico -out:$OUT/BMonitorHUD.exe \
  -r:$R/mscorlib.dll -r:$R/System.dll -r:$R/System.Core.dll -r:$R/System.Drawing.dll -r:$R/System.Windows.Forms.dll -r:$R/System.Management.dll \
  -r:$F/System.Runtime.dll -r:$F/System.Collections.dll -r:$F/System.Threading.Tasks.dll \
  -r:$R/System.Web.Extensions.dll -r:$R/System.Security.dll -r:$R/System.IO.Compression.dll -r:$R/System.ServiceProcess.dll -r:$R/System.IO.Compression.FileSystem.dll -resource:src/phone.html,phone.html -resource:src/phone-icon.png,phone-icon.png \
  $REFS src/BMonitorHUD.cs src/Updater.cs src/Autostart.cs src/Theme.cs src/Services.cs src/Osd.cs src/UpdateDialog.cs src/ColorPicker.cs src/Installer.cs src/GamePicker.cs src/Diagnostics.cs src/Extras.cs src/Ferramentas.cs src/Avancado.cs src/Qr.cs src/Lang.cs src/Controle.cs src/Mesa.cs src/Deck.cs src/Presets.cs src/Obs.cs src/ObsClient.cs src/SysVol.cs src/LangData.cs 2>&1 | grep -v -E "warning (CS0162|CS0414)"
cp lib/*.dll $OUT/; cp src/App.config $OUT/BMonitorHUD.exe.config; cp lib/PawnIO_setup.exe $OUT/Driver/ 2>/dev/null; rm -f $OUT/PawnIO_setup.exe
ls -la $OUT $OUT/Driver
