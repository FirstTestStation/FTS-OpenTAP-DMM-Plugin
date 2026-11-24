using OpenTap;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Xml.Serialization;

namespace FTS_DMM
{
    [Display("DMM Function", Group: "FTS_DMM")]
    public class DmmFunction : TestStep
    {
        #region Settings

        public DmmFunction()
        {
            Dbg("ctor");
        }

        private GenericDmm _dmm;

        [Display("DMM", Group: "Hardware", Order: 1)]
        public GenericDmm Dmm
        {
            get => _dmm;
            set
            {
                _dmm = value;
                Dbg($"Dmm set -> {(value == null ? "null" : "Model='" + value.Model + "'")}");
            }
        }

        [Display("Target Display", Group: "Display", Order: 2)]
        [EnabledIf(nameof(IsDualDisplaySupported), true, HideIfDisabled = true)]
        public DisplayTarget TargetDisplay { get; set; } = DisplayTarget.Primary;

        [Browsable(false)]
        public bool IsDualDisplaySupported
        {
            get
            {
                bool r = Dmm != null && (DmmScpiRepository.GetDefinition(Dmm.Model)?.IsDualDisplay ?? false);
                Dbg($"get IsDualDisplaySupported = {r}");
                return r;
            }
        }

        [Browsable(false)]
        public bool IsPrimaryDisplay
        {
            get
            {
                bool r = TargetDisplay == DisplayTarget.Primary;
                Dbg($"get IsPrimaryDisplay = {r}");
                return r;
            }
        }

        // ------------------------------------------------------------------------------
        // Stored in the TapPlan: DMM-independent ALIASES (hidden in the editor).
        // ------------------------------------------------------------------------------
        [Browsable(false)] public string FunctionAlias { get; set; } = "";
        [Browsable(false)] public string RangeAlias { get; set; } = "";
        [Browsable(false)] public string SpeedAlias { get; set; } = "";
        [Browsable(false)] public string TriggerAlias { get; set; } = "Internal";

        // ------------------------------------------------------------------------------
        // Shown in the editor: the NAMES of the selected DMM (not saved in the TapPlan).
        // Reading converts alias -> name of the current DMM; writing converts name -> alias.
        // ------------------------------------------------------------------------------
        [Display("Function", Group: "Setup", Order: 3)]
        [AvailableValues(nameof(AvailableFunctions))]
        [Browsable(true)] // XmlIgnore hides a setting from the editor unless Browsable(true) is explicit
        [XmlIgnore]
        public string Function
        {
            get => Safe("Function", () => GetCurrentFunction()?.Name, FunctionAlias);
            set { FunctionAlias = DmmScpiRepository.ToAlias(GetDefinition()?.Functions, f => f.Name, f => f.Alias, value); Dbg($"set Function '{value}' -> FunctionAlias='{FunctionAlias}'"); }
        }

        [Display("Range", Group: "Setup", Order: 4)]
        [AvailableValues(nameof(AvailableRanges))]
        [EnabledIf(nameof(IsPrimaryDisplay), true, HideIfDisabled = true)]
        [Browsable(true)] // XmlIgnore hides a setting from the editor unless Browsable(true) is explicit
        [XmlIgnore]
        public string SelectedRange
        {
            get => Safe("SelectedRange", () => GetCurrentFunction()?.Ranges.FirstOrDefault(r => r.Alias == RangeAlias)?.Name, RangeAlias);
            set { RangeAlias = DmmScpiRepository.ToAlias(GetCurrentFunction()?.Ranges, r => r.Name, r => r.Alias, value); Dbg($"set SelectedRange '{value}' -> RangeAlias='{RangeAlias}'"); }
        }

        [Display("Speed", Group: "Setup", Order: 5)]
        [AvailableValues(nameof(AvailableSpeeds))]
        [EnabledIf(nameof(IsPrimaryDisplay), true, HideIfDisabled = true)]
        [Browsable(true)] // XmlIgnore hides a setting from the editor unless Browsable(true) is explicit
        [XmlIgnore]
        public string SelectedSpeed
        {
            get => Safe("SelectedSpeed", () => GetCurrentSpeeds()?.FirstOrDefault(s => s.Alias == SpeedAlias)?.Name, SpeedAlias);
            set { SpeedAlias = DmmScpiRepository.ToAlias(GetCurrentSpeeds(), s => s.Name, s => s.Alias, value); Dbg($"set SelectedSpeed '{value}' -> SpeedAlias='{SpeedAlias}'"); }
        }

