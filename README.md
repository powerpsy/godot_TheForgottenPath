# Aranna-like — action-RPG original (nom de travail)

Squelette de jeu **original** inspiré du genre action-RPG à groupe (caméra haute, combat
temps réel automatique, compagnons qui suivent). Aucun asset, texte, monstre ou lieu de
Aucun contenu d'un autre jeu n'est utilisé ni copié : tout le contenu du jeu est défini dans `data/content.json`
et doit rester… original.

État actuel : **squelette M0** — boucle jouable (déplacement caméra-relative, caméra orbitale,
ciblage, combat, XP, compagnon qui suit, HUD), architecture ECS testée.

## Exigences

- Godot **4.8 .NET (mono)**, installé dans `S:\Deepseek\tools\godot-mono` — voir
  [tools/GODOT_SETUP.md](tools/GODOT_SETUP.md). L'édition standard ne charge pas le C#.
- .NET SDK **11** (installé dans `C:\Program Files\dotnet`). Le projet et les tests ciblent `net11.0`.

## Lancer

```powershell
cd S:\Deepseek\godot_TheForgottenPath
& 'C:\Program Files\dotnet\dotnet.exe' build ArannaLike.csproj -nologo
S:\Deepseek\tools\godot-mono\Godot_v4.8-stable_mono_win64\Godot_v4.8-stable_mono_win64_console.exe --path .
& 'C:\Program Files\dotnet\dotnet.exe' run --project S:\Deepseek\tests\Core.Tests\Core.Tests.csproj --nologo  # 34 tests du cœur (sans Godot)
```

Puis ouvrir le projet avec l'éditeur Godot .NET et F5.

```powershell
& "<Godot mono>\Godot_v4.7.2-stable_mono_win64.exe" --path S:\Deepseek\godot_TheForgottenPath
```

Smoke test headless (vérifie contenu + simulation sans rendu) :

```powershell
& "<Godot mono>\...mono_win64.exe" --headless --path . res://scenes/SmokeTest.tscn
```

## Touches

| Action | Touche |
|---|---|
| Déplacer (relatif à la caméra) | ZQSD / WASD / flèches |
| Tourner la caméra | Q / E |
| Zoom | +/- et molette |
| Relancer la partie | R |

Le joueur cible automatiquement l'ennemi le plus proche ; 3 compagnons suivent en formation et
se battent. Les vagues s'enchaînent quand l'arène est nettoyée (vague 1 : 3 crawlers, puis de
plus en plus, avec des brutes à partir de la 2). Mort = R pour recommencer.

## Prototype actuel

- Arène construite avec des modèles CC0 Kenney (murs, colonnes, statues, arbres, bannières).
- Personnages animés (idle / walk / attack / die) : chevalier, 3 compagnons, zombies et raiders.
- Vagues successives, XP, niveaux, barre de vie, flash de coup, HUD, caméra orbitale.
- Assets : [assets/CREDITS.md](assets/CREDITS.md) (tout CC0).

## Structure

```
godot_TheForgottenPath/
  project.godot, ArannaLike.csproj, ArannaLike.sln
  scenes/Main.tscn              scène jouable (Main.cs)
  scenes/SmokeTest.tscn         test headless
  scripts/Core/                 gameplay pur C# : ECS, systèmes, contenu, RNG (sans Godot)
  scripts/Game/                 couche Godot : Main, GameSession, EntityVisual, CameraRig, Hud
  scripts/Input/                bindings clavier physiques (AZERTY-safe) définis en code
  data/content.json             monstres, courbes d'XP/dégâts, arène
  data/level.json               carte campagne (grille 192x144, tuiles, props, spawns, vagues, terrain 3D procédural ou heightMap)
../tests/Core.Tests/            runner de tests (hors arbre Godot, voir ARCHITECTURE.md)
```

## Documentation

- [ARCHITECTURE.md](ARCHITECTURE.md) — design ECS, règles, conventions pour l'IA.
- [ROADMAP.md](ROADMAP.md) — jalons jusqu'à 2027 et ce qui reste à faire.
- [tools/GODOT_SETUP.md](tools/GODOT_SETUP.md) — installation Godot .NET sur cette machine.
- [jukebox/README.md](jukebox/README.md) — Jukebox Windows (`jukebox.cmd`) : écouter les musiques du jeu, voter ♥ / 👎, renouvellement automatique de la playlist (CC0, OpenGameArt).

## Légal

Ce projet ne doit **jamais** contenir : code source ou données extraites d'un autre jeu,
assets du jeu original, ni le code d'un projet communautaire (GPL, clean-room ou non)
copié dans le dépôt. Voir ROADMAP.md § Légal.
