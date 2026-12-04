# Third-party components

ScreenOff's own code is MIT licensed (see `LICENSE`). The driver is not part of the app: it is a separate
download (`SudoVDA-1.10.9.289.zip`, release `driver-1.10.9.289`) with files copied unchanged from an
Apollo 0.4.6 installation.

| Component | Files | Author | Licence |
|---|---|---|---|
| [SudoVDA](https://github.com/SudoMaker/SudoVDA) virtual display driver | `SudoVDA.dll`, `.inf`, `.cat`, `.cer` | SudoMaker | Its README says "MIT and CC0 or Public Domain". The repository has no LICENSE file and no releases of its own. |
| [nefcon](https://github.com/nefarius/nefcon) | `nefconc.exe` | Nefarius Software Solutions | MIT (text included in the zip) |
| [Apollo](https://github.com/ClassicOldSong/Apollo) | none of its own code | ClassicOldSong | GPL-3.0. It is where the driver build comes from. |

**Before making this repository public:** because SudoVDA ships no LICENSE file, confirm with SudoMaker that
redistributing the signed binaries is allowed, or remove the driver release and point users to Apollo.