        [Display("Trigger Source", Group: "Trigger", Order: 10)]
        [AvailableValues(nameof(AvailableTriggers))]
        [EnabledIf(nameof(IsPrimaryDisplay), true, HideIfDisabled = true)]
        [Browsable(true)] // XmlIgnore hides a setting from the editor unless Browsable(true) is explicit
        [XmlIgnore]
        public string SelectedTrigger
        {
            get => Safe("SelectedTrigger", () => DmmScpiRepository.FindTriggerSource(GetDefinition(), TriggerAlias)?.Name, TriggerAlias);
            set { TriggerAlias = DmmScpiRepository.ToAlias(GetDefinition()?.Triggers?.Sources, s => s.Name, s => s.Alias, value); Dbg($"set SelectedTrigger '{value}' -> TriggerAlias='{TriggerAlias}'"); }
        }

        #endregion

        #region Current DMM lookups

        private DmmDefinition GetDefinition() => DmmScpiRepository.GetDefinition(Dmm?.Model);

        private DmmFuncSet GetCurrentFunction() => DmmScpiRepository.FindFunction(GetDefinition(), FunctionAlias);

        private List<DmmSpeed> GetCurrentSpeeds() => DmmScpiRepository.GetAvailableSpeeds(Dmm?.Model, FunctionAlias);

        // A getter must never throw: an exception while the editor reads a setting empties the whole panel.
        private string Safe(string label, Func<string> read, string fallback)
        {
            try
            {
                string r = read();
                Dbg($"get {label} = '{r ?? "<null> -> fallback '" + fallback + "'"}' (Dmm model='{Dmm?.Model}')");
                return r ?? fallback;
            }
            catch (Exception ex)
            {
                Dbg($"get {label} THREW {ex.GetType().Name}: {ex.Message}{Environment.NewLine}{ex.StackTrace}");
                return fallback;
            }
        }

        private void Dbg(string message) =>
            Debug.WriteLine($"[DmmFunction#{GetHashCode():X}] {message}");

        #endregion

        #region Run

