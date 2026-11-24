using OpenTap;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Runtime;

namespace FTS_DMM
{
    [Display("DMM Measure", Group: "FTS_DMM", Description: "Executes trigger sequence and fetches reading with limits check.")]
    public class DmmMeasure : BaseTestStep
    {
        #region Settings

        [Display("DMM", Group: "Hardware", Order: 1)]
        public GenericDmm Dmm { get; set; }

        [Display("Target Display", Group: "Hardware", Order: 2)]
        [EnabledIf(nameof(IsDualDisplaySupported), true, HideIfDisabled = true)]
        public DisplayTarget TargetDisplay { get; set; } = DisplayTarget.Primary;

        [Browsable(false)]
        public bool IsDualDisplaySupported =>
            Dmm != null && (DmmScpiRepository.GetDefinition(Dmm.Model)?.IsDualDisplay ?? false);

        [Display("Low Limit", Group: "Limits", Order: 10)]
        public double LowLimit { get; set; } = 0.0;

        [Display("High Limit", Group: "Limits", Order: 11)]
        public double HighLimit { get; set; } = 5.0;

        [Output]
        [Display("Measured Value", Group: "Output", Order: 20)]
        public double MeasuredValue { get; set; }

        [Output]
        [Display("Scientific Value", Group: "Output", Order: 21)]
        public string MeasuredValueFormatted => MeasuredValue.ToString("E2", CultureInfo.InvariantCulture);

        [Output]
        [Display("Measured Unit", Group: "Output", Order: 22)]
        public string MeasuredUnit { get; set; }



     
        #endregion

        public override void Run()
        {
            if (Dmm == null)
                throw new InvalidOperationException("DMM instrument is not assigned.");

 
            var def = DmmScpiRepository.GetDefinition(Dmm.Model)
                ?? throw new InvalidOperationException($"No definition found for model '{Dmm.Model}'.");

            DisplayTarget activeDisplay = IsDualDisplaySupported ? TargetDisplay : DisplayTarget.Primary;
            string displayIndex = (activeDisplay == DisplayTarget.Primary) ? "1" : "2";

            string activeFunction = (activeDisplay == DisplayTarget.Primary)
                 ? Dmm.ActiveFunctionPrimary
                  : Dmm.ActiveFunctionSecondary;

            var funcDef = def.Functions.FirstOrDefault(f => f.Name == activeFunction);
            string xmlUnit = funcDef?.Unit ?? "N/A";
            Log.Debug($"[Measure] ActiveFunction ({activeDisplay}): {activeFunction} → Unit: {xmlUnit}");


            string triggerSource = Dmm.ActiveTriggerSource;
            var sequence = def.Triggers.Sequences
                .FirstOrDefault(s => s.Name == triggerSource)
                ?? throw new InvalidOperationException(
                    $"No TriggerSequence found for source '{triggerSource}' on model '{Dmm.Model}'.");

            string rawResult = null;
            foreach (var step in sequence.Steps)
            {
                string cmd = step.Command?.Replace("{Display}", displayIndex) ?? "";
                if (string.IsNullOrEmpty(cmd))
                {
                    Log.Debug($"[Measure] Step '{step.Name}' skipped (empty command).");
                    continue;
                }
                if (step.Name == "Fetch")
                {
                    Log.Debug($"[Measure] TX (Fetch): {cmd}");
                    rawResult = Dmm.ExecuteCommand(cmd, expectQuery: true);
                    Log.Debug($"[Measure] RX: {rawResult}");
                }
                else
                {
                    Log.Debug($"[Measure] TX ({step.Name}): {cmd}");
                    Dmm.ExecuteCommand(cmd, expectQuery: false);
                }
            }

            if (string.IsNullOrWhiteSpace(rawResult))
            {
                Log.Error("DMM returned an empty response.");
                UpgradeVerdict(Verdict.Error);
                return;
            }

            string[] parts = rawResult.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (!double.TryParse(parts[0], NumberStyles.Any, CultureInfo.InvariantCulture, out double val))
            {
                Log.Error($"Could not parse numeric part: '{parts[0]}' (Raw: '{rawResult}')");
                UpgradeVerdict(Verdict.Error);
                return;
            }

            MeasuredValue = val;


            MeasuredUnit = (parts.Length > 1 && !string.IsNullOrWhiteSpace(parts[1]))
                ? parts[1].Trim()
                : xmlUnit;

            bool isPass = val >= LowLimit && val <= HighLimit;
            Verdict verdict = isPass ? Verdict.Pass : Verdict.Fail;
            UpgradeVerdict(verdict);

            PublishDouble(activeFunction, MeasuredValue, LowLimit, HighLimit, MeasuredUnit, verdict);

          
        }
    }
}
