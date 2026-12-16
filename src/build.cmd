@echo off
cd /d "%~dp0"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /optimize+ /r:Accessibility.dll /win32icon:app.ico /resource:icon.png,icon.png /resource:heart.png,heart.png /resource:help.png,help.png /resource:close.png,close.png /resource:minimize.png,minimize.png /resource:Raccoon.svg,Raccoon.svg /out:AKU1.exe AKU15.cs Panel15.cs
exit /b %errorlevel%