        public override void Run()
        {
            try
            {
                Dbg($"Run: Dmm model='{Dmm?.Model}', FunctionAlias='{FunctionAlias}', RangeAlias='{RangeAlias}', SpeedAlias='{SpeedAlias}', TriggerAlias='{TriggerAlias}'");
                if (Dmm == null) throw new ArgumentNullException("DMM Hardware not assigned.");

                var def = DmmScpiRepository.GetDefinition(Dmm.Model)
                    ?? throw new Exception("Model definition missing.");

                // ------------------------------------------------------------------
                // Resolve the aliases (stored in the TapPlan) to the entries of the DMM
                // currently assigned. Done BEFORE sending anything so an incompatible
                // TapPlan never leaves the instrument half-configured.
                // ------------------------------------------------------------------
                string displayIndex = IsPrimaryDisplay ? "1" : "2";

                var funcDef = DmmScpiRepository.FindFunction(def, FunctionAlias);
                if (!string.IsNullOrWhiteSpace(FunctionAlias) && funcDef == null)
                {
                    FailStep($"Function '{FunctionAlias}' is not supported by {Dmm.Model}.");
                    return;
                }

                string funcToken = funcDef?.FuncScpiToken ?? "";

                DmmRange rangeDef = null;
                if (!string.IsNullOrWhiteSpace(RangeAlias) && funcDef != null)
                    rangeDef = funcDef.Ranges.FirstOrDefault(r => r.Alias == RangeAlias);
                if (IsPrimaryDisplay && !string.IsNullOrWhiteSpace(RangeAlias) && funcDef != null && rangeDef == null)
                {
                    FailStep($"Range '{RangeAlias}' is not available for '{funcDef.Name}' on {Dmm.Model}.");
                    return;
                }

                DmmSpeed speedDef = null;
                if (!string.IsNullOrWhiteSpace(SpeedAlias))
                    speedDef = DmmScpiRepository.GetAvailableSpeeds(Dmm.Model, FunctionAlias)
                                   ?.FirstOrDefault(s => s.Alias == SpeedAlias);
                if (IsPrimaryDisplay && !string.IsNullOrWhiteSpace(SpeedAlias) && speedDef == null)
                {
                    FailStep($"Speed '{SpeedAlias}' is not available for '{funcDef?.Name}' on {Dmm.Model}.");
                    return;
                }

                DmmTriggerSource trigSource = null;
                if (!string.IsNullOrWhiteSpace(TriggerAlias))
                    trigSource = DmmScpiRepository.FindTriggerSource(def, TriggerAlias);
                if (IsPrimaryDisplay && !string.IsNullOrWhiteSpace(TriggerAlias) && trigSource == null)
                {
                    FailStep($"Trigger source '{TriggerAlias}' is not supported by {Dmm.Model}.");
                    return;
                }

                string rangeScpi = rangeDef?.ScpiValue ?? "";
                string speedScpi = speedDef?.ScpiValue ?? "";

                Dmm.WaitForIdle();

                // --- 1. FUNCTION ---
                if (!string.IsNullOrWhiteSpace(FunctionAlias) && funcDef != null)
                {
                    string configCmd = IsPrimaryDisplay
                        ? funcDef.ConfigCommandPrimary
                        : funcDef.ConfigCommandSecondary;

                    string funcQuery = ResolveTokens(def.CommonCommands.FuncQuery, rangeScpi, speedScpi, displayIndex, funcToken);
                    string expected = !string.IsNullOrEmpty(funcDef.ScpiValue) ? funcDef.ScpiValue : configCmd;

                    if (!string.IsNullOrEmpty(configCmd))
                    {
                        Log.Info($"Setting Function: {FunctionAlias} -> {funcDef.Name} (Display {displayIndex})");
                        bool ok = Dmm.ScpiCommandValidated(
                            ResolveTokens(configCmd, rangeScpi, speedScpi, displayIndex, funcToken),
                            funcQuery,
                            expected);

                        if (!ok)
                        {
                            Log.Error($"Function verification failed: {funcDef.Name}");
                            UpgradeVerdict(Verdict.Fail);
                            return;
                        }

                        // Store the instrument-specific Name (not the Alias): DmmMeasure looks it up in the XML.
                        if (IsPrimaryDisplay)
                            Dmm.ActiveFunctionPrimary = funcDef.Name;
                        else
                            Dmm.ActiveFunctionSecondary = funcDef.Name;

                        Log.Debug($"[Function] Stored Active Function ({(IsPrimaryDisplay ? "Primary" : "Secondary")}): {funcDef.Name}");
                    }
                }

                // --- 2. RANGE (primary only) ---
                if (IsPrimaryDisplay && rangeDef != null && !string.IsNullOrEmpty(rangeScpi))
                {
                    string finalCmd, finalQuery, expectedResp;

                    if (rangeScpi == "AUTO")
                    {
                        finalCmd = ResolveTokens(def.CommonCommands.AutoRangeCommand, rangeScpi, speedScpi, displayIndex, funcToken);
                        finalQuery = ResolveTokens(def.CommonCommands.AutoRangeQuery, rangeScpi, speedScpi, displayIndex, funcToken);
                        expectedResp = def.CommonCommands.AutoRangeExpectedValue;
                    }
                    else
                    {
                        string rangeTemplate = !string.IsNullOrEmpty(funcDef?.RangeCommand)
                            ? funcDef.RangeCommand
                            : def.CommonCommands.RangeCommand;

                        finalCmd = ResolveTokens(rangeTemplate, rangeScpi, speedScpi, displayIndex, funcToken);
                        finalQuery = ResolveTokens(def.CommonCommands.RangeQuery, rangeScpi, speedScpi, "1", funcToken);
                        expectedResp = rangeScpi;
                    }

                    if (!string.IsNullOrEmpty(finalCmd))
                    {
                        Log.Info($"Setting Range: {RangeAlias} -> {rangeDef.Name}");
                        bool ok = Dmm.ScpiCommandValidated(finalCmd, finalQuery, expectedResp);

                        if (!ok)
                        {
                            Log.Error($"Range verification failed: {rangeDef.Name}");
                            UpgradeVerdict(Verdict.Fail);
                            return;
                        }
                    }
                }

                // --- 3. SPEED (primary only) ---
                if (IsPrimaryDisplay && speedDef != null && !string.IsNullOrEmpty(speedScpi))
                {
                    string rateCmd = ResolveTokens(def.CommonCommands.RateCommand, rangeScpi, speedScpi, displayIndex, funcToken);
                    string rateQuery = ResolveTokens(def.CommonCommands.RateQuery, rangeScpi, speedScpi, displayIndex, funcToken);

                    if (!string.IsNullOrEmpty(rateCmd))
                    {
                        Log.Info($"Setting Speed: {SpeedAlias} -> {speedDef.Name}");
                        bool ok = Dmm.ScpiCommandValidated(rateCmd, rateQuery, speedScpi);

                        if (!ok)
                        {
                            Log.Error($"Speed verification failed: {speedDef.Name}");
                            UpgradeVerdict(Verdict.Fail);
                            return;
                        }
                    }
                }

                // --- 4. TRIGGER SOURCE (primary only) ---
                if (IsPrimaryDisplay && trigSource != null && !string.IsNullOrEmpty(trigSource.Command))
                {
                    Log.Info($"Setting Trigger: {TriggerAlias} -> {trigSource.Name}");
                    bool ok = Dmm.ScpiCommandValidated(
                        trigSource.Command,
                        def.CommonCommands.TriggerQuery,
                        trigSource.ScpiValue);

                    if (!ok)
                    {
                        Log.Error($"Trigger verification failed: {trigSource.Name}");
                        UpgradeVerdict(Verdict.Fail);
                        return;
                    }
                }

                // --- Store active state on instrument for DmmMeasure ---
                // Instrument-specific Name: DmmMeasure matches trigger sequences by it.
                if (IsPrimaryDisplay)
                    Dmm.ActiveTriggerSource = trigSource?.Name ?? TriggerAlias;

                Dmm.ActiveTargetDisplay = TargetDisplay;

                Dmm.WaitForIdle();

                UpgradeVerdict(Verdict.Pass);
            }
            catch (Exception ex)
            {
                Dbg($"Run THREW {ex.GetType().Name}: {ex.Message}{Environment.NewLine}{ex.StackTrace}");
                Log.Error($"Step Failed: {ex.Message}");
                UpgradeVerdict(Verdict.Fail);
            }
        }

