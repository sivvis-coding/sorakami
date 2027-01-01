# Crimson Moon

## Sources

- **Program name, settings file and keys:** the Steam version installed on a ROG Xbox Ally X, build `release_Shipping_Production_175390`, 31 December 2026. The program is in `CrimsonMoonNG\Binaries\Win64`, started by `CrimsonMoonNG.exe`. A player gives the same settings folder in [this thread](https://steamcommunity.com/app/4317690/discussions/0/582807145029867324/).
- **Quality levels:** 0 is Low and 3 is Epic for shadows, textures and effects in the [reference of Unreal](https://dev.epicgames.com/documentation/en-us/unreal-engine/scalability-reference-for-unreal-engine).
- **Window modes:** 0 is exclusive full screen and 1 is borderless, from the [Unreal documentation](https://dev.epicgames.com/documentation/en-us/unreal-engine/python-api/class/WindowMode?application_version=5.4).
- **Resolution scale at 70 %, and what to lower:** [AllThingsHow](https://allthings.how/crimson-moon-best-graphics-settings-for-max-fps-on-pc-and-steam-deck/), 2 September 2026. It names no machine and gives no measurements, so it is only a starting point.
- **Resolution scale at 100 %, motion blur off and FSR in Quality or Balanced:** [Steam Machine Life](https://steammachinelife.com/crimson-moon-steam-machine-settings/), 10 November 2026, tested on a Steam Machine.
- **About 30 FPS on Steam Deck with everything at the lowest:** a player in [this thread](https://steamcommunity.com/app/4317690/discussions/0/582807145029888545/).
- **Trophies:** names from Steam.
- **Nexus Mods:** the game is [there](https://www.nexusmods.com/crimsonmoon). On 1 January 2027 it had eight mods and none was about performance.
- **The measures below:** PresentMon, on a ROG Xbox Ally X with the charger, game version 1.1.1.175390, 1 January 2027. Each one is 8 to 12 seconds.

## Measured on the console

All in the same place, the cathedral with the War Table, which is a heavy one. "Shown" counts the generated frames, which are about half with FSR frame generation on.

| Watts | Screen | Graphics | FSR | Frame generation | Shown FPS | 1 % low |
|---|---|---|---|---|---|---|
| Turbo | 720p | Medium, shadows High, scale 100 % | no | no | 35 | 27 |
| Turbo | 720p | Low, scale 50 % | no | no | 54 | 36 |
| Turbo | 720p | Low | Balanced | on, game not restarted | 47 | 33 |
| Turbo | 720p | Low | Balanced | yes | 92 | 65 |
| Turbo | 720p | Medium | Balanced | yes | 89 | 63 |
| Turbo | 1080p | Medium | Balanced | yes | 59 | 51 |
| Turbo | 1080p | Medium | Performance | yes | 65 | 52 |
| 25 W, the Turbo of the battery | 1080p | Medium | Performance | yes | 57 | 48 |
| 25 W, the Turbo of the battery | 1080p | Medium, global illumination and shadows Low | Performance | yes | 60 | 53 |
| 17 W | 1080p | Medium, global illumination and shadows Low | Performance | yes | 53 | 41 |
| 17 W | 1080p | Medium | Balanced | yes | 46 | 35 |
| 17 W | 1080p | Medium | Performance | yes | 51 | 42 |
| 17 W | 1080p | Low | Performance | yes | 55 | 48 |
| **17 W** | **720p** | **Medium** | **Balanced** | **yes** | **68** | **54** |

17 W and 25 W were set through the ASUS driver, as SoraKami does, with the charger in, so 25 W here is not yet a game played on battery. AFMF and RSR of the driver were not held: some sessions ended with them on. PresentMon does not count the frames of AFMF here.

## Good to know

- **The game keeps what SoraKami writes.** Written with the game closed: resolution scale 80 and shadows 2. The menu showed 80 % and High. Then *Calidad* and «Reiniciar el juego» left 100 %, and the menu showed that too. They were still there after closing it.
- **Frame generation does nothing until the game is restarted.** Turned on in the menu, it costs what FSR costs and makes no frame. After closing and opening the game it works.
- **PresentMon does not tell those frames apart** in this game, so SoraKami counts them as real ones. With a limit of 60 only 30 would be real.
- **The game only sees 1280 x 720 on a 1080p screen with Windows at 150 %.** It does not tell Windows that it knows about scaling. With «Invalidar el comportamiento de PPP alto: Aplicación» in the compatibility settings of its program, it sees 1920 x 1080. `bAllowHighDPIInGameMode` in `Engine.ini` changes nothing.
- **Do not use 1600 x 900 in full screen:** the window stays where it would be in 1080p and part of the image is out of the screen. The menu did not let the resolution be changed either, only the file.
- **An `Engine.ini` without virtual shadows, ray tracing and volumetric fog gave nothing:** 87 FPS against 89, at Turbo and 720p. That is what most general Unreal tweaks change, so none is proposed.
- FSR is packed inside `UserChosenUpscalerSettings=(...)` and frame generation inside `UserChosenFrameGeneratorSettings=(...)`. SoraKami turns both on and off with their `FeatureID`, which is `None` when they are off. The quality of FSR is one level deeper, as `("FSRFeatureUpscaler", 2)` in `QualityLevels`, where SoraKami does not reach: 2 is Balanced and 3 is Performance. It stays as the player has left it in the menu.
- **The frame rate limit is not mapped.** The game keeps it twice, in `FrameRateLimit` and in `Graphics_FrameRateLimitIndex`. The file had 120 and 3, and it is not known which one rules. Players also report being held at 60 or 120 with the limit off.
- The resolution scale goes from 50, the one of the game's Low, to 100. The game may allow less.
- `PlayerSettingsSave.sav`, next to the saved games, names no graphics option in this player's copy.

## Still to be confirmed

- That global illumination, reflections and draw distance also admit 2 and 3. The game's menu shows four steps for each, and only 0 and 1 were seen in the file.
- Motion blur: `Graphics_MotionBlurQuality` was 2, and what each number means is unknown. That is why the recipe sends the player to the menu.
- HDR and dynamic resolution: the keys exist, but the game's menu does not have them.
- The recipes without `tested`, on the ROG Xbox Ally X.
- The same measures on battery, in other places and in a fight.
- Whether the game has anti-cheat, and how to get each trophy.
- The Epic Games Store version: its program probably has another name.
