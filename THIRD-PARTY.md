# Third-party components

ScreenOff's own code is MIT licensed (see `LICENSE`). The driver is not part of the app: it is a separate
download (`drivers/SudoVDA-1.10.9.289.zip`) with SudoMaker's signed SudoVDA
1.10.9.289 driver files, unchanged.

Credit: the virtual display driver that makes ScreenOff possible is [SudoVDA](https://github.com/SudoMaker/SudoVDA)
by [SudoMaker](https://github.com/SudoMaker). Thank you.

| Component | Files | Author | Licence |
|---|---|---|---|
| [SudoVDA](https://github.com/SudoMaker/SudoVDA) virtual display driver | `SudoVDA.dll`, `.inf`, `.cat`, `.cer` | SudoMaker, parts © Microsoft | Its README offers "MIT and CC0 or Public Domain". The repository has no LICENSE file and no releases of its own. Files derived from Microsoft's Indirect Display driver sample are under the [Microsoft Public License (MS-PL)](https://opensource.org/license/ms-pl-html). |
| [nefcon](https://github.com/nefarius/nefcon) | `nefconc.exe` | Nefarius Software Solutions | MIT (text included in the zip) |

## SudoVDA licence notes

- The driver files are redistributed unchanged, as compiled binaries only. ScreenOff contains no SudoVDA source.
- MS-PL: compiled code may only be redistributed under terms that comply with the MS-PL, and copyright,
  patent, trademark and attribution notices must be kept. Nothing here removes or changes them.
- MS-PL's patent grant ends for anyone who brings a patent claim over the software.
- SudoMaker's MIT / CC0 grant comes only from a README line; a LICENSE file in their repository would be clearer.
- Not checked: the licences of the other projects SudoVDA's README thanks (IddSampleDriver forks, edid-generator).

**Before making this repository public:** ask SudoMaker to confirm (or add a LICENSE file) that redistributing
the signed binaries is fine, or remove the `drivers` folder and point users to the SudoVDA project.