        private void FailStep(string message)
        {
            Log.Error(message);
            UpgradeVerdict(Verdict.Fail);
        }

        #endregion

        #region Available Values (names of the selected DMM)

        [Browsable(false)]
        public IEnumerable<string> AvailableFunctions
        {
            get
            {
                var l = (GetDefinition()?.Functions.Select(f => f.Name).Distinct() ?? Enumerable.Empty<string>()).ToList();
                Dbg($"get AvailableFunctions count={l.Count} (Dmm model='{Dmm?.Model}', repo models={DmmScpiRepository.GetModels().Count()})");
                return l;
            }
        }

        [Browsable(false)]
        public IEnumerable<string> AvailableRanges
        {
            get
            {
                var l = (GetCurrentFunction()?.Ranges.Select(r => r.Name).Distinct() ?? Enumerable.Empty<string>()).ToList();
                Dbg($"get AvailableRanges count={l.Count} (FunctionAlias='{FunctionAlias}')");
                return l;
            }
        }

        [Browsable(false)]
        public IEnumerable<string> AvailableSpeeds
        {
            get
            {
                var list = new List<string> { "" };
                var speeds = GetCurrentSpeeds();
                if (speeds != null) list.AddRange(speeds.Select(s => s.Name));
                var result = list.Distinct().ToList();
                Dbg($"get AvailableSpeeds count={result.Count} (FunctionAlias='{FunctionAlias}')");
                return result;
            }
        }

        [Browsable(false)]
        public IEnumerable<string> AvailableTriggers
        {
            get
            {
                var l = (GetDefinition()?.Triggers?.Sources.Select(s => s.Name).Distinct() ?? Enumerable.Empty<string>()).ToList();
                Dbg($"get AvailableTriggers count={l.Count}");
                return l;
            }
        }

        #endregion

        #region Helpers

        private string ResolveTokens(string template, string rangeScpi, string speedScpi = "",
                                     string display = "1", string funcToken = "")
        {
            if (string.IsNullOrEmpty(template)) return "";
            return template
                .Replace("{Range}",   rangeScpi  ?? "")
                .Replace("{Speed}",   speedScpi  ?? "")
                .Replace("{Display}", display)
                .Replace("{Func}",    funcToken  ?? "");
        }

        #endregion
    }
}
