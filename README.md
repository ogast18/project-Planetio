# Project Planetio DEMO

## Overview

Planetio is a mobile PvE sci-fi base-defense game. You drive a modular vehicle, drop onto planets and defend your base from waves of enemies. Between levels you upgrade your vehicle and base with materials and blueprints, then move on to harder levels.

The **demo** is a solo project made to experiment and understand how the systems work together. It will not be published. It should be a functional game with a clear start and end, with nothing special beyond that.

## Technical

- **Engine:** Unity
- **Platform:** Android first, iOS maybe later
- **Orientation:** Landscape (lots of action on screen)
- **Team:** Everything is made by one person for now
- **Perspective:** 3D, camera diagonal, above the vehicle
- **Art style:** Hyperrealistic environment, with a stable 60 FPS on a mid-range phone

## Plot

### Story

Earth is abandoned. A small group of mechanics lives on a space station and travels to different planets, where they research new technology and materials to survive. You are the driver of the vehicle and the chief of the station, responsible for the crew's survival.

### Levels

- A few planets at the beginning of the project, each with 4-5 levels and its own specific materials.
- Each planet has different enemies, and every level is harder than the last.
- Every level has **3 waves** of enemies, each stronger than the previous one.
- The last wave of the last level has a **final boss**. Beating it gives you control of the planet and a passive material income.

## Gameplay

### Controls

- **Two virtual sticks:** one moves the vehicle, the other aims the turret. Movement and aim are independent.
- **Auto-aim option:** the turret can aim at the nearest target automatically.
- **Automatic firing:** the turret fires whenever a target is inside its **firing cone**. The cone depends on the turret (for example, a sniper has a tight, long cone, while a shotgun has a wide, short one).
- **Camera:** follows the vehicle.
- **Abilities:** after the demo.

### Round rules

- Enemies spawn at fixed points, such as a landing ship or a cave.
- Enemies head for the base. They attack whatever is closest, including your vehicle.
- If the vehicle is destroyed there is **no respawn**. A special attribute or ability might allow it later.
- **Winning a round:** defeat every enemy of the last wave. The level is not over yet: the area is clear, so you can keep driving and collect the remaining loot (drops stop expiring). The round ends with **victory** when your vehicle drives back to the base.
- **Base under attack:** if the base is hit while it is off screen, a "BASE UNDER ATTACK!" message shows and the screen edges glow red until the attack stops.
- **Losing a round** (vehicle or base destroyed, or you quit during a wave): you keep **half of the materials** you collected and lose all **blueprints**. Then try again.
- **Retreating:** during a break between waves you can retreat. You keep **all the loot**, blueprints included, but the level is not completed and starts again from wave 1.
- **Breaks:** each break lasts around 10 or 30 seconds and can be skipped. The base opens and restores some of the vehicle's health, or you can simply take a real-life break.

### Map

- Bigger than one screen, but not massive, so camera movement is needed.
- No walls around the map: its irregular edge is cliffs, mountains, sea or big scrap. Bullets hit mountains and fly on over drops.
- Obstacles and hard terrain: some terrain slows you down, some makes you slide.
- Later (after the demo): some weapons can destroy obstacles or shoot through them.

## Your vehicle

You can modify both the hull and the turret. The hull defines the movement, and each option has pros and cons.

### Hulls

- `Basic hull (wheels):` moves like a car, all stats are medium (speed, turn, armor, health).
- `Tank hull (tracks):` bigger hull, slow movement, can turn while stationary, more health and armor.
- `Flying hull (thrusters):` smaller hull, great acceleration, turns like sliding on ice so it is easy to dodge, but low armor and health.

### Turrets

- `Cannon:` single target, moderate damage and fire rate.
- `Heavy Cannon:` single target, very high damage, slow fire rate.
- `Laser:` single target, damage over time, high precision, **high armor penetration**.
- `Machine gun:` can hit multiple targets because of the high bullet spread, high fire rate, low damage.
- `Shotgun:` multiple targets, bullets spread and lose damage over distance, high damage at close range.
- `Flamethrower:` multiple targets, starts with very low damage that grows the longer it keeps hitting. Sets targets on fire (damage over time) even after it stops attacking them. **High armor penetration.**

Each turret has its own firing cone (see Controls).

## Base

Every soul needs a cozy place, so you and your vehicle won't go solo on a foreign planet. The base repairs your vehicle during the level, stores the loot from enemies and offers help during the level. You have to protect it, otherwise you lose the round and have to try again.

- **Storage:** keeps all your materials, with no space limit.
- **Vehicle section:** your own space. You can upgrade it to give special help, such as repairing your vehicle, boosting fire rate and damage, adding a better loot collector so you get more loot, or an AI drone that helps defeat enemies.

## Enemies

