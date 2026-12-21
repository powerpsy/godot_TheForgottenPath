@echo off
setlocal
REM Ouvre l'outil de reglage des animations (fenetre independante du jeu).
set "ROOT=%~dp0"
set "DOTNET=C:\Program Files\dotnet\dotnet.exe"
set "GODOT=%ROOT%tools\godot-mono\Godot_v4.8-stable_mono_win64\Godot_v4.8-stable_mono_win64.exe"
if not exist "%GODOT%" set "GODOT=%ROOT%..\tools\godot-mono\Godot_v4.8-stable_mono_win64\Godot_v4.8-stable_mono_win64.exe"
"%DOTNET%" build "%ROOT%ArannaLike.csproj" -nologo --verbosity quiet
if errorlevel 1 (
    echo [tuner] La compilation a echoue.
    pause
    exit /b 1
)
start "" "%GODOT%" --path "%ROOT%." res://scenes/AnimationTuner.tscn
endlocal
