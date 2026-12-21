# Roadmap — ArannaLike

## Fait

### Modèles et équipement
- **Modèles Quaternius** : bases `Male`/`Female` + tenues `Peasant`/`Ranger` par-dessus (le corps de base est visible dans les habits), armes séparées attachées à `hand_r`, changement dynamique tenue + arme selon le style (inventaire et touches 1/2/3).
- **Armes** : `Claymore` (mêlée), `Bow_Wooden` (distance), `Staff` (magie) + autres armes prêtes ; bâton orienté (main sur le manche, tête au-dessus) pour les deux sexes.
- **Trails d'armes** : ruban de balayage procédural (`WeaponTrail`, ArrayMesh mis à jour chaque frame), actif en permanence (y compris en idle, caché à la mort), partant du manche (décalage zéro) jusqu'à la pointe, avec frémissement en idle ; couleurs : acier gris pour l'épée, doré pour l'arc, bleu pâle pour les bâtons.
- **Raccourcis** : `1`/`2`/`3`/`4` convertissent tout le groupe en mêlée/ranger/mage/nature.
- **Synchronisation des pieds** : la vitesse de lecture de la course est proportionnelle à la vitesse réelle au sol (`SpeedScale = vitesse réelle / vitesse du clip` ; le clip `Jog_Fwd` implique ~6,76 m/s à l'échelle Peasant 1,16, mise à l'échelle selon la tenue). Caractéristique **Movement Speed** ajoutée aux attributs (base 4,5 m/s + 0,05 m/s par point, dépensable dans l'inventaire).

### Animation
- Clips : `Idle`/`Walk`/`Jog_Fwd`, mêlée (`Sword_Regular_A`), magie (`Spell_Simple_Shoot`), distance (`OverhandThrow` en provisoire), hit, mort, dash.
- **Attaque en courant** : calque `Blend2` filtré sur le haut du corps au-dessus de la locomotion.
- **Rotation** : yaw du modèle lissé (interpolation angulaire, plus de saut sec).
- **Dash** : animation `Roll` jouée à vitesse adaptée pendant la rafale, puis retour à la course/idle ; durée du dash portée à 0,312 s (~+30 % de distance).

### Combat et ennemis
- **4e classe — magie nature (`AttackStyle.Nature`)** : ne frappe pas les ennemis (Aggro/Combat ignorés), lance toutes les 1,5 s un **sort de régénération** sur l'allié le plus blessé à ≤ 12 m : `2 + NatureMagic×0,6 + Intelligence×0,25` PV/s pendant 4 s (`Regeneration`), orbe verte + texte `+X/s`. Bouton « Nature » dans l'inventaire, icône feuille dans le panneau d'équipe, tenue Peasant + `WoodenStaff` (trail vert).
- **Ennemis** : Ultimate Monsters (`Green_Blob` rapide, `Orc` brute) avec leurs clips animés intégrés.
- **Projectiles** : trait pour l'arc, orbe pour les sorts, impact à l'arrivée (dégâts, étincelles, son) ; pas de projectile en mêlée.

### Carte
- **Carte 3D en relief** : champ de hauteurs `Heightfield`/`TerrainGenerator` (bruit de valeur déterministe, ~26 tuiles de maille, ±3,8 m) — bosses et vallées ; chemins, ponts et rivière adoucis en rampes ; maillage triangulaire vertex-coloré (normales lissées) + collision concave exacte ; joueur et entités suivent la hauteur du sol (`SnapEntitiesToGround`, `ApplyPlayerCollision`) ; props, arbres, clôtures et spawns posés à l'altitude du terrain. `data/level.json` peut fournir un `heightMap` explicite (`(width+1)×(height+1)`) au lieu du procédural (`terrainScale`, `terrainAmplitude`). Vue : `docs/terrain_overview.png`.
- **Grande carte** : `192 × 144` tuiles (27 648, soit 16× l'ancienne `48 × 36`) — rivière sinueuse avec 3 ponts, route principale et avenues, 13 forêts, champs, 4 villages, 48 spawns, 6 vagues. L'ancienne carte est sauvegardée (`data/level_small_backup.json`).

### Tests
- 60 tests Core + 21 scènes headless (`Smoke`, `PartyPanel`, `Dash`, `MovementInput`, `Inventory`, `CameraLag`, `Rig`, `ClipCheck`, `EnemyVisual`, `UpperAttack`, `AnimPlay`, `Projectile`, `PartyStyle`, `UpperAttackVis`, `WeaponTrail`, `DashAnim`, `FootSync`), tous verts.

### Outil de réglage (standalone)
- **AnimationTuner** (`scenes/AnimationTuner.tscn`, lanceur `tuner.cmd`) : fenêtre indépendante du jeu avec un héros, un ennemi factice (`F1`/`F2` crawler/brute), une grille au sol et la caméra libre. `1`/`2`/`3`/`4` changent de classe comme en jeu, clic gauche = attaque vers l'ennemi (projectile/orbe lancé pour distance/magie/nature), `Q`/`E` tournent la caméra, molette = zoom, `W`/`S` = distance de l'ennemi, `A`/`D` = angle.
- Réglages en direct de la prise d'arme : `rotate X/Y/Z` (`T/G`, `Y/H`, `U/J`), `grip` (`O/P`), **offset X/Y/Z** (`Z/X`, `C/V`, `B/N`, pas 0,01 m), `F5` = sauvegarde dans `data/tuner.json`, `R` = défauts.
- **Le jeu lit `data/tuner.json`** (via `TunerSettingsStore`, chargé dans `GameSession.Create`) : `HeroVisual.FitWeapon` applique la longueur, la rotation et la prise par famille d'arme (staff/bow/blade), et la fenêtre d'attaque (`AttackLockout`) est utilisée par `GameSession.SyncVisuals` et `HeroVisual`. Le test `TunerTest` vérifie le round-trip + l'application au héros.

### Interface
- **Minimap** (`Minimap`, coin bas-droit, translucide : fond alpha 0,55, carte alpha 0,82, calque 4 sous le panneau d'équipe) : image de la grille de campagne (herbe, arbres, chemins, rivière, ponts, champs) + points bleus pour l'équipe et rouges pour les ennemis vivants, mis à jour chaque frame. **Centrée sur le héros** (le point bleu clair reste au centre du panneau, la carte défile dessous) et **rotation temps réel** avec la caméra (`CameraYaw` lissé de `CameraRig`, avant de la caméra vers le haut), mise à l'échelle de couverture (diagonale) pour toujours remplir le panneau, contenu clippé. `GameSession.Level` expose le `LevelDefinition`.

### Musique
- **MusicPlayer** (démarré par `Main`) : parcourt `res://assets/audio/music/*.ogg` (16 pistes), les joue dans un ordre **aléatoire** (sac mélangé, pas de répétition immédiate) avec **fondu enchaîné** (fondu sortant 2 s, entrant 2,5 s, cible −10 dB) à chaque changement de piste, en lisant l'événement `Finished`.

## Reste à faire (par ordre d'importance)

1. **Vrai clip de tir à l'arc** — toujours `OverhandThrow` en provisoire, faute de clip gratuit sur le squelette Universal (UAL2 payant, Mixamo avec compte Adobe, KinemIQ à exporter à la main).
2. **Clips de locomotion directionnels** (strafe/back/diagonales) pour un vrai 360° d'animation au-delà de la rotation adoucie.
3. **Combat mêlée** — ressenti en jeu à confirmer après le passage au `Blend2` (attaque en courant).
4. **Armes** — la lance n'a pas été trouvée (épée/marteau/lance/arcs demandés) ; les autres armes disponibles n'ont pas de prise en main calibrée (seules `Claymore`/`Bow_Wooden`/`Staff` le sont). L'orientation exacte pendant les animations d'attaque reste à peaufiner (le bâton n'a pas d'anim spécifique, il utilise le swing d'épée).
5. **Ennemis** — seulement 2 monstres utilisés sur 28 intégrés ; les variantes par teinte/échelle (J11) et le schéma commun joueurs/ennemis (J8) ne sont pas en place ; la mort longue au sol (J10) n'est pas faite (corps supprimé vite).
6. **Cadavre au sol longue durée** (J10) et **variantes d'ennemis** (J11) — pas commencés.
7. **Divers** — armes tenues à deux mains non gérées ; l'attaque en courant utilise le même clip que la mêlée à l'arrêt ; `OverhandThrow`/`Spell_Simple_Shoot` non adaptés au bâton.

8. **Système de combat** - revisiter le système de combat mélée et à distance, avec les animations correctes, les distances d'attaque, le système de parade, d'évitement, les dommages critiques

9. **music & SoundFX** - ambiance musicale différente à chaque démarrage

10. **maps différentes**, point d'entrée et de sortie, possibilité d'ajouter des blocages (ex: une grande pierre, une porte fermée, un pont cassé, une rivière en haut débit....) les forets denses ne sont pas accessibles, il ne faut pas mettre trop d'arbres, créer un parcours de niveau

11. **godot-bridge** - installer le plugin https://github.com/Smalldy/godot-bridge. première étape: laisser le développement en C#, utiliser le plugin. Evaluer si besoin de passer de C# à GDScript complètement.