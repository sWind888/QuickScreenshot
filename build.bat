@echo off
rem ============================================
rem  QuickScreenshot build script
rem  Compile with built-in .NET Framework csc
rem  Auto-kill old instance and start new build
rem ============================================
setlocal
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
  echo [ERROR] csc.exe not found.
  pause
  exit /b 1
)

rem Kill old running instance first (avoid file lock and stale version)
taskkill /f /im QuickScreenshot.exe >nul 2>&1

"%CSC%" /nologo /target:winexe /optimize+ /out:QuickScreenshot.exe ^
  /win32icon:assets\app.ico ^
  /resource:assets\app.ico,QuickScreenshot.app.ico ^
  /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:Microsoft.CSharp.dll ^
  src\*.cs

if %errorlevel%==0 (
  echo.
  echo [OK] Build success: QuickScreenshot.exe
  start "" "%~dp0QuickScreenshot.exe"
  echo [OK] New version started.
) else (
  echo.
  echo [FAIL] Build failed.
)
pause
