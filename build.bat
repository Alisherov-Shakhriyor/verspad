@echo off
cd /d "%~dp0"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /optimize+ /out:Verspad.exe /codepage:65001 /win32icon:verspad.ico /resource:verspad.ico,verspad.ico /r:System.Management.dll Verspad.cs Gesture.cs Shapes.cs Overlay.cs Settings.cs
if errorlevel 1 (echo XATO) else (echo Tayyor: Verspad.exe)
pause