Basic enemies are robots and aliens, in specific categories:

- `Detonator:` small, very low HP, high speed. It only deals damage when it reaches you, where it explodes and dies.
- `Warrior:` melee, above-average HP and armor, slow. It has to get close and hit you.
- `Thrower:` moderate range, throws projectiles that deal moderate damage, slow fire rate, low health and armor.

### Combat rules

- **Armor** reduces damage by a **percentage**.
- Turrets with high armor penetration (laser, flamethrower) are strong against tanky enemies.
- Each wave is stronger than the previous one.
- Each planet can have different enemy skins and some improved stats.
- All stat numbers (hulls, turrets, enemies) will be tuned through experimenting.

### Drops

Enemies drop materials and blueprints depending on their type. Tanky enemies drop blueprints for HP and armor, fast enemies drop blueprints for speed, and so on.

## Upgrades and progression

- Hulls, turrets and the base can be upgraded. The demo has **3 upgrade tiers** for each.
- An upgrade needs **materials** (found on different planets) and a **blueprint** (a random enemy drop).
- **One blueprint drop** is enough to unlock an upgrade.
- **Duplicate blueprints** turn into planet materials, or the materials needed to craft that blueprint item.
- **Passive income:** once a planet is taken over, it gives a small amount of its materials every hour.

## Economy and monetization (planned, after the demo)

- **Ads:** none during gameplay or at the end of a round. The player can optionally watch an ad to double the round rewards.
- **Home screen ad rewards:** watch an ad for random materials, or to claim a planet's passive rewards immediately instead of waiting.
- **Monthly subscriptions:** one gives double rewards without watching ads, another gives a small amount of gems daily.
- **Gems:** the only currency in the game, shown as a galaxy crypto-chip coin. Gems buy blueprints in a daily shop/market, or rare materials.

## Demo scope

- **1 planet, 3 levels,** with 3 waves per level and a **final boss** in the last wave of level 3.
- **All 3 hulls** and **all 6 turrets**.
- **3 enemy types:** detonator, warrior, thrower.
- **3 upgrade tiers** for hulls, turrets and the base.
- Base with storage and vehicle section.
- Loot, blueprints and the upgrade system.
- Start and end of the game, so the demo can be played through.

## Roadmap

What is left for the demo, in order:

1. **Better graphics** (see below), one step at a time.
2. **Natural enemy spawning (in progress, before the rest of 1).** Every entrance gives a short warning (dust, shaking, sound), and enemies neither take nor deal damage until they are out. In a cave they can be hurt as soon as they come into view, and shots reach just that far.
   - **Cave** in a mountain or cliff face: the main entrance, for Warriors and Throwers. The Warlord comes out of a big cave with a camera shake.
   - **Scrap heap** that shakes and bursts open: Detonators.
   - **Drop pods** with a growing shadow on the ground: the enemies the Warlord calls.
   - Status: caves, scrap heaps and drop pods were tested, the pods on a phone in level 3. Left: retest a pod that lands next to a wall (its Warrior once walked through it), play-test the new effects and bullets (orange = yours, green = enemy, cyan = energy), the lights and the flying hull's dust, put cover scrap back in level 3, check LOW graphics on a phone.
   - Later planets: burrowing out of the ground, climbing over a cliff edge, a transport with a ramp, coming out of the sea, organic nests.
3. **Safe save file (done, not yet tested on a phone):** a crash, a kill or a full disk while saving must not lose progress. Write to a temporary file first, then swap it in and keep the previous save as a backup. If the save cannot be read, load the backup instead of starting over.
4. **Camera look-ahead (done, tested on a phone):** the camera shifts a little towards where the turret points, slowly and smoothly, so the player sees more of what they aim at. It stays inside the map limits. Shift distance and speed are tunable.
5. **First phone test (done):** almost a steady 60 FPS on HIGH on a Galaxy S24 Ultra, with a development build. That is a high-end phone, so a mid-range one still has to be tested.
6. **Missing sounds:** menu and battle music, victory, defeat, boss roar, small explosion, alien death.
   - **Sound variations**, once all the sounds are in: 3-4 versions of every sound effect that differ in length, bass, pitch and character, so repeated shots, hits and explosions do not sound the same. The game picks one at random and never the same one twice in a row.
7. **Auto-aim** option in the settings.
8. **Build cleanup:** remove `SampleScene` and unused assets from the build, add an app icon.
9. **Full playthrough on a phone:** FPS, balance and bugs.

### Done so far

