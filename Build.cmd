@echo off
setlocal
pushd "%~dp0" || exit /b 1
set "compiler=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
"%compiler%" /nologo /target:exe /platform:x64 /r:System.Drawing.dll /out:IconGen.exe IconGen.cs
if errorlevel 1 goto failed
".\IconGen.exe"
if errorlevel 1 goto failed
"%compiler%" /nologo /codepage:65001 /optimize+ /target:winexe /platform:x64 /r:System.Management.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /resource:wifi.ico,wifi.ico /resource:idle.ico,idle.ico /win32icon:wifi.ico /win32manifest:TunHelper.manifest /out:CampusTunHelper.exe /r:Microsoft.CSharp.dll Network.cs Dashboard.cs Startup.cs
if errorlevel 1 goto failed
echo Built CampusTunHelper.exe
popd
exit /b 0
:failed
echo Build failed
popd
exit /b 1


