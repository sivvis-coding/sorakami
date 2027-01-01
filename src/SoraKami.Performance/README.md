# Performance

Turns frames into decisions: how the game runs, what limits it, which cap it can hold and what to change.

- **Offers:** `FrameStats`, `FpsMeter` with the FPS of each second for the counter, `TargetKeeper`, `WattKeeper` with its `PowerGuard`, `Diagnosis`, `Advisor`, `GameSettings`, and `IAmdDriver` for whoever talks to the driver. For changing a game by talking:
  - `Orders` understands a few phrases, and only when they are all that has been said. Another way to say one of them is a line there and another in its tests, with its opposite and what sounds like it and is not. Something new to ask for is also an `Order`, and `Tuning.Obey` in App has to do something with it.
  - `Proposals` says what can be changed and how it is now, checks what somebody asks for against that and the rules of `Advisor`, and puts it in words for the player. Another option of a game goes in `Option`, in `Names` and in the lists of the schemas, and the tests tell what is missing. `Knobs` and `At` are the same for the player: one step of an option, or all of the quality at a `Level`. `Proposal.For` is a whole `PlayMode`, and `Advisor.For` says what it is made of and in which order. A mode begins from `Own`, how the game was without any, so that it always does the same; `Proposal.Again` is the one for the FPS when it is picked again: it goes further if the game falls short, and does not undo what it had done. A word that a game has for a level goes in `Word`. Another one of the driver goes in `DriverState`, in the table of `Proposals` and in `Adlx`.
  - `Trial` compares how the game ran before a change and after, minute by minute: it is sure of a difference when it is larger than those from one minute to the next, and until then it says that it may be chance.
- **Knows:** Games.
- **Must not:** call Windows directly, or know about trophies or how a mod gets into a game. What a mod needs of its game comes in the game folder.

## When the limit moves by itself

«Automático» is off until the player turns it on, and no mode turns it on: in a game with frames in between, a lower limit can take away more than it smooths. With it, `TargetKeeper` lowers it to the next even step when the game cannot hold the one chosen: after 15 seconds far from it, or half a minute when it nearly gets there. A stop with power to spare does not lower it, because the game would stop with any limit. It goes back up when there is clear room, and each time that this does not last it waits longer. After a loading screen it goes back at once to where it was. The 15 and 30 seconds are chosen, not measured: **still to be tried on the handheld.**

As the game opens, the options that another program has put back are sent once more. Later, only those that the plan has turned off, and once each time that the player comes to the game: the profiles of other programs turn them on again minutes after that. The player is told. If they go to another program and change them twice, they stay; without going anywhere nobody can tell them from a profile. A limit that is not ours is left alone.

## How the memory is shared out

The console has one memory for everything, and a part of it is set apart for the graphics. `MemoryNeed` keeps the most that a game has needed of each part, looked at every ten seconds while it is being played, and goes with its `Session`. `Advisor` recommends a change only when one part has been missing in a quarter of at least three minutes, in steps of 2 GB at most, and never takes it from where it would be missed:

- **More for the graphics,** if their part was 90 % full and the game was taking 1 GB or more of the rest, as long as 2.5 GB would still be free. If not, lower textures.
- **Less for the graphics,** if less than 1.5 GB was free of the rest, as long as the most that was used of their part still fits with 1 GB to spare. If not, closing other programs.

The player changes it in Armoury Crate, and the console has to start again, so it is for every game: nothing here changes it. Those numbers are chosen, not measured: **still to be tried** whether a game runs better after following the advice.

## The limit of the driver does not hold every game

The limit is AMD's Frame Rate Target Control, and AMD only offers it [in exclusive full screen](https://www.amd.com/en/products/software/adrenalin/frtc.html), from 30 to 200 FPS, with DirectX 9 to 12 and Vulkan. [ADLX](https://github.com/GPUOpen-LibrariesAndSDKs/ADLX/blob/main/SDK/Include/I3DSettings.h) says "in full-screen applications". Without borders it may work or not.

What was measured apart with PresentMon on a ROG Xbox Ally X, with v0.2.1 and in the menus, agrees:

| Game | Limit | FPS |
|---|---|---|
| Dead Cells, `Composed: Copy with GPU GDI` | 40 | 104–119 |
| Stellar Blade without borders | 30 | 35–46 |
| Stellar Blade in exclusive full screen | 30 | 29–36 |

`Composed: Copy with GPU GDI` is, for [PresentMon](https://github.com/GameTechDev/PresentMon/blob/main/README-ConsoleApplication.md), a game in a window. So `GameSession` says two things: that a game ignores the limit, after two windows of frames in a row more than 15 % over it, and, with the `ScreenMode` of each frame, whether it is in a window, which is why. `Independent Flip` does not tell full screen from borderless, so then nothing is said.

The panel needs the opposite: over a game in exclusive full screen it cannot be. So `Advisor` recommends one or the other depending on the game:

- **Without borders**, if the game has a limit of its own that SoraKami can read, or the player wants none.
- **Exclusive full screen**, if in a window it has been seen to ignore the limit and none of its own is known.

With v0.4.0 Dead Cells went at 120 in a window and at 40 in exclusive full screen, both with the limit in 40 and without Lossless Scaling open.

ADLX does not always say the limit there is: once another process has changed it, the objects that were already open go on giving the one from before. So the one that the player picks is sent whatever is read, once there is a way back for the limit written down. That somebody else has changed it may go unseen. **Still to be tried:** whether asking the same session for the object of the limit again gives the real one.

**Still to be tried on the handheld:** Radeon Chill with the same minimum and maximum is another way to limit, but it turns Anti-Lag and Boost off, and players do not agree on whether it works without borders, so it is not used.