- **Screens:** level path on the planet, round planet with an atmosphere, "PLANET CAPTURED" ending screen, attributes in the blueprint list, upgrade arrows.
- **The world in the menus:** the hangar stands in the land of the level the player is at, with the same light. The planet has its own map from orbit, with seas, mountain ranges, canyons and drifting dust.
- **Environment:** ground cover, boulders and scrap heaps, new light and picture, natural map edges instead of border walls.
- **Fixes:** the Warlord no longer gets stuck on its summons, bullets hit Detonators and other small enemies, the "Enemies left" text no longer covers the boss bar.
- **Performance:** 60 FPS is the default, 120 stays as an option.

### Better graphics, in order

1. **Light and picture (done):** soft directional shadows (shadow mapping), HDR with a soft bloom, film-like color grading, ambient occlusion on HIGH.
2. **PBR materials:** roughness, metal and occlusion maps. Vehicle, turrets and base are done (metal that turns dull where dusty, dark tinted windows). Their glowing parts cast real light: full on HIGH, faint on MEDIUM, off on LOW. Left: scrap, rocks and walls, ground.
3. **Map edges and the world outside (done):** no border walls. Each level has its own irregular outline, and the land itself stops you: layered mountains in the north, canyons or a sea in the south, ravines and scrap fields at the sides. The land is baked in the editor, so it costs nothing at level start. To change a level, select its `Land_L*` asset in `Assets/Data/Campaign/Resources`, drag the points in the Scene view (with the level's scene open) and press **Bake**, or use **Planetio > Bake All Land**. Every obstacle, spawner and passage must stay inside the outline.
4. **Liquids:** one animated shader for water, mud, acid (glows green), lava (glows orange) and ice, with reflections. Real planar reflections draw the scene twice, so only on HIGH and only where a level has a lake; elsewhere a baked reflection.
5. **Air and weather:** height fog and light shafts (cheap versions, not true volumetrics, except where HIGH can afford it), dust, rain and snow, chosen per level.
6. **Trees**, and grass that sways in the wind.

### Richer environment

Goal: a dense, hyperrealistic world (materials, light, shadows, reflections) at a stable 60 FPS on a mid-range phone. Low-end phones get a lighter version through the LOW graphics setting.

- **Ground cover (visual only):** grass tufts, dry bushes, pebbles, cracks and sand drifts. No colliders, so they never touch the vehicle, the bullets or the enemies' paths.
- **Ground variety:** a second ground texture blended in with large soft patches, so the tiling does not show.
- **Big props (real obstacles):** irregular rocks, trees and wrecks. They have simple colliders and count in the `NavGrid`, so enemies walk around them.
- **Scrap:** broken robots, metal plates, pipes and crashed ship parts, to tell the story of the planet. Small pieces are visual only.
- **Atmosphere:** drifting dust, a light distance haze, slow cloud shadows, and grass that sways in the wind.
- **Light and shadows:** softer shadows, contact shadows under props, and one light, haze and sky setup per planet.
- **Reflections:** a baked reflection image per planet for metal, wet mud and ice. Real-time planar reflections only for lakes, on HIGH.
- **Performance rules:** everything repeated is drawn with GPU instancing, small props cast no real-time shadows, and the amount follows the graphics setting (LOW, MEDIUM, HIGH).
- **Built per planet:** props, density, colours and light live in the planet's data, placed by a fixed seed, so a new planet needs new data and not new code.

The order of the steps is in "Better graphics" above.

### Planet themes (after the demo)

Each planet gets its own look, effects and a rule that changes the strategy. First ideas:

- **Desert (the demo planet):** open ground, mud lakes slow you down. Sandstorms cut the view.
- **Ice:** slippery ground, so wheels slide and tracks hold better. Weapons overheat more slowly.
- **Toxic jungle:** dense trees block shots and the view, acid pools hurt whoever stands in them. Fire clears a path.
- **Volcanic:** lava splits the map into narrow paths. Weapons overheat faster.
- **Scrapyard:** metal cover everywhere that breaks, with more scrap to collect.

## After the demo

- Vehicle abilities.
- Vehicle skin and color customization.
- Attributes that boost vehicle stats.
- More planets and more enemy variety, including planet-specific skins and stats.
- Bosses with unique abilities.
- Something against camping at the entrances, now that enemies can be shot inside the caves. Ideas: enemies get a buff (armor or speed) while the vehicle waits near their exit, a defence on the enemy side (a turret or an acid spitter by the cave), or the wave switches to another entrance.
- Destructible obstacles and shooting through obstacles.
- Vehicle respawn as a special attribute or ability.
- Monetization: ads, subscriptions, gems and the daily shop.
- Replayability: star ratings per level, a harder mode, an endless mode or daily challenges.
- Planet hazards such as acid pools, storms or low visibility (see Planet themes).
- In-level pickups (repair kits, damage boosts) and crew members who unlock base upgrades.
- Tutorial and extra game feel polish (screen shake, damage numbers, hit effects, haptics, sound).
- iOS version.
