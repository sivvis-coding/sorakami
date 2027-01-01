# Crimson Moon

## Sources

- **Program name, settings file and keys:** the Steam version installed on a ROG Xbox Ally X, build `release_Shipping_Production_175390`, 31 December 2026. The program is in `CrimsonMoonNG\Binaries\Win64`, started by `CrimsonMoonNG.exe`. A player gives the same settings folder in [this thread](https://steamcommunity.com/app/4317690/discussions/0/582807145029867324/).
- **Quality levels:** 0 is Low and 3 is Epic for shadows, textures and effects in the [reference of Unreal](https://dev.epicgames.com/documentation/en-us/unreal-engine/scalability-reference-for-unreal-engine).
- **Window modes:** 0 is exclusive full screen and 1 is borderless, from the [Unreal documentation](https://dev.epicgames.com/documentation/en-us/unreal-engine/python-api/class/WindowMode?application_version=5.4).
- **Resolution scale at 70 %, and what to lower:** [AllThingsHow](https://allthings.how/crimson-moon-best-graphics-settings-for-max-fps-on-pc-and-steam-deck/), 2 September 2026. It names no machine and gives no measurements, so it is only a starting point.
- **Resolution scale at 100 %, motion blur off and FSR in Quality or Balanced:** [Steam Machine Life](https://steammachinelife.com/crimson-moon-steam-machine-settings/), 10 November 2026, tested on a Steam Machine.
- **About 30 FPS on Steam Deck with everything at the lowest:** a player in [this thread](https://steamcommunity.com/app/4317690/discussions/0/582807145029888545/).
- **Trophies:** names from Steam.

## Good to know

- FSR, its quality and its sharpness are packed inside `UserChosenUpscalerSettings=(...)`, and frame generation inside `UserChosenFrameGeneratorSettings=(...)`. SoraKami cannot reach them: they are changed in the game's menu. All of them can be off, so there is no `alwaysHas`.
- **The frame rate limit is not mapped.** The game keeps it twice, in `FrameRateLimit` and in `Graphics_FrameRateLimitIndex`. The file had 120 and 3, and it is not known which one rules. Players also report being held at 60 or 120 with the limit off.
- The resolution scale goes from 60 to 100 because those are the lowest and the highest that were seen. The game may allow less.
- `PlayerSettingsSave.sav`, next to the saved games, names no graphics option in this player's copy.

## Still to be confirmed

- **Whether the game keeps what SoraKami writes.** To check it: change an option with the game closed, open it, look at its menu, close it and see whether the value is still in the file.
- That the levels of global illumination, reflections and draw distance also go from 0 to 3. Only 1 was seen in the file, and the Unreal page does not describe those three.
- Motion blur: `Graphics_MotionBlurQuality` was 2, and what each number means is unknown. That is why the recipe sends the player to the menu.
- HDR and dynamic resolution: the keys exist, but the game's menu does not seem to have them.
- Every recipe on the ROG Xbox Ally X. None is marked as `tested`.
- Whether the game has anti-cheat, whether it has a page on Nexus Mods, and how to get each trophy.
- The Epic Games Store version: its program probably has another name.
