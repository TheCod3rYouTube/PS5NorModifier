# PS5 NOR Modifier

Read, edit and rebuild PlayStation 5 NOR dumps, and diagnose consoles over UART. One app for **Windows, Linux and
macOS**, covering every board: PS5 10xx, 11xx, 12xx, Slim (20xx, 21xx) and Pro (70xx).

**[⬇ Download the latest version](https://github.com/TheCod3rYouTube/PS5NorModifier/releases/latest)** ·
[Support the project](https://www.streamelements.com/thecod3r/tip)

![NOR Editor (dark mode)](docs/images/nor-editor-dark.png)

Useful when a console's NOR is corrupt or faulty, for example:

* No power at all: the console draws 0–8 mA on a bench power supply.
* Three beeps when the mains cable is plugged in.
* The console can't update.

It's also useful when a console can't update because its disc drive is faulty or doesn't match the motherboard: you
can convert the NOR from disc to digital edition so the update goes through. To use the drive again later, convert it
back with the matching serial number.

| Tab | What it does |
| --- | --- |
| **NOR Editor** | Open a `.bin` dump (or drop it on the window). Change the edition (disc or digital), region, model, console serial, motherboard serial, and WiFi and LAN MACs. Changed fields are highlighted, a list shows every pending change, and you save a modified copy. The original file is never touched unless you save over it. |
| **New from Skeleton** | Pick a board (PS5 10xx, 11xx, 12xx, Slim 20xx, Slim 21xx, Pro), take the console's values from its old dump or type them in, and write a new NOR based on that board's skeleton. |
| **UART** | Connect to a USB-TTL adapter, read the error log (`errlog 0…N`) with descriptions looked up automatically, clear the error log, send any custom command (the `:XX` checksum is added for you), and see all raw traffic. |
| **Error Codes** | Look up or search codes, download the uartcodes.com database for offline use or import an XML file, and choose online or offline lookups. |
| **Controller Tools** | Opens [DualShock Tools](https://dualshock-tools.github.io/) (calibration and testing for DualShock 4, DualSense and DualSense Edge) in Chrome, Edge or Brave if one is installed, or in your default browser. The site needs a WebHID browser; Firefox and Safari won't work. On Linux the page also gives the one-line udev rule that lets the browser open the controller. |
| **Settings** | Light, dark or system theme (also in the sidebar), errlog slots, UART timeout and the data folder. |

**File check:** every file the app opens (dumps, skeletons, old dumps) must be a `.bin` that starts with
`SONY COMPUTER ENTERTAINMENT INC` and is about 2 MB, or it is rejected with the reason.

**Edition, region and model** are linked. In a model like `CFI-1015A 01Y` (original) or `CFI-2016 B01Y`
(Slim/Pro), `10`/`20` is the series, `15`/`16` the region and `A`/`B` the edition (A = disc, B = digital); the rest
is kept as-is. Choosing a region changes the two region digits. On the skeleton page, picking a region with no model
entered builds one from the skeleton's model, e.g. `CFI-1103B 01Y` or `CFI-2103 B01Y`.

How the edition is stored depends on the console family, which the app reads from the type flag at `0x1C7010`:

| Flag at `0x1C7010` | Family | Where the edition lives |
| --- | --- | --- |
| `22 02 01 01` | PS5 (original) | Flag = Disc. The model letter normally matches. |
| `22 03 01 01` | PS5 (original) | Flag = Digital. The model letter normally matches. |
| `22 01 01 01` | PS5 Slim | Only in the model letter. The flag is the same for disc and digital. |
| `A2 01 01 01` | PS5 Pro | Only in the model letter. |

On an original console, changing the edition rewrites the flag, and the **Also change the model letter** box decides
whether the letter follows. A console whose flag and letter disagree (for example a disc board set to Digital on
purpose to update without a working drive) opens with a warning rather than an error, and the box starts unticked so
saving doesn't undo the conversion. On Slim and Pro, changing the edition only changes the model letter; the flag is
never touched.

**Which NOR fits which console**

* Original NORs (10xx, 11xx, 12xx) work on any original board. A Slim needs a Slim NOR and a Pro needs a Pro NOR.
  The app refuses to mix them: a skeleton, old dump or model number from another family is rejected.
* Disc edition (10xx–12xx): the disc drive must be the one that matches the serials in the NOR. With a different
  drive, discs won't load and updates end in a safe mode loop (error SU-101312). The app shows this note whenever
  you change the edition or a serial on an original console.
* A digital edition NOR disables the disc drive, even if one is fitted.
* Every NOR needs a console serial and a motherboard serial, whatever the console: without them it won't power on,
  not even a beep. On digital, Slim and Pro consoles they don't have to be the console's own, so you don't have to
  change them (many people still write the real ones). The app won't let a serial be blanked, refuses to build a
  NOR without one, and warns when you open a dump that's missing one.
* The region code doesn't affect how a console runs. Pro region codes (such as 19 and 21) aren't known yet, so the
  region is hidden on a Pro and its model's region digits are left as they are.

> Changing serials or MAC addresses will **not** unban a console. That can't be done through the NOR; if Sony
> won't lift a ban, the only fix is a board swap.

| | |
| --- | --- |
| ![New from Skeleton](docs/images/skeleton-light.png) | ![Changing the edition](docs/images/nor-editor-light.png) |

## Downloads

Every platform gets one self-contained file, so you don't need to install .NET. Download the zip for your system
from the Releases page:

| System | File |
| --- | --- |
| Windows 10/11 (Intel/AMD) | `PS5NorModifier-win-x64.zip` |
| Windows on ARM | `PS5NorModifier-win-arm64.zip` |
| Linux (x64 / ARM64) | `PS5NorModifier-linux-x64.zip` / `-linux-arm64.zip` |
| macOS (Apple Silicon / Intel) | `PS5NorModifier-osx-arm64.zip` / `-osx-x64.zip` |

* **Linux:** to use UART without root, add yourself to the serial group (`sudo usermod -aG dialout $USER`; on Arch
  it's `uucp`), then log out and back in. Adapters show up as `/dev/ttyUSB0` or `/dev/ttyACM0`.
* **macOS:** the build isn't signed. The first time, right-click the app and choose **Open**, or run
  `xattr -d com.apple.quarantine PS5NorModifier`. Adapters show up as `/dev/cu.usbserial-…`.
* **Windows:** adapters show up as `COM3` and so on. CH340 and CP210x adapters may need their vendor driver.

## Skeleton files

The app ships with a skeleton for every board, built in from sample dumps in `testdata/`:

| Board | Built-in skeleton |
| --- | --- |
| PS5 10xx | `PS5_10xx.bin` |
| PS5 11xx | `PS5_11xx.bin` |
| PS5 12xx | `PS5_12xx.bin` |
| PS5 Slim 20xx | `PS5_Slim_20xx.bin` |
| PS5 Slim 21xx | `PS5_Slim_21xx.bin` |
| PS5 Pro | `PS5_Pro.bin` |

The first time a board is used, its skeleton is copied into the app's `skeletons` folder. To use your own instead,
click **Add skeleton…** on that board; the file is checked and replaces the built-in one in the data folder.
**Use other file…** picks a skeleton for one build only.

To build a NOR, the app loads the skeleton and then writes in the edition, model, console serial, motherboard serial
and MACs. Each value comes from what you typed, or from the console's old dump when you leave the box empty. Nothing
else in the skeleton changes. A profile can also list extra `transplantRegions` (byte ranges copied from the old
dump), for example per-console data blocks; none are set by default.

> ⚠ Keep the original dump. Load every NOR you build in the NOR Editor and check it before flashing.

## Layouts

All offsets were checked against 14 real dumps covering 10xx, 11xx, 12xx, Slim and Pro boards, and they are the
same on every board:

| Value | Offset | Length | Notes |
| --- | --- | --- | --- |
| Type flag | `0x1C7010` | 4 | See the table above. |
| Motherboard serial | `0x1C7200` | 16 | |
| Console serial | `0x1C7210` | 17 | `00`-padded to 16 bytes; byte 17 stays `FF` unless used. |
| Model | `0x1C7230` | 32 | `00`-padded. |
| WiFi MAC | `0x1C73C0` | 3 × 6 | Three consecutive addresses (X, X+1, X+2), all written. |
| LAN MAC | `0x1C4020` | 6 | |

Each value is stored exactly once. If a future board differs, you can override the layout without a code change:

* The data folder holds `layouts.example.json` and `skeletons.example.json`, which list the built-in profiles.
* Copy one to `layouts.json` or `skeletons.json` and keep only the entries you change. An entry with the same `id`
  replaces the built-in one, and a new `id` adds a profile.
* Click **Reload layouts & skeleton profiles**, or restart the app.

```json
[
  {
    "id": "ps5-standard",
    "name": "PS5 (all boards)",
    "verified": true,
    "expectedSize": "0x200000",
    "editionFlagOffsets": ["0x1C7010"],
    "fields": [
      { "name": "ConsoleSerial",     "offset": "0x1C7210", "length": 17, "padTo": 16 },
      { "name": "MotherboardSerial", "offset": "0x1C7200", "length": 16 },
      { "name": "Model",             "offset": "0x1C7230", "length": 32 },
      { "name": "WifiMac",           "offset": "0x1C73C0", "length": 6, "kind": "Mac", "count": 3 },
      { "name": "LanMac",            "offset": "0x1C4020", "length": 6, "kind": "Mac" }
    ]
  }
]
```

**Data folder:** `%APPDATA%\PS5NorModifier` on Windows, `~/.config/PS5NorModifier` on Linux and
`~/Library/Application Support/PS5NorModifier` on macOS. If a folder named `data` sits next to the executable, the
app uses that instead (portable mode). The **Settings** tab has a button that opens it.

## Building from source

You need the [.NET 8 SDK](https://dotnet.microsoft.com/download).

```bash
dotnet run --project src/PS5NorModifier.App            # run
dotnet test PS5NorModifier.sln            # unit tests
dotnet publish src/PS5NorModifier.App -c Release -r win-x64   # or linux-x64, osx-arm64, ...
```

| Project | Contents |
| --- | --- |
| `src/PS5NorModifier.Core` | NOR parsing and editing, layouts, the skeleton builder, the UART protocol and client, and the error database. No UI code, so it can back a CLI later. |
| `src/PS5NorModifier.App` | The Avalonia desktop UI (MVVM). |
| `tests/PS5NorModifier.Core.Tests` | Tests for all of the above, with a fake console, a fake HTTP server and every dump in `testdata/`. |
| `testdata/` | Sample 2 MB dumps for every board. Six of them are built into the app as skeletons. |

`.github/workflows/build.yml` runs the tests and builds every download. Pushing a `v*` tag attaches the zips
to a GitHub release.

## Differences from the original apps

The original Windows-only PS5 NOR Modifier and UART-CL are kept in [`old/`](old/).


* Values are written at their offsets with the same padding as real dumps:
  * The console serial is padded with `00` up to 16 bytes, and byte 17 (`0x1C7220`) stays `FF` unless the serial
    is 17 characters long. A short serial written over a long one leaves nothing of the old one behind. The original
    app left the old tail, so `AJ163221892` over `G22201W9D16904457` became `AJ163221892904457`.
  * The model is stored at `0x1C7230` (e.g. `CFI-1015A 01Y`, padded with `00`).
* Only `0x1C7010` is treated as the type flag. The original apps also wrote `0x1C7030`, which holds board data on
  real dumps, so writing there corrupted the file.
* A Slim or Pro flag is never overwritten with an original-PS5 flag; their edition is changed through the model
  letter instead.
* The original GUI read the first flag offset twice, so some files showed the wrong edition. That's fixed.
* UART reads time out instead of hanging when the console doesn't answer. The `:XX` checksum on replies is stripped,
  and empty `FFFFFFFF` slots are skipped.
* If a lookup finds no exact entry, it falls back to the closest code that shares the same leading digits (labelled
  "closest match"). If the online lookup fails, it can fall back to the offline database.
