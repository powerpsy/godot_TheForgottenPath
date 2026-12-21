# Architecture

## Principe : séparation stricte simulation / présentation

```
scripts/Core/   (dépendances : System uniquement)
    EcsWorld        dictionnaire de composantes struct + système d'ids
    Components      données pures (Position, Health, MeleeAttack, Aggro, ...)
    Simulation      ordre d'exécution fixe + pas fixe 1/60 s
    CombatSystem    portée, cooldown, dégâts, mort, XP
    AggroSystem     choix de cible + orientation vers la cible
    MovementSystems PartyFollow + Movement + DeathCleanup
    Progression     courbes d'XP, RNG déterministe (xorshift64*)
    Content         objets JSON (monstres, courbes) + validation
scripts/Game/   (dépendances : Core + Godot)
    Main            chargement du contenu, câblage, restart
    GameSession     pont ECS <-> scène ; crée les entités et les visuels
    EntityVisual    capsule + nom + barre de vie + flash de dégât (view only)
    CameraRig       caméra orbitale 3e personne
    Hud             barres HP/XP + état
```

Règles pour écrire du code ici (y compris pour un agent IA) :

1. **Toute règle de gameplay va dans `Core/`.** Elle doit être testable sans Godot.
2. `Game/` ne fait que lire l'ECS et piloter des nœuds Godot. Il ne modifie pas
   `Health`, `Progression`, `Velocity`, etc. (exception documentée : `Position` du joueur après
   `MoveAndSlide`, parce que la collision physique est côté moteur en M0).
3. Pas de `GD.Randf` dans `Core/` : utiliser `Rng`, sinon la simulation n'est plus reproductible.
4. Un système = une responsabilité. L'ordre dans `Simulation` est stable et documenté.
5. Chaque composante est un `struct` marqué `IComponent` ; on utilise `world.Get<Health>(e)`
   par référence pour éviter les copies, `TryGet` pour les cas optionnels.

## Boucle d'exécution

`Main._Process` → intention de déplacement → `GameSession._Process` :
intention joueur → `Simulation.Tick(delta)` (pas fixe, max 4 sous-pas) →
`MoveAndSlide` du joueur → synchronisation des visuels.

## Contenu

`data/content.json` est la source de vérité pour les monstres et les courbes.
`ContentLoader` valide au chargement (ids uniques, valeurs positives) et lève une
`InvalidDataException` explicite. Pour ajouter un monstre : une entrée dans `monsters`,
rien à compiler.

## Tests

`../tests/Core.Tests` référence les sources Core via `<Compile Include="../../godot_TheForgottenPath/scripts/Core/**/*.cs">`
et tourne en console pure (`dotnet run`, cible `net11.0`). Il vit **hors** de l'arbre Godot car le SDK Godot
compile `**/*.cs` depuis la racine du projet : des tests imbriqués seraient compilés deux fois.

## Ce qui manque encore (dettes assumées)

- Pas d'inventaire/loot, pas de compétences (le système de skills est l'âme d'un DS-like).
- Collisions seulement pour le joueur ; monstres et compagnons traversent les piliers.
- Pas de navigation (NavMesh) : poursuite en ligne droite.
- Un seul compagnon, pas d'assignation de formation ni d'ordre (tenir position / attaquer).
- Pas de sauvegarde, pas de menu, pas de passage en zone.
- Le rendu des visuels (capsules) est temporaire par construction.

Voir ROADMAP.md pour l'ordre de priorité.
