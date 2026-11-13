# PopScan AR

**Point your phone at a snack pack and it turns into a 20-second mini-game.**

PopScan AR is a Unity + AR Foundation app that recognises product packaging (bottles, bags, bars and cans) and plays a branded AR game right on top of the pack. Score high enough and you win a badge or coupon code for your rewards wallet.

<p align="center">
  <img src="docs/screenshots/app-home.png" width="260" alt="Home screen with live quests" />
  &nbsp;&nbsp;
  <img src="docs/screenshots/app-rewards.png" width="260" alt="Rewards wallet with earned badges" />
</p>

## The games

Every campaign uses one of four game types, styled with the brand's colours, pieces and sounds.

| Smoodh · Caramel Swirl | Cadbury Dairy Milk · Chunk Catch | KitKat · Break Time |
|:---:|:---:|:---:|
| <img src="docs/screenshots/game-smoodh-caramel-swirl.png" width="240" /> | <img src="docs/screenshots/game-dairy-milk-chunk-catch.png" width="240" /> | <img src="docs/screenshots/game-kitkat-take-a-break.png" width="240" /> |
| **Catch:** tap toffee caramels as they swirl up streams of milk | **Catch:** grab chocolate chunks as they rain down | **Slice:** swipe to snap the wafer fingers |

| Lay's · Chip Storm | Maggi · Noodle Rain | Scan highlight |
|:---:|:---:|:---:|
| <img src="docs/screenshots/game-lays-chip-storm.png" width="240" /> | <img src="docs/screenshots/game-maggi-noodle-rain.png" width="240" /> | <img src="docs/screenshots/scan-highlight.png" width="240" /> |
| **Whack:** tap the golden chips, avoid the burnt ones | **Catch:** catch the noodles falling out of the pack | A glowing outline snaps onto the pack when it's recognised |

> The game screenshots are renders from the Unity editor. On a phone, the game appears over the live camera view on top of the real pack.

| Game type | How you play | Used by |
|---|---|---|
| `catch` | Items fly out of the pack (`swirl`, `fountain`, `rain`, `bubbles` or `orbit`); tap them before they escape | Smoodh, Dairy Milk, Parle-G, Amul, Dettol, Maggi |
| `shake` | Shake the phone to build fizz pressure and burst the drink | Coca-Cola, Fanta |
| `whack` | Items pop up out of a grid on the pack; whack the good ones | Lay's, Halke Fulke |
| `slice` | Swipe through items flying past; slicing several in one swipe gives a combo | KitKat |

### What makes it feel good
- **Combos:** quick successive hits multiply your points, and each hit sound climbs up a musical scale.
- **Synthesised sound effects:** bloops, crunches, milky splashes, a win fanfare and a sad trombone, all generated in code (no audio files).
- **Haptics, splashes, floating score popups** and a ticking clock for the last 5 seconds.
- **Scan feedback:** the on-screen frame snaps onto the pack in the brand colour, and a glowing outline appears on the pack in AR.
- **Tracking-aware:** the game pauses when the pack leaves the camera and resumes when it comes back.

## How it works

```
 Camera ──▶ ARTrackedImageManager ──▶ TrackedImageRouter ──▶ CampaignService.FindByImage()
                                            │                        │
                                            │                        ▼
                                            │                 campaigns.json (remote → cache → bundled)
                                            ▼
                                     ExperienceLoader ──▶ prefab (built-in registry or remote AssetBundle)
                                            │
                                            ▼
                         ExperienceBase on the tracked pack ──▶ score ──▶ RewardStore (badges / codes)
```

- **`TrackedImageRouter`** listens to AR Foundation image tracking. Several packs can be tracked at once, so it focuses on the one closest to the centre of the screen. Only that pack's game is active, and focus locks once a game starts.
- **`CampaignService`** loads the campaign feed from a REST endpoint, caches it on the device, and falls back to the cached copy or the bundled `StreamingAssets/campaigns.json` when offline.
- **`ExperienceLoader`** resolves a campaign to a game prefab: a remote AssetBundle if `bundleUrl` is set, otherwise a built-in prefab. New games can ship without an app update.
- **`ExperienceBase`** is the only contract the app knows about. The prefab is parented to the tracked image (origin = label centre, +Y = out of the label, 1 unit = 1 m), so games scale to the printed pack size.
- **`PackGameBase`** adds the shared game loop: 3-2-1 countdown, timer, scoring and combos, splashes, popups, sounds and haptics. `PackCatch`, `PackShake`, `PackSlice` and `PackWhack` build on it.
- **UI** is UI Toolkit (`AppShell.uxml`, `ScannerScreen.uxml`, `PopScanAR.uss`): Home (live quests), Rewards (badges and codes) and the Scanner. The AR session only runs while the scanner is showing.

## Adding a campaign

Campaigns are data, not code. Add an entry to the feed (`Assets/StreamingAssets/campaigns.json`, or your remote feed):

```json
{
  "id": "smoodh-caramel-swirl",
  "imageName": "smoodh_toffee_caramel",
  "brand": "Smoodh",
  "title": "Caramel Swirl",
  "subtitle": "Tap the toffee caramels as they swirl up the milk",
  "experience": "catch",
  "startsAt": "2026-11-01T00:00:00Z",
  "endsAt": "2027-03-31T23:59:59Z",
  "reward": { "label": "Caramel Champ badge (demo)", "code": "", "expiresAt": null },
  "config": {
    "printWidthCm": 5,
    "duration": 20,
    "targetScore": 18,
    "pattern": "swirl",
    "itemShape": "caramel",
    "milkStream": true,
    "swirlSpeed": 65,
    "travelSeconds": 6.5,
    "cardColor": "#E39B45"
  }
}
```

