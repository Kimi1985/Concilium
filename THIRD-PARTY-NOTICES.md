# Concilium — Third-party notices

**English first. Italian version below ("Versione italiana").**

Concilium is Copyright (C) 2026 Danilo De Simone, Dino Apicella (AGPL-3.0-or-later).
Concilium uses the software parts listed here. Each part keeps its own license.
All these licenses allow use inside a program that Concilium releases under **AGPL-3.0-or-later**.
When you give the Concilium program (`Concilium.exe`) to other people, you must keep these notices with it.

## Summary

| Part | Version | License | Use in Concilium |
|---|---|---|---|
| NAudio (and sub-packages Core, Wasapi, WinMM, WinForms, Asio, Midi) | 2.2.1 | MIT | Audio capture and playback |
| Concentus | 2.2.2 | BSD 3-Clause (Opus license) | Opus voice codec |
| .NET 8 runtime and Windows Forms | 8.0.33 | MIT (plus permissive third-party licenses, see section 3) | Runtime and user interface |
| `Streaming/MfComInterfaces.cs` (derived from NAudio) | — | MIT | Windows Media Foundation interfaces |
| Windows Media Foundation, DXGI, Windows API | — | Part of Windows (not redistributed) | Video encoding and screen capture |

## 1. NAudio

Copyright 2020 Mark Heath (as in the `license.txt` file of the NAudio project).

```
MIT License

Copyright 2020 Mark Heath

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

The file `Streaming/MfComInterfaces.cs` contains code derived from NAudio. It keeps the same MIT license.

## 2. Concentus (Opus codec for .NET)

Concentus is a C# port of the Opus codec. It uses the Opus license (BSD 3-Clause).
The NuGet package lists these copyright holders: Skype Limited, Xiph.Org Foundation, CSIRO,
Microsoft Corporation, Jean-Marc Valin, Gregory Maxwell, Mark Borgerding, Timothy B. Terriberry
and Logan Stromberg.

```
Copyright (c) by various holding parties, including (but not limited to):
Skype Limited, Xiph.Org Foundation, CSIRO, Microsoft Corporation,
Jean-Marc Valin, Gregory Maxwell, Mark Borgerding, Timothy B. Terriberry,
Logan Stromberg. All rights are reserved by their respective holders.

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are met:

- Redistributions of source code must retain the above copyright notice,
  this list of conditions and the following disclaimer.

- Redistributions in binary form must reproduce the above copyright notice,
  this list of conditions and the following disclaimer in the documentation
  and/or other materials provided with the distribution.

- Neither the name of Internet Society, IETF or IETF Trust, nor the names of
  specific contributors, may be used to endorse or promote products derived
  from this software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS"
AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE
IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT OWNER OR CONTRIBUTORS BE LIABLE
FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL
DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR
SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER
CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY,
OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
```

## 3. .NET runtime and Windows Forms

Copyright (c) .NET Foundation and Contributors.
License: MIT.

The self-contained `Concilium.exe` includes the .NET runtime and Windows Forms
(packages `microsoft.netcore.app.runtime.win-x64` and `microsoft.windowsdesktop.app.runtime.win-x64`, version 8.0.33).
The license files of these packages are in the `licenses` folder of this project:

- `licenses/dotnet-LICENSE.txt`: the MIT license of the .NET runtime. The Windows Desktop package has the same text.
- `licenses/dotnet-THIRD-PARTY-NOTICES.txt`: the notices of the third-party code inside the .NET runtime.
  These licenses are permissive (for example MIT, BSD, Apache 2.0, zlib and Unicode).

All these files are also inside `Concilium.exe`. Open them with **Settings → Information → License…**.
When you give the executable to other people, also give them the `licenses` folder.

## 4. Windows components

Concilium calls Windows components (Media Foundation, DXGI, Core Audio, Win32 API).
Windows provides them. Concilium does not include them. Microsoft's Windows license applies.

## 5. Notes

- The copyright lines of NAudio and Concentus were checked against the NAudio `license.txt` file and the
  license page of the Concentus 2.2.2 NuGet package (December 2026).
- The text above is not legal advice.
- The license of Concilium itself is **AGPL-3.0-or-later** (SPDX identifier). The complete text is in the
  `LICENSE.txt` file of this project. Always keep that file in every release.

---

# Concilium — Avvisi sui componenti di terzi

## Versione italiana

Concilium è Copyright (C) 2026 Danilo De Simone, Dino Apicella (AGPL-3.0-or-later).
Concilium usa le parti di software elencate qui. Ogni parte mantiene la sua licenza.
Tutte queste licenze permettono l'uso in un programma che Concilium rilascia con licenza **AGPL-3.0-or-later**.
Quando dai il programma Concilium (`Concilium.exe`) ad altre persone, devi tenere questi avvisi insieme a esso.

## Riepilogo

| Parte | Versione | Licenza | Uso in Concilium |
|---|---|---|---|
| NAudio (e sotto-pacchetti Core, Wasapi, WinMM, WinForms, Asio, Midi) | 2.2.1 | MIT | Cattura e riproduzione audio |
| Concentus | 2.2.2 | BSD a 3 clausole (licenza Opus) | Codec vocale Opus |
| Runtime .NET 8 e Windows Forms | 8.0.33 | MIT (più licenze permissive di terzi, vedi sezione 3) | Runtime e interfaccia utente |
| `Streaming/MfComInterfaces.cs` (derivato da NAudio) | — | MIT | Interfacce di Windows Media Foundation |
| Windows Media Foundation, DXGI, API di Windows | — | Parte di Windows (non ridistribuita) | Codifica video e cattura dello schermo |

## 1. NAudio

Copyright 2020 Mark Heath. Il testo della licenza MIT è nella sezione inglese (sezione 1).

Il file `Streaming/MfComInterfaces.cs` contiene codice derivato da NAudio. Mantiene la stessa licenza MIT.

## 2. Concentus (codec Opus per .NET)

Concentus è un porting in C# del codec Opus. Usa la licenza Opus (BSD a 3 clausole).
Il pacchetto NuGet elenca questi titolari del copyright: Skype Limited, Xiph.Org Foundation, CSIRO,
Microsoft Corporation, Jean-Marc Valin, Gregory Maxwell, Mark Borgerding, Timothy B. Terriberry
e Logan Stromberg. Il testo della licenza è nella sezione inglese (sezione 2).

## 3. Runtime .NET e Windows Forms

Copyright (c) .NET Foundation e collaboratori.
Licenza: MIT.

Il file `Concilium.exe` autonomo include il runtime .NET e Windows Forms
(pacchetti `microsoft.netcore.app.runtime.win-x64` e `microsoft.windowsdesktop.app.runtime.win-x64`, versione 8.0.33).
I file di licenza di questi pacchetti sono nella cartella `licenses` di questo progetto:

- `licenses/dotnet-LICENSE.txt`: la licenza MIT del runtime .NET. Il pacchetto Windows Desktop ha lo stesso testo.
- `licenses/dotnet-THIRD-PARTY-NOTICES.txt`: gli avvisi del codice di terzi dentro il runtime .NET.
  Sono licenze permissive (per esempio MIT, BSD, Apache 2.0, zlib e Unicode).

Tutti questi file sono anche dentro `Concilium.exe`. Si aprono con **Settaggi → Informazioni → Licenza…**.
Quando dai l'eseguibile ad altre persone, dai anche la cartella `licenses`.

## 4. Componenti di Windows

Concilium usa componenti di Windows (Media Foundation, DXGI, Core Audio, API Win32).
Li fornisce Windows. Concilium non li include. Vale la licenza di Windows di Microsoft.

## 5. Note

- Le righe di copyright di NAudio e Concentus sono state controllate sul file `license.txt` di NAudio e sulla
  pagina della licenza del pacchetto NuGet Concentus 2.2.2 (dicembre 2026).
- Il testo sopra non è una consulenza legale.
- La licenza di Concilium è **AGPL-3.0-or-later** (identificatore SPDX). Il testo completo è nel file
  `LICENSE.txt` di questo progetto. Tieni sempre questo file in ogni versione rilasciata.
