using OpenTap;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;

namespace FTS_DMM
{
    [Display("DMM Function", Group: "FTS_DMM")]
    public class DmmFunction : TestStep
    {
        #region Settings

        [Display("DMM", Group: "Hardware", Order: 1)]
        public GenericDmm Dmm { get; set; }

        [Display("Target Display", Group: "Display", Order: 2)]
        [EnabledIf(nameof(IsDualDisplaySupported), true, HideIfDisabled = true)]
        public DisplayTarget TargetDisplay { get; set; } = DisplayTarget.Primary;

        [Browsable(false)]
        public bool IsDualDisplaySupported =>
            Dmm != null && (DmmScpiRepository.GetDefinition(Dmm.Model)?.IsDualDisplay ?? false);

        [Browsable(false)]
        public bool IsPrimaryDisplay => TargetDisplay == DisplayTarget.Primary;

        [Display("Function", Group: "Setup", Order: 3)]
        [AvailableValues(nameof(AvailableFunctions))]
        public string Function { get; set; } = "";

        [Display("Range", Group: "Setup", Order: 4)]
        [AvailableValues(nameof(AvailableRanges))]
        [EnabledIf(nameof(IsPrimaryDisplay), true, HideIfDisabled = true)]
        public string SelectedRange { get; set; } = "";

        [Display("Speed", Group: "Setup", Order: 5)]
        [AvailableValues(nameof(AvailableSpeeds))]
        [EnabledIf(nameof(IsPrimaryDisplay), true, HideIfDisabled = true)]
        public string SelectedSpeed { get; set; } = "";

        [Display("Trigger Source", Group: "Trigger", Order: 10)]
        [AvailableValues(nameof(AvailableTriggers))]
        [EnabledIf(nameof(IsPrimaryDisplay), true, HideIfDisabled = true)]
        public string SelectedTrigger { get; set; } = "Internal";

        #endregion

        #region Run

        public override void Run()
        {
            try
            {
                if (Dmm == null) throw new ArgumentNullException("DMM Hardware not assigned.");

                var def = DmmScpiRepository.GetDefinition(Dmm.Model)
                    ?? throw new Exception("Model definition missing.");

                Dmm.WaitForIdle();

                string displayIndex = IsPrimaryDisplay ? "1" : "2";
                var funcDef = def.Functions.FirstOrDefault(f => f.Name == Function);
                string funcToken = funcDef?.FuncScpiToken ?? "";

                string rangeScpi = funcDef?.Ranges.FirstOrDefault(r => r.Name == SelectedRange)?.ScpiValue ?? "";
                string speedScpi = DmmScpiRepository.GetAvailableSpeeds(Dmm.Model, Function)
                                       ?.FirstOrDefault(s => s.Name == SelectedSpeed)?.ScpiValue ?? "";

                // --- 1. FUNCTION ---
                if (!string.IsNullOrWhiteSpace(Function) && funcDef != null)
                {
                    string configCmd = IsPrimaryDisplay
                        ? funcDef.ConfigCommandPrimary
                        : funcDef.ConfigCommandSecondary;

                    string funcQuery = ResolveTokens(def.CommonCommands.FuncQuery, rangeScpi, speedScpi, displayIndex, funcToken);
                    string expected = !string.IsNullOrEmpty(funcDef.ScpiValue) ? funcDef.ScpiValue : configCmd;

                    if (!string.IsNullOrEmpty(configCmd))
                    {
                        Log.Info($"Setting Function: {Function} (Display {displayIndex})");
                        bool ok = Dmm.ScpiCommandValidated(
                            ResolveTokens(configCmd, rangeScpi, speedScpi, displayIndex, funcToken),
                            funcQuery,
                            expected);

                        if (!ok)
                        {
                            Log.Error($"Function verification failed: {Function}");
                            UpgradeVerdict(Verdict.Fail);
                            return;
                        }

                        if (IsPrimaryDisplay)
                            Dmm.ActiveFunctionPrimary = Function;
                        else
                            Dmm.ActiveFunctionSecondary = Function;

                        Log.Debug($"[Function] Stored Active Function ({(IsPrimaryDisplay ? "Primary" : "Secondary")}): {Function}");
                    }
                }

                // --- 2. RANGE (primary only) ---
                if (IsPrimaryDisplay && !string.IsNullOrWhiteSpace(SelectedRange) && !string.IsNullOrEmpty(rangeScpi))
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
                        Log.Info($"Setting Range: {SelectedRange}");
                        bool ok = Dmm.ScpiCommandValidated(finalCmd, finalQuery, expectedResp);

                        if (!ok)
                        {
                            Log.Error($"Range verification failed: {SelectedRange}");
                            UpgradeVerdict(Verdict.Fail);
                            return;
                        }
                    }
                }

