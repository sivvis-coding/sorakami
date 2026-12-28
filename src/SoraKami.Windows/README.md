# Windows

Everything that only exists on Windows: PresentMon, the AMD driver (ADLX), Steam, the gamepad, power.

- **Offers:** `Adlx`, `AsusPower` for the watts, which it only touches when Armoury Crate and the power plan agree on the mode there is (to write them has yet to be tried on a console), `FrameCapture`, `GameWatcher`, `SteamLibrary`, `SteamPictures`, `SteamUnlocked`, `Machine`, `Vortex`, `NexusKey`, which keeps the key of the player, `Impostors`, `Gamepad`, `Summon` with the `Calls` that the player has chosen, which listens to XInput and to Raw Input (`RawPad`) because in Xbox mode the first one only tells whoever is in front, `PanelLink`, the link with which Game Bar opens the panel, `FrontWindow`, which also knows Game Bar and puts it away, and says where a game draws and what makes a window one that is only to be looked at, `StartWithWindows`, `XboxMode`, and `Tool`, which runs a command line program of the player without a window, all at once or line by line.
- **To start with Windows** it is one more on the list of Settings > Apps > Startup. In Xbox mode [those wait](https://support.microsoft.com/en-us/topic/windows-gaming-full-screen-experience-67fb8d12-5467-4a95-8adf-0a10789576ab) until the player goes to the desktop, unless they choose *Start at log in* there. No program can choose it for them, so `StartWithWindows.ShowList` takes them to it.
- **Knows:** Games and Performance, whose interfaces it implements.
- **Must not:** decide anything. It reads, writes what it is told, and reports problems. Only a picture that cannot be had is not worth one.
