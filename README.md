# FTS_DMM OpenTAP Plugin 800-1105-xxx

An [OpenTAP](https://www.opentap.io/) plugin providing test steps and instrument definitions for bench Digital Multimeters. Designed for automated validation, characterization, and production test plans.

> **Development note:** This plugin was developed with significant assistance from [Claude](https://www.anthropic.com/claude) (Anthropic AI). Claude contributed to the architecture design, C# implementation, XML definition format, SCPI command mapping, TapPlan generation, and this documentation. The instrument responses for the Fluke 8808A profile were validated against a physical unit.

---

## Supported Instruments

| Model | Interface | Dual Display | Validation status |
|---|---|---|---|
| Fluke 8808A | RS-232 | ✓ | Verified |
| Keysight 34401A | RS-232 / GPIB | | Simulated |

See *Validation status* below for the meaning of each status.

Adding support for a new model requires only a new XML definition file — no C# code changes.

---

## Test Steps

The plugin exposes four test steps in the **FTS_DMM** group within the OpenTAP Editor. A typical sequence starts with **DmmFunction** to configure the measurement, followed by **DmmMeasure** to read the value and apply limits. **DmmDirectCommand** and **DmmDirectQuery** give direct SCPI access.

All steps use the DMM instrument driver (see *Instrument Driver* below) through their **DMM** property.

### `DmmFunction` — Configure Measurement
Configures the DMM for a specific measurement function, range, speed, and trigger source. Must precede a `DmmMeasure` step.

| Property | Description |
|---|---|
| Target Display | `Primary` or `Secondary` (dual-display instruments) |
| Function | DC Volt, AC Volt, AC+DC rms Volt, DC Current, AC Current, AC+DC rms Current, Resistance, Frequency, Continuity, Diode |
| Range | Auto or fixed range — list populated from XML per function |
| Speed | Fast / Medium / Slow (instrument-dependent) |
| Trigger | Internal / Bus (`*TRG`) / External Rear |

### `DmmMeasure` — Read and Validate
Executes the trigger sequence and fetches a reading from the instrument. Applies pass/fail limits.

| Property | Description |
|---|---|
| Target Display | `Primary` or `Secondary` |
| Low Limit | Minimum acceptable value |
| High Limit | Maximum acceptable value |
| Measured Value | Output — populated after execution |
| Measured Unit | Output — populated after execution (e.g. `VDC` in Format 2) |

An open input on the resistance function is reported by the instrument as an overload (`9.9E+37`), which is outside any realistic limit and ends the step with a **Fail** verdict.

### `DmmDirectCommand` — Send SCPI Command
Sends a SCPI command to the instrument. Three input modes:

| Mode | How to use |
|---|---|
| **Predefined** | Select from dropdown — list populated from `<Commands>` in the XML definition |
| **Custom** | Type any SCPI string directly into the command field |
| **Parameterized** | Select from `<CommandsWithParam>` — value fields appear for `{Value}` / `{Value1}` / `{Value2}` placeholders |

Optional validation: after sending the command, a follow-up query can be sent and its response compared against an expected value. The step verdict is set to `Pass` or `Fail` accordingly.

### `DmmDirectQuery` — Send SCPI Query
Sends a SCPI query and returns the response. Optionally validates the response, either as text or as a number.

| Property | Description |
|---|---|
| Predefined Query | Select from `<Queries>` in the XML definition. Only its alias is saved in the TapPlan |
| Custom SCPI Query | Raw SCPI query, used only when no predefined query is selected. Not portable between DMMs |
| Actual SCPI | Read-only — the SCPI that will really be sent to the selected DMM |
| Check Response? | Enable to compare the response against an expected value |
| Match Mode | `Substring` (default) or `Numeric` |
| Expected Substring | `Substring` mode — validation passes if this string is found anywhere in the response (case-insensitive) |
| Expected Value | `Numeric` mode — the number the response must match |
| Absolute Tolerance | `Numeric` mode — validation passes if the absolute difference between the response and the expected value is at most this tolerance (default `1E-06`) |
| Response Output | Output — the raw string returned by the instrument |

In `Numeric` mode the first comma-separated field of the response is converted to a number, whatever the regional settings of the computer. Scientific notation (`+100.00E-3`) and trailing spaces are accepted. If the response is not a number (empty response, text), the step fails with a message that shows the response received.

Use `Numeric` mode when the format of the answer differs between instruments or between a real and a simulated unit, for example a stored offset returned as `0.1` by one DMM and `+100.00E-3` by another. Use `Substring` for identification strings and status words.

TapPlans saved before the *Match Mode* property existed load in `Substring` mode and behave as before.

### Instrument Driver

The DMM instrument is the SCPI communication layer shared by all test steps. Its **Model** property is the exact model name of the XML definition (`Fluke_8808A` or `Keysight_34401A`) and is used to look up the commands, functions, ranges and queries in the XML repository.

---

## Installation

To install the `FTS_DMM` plugin, two methods are available: download the TapPackage from the **Releases** section of this repository, or, if modifications are required, clone the repository and build it.

### Method 1: Download from Releases

1. **Download the Package**:
    - Go to the [Releases](https://github.com/FirstTestStation/FTS-OpenTAP-DMM-Plugin/releases) section of the repository.
    - Download the latest `FTS_DMM.<version>.TapPackage` file from the **Assets** list.

2. **Install the Package using the OpenTAP Package Manager**:
    - Launch the OpenTAP Package Manager.
    - Click on the **`+`** button to open the file explorer, navigate to the downloaded file, and select the **TapPackage** to install.
    - Once the installation is complete, close the Package Manager.

### Method 2: Clone and Build

1. **Clone the Repository**:
    ```sh
    git clone https://github.com/FirstTestStation/FTS-OpenTAP-DMM-Plugin.git
    ```

2. **Build and Pack** the project in Visual Studio (see the *Build* section).

3. **Install the Package using the OpenTAP Package Manager**:
    - Launch the OpenTAP Package Manager.
    - Click on the **`+`** button to open the file explorer, navigate to the cloned directory (`bin/release/*.TapPackage`), and select the **TapPackage** to install.
    - Once the installation is complete, close the Package Manager.

---

## Validation

The OpenTAP plugin test steps have been verified by running a validation TapPlan. No other instrument was required to perform the validation.

The validation of the test steps does not verify the functionality of the instrument; it only verifies that the test steps execute the commands and provide the expected answers.

The validation TapPlan must not be considered a selftest of the instrument.

The package ships the validation plans, the bench settings they need and the log of the validation run. They are installed under `Packages/FTS_DMM/Validation/` (the log is in the `Logs/` sub-folder).

| File | Purpose | Status |
|---|---|---|
| `Fluke_8808A_Validation_[Verified].TapPlan` | Full validation of the Fluke 8808A | Verified & Simulated|
| `Keysight_34401A_Validation_[Simulated].TapPlan` | Validation plan for the Keysight 34401A | Not Tested |
| `DMM.TapSettings` | Bench settings: the DMM instrument entry named `DMM` that the plans reference | — |
| `Logs/Fluke_8808A-<date>.txt` | Log of the validation run on the real Fluke 8808A, kept as the evidence behind the **Verified** status | — |

### Validation status

Each validation plan and each supported instrument has one of three statuses:

| Status | Meaning |
|---|---|
| **Verified** | The validation TapPlan was run against the real instrument and every step ended with a **PASS** verdict. |
| **Simulated** | The validation TapPlan was run against a simulated instrument only ([FTS Simulator](https://github.com/FirstTestStation/FTS_Simulator)). Not yet run against the real instrument, and a **PASS** on each step is not guaranteed. |
| **Not Tested** | No validation TapPlan has been run for this instrument. |

The status is shown in three places: the *Validation status* column of *Supported Instruments*, the *Status* column above, and the name of the root step of the TapPlan, for example `Fluke 8808A [Verified]`.

> **Note:** The validation plan of the Keysight 34401A has not been run against hardware. Its XML definition is built from the instrument programming manual and has not been validated on a physical unit.

> **Note:** A physical or simulated DMM needs to be present to run the validation plan. With a simulated instrument, a **PASS** on each test step is not guaranteed.

> **Note:** Some steps of the Fluke 8808A plan measure the instrument input with the HI and LO terminals shorted (REL, RELSET and compare tests). Short the input terminals before running the plan on a physical unit.

### Preparation

Before running a validation plan, the instrument must be defined in **Keysight Connection Expert**:

1. Connect the DMM to the computer (RS-232 or GPIB).
2. Open **Keysight Connection Expert** and check that the instrument is detected under *Devices and Interfaces*, with its communication settings matching the instrument configuration.
3. Define the alias **`DMM`** for the instrument address. This is the address name already selected in the imported `DMM.TapSettings`, so the plans work without any change in the instrument settings. In Keysight Connection Expert, the alias is set in the instrument properties as the VISA alias.
4. Test the communication with **Interactive IO**: send the `*IDN?` query and check that the instrument returns its identification string.

> **Note:** Connection Expert is used here as an example. Any other tool that can define the resource and test the communication can be used instead, such as NI-MAX or a Python script (for example with PyVISA).

If the instrument is not defined, or if its name differs from the one in the bench settings, the plugin cannot open the connection and the validation plan will fail on the first step. To use another name, select it in the instrument settings after the import (see below).

### Using them

1. Import `DMM.TapSettings` from the Bench Settings window (*Settings → Bench*, **Import**), or recreate the instrument there and name it `DMM`.
2. In the instrument settings, check that the address is `8088A` (the alias defined in Keysight Connection Expert), or select the model (`Fluke_8808A` or `Keysight_34401A`) and the alias of your own instrument.
3. Load the validation plan in the OpenTAP Editor: select **File → Open** (or `Ctrl+O`), go to the `Packages/FTS_DMM/Validation/` folder of the OpenTAP installation, and open the plan that matches your instrument (`Fluke_8808A_True_Validation.TapPlan` or `Keysight_34401A_Validation.TapPlan`).
4. Check that each step shows the `DMM` instrument without a warning icon. If a step shows a warning, the instrument was not found in the bench settings (see step 1).
5. Click **Run** to start the plan and check that every step ends with a **PASS** verdict.

---

## XML Instrument Definition

Each instrument is described by one XML file in the `DmmModels/` folder. The driver loads it at runtime, so the instrument behaviour is **configurable without touching the C# code**: edit the XML, rebuild the package, and the change is available in the test steps.

An XML file can define:

- **Model and display type:** the model name and whether the instrument has a dual display.
- **Communication:** the prompt the instrument returns after a successful command.
- **Speeds and trigger sources:** the values offered in `DmmFunction`, each with its SCPI command.
- **Trigger sequence:** the SCPI steps executed by `DmmMeasure` to trigger and fetch a reading.
- **Common commands:** range, auto-range and function query commands shared by all functions.
- **Functions and ranges:** the measurement functions (DC Volt, Resistance, ...), their SCPI configuration commands for the primary and secondary display, and the range list of each function.
- **Commands, parameterized commands and queries:** any SCPI command or query of the instrument can be added to the XML. They then appear in the predefined lists of `DmmDirectCommand` and `DmmDirectQuery`, so new SCPI commands can be exposed without writing code.

Parameterized commands use the placeholders `{Value}`, `{Value1}` and `{Value2}` in their SCPI string. In `DmmDirectCommand`, one input field appears per placeholder.

Do not repeat in `<Commands>` or `<Queries>` what the common commands, the functions or the trigger sequence already cover (range, speed, function query, trigger query, auto-range, local). Those settings are configured through `DmmFunction` and `DmmMeasure`.

### Aliases

Every selectable entry of the XML carries an **`Alias`**:

| Attribute | Role |
|---|---|
| `Alias` | Standard, DMM-independent name, a single word. **This is the value stored in the TapPlan.** |
| `Name` | Label of the instrument-specific entry (display only). |
| `Scpi` | What is actually sent to the instrument. Each XML maps the alias to its own SCPI. |

Aliases are defined for functions, speeds, trigger sources, `<Commands>`, `<CommandsWithParam>` and `<Queries>`.

The same alias can therefore hide different SCPI on each model. A `DmmDirectQuery` step that stores the alias of a predefined query runs on any DMM whose XML defines that alias, and its results are published under the alias, so the result files are identical whatever the instrument.

A TapPlan saved with one DMM can therefore run on another one without edits, as long as the alias exists in the XML of the target model. If it does not, the step fails with a clear message. The **Fluke 8808A** XML is the reference vocabulary, because it is the profile validated on hardware: the other XML files reuse its alias names. Alias names must not be changed once TapPlans use them.

---
## Build

### Prerequisites
- Visual Studio 2022 or later with the .NET 9 SDK (`net9.0-windows`)
- OpenTAP 9.x (restored automatically through the `OpenTAP` NuGet package)
- Git, with the full history and the tags of the repository (no shallow clone)

### Versioning

The package version is computed by OpenTAP's *Git assisted versioning*:

- `package.xml` uses `Version="$(GitVersion)"`, and the DLL receives the same version.
- The `.gitversion` file at the root of the repository sets the first three numbers:
  ```
  version = 1.0.0
  ```
- The rest comes from the Git history:

| Build from | Resulting version |
|---|---|
| Commit with an **annotated tag** `vX.Y.Z` | `X.Y.Z` (release) |
| Branch `main` / `master` / `develop`, no tag | `X.Y.Z-beta.N+<hash>` |
| Any other branch | `X.Y.Z-alpha.N.M+<hash>.<branch>` |

Only **annotated** tags are recognized.

To preview the version, run from the project output folder (`FTS_DMM\bin\Release`):

```powershell
.\tap sdk gitversion
```

### Build and Pack (Visual Studio)

1. Check the version with `.\tap sdk gitversion`.
2. Set the configuration to **Release** (the package is only created in Release).
3. In Solution Explorer, right-click the project and select **Pack**.

This produces `FTS_DMM.<version>.TapPackage` containing the DLL, all XML definition files (`DmmModels/`) and the validation files (`Validation/`: TapPlans, `DMM.TapSettings` and the validation log).

### Releasing a new version

1. Update `version` in `.gitversion` if the number changes, then commit all changes.
2. Create and push an annotated tag:
   ```sh
   git tag -a v1.0.0 -m "version 1.0.0"
   git push origin v1.0.0
   ```
3. Check that `.\tap sdk gitversion` returns exactly `1.0.0`, then build in **Release** and pack.
4. Attach the `.TapPackage` to a GitHub release.

> **Warning:** Never move or reuse a tag after a package has been published. Fix the problem in a new patch version instead.
---

## Adding a New Instrument Model

1. Create a new XML file in `DmmModels/` following the structure above.
2. Set `Model` and `IsDualDisplay` on the `<Dmm>` element.
3. Define `RangeGroups`, `Functions`, `Commands`, `CommandsWithParam`, and `Queries`.
4. Reuse the existing **aliases** (see *Aliases*) so that TapPlans stay portable between models, using the Fluke 8808A XML as the reference. Map each alias to the SCPI of the new instrument.
5. Keep `<Commands>` and `<Queries>` short: leave out what the common commands, functions and trigger sequence already cover.
6. Optionally add a validation plan in `Validation/`. `DmmModels/*.xml`, `Validation/*.TapPlan` and `Validation/*.TapSettings` are included in the package by wildcard, so `package.xml` needs no change.

No C# code changes required.

---

## License

MIT License — see [`LICENSE`](LICENSE) for details.
