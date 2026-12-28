@echo off
setlocal
REM The Forgotten Path - Jukebox (music library of the game).
REM Runs with the GLOBAL Python 3 install (py -3 / pythonw) and the global pygame-ce
REM package (pip install pygame-ce). No virtual environment is created by the project.
set "HERE=%~dp0"
py -3 -c "import pygame" >nul 2>nul
if errorlevel 1 (
    echo [jukebox] Installing pygame-ce ^(OGG/MP3 playback^) in the global Python...
    py -3 -m pip install --quiet --disable-pip-version-check pygame-ce
    if errorlevel 1 (
        echo [jukebox] Could not install pygame-ce. Check Python 3 and the Internet connection.
        pause
        exit /b 1
    )
)
REM pythonw = no console window; -B = no __pycache__ files in the repository.
start "" pythonw -B "%HERE%jukebox.py"
endlocal