1. Put a clear, front-on photo of the pack in `Assets/PopScanAR/AR/Images/`, named after `imageName`.
2. Run **PopScanAR → 6. Sync pack photos only** to add it to the reference image library (`PackImages.asset`). Set `printWidthCm` to the real printed width of the pack face; tracking accuracy depends on it.
3. Tune the game with `config`:

| Applies to | Keys |
|---|---|
| All games | `duration`, `targetScore`, `itemColor`, `itemColor2`, `bonusColor`, `avoidColor`, `splashColor`, `itemScale`, `packDepth`, `sfxHit`, `fx`, `cardColor`, `fizzColor`, `fizzRate` |
| `catch` | `pattern`, `itemShape`, `avoidShape`, `spawnInterval`, `travelSeconds`, `bonusChance`, `bonusPoints`, `avoidChance`, `avoidPenalty`, `swirlSpeed`, `spinScale`, `milkStream`, `ribbonColor` |
| `shake` | `shakeTarget`, `burstInterval`, `itemShape`, `bonusShape`, `bonusChance`, `bonusPoints`, `sprayColor` |
| `whack` | `rows`, `columns`, `upSeconds`, `spawnInterval`, `itemShape`, `avoidShape`, `avoidChance`, `avoidPenalty`, `bonusChance`, `bonusPoints` |
| `slice` | `itemShape`, `avoidShape`, `bonusShape`, `spawnInterval`, `travelSeconds`, `avoidChance`, `avoidPenalty`, `bonusChance`, `bonusPoints` |

Sound names for `sfxHit`: `pop`, `crunch`, `splash`, `snap`, `fizz`.

## Getting started

### Requirements
- **Unity 6000.3.28f1** (Unity 6.3) with Android Build Support (and iOS Build Support for iPhone)
- An **ARCore-supported Android phone** (or an ARKit iPhone)
- Key packages (already in `Packages/manifest.json`): AR Foundation 6.3, ARCore/ARKit XR Plugin 6.3, URP 17.3, Input System 1.20, Newtonsoft JSON

### Open and run
1. Clone the repo and open the folder in Unity Hub with Unity 6000.3.28f1. The first import rebuilds `Library/` and takes a few minutes.
2. Open `Assets/PopScanAR/Scenes/Scanner.unity`.
3. **File → Build Profiles → Android**, connect your phone with USB debugging on, and choose **Build And Run**.
4. Open the app, tap **Scan a pack** and point it at one of the supported packs (a real pack or a photo of one on a screen).

### Project setup menu
The **PopScanAR** menu in the editor rebuilds generated parts of the project. You only need it when setting up from scratch or after changing pack photos and materials:

| Menu | What it does |
|---|---|
| 1. Configure player settings | Product name, package ID and AR-ready Android player settings |
| 2. Create scanner scene | AR Session + XR Origin with image tracking |
| 3. Add scanner UI to open scene | Scanner overlay (UI Toolkit) |
| 4. Add Smoodh Caramel Swirl demo | Demo prefab, materials and registry entry |
| 5. Set up product games and sync pack photos | Registers all game prefabs and reference images |
| 6. Sync pack photos only | Rebuilds the reference image library from `AR/Images` |
| 7. Add app shell (Home + Rewards) to open scene | Home and Rewards screens |
| 8. Create UI font assets | Fredoka + Nunito SDF fonts |
| 9. Apply app icon | App icon (incl. Android adaptive icon) from `UI/Brand` |
| 10. Build game item + particle materials | URP materials in `Resources/PackFX` (incl. the glossy milk stream) |

### Tests
Edit-mode tests live in `Assets/PopScanAR/Scripts/Editor/Tests`. They cover:
- **Campaign feed:** it parses, IDs are unique, every campaign has a scan image and a banner, live dates are respected, image lookup works, and configs are valid with reachable targets.
- **Game lifecycle:** begin, pause, resume and finish, including losing the pack before play starts.
- **Rewards:** the wallet keeps the best score and persists it.
- **Sounds:** every sound effect synthesises.
- **Scene and build setup:** URP draws the camera feed, the scanner scene is wired up, and the Android player settings are AR-ready.

Run them from **Window → General → Test Runner → EditMode**.

## Project layout

```
Assets/
├── PopScanAR/
│   ├── AR/                  Reference images + PackImages library
│   ├── Experiences/         Game prefabs, parts and materials
│   ├── Resources/
│   │   ├── Banners/         Quest card art
│   │   └── PackFX/          Item textures + runtime materials
│   ├── Scenes/Scanner.unity
│   ├── Scripts/
│   │   ├── AR/              TrackedImageRouter, ScanHighlight
│   │   ├── Audio/           Sfx (runtime synth), Haptics
│   │   ├── Campaigns/       Feed models, CampaignService, RewardStore
│   │   ├── Experiences/     ExperienceBase, PackGameBase + the four game types
│   │   ├── UI/              AppNavigator, ScannerScreenController, theme
│   │   └── Editor/          Setup menus + tests
│   └── UI/                  UXML / USS, fonts, brand assets
└── StreamingAssets/campaigns.json   Bundled (offline) campaign feed
```

## Note on brands

The brand names, logos and pack images in this repo are used for a **demo / prototype only**. They belong to their respective owners, and this project isn't affiliated with or endorsed by them. Rewards in the bundled feed are demo badges, not real offers.
