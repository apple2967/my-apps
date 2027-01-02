@echo off
cd /d "%~dp0"
set F=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
"%F%\csc.exe" /nologo /target:winexe /codepage:65001 /win32icon:app.ico /win32manifest:app.manifest /lib:"%F%\WPF","%F%" /r:PresentationFramework.dll,PresentationCore.dll,WindowsBase.dll,System.Xaml.dll /resource:app.ico,app.ico /resource:styles.xaml,styles.xaml /resource:main.xaml,main.xaml /resource:mini.xaml,mini.xaml /resource:fonts\Pretendard-Regular.ttf,Pretendard-Regular.ttf /resource:fonts\Pretendard-SemiBold.ttf,Pretendard-SemiBold.ttf /resource:fonts\Pretendard-Bold.ttf,Pretendard-Bold.ttf /out:StudyTimer.exe *.cs ..\공통\*.cs
pause
