#!/bin/bash
# Compila com o compilador Roslyn (o mesmo do Visual Studio) usando as referências do .NET Framework.
cd "$(dirname "$0")"
CSC=$(ls /usr/lib/dotnet/sdk/*/Roslyn/bincore/csc.dll | head -1)
R=/usr/lib/mono/4.5-api; F=$R/Facades; OUT=dist/PCMonitorHUD
rm -rf dist; mkdir -p $OUT/Driver
REFS=""; for d in lib/*.dll; do REFS="$REFS -r:$d"; done
dotnet $CSC -nologo -target:winexe -optimize+ -langversion:5 -nostdlib -noconfig -warn:1 \
  -win32manifest:app.manifest -win32icon:app.ico -out:$OUT/PCMonitorHUD.exe \
  -r:$R/mscorlib.dll -r:$R/System.dll -r:$R/System.Core.dll -r:$R/System.Drawing.dll -r:$R/System.Windows.Forms.dll -r:$R/System.Management.dll \
  -r:$F/System.Runtime.dll -r:$F/System.Collections.dll -r:$F/System.Threading.Tasks.dll \
  $REFS PCMonitorHUD.cs 2>&1 | grep -v -E "warning (CS0162|CS0414)"
cp lib/*.dll $OUT/; cp PCMonitorHUD.exe.config $OUT/; cp lib/PawnIO_setup.exe $OUT/Driver/ 2>/dev/null; rm -f $OUT/PawnIO_setup.exe
ls -la $OUT $OUT/Driver
