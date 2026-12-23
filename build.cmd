@echo off
cd /d "%~dp0"
set FW=C:\Windows\Microsoft.NET\Framework64\v4.0.30319
set REFS=/r:"%FW%\WPF\UIAutomationClient.dll" /r:"%FW%\WPF\UIAutomationTypes.dll" /r:"%FW%\WPF\WindowsBase.dll"
"%FW%\csc.exe" /nologo /codepage:65001 /platform:x64 /optimize /target:winexe /main:GreekFix.Program /out:GreekFix.exe %REFS% GreekFix.cs || exit /b 1
if "%1"=="test" "%FW%\csc.exe" /nologo /codepage:65001 /platform:x64 /target:exe /main:GreekFix.Tests /out:Tests.exe %REFS% GreekFix.cs Tests.cs
