# The Forgotten Path — Jukebox

Petite application Windows autonome pour écouter les musiques du jeu (`assets/audio/music`),
voter pour chaque piste et laisser la bibliothèque se renouveler toute seule.

## Lancer

Double-cliquer sur **`jukebox.cmd`** à la racine du projet (ou `jukebox\jukebox.cmd`).

- Le script utilise l'installation **Python 3 globale** (`py -3` / `pythonw`) avec
  **pygame-ce** (lecture OGG/MP3/WAV) installé globalement :
  `py -m pip install pygame-ce`. Aucun environnement virtuel n'est créé par le projet ;
  si `pygame-ce` manque, le lanceur l'installe une fois dans le Python global.
- L'application s'ouvre ensuite directement (sans console, via `pythonw`).

## Utilisation

- **Liste des musiques** avec leur durée, la colonne ♥ (aimée) et la colonne 👎 (détestée).
- **Double-clic sur une musique** (ou bouton *Entrée*) : lecture immédiate dans l'application.
  Boutons **Pause / Reprendre**, **Arrêter** ; la piste suivante enchaîne toute seule à la fin.
- **♥ Cœur** : marque la musique comme aimée (re-cliquer pour retirer le vote).
- **👎 Pouce en bas** : marque la musique comme non aimée (re-cliquer pour retirer le vote).
- Les votes sont enregistrés dans `jukebox/votes.json` et **retrouvés au prochain lancement** :
  le ♥ ou le 👎 reste affiché à côté de la musique.

## À la fermeture

Quand on ferme la fenêtre du jukebox :

1. les musiques ayant un 👎 sont **supprimées** du dossier `assets/audio/music` ;
2. l'application **recherche en ligne** de nouvelles musiques libres **CC0** sur
   [OpenGameArt](https://opengameart.org) (filtre musique + licence CC0) : la recherche
   tourne dans un processus **d'arrière-plan détaché** qui continue après la fermeture de
   la fenêtre, privilégie les pistes **longues (≥ 70 s, packs/musiques plusieurs minutes)**
   et télécharge jusqu'à revenir à **~50 musiques** dans le dossier. Sa progression est
   écrite dans `assets/audio/music/jukebox_fetch.log` ;
3. la source, l'auteur et la licence de chaque musique téléchargée sont notés dans
   `assets/audio/music/jukebox_sources.json` ; les morceaux déjà téléchargés ne sont pas
   ré-téléchargés (liste des pages déjà vues dans ce fichier).

Une fenêtre de progression affiche ce qui est supprimé ; le bouton **Fermer le jukebox**
termine ensuite l'application. Si la recherche en ligne échoue (hors ligne), les
suppressions sont faites et le jukebox se ferme normalement.

## Fichiers

| Fichier | Rôle |
|---|---|
| `jukebox\jukebox.py` | interface tkinter, lecture pygame-ce, votes |
| `jukebox\music_fetcher.py` | recherche/téléchargement OpenGameArt CC0 (threads), estimation de durée |
| `jukebox\votes.json` | votes persistants (nom de fichier → `like` / `dislike`) |
| `jukebox.cmd` | lanceur Windows |

Les musiques elles-mêmes restent dans `assets/audio/music/` : ce sont celles que le jeu
joue (le `MusicPlayer` du jeu parcourt tous les `.ogg` du dossier ; les `.mp3`/`.wav`
ajoutés par le jukebox sont écoutables dans le jukebox — pour qu'ils soient aussi joués
en jeu, convertir en `.ogg`).

## Réglages pour les tests

Variables d'environnement (optionnelles) :

- `JUKEBOX_MUSIC_DIR` : dossier des musiques (par défaut `assets/audio/music` du projet) ;
- `JUKEBOX_VOTES_PATH` : fichier des votes (par défaut `jukebox/votes.json`) ;
- `JUKEBOX_NO_FETCH=1` : désactive la recherche en ligne à la fermeture (tests).
