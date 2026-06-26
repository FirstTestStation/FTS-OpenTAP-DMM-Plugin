# FTS_DMM

An [OpenTAP](https://www.opentap.io/) plugin providing test steps and instrument definitions for bench Digital Multimeters. Designed for automated validation, characterization, and production test plans.

> **Development note:** This plugin was developed with significant assistance from [Claude](https://www.anthropic.com/claude) (Anthropic AI). Claude contributed to the architecture design, C# implementation, XML definition format, SCPI command mapping, TapPlan generation, and this documentation. The instrument responses for the Fluke 8808A profile were validated against a physical unit; Claude helped interpret the results and align the simulator behavior accordingly.

---

## Supported Instruments

| Model | Interface | Dual Display | Simulator Profile |
|---|---|---|---|
| Fluke 8808A | RS-232 | ✓ | `Fluke_8808A_Sim.xml` |
| Keysight 34401A | RS-232 / GPIB | — | `Keysight_34401A_Sim.xml` |

Adding support for a new model requires only a new XML definition file — no C# code changes.

---

## Test Steps

The plugin exposes four test steps in the **FTS_DMM** group within the OpenTAP Editor.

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

### `DmmDirectCommand` — Send SCPI Command
Sends a SCPI command to the instrument. Three input modes:

| Mode | How to use |
|---|---|
| **Predefined** | Select from dropdown — list populated from `<Commands>` in the XML definition |
| **Custom** | Type any SCPI string directly into the command field |
| **Parameterized** | Select from `<CommandsWithParam>` — value fields appear for `{Value}` / `{Value1}` / `{Value2}` placeholders |

Optional validation: after sending the command, a follow-up query can be sent and its response compared against an expected value. The step verdict is set to `Pass` or `Fail` accordingly.

### `DmmDirectQuery` — Send SCPI Query
Sends a SCPI query and returns the response. Optionally validates the response.

| Property | Description |
|---|---|
| Predefined Query | Select from `<Queries>` in the XML definition |
| SCPI Query | Auto-filled from selection, or enter a custom query |
| Check Response | Enable to compare the response against an expected substring |
| Expected | Expected response string |
| Response | Output — the raw string returned by the instrument |

---

## Project Structure

```
FTS_DMM/
├── FTS_DMM.csproj
├── DmmFunction.cs           — Configure function / range / speed / trigger
├── DmmMeasure.cs            — Fetch reading with limits check
├── DmmDirectCommand.cs      — Send any SCPI command (predefined, custom, or parameterized)
├── DmmDirectQuery.cs        — Send any SCPI query with optional response validation
├── DmmModels.cs             — Data model classes (DmmDefinition, DmmFunction, DmmRange, etc.)
├── DmmScpiRepository.cs     — XML loader — parses instrument definitions at runtime
├── README.md
└── Definitions/
    ├── DmmModels.xml        — Fluke 8808A instrument definition
    └── Keysight_34401A.xml  — Keysight 34401A instrument definition
```

---

## XML Instrument Definition

Each instrument is defined in a single XML file. The driver loads the file at runtime using `Assembly.Location` — no hardcoded paths.

### Structure Overview

```xml
<DmmModels>
  <Dmm Model="Fluke_8808A" IsDualDisplay="true">

    <CommunicationSettings>
      <SuccessPrompt>=></SuccessPrompt>
    </CommunicationSettings>

    <GlobalSpeeds>
      <Speed Name="Fast" ScpiValue="F" />
      ...
    </GlobalSpeeds>

    <TriggerSettings>
      <Source Name="Internal" Command="TRIGGER 1" ScpiValue="1" />
      ...
    </TriggerSettings>

    <TriggerSequence Name="Internal">
      <Step Order="1" Name="Fetch" Command="MEAS{Display}?" />
    </TriggerSequence>

    <CommonCommands>
      <RangeCommand>RANGE {Range}</RangeCommand>
      <FuncQuery>FUNC{Display}?</FuncQuery>
      <AutoRangeCommand>AUTO</AutoRangeCommand>
      ...
    </CommonCommands>

    <Commands>
      <Command Name="WIRE2" Scpi="WIRE2" Description="Select 2-wire resistance mode" />
      ...
    </Commands>

    <CommandsWithParam>
      <Command Name="RELSET" Scpi="RELSET {Value}"
               Description="Set relative offset" ParamLabel="Offset Value" />
      <Command Name="MNMXSET" Scpi="MNMXSET {Value1},{Value2}"
               Description="Set Min/Max preset values"
               ParamLabel="Max Value" ParamLabel2="Min Value" />
      ...
    </CommandsWithParam>

    <Queries>
      <Query Name="MOD?" Scpi="MOD?" Description="Get active modifier bitmask" />
      ...
    </Queries>

    <RangeGroups>
      <RangeGroup Name="Volt_DC">
        <Range Name="200mV" ScpiValue="1" />
        <Range Name="2V"    ScpiValue="2" />
        ...
      </RangeGroup>
    </RangeGroups>

    <Function Name="DC Volt"
              ConfigCommandPrimary="VDC"
              ConfigCommandSecondary="VDC2"
              ScpiValue="VDC"
              RangeGroup="Volt_DC" />
    ...

  </Dmm>
</DmmModels>
```

### Parameterized Commands

Commands with runtime values use `{Value}`, `{Value1}`, and `{Value2}` placeholders:

```xml
<Command Name="RELSET"   Scpi="RELSET {Value}"            ParamLabel="Offset Value" />
<Command Name="COMPHI"   Scpi="COMPHI {Value}"            ParamLabel="High Limit" />
<Command Name="MNMXSET"  Scpi="MNMXSET {Value1},{Value2}" ParamLabel="Max Value"
                                                          ParamLabel2="Min Value" />
```

When selected in `DmmDirectCommand`, one or two input fields appear automatically. The second field is only shown when `{Value2}` is present in the template.

---

## Build

### Prerequisites
- .NET 6+ or .NET Framework 4.8
- OpenTAP 9.x

### Build the Plugin

```bash
dotnet build -c Release
```

### Create the OpenTAP Package

```bash
tap package create package.xml
```

This produces `FTS_DMM.TapPackage` containing the DLL and all XML definition files.

### Install

```bash
tap package install FTS_DMM.TapPackage
```

---

## Running Without Hardware

Use the companion **FTS_SIM** application to run TapPlans against a virtual instrument over a virtual COM port pair.

1. Create a virtual COM port pair (e.g. `COM10` ↔ `COM11`) using [com0com](https://sourceforge.net/projects/com0com/)
2. Start FTS_SIM on `COM10` with the appropriate profile:
   ```bash
   FTS_SIM.exe COM10 Profiles/Fluke_8808A_Sim.xml
   ```
3. Configure the FTS_DMM instrument resource in OpenTAP to connect to `COM11`
4. Run any TapPlan normally

The simulator replicates real instrument behavior including dynamic query state, parameterized command handling, and the `=>` success prompt used by the Fluke 8808A.

→ See [`FTS_SIM/README.md`](../FTS_SIM/README.md) for full simulator documentation.

---

## Fluke 8808A — Confirmed Behaviors

These behaviors were verified by running a full validation TapPlan on a physical Fluke 8808A unit:

| Behavior | Detail |
|---|---|
| `COMP?` returns `"PASS"` | Not `"1"` — the instrument returns a string verdict |
| `MOD?` with COMP active returns `68` | 64 (COMP bit) + 4 (FORMAT bit active simultaneously) |
| `RELSET?` returns value in mV | `RELSET 0.1` stores `0.1` V → `RELSET?` returns `"100"` |
| No `WIRE?` query | Only `WIRE2` and `WIRE4` setter commands exist |
| `*ESR?` returns `128` after `*RST` | PON (Power-On) bit is set |
| `*STB?` returns `16` | MAV bit — output buffer has data ready |
| `HOLDTHRESH?` persists last set value | Default after `*RST` is `3` (1% threshold) |

---

## Adding a New Instrument Model

1. Create a new XML file in `Definitions/` following the structure above
2. Set `Model` and `IsDualDisplay` on the `<Dmm>` element
3. Define `RangeGroups`, `Functions`, `Commands`, `CommandsWithParam`, and `Queries`
4. Add the file to `package.xml` under `<Files>`
5. Create a matching simulator profile in `FTS_SIM/Profiles/` for offline testing

No C# code changes required.

---

## License

MIT License — see [`LICENSE`](LICENSE) for details.
