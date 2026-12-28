@echo off
setlocal
REM The Forgotten Path - Jukebox (bibliotheque musicale du jeu)
REM Premier lancement : cree un environnement Python local (jukebox\.venv) et installe pygame-ce (lecture OGG/MP3).
set "HERE=%~dp0"
set "VENV=%HERE%.venv"
if not exist "%VENV%\Scripts\python.exe" (
    echo [jukebox] Premier lancement : creation de l'environnement Python...
    py -3 -m venv "%VENV%"
    if errorlevel 1 (
        echo [jukebox] Python 3 introuvable. Installez Python 3 depuis https://www.python.org/downloads/
        pause
        exit /b 1
    )
    "%VENV%\Scripts\python.exe" -m pip install --quiet --disable-pip-version-check pygame-ce
    if errorlevel 1 (
        echo [jukebox] Installation de pygame-ce impossible (verifiez la connexion Internet).
        pause
        exit /b 1
    )
)
REM -B : pas de fichiers __pycache__ dans le depot.
start "" "%VENV%\Scripts\python.exe" -B "%HERE%jukebox.py"
endlocal
