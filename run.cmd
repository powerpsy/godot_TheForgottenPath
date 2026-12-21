@echo off
setlocal
REM Lance le prototype en mode test : compile le C# puis ouvre le jeu avec Godot .NET.
REM Double-clic suffit. Pour compiler sans lancer : run.cmd --build-only

set "ROOT=%~dp0"
set "DOTNET=C:\Program Files\dotnet\dotnet.exe"
set "GODOT=%ROOT%tools\godot-mono\Godot_v4.8-stable_mono_win64\Godot_v4.8-stable_mono_win64.exe"
if not exist "%GODOT%" set "GODOT=%ROOT%..\tools\godot-mono\Godot_v4.8-stable_mono_win64\Godot_v4.8-stable_mono_win64.exe"

if not exist "%DOTNET%" (
    echo [run] .NET SDK introuvable : %DOTNET%
    pause
    exit /b 1
)
if not exist "%GODOT%" (
    echo [run] Godot .NET introuvable : %GODOT%
    pause
    exit /b 1
)

echo [run] Compilation du projet...
"%DOTNET%" build "%ROOT%ArannaLike.csproj" -nologo --verbosity quiet
if errorlevel 1 (
    echo [run] La compilation a echoue. Voir les erreurs ci-dessus.
    pause
    exit /b 1
)

if /i "%~1"=="--build-only" (
    echo [run] Compilation OK.
    exit /b 0
)

echo [run] Lancement du prototype (mode test)...
start "" "%GODOT%" --path "%ROOT%."
endlocal