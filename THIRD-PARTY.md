# Third-party components

ScreenOff's own code is under the PolyForm Noncommercial License 1.0.0 (see `LICENSE`). The driver is not part of the app: it is a separate
download (`drivers/SudoVDA-1.10.9.289.zip`) with SudoMaker's signed SudoVDA
1.10.9.289 driver files, unchanged.

Credit: the virtual display driver that makes ScreenOff possible is [SudoVDA](https://github.com/SudoMaker/SudoVDA)
by [SudoMaker](https://github.com/SudoMaker). Thank you.

| Component | Files | Author | Licence |
|---|---|---|---|
| [SudoVDA](https://github.com/SudoMaker/SudoVDA) virtual display driver | `SudoVDA.dll`, `.inf`, `.cat`, `.cer` | SudoMaker, parts © Microsoft | Its README offers "MIT and CC0 or Public Domain". Files derived from Microsoft's Indirect Display driver sample are under the [Microsoft Public License (MS-PL)](https://opensource.org/license/ms-pl-html). |
| [nefcon](https://github.com/nefarius/nefcon) | `nefconc.exe` | Nefarius Software Solutions | MIT (text included in the zip) |

## SudoVDA licence notes

- The driver files are redistributed unchanged, as compiled binaries only. ScreenOff contains no SudoVDA source.
- MS-PL: compiled code may only be redistributed under terms that comply with the MS-PL, and copyright,
  patent, trademark and attribution notices must be kept. Nothing here removes or changes them.
- MS-PL's patent grant ends for anyone who brings a patent claim over the software.