                // --- 3. SPEED (primary only) ---
                if (IsPrimaryDisplay && !string.IsNullOrWhiteSpace(SelectedSpeed) && !string.IsNullOrEmpty(speedScpi))
                {
                    string rateCmd = ResolveTokens(def.CommonCommands.RateCommand, rangeScpi, speedScpi, displayIndex, funcToken);
                    string rateQuery = ResolveTokens(def.CommonCommands.RateQuery, rangeScpi, speedScpi, displayIndex, funcToken);

                    if (!string.IsNullOrEmpty(rateCmd))
                    {
                        Log.Info($"Setting Speed: {SelectedSpeed}");
                        bool ok = Dmm.ScpiCommandValidated(rateCmd, rateQuery, speedScpi);

                        if (!ok)
                        {
                            Log.Error($"Speed verification failed: {SelectedSpeed}");
                            UpgradeVerdict(Verdict.Fail);
                            return;
                        }
                    }
                }

                // --- 4. TRIGGER SOURCE (primary only) ---
                if (IsPrimaryDisplay && !string.IsNullOrWhiteSpace(SelectedTrigger))
                {
                    var trigSource = def.Triggers.Sources.FirstOrDefault(s => s.Name == SelectedTrigger);
                    if (trigSource != null && !string.IsNullOrEmpty(trigSource.Command))
                    {
                        Log.Info($"Setting Trigger: {SelectedTrigger}");
                        bool ok = Dmm.ScpiCommandValidated(
                            trigSource.Command,
                            def.CommonCommands.TriggerQuery,
                            trigSource.ScpiValue);

                        if (!ok)
                        {
                            Log.Error($"Trigger verification failed: {SelectedTrigger}");
                            UpgradeVerdict(Verdict.Fail);
                            return;
                        }
                    }
                }

                // --- Store active state on instrument for DmmMeasure ---
                if (IsPrimaryDisplay)
                    Dmm.ActiveTriggerSource = SelectedTrigger;

                Dmm.ActiveTargetDisplay = TargetDisplay;

                Dmm.WaitForIdle();

                UpgradeVerdict(Verdict.Pass);
            }
            catch (Exception ex)
            {
                Log.Error($"Step Failed: {ex.Message}");
                UpgradeVerdict(Verdict.Fail);
            }
        }

        #endregion

        #region Available Values

        public IEnumerable<string> AvailableFunctions =>
            DmmScpiRepository.GetDefinition(Dmm?.Model)?.Functions.Select(f => f.Name)
            ?? Enumerable.Empty<string>();

        public IEnumerable<string> AvailableRanges =>
            DmmScpiRepository.GetDefinition(Dmm?.Model)?.Functions
                .FirstOrDefault(f => f.Name == Function)?.Ranges.Select(r => r.Name)
            ?? Enumerable.Empty<string>();

        public IEnumerable<string> AvailableSpeeds
        {
            get
            {
                var list = new List<string> { "" };
                var speeds = DmmScpiRepository.GetAvailableSpeeds(Dmm?.Model, Function);
                if (speeds != null) list.AddRange(speeds.Select(s => s.Name));
                return list;
            }
        }

        public IEnumerable<string> AvailableTriggers =>
            DmmScpiRepository.GetDefinition(Dmm?.Model)?.Triggers?.Sources.Select(s => s.Name)
            ?? Enumerable.Empty<string>();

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
