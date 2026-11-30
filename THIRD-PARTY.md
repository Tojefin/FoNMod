# Third-party components

This project (FoNMod) is unofficial and is NOT affiliated with the developers of
Force of Nature. The game, its assets and its code remain the property of their
owners; nothing belonging to the game is redistributed here (no game binaries,
no decompiled game sources, no decrypted game assets).

| Component | License | How it is used / obtained |
|---|---|---|
| Lib.Harmony 2.2.2 (0Harmony.dll) | MIT | Runtime patching library; extracted from the official NuGet package by `build.ps1`; shipped in release zips |
| Mono.Cecil 0.11.5 | MIT | IL patching in `FoNPatcher.exe` (dev/install time); extracted from the official NuGet package; shipped in release zips |
| SlimDX (2.0.13.43) | MIT | Game's own graphics/input library; mod code compiles against it. Obtained from your installed game (`fetch-tools.ps1` copies it into `tools\ref\`); NOT redistributed in git. Release zips do not include it — the game already ships it |
| dnSpyEx 6.6.0 | GPL-3.0 | Dev-only decompiler (`tools\dnSpy`), downloaded by `fetch-tools.ps1`; not redistributed |
| de4dot (de4dot-cex) | GPL-3.0 | Dev-only deobfuscation helper (`tools\de4dot`), optional, downloaded manually; not redistributed |
| .NET Framework compilers (csc) | Microsoft | System component used for building; not redistributed |

The FoNMod source code itself (loader, patcher, mods, scripts, docs) is licensed under the
MIT License — see `LICENSE`.

Anti-DRM statement: FoNMod does not bypass, disable or circumvent any protection. The game's
Steam authentication (Encrypted App Ticket) remains fully intact; the mod only runs after the
game has been launched legitimately through Steam.
