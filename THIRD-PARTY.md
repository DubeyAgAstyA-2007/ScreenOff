# Third-party components

ScreenOff's own code is MIT licensed (see `LICENSE`). The driver is not part of the app: it is a separate
download (`SudoVDA-1.10.9.289.zip`, release `driver-1.10.9.289`) with files copied unchanged from an
Apollo 0.4.6 installation.

| Component | Files | Author | Licence |
|---|---|---|---|
| [SudoVDA](https://github.com/SudoMaker/SudoVDA) virtual display driver | `SudoVDA.dll`, `.inf`, `.cat`, `.cer` | SudoMaker, parts © Microsoft | Its README offers "MIT and CC0 or Public Domain". The repository has no LICENSE file and no releases of its own. Files derived from Microsoft's Indirect Display driver sample are under the [Microsoft Public License (MS-PL)](https://opensource.org/license/ms-pl-html). |
| [nefcon](https://github.com/nefarius/nefcon) | `nefconc.exe` | Nefarius Software Solutions | MIT (text included in the zip) |
| [Apollo](https://github.com/ClassicOldSong/Apollo) | none of its own code | ClassicOldSong | GPL-3.0. It is where the driver build comes from. |

## SudoVDA licence notes

- The driver files are redistributed unchanged, as compiled binaries only. ScreenOff contains no SudoVDA source.
- MS-PL: compiled code may only be redistributed under terms that comply with the MS-PL, and copyright,
  patent, trademark and attribution notices must be kept. Nothing here removes or changes them.
- MS-PL's patent grant ends for anyone who brings a patent claim over the software.
- SudoMaker's MIT / CC0 grant comes only from a README line; a LICENSE file in their repository would be clearer.
- Not checked: the licences of the other projects SudoVDA's README thanks (IddSampleDriver forks, edid-generator).

**Before making this repository public:** ask SudoMaker to confirm (or add a LICENSE file) that redistributing
the signed binaries is fine, or remove the driver release and point users to Apollo.
