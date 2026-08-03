using FTS_DMM;
using OpenTap;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Reflection.Metadata;

namespace FTS_DMM
{
    [Display("DMM Command", Group: "FTS_DMM", Description: "Sends a SCPI command to the DMM. Select from predefined list or enter a custom command.")]
    public class DmmDirectCommand : BaseTestStep
    {
        [Display("DMM", Group: "Resources", Order: 1.1, Description: "The DMM instrument to communicate with.")]
        public GenericDmm Dmm { get; set; }

        // ── SECTION: Fixed command (no parameter) ────────────────────────────

        [Display("Command", Group: "Command", Order: 2.1,
            Description: "Select a predefined command from the instrument definition.")]
        [AvailableValues(nameof(AvailableCommands))]
        public string SelectedCommand
        {
            get => _selectedCommand;
            set { _selectedCommand = value; SyncScpiFromSelection(); }
        }
        private string _selectedCommand = "";

        // Auto-filled from predefined selection, or enter a custom SCPI command
        [Display("SCPI Command", Group: "Command", Order: 2.2,
            Description: "The SCPI command to send. Auto-filled from predefined selection, or enter a custom command.")]
        public string ScpiCommand { get; set; } = "";

        // ── SECTION: Parameterized command ───────────────────────────────────

        [Display("Command w/ Parameter", Group: "Command w/ Parameter", Order: 3.1,
            Description: "Select a parameterized command — a Value field will appear below.")]
        [AvailableValues(nameof(AvailableParamCommands))]
        public string SelectedParamCommand
        {
            get => _selectedParamCommand;
            set { _selectedParamCommand = value; SyncParamCommandFromSelection(); }
        }
        private string _selectedParamCommand = "";

        // Template shown read-only so user can see the {Value1}/{Value2} placeholders
        [Display("SCPI Template", Group: "Command w/ Parameter", Order: 3.2,
            Description: "SCPI template auto-filled from selection. Placeholders replaced by values below.")]
        public string ScpiParamTemplate { get; set; } = "";

        // First parameter — visible when a parameterized command is selected
        [EnabledIf(nameof(HasParamCommand), true, HideIfDisabled = true)]
        [Display("Parameter Value", Group: "Command w/ Parameter", Order: 3.3,
            Description: "Value substituted into {Value} or {Value1} placeholder.")]
        public string ParameterValue { get; set; } = "";

        // Second parameter — visible only for two-parameter commands (e.g. MNMXSET)
        [EnabledIf(nameof(HasTwoParams), true, HideIfDisabled = true)]
        [Display("Parameter Value 2", Group: "Command w/ Parameter", Order: 3.4,
            Description: "Value substituted into {Value2} placeholder (e.g. Min Value for MNMXSET).")]
        public string ParameterValue2 { get; set; } = "";

        // ── SECTION: Validation ──────────────────────────────────────────────

        [Display("Validate?", Group: "Validation", Order: 4.1,
            Description: "Send a query after the command to verify it was accepted.")]
        public bool Validate { get; set; } = false;

        [EnabledIf(nameof(Validate), true)]
        [Display("Predefined Query", Group: "Validation", Order: 4.2,
            Description: "Select a predefined query from the instrument definition.")]
        [AvailableValues(nameof(AvailableQueries))]
        public string SelectedQuery
        {
            get => _selectedQuery;
            set { _selectedQuery = value; SyncQueryFromSelection(); }
        }
        private string _selectedQuery = "";

        [EnabledIf(nameof(Validate), true)]
        [Display("Validation Query", Group: "Validation", Order: 4.3,
            Description: "Query to verify state. Auto-filled from predefined selection, or enter a custom query.")]
        public string ValidationQuery { get; set; } = "";

        [EnabledIf(nameof(Validate), true)]
        [Display("Expected Response", Group: "Validation", Order: 4.4,
            Description: "Expected string from the validation query.")]
        public string ExpectedResponse { get; set; } = "";

        // ── Available value lists ─────────────────────────────────────────────

        [Browsable(false)]
        public IEnumerable<string> AvailableCommands
        {
            get
            {
                var list = new List<string> { "" };
                var cmds = DmmScpiRepository.GetDefinition(Dmm?.Model)?.Commands;
                if (cmds != null)
                    list.AddRange(cmds.Select(c => $"{c.Scpi} — {c.Description}"));
                return list;
            }
        }

        [Browsable(false)]
        public IEnumerable<string> AvailableParamCommands
        {
            get
            {
                var list = new List<string> { "" };
                var cmds = DmmScpiRepository.GetDefinition(Dmm?.Model)?.CommandsWithParam;
                if (cmds != null)
                    list.AddRange(cmds.Select(c => $"{c.Name} — {c.Description}"));
                return list;
            }
        }

        [Browsable(false)]
        public IEnumerable<string> AvailableQueries
        {
            get
            {
                var list = new List<string> { "" };
                var queries = DmmScpiRepository.GetDefinition(Dmm?.Model)?.Queries;
                if (queries != null)
                    list.AddRange(queries.Select(q => $"{q.Scpi} — {q.Description}"));
                return list;
            }
        }

        // True when a parameterized command template is loaded
        [Browsable(false)]
        public bool HasParamCommand => !string.IsNullOrWhiteSpace(ScpiParamTemplate);

        // True when the loaded template requires two parameters (contains {Value2})
        [Browsable(false)]
        public bool HasTwoParams => HasParamCommand && ScpiParamTemplate.Contains("{Value2}");

        // ── Run ──────────────────────────────────────────────────────────────
        public override void Run()
        {
            try
            {
                if (Dmm == null) throw new ArgumentNullException("Dmm");

                // Resolve which command to send — parameterized takes priority over fixed
                string commandToSend = ResolveCommand();

                if (string.IsNullOrWhiteSpace(commandToSend))
                {
                    Log.Warning("No command specified — step skipped.");
                    UpgradeVerdict(Verdict.Fail);
                    return;
                }

                Log.Info($"Sending: {commandToSend}");

                if (Validate)
                {
                    // Send command
                    Dmm.ExecuteCommand(commandToSend, expectQuery: false);

                    // Send validation query and compare response
                    string actual = (Dmm.ExecuteCommand(ValidationQuery, expectQuery: true) ?? "").Trim();
                    bool isMatch = actual.Equals(ExpectedResponse.Trim(), StringComparison.OrdinalIgnoreCase);
                    Verdict verdict = isMatch ? Verdict.Pass : Verdict.Fail;
                    UpgradeVerdict(verdict);

                    if (isMatch)
                        Log.Info($"VERDICT PASS: {ValidationQuery} returned '{actual}' (expected '{ExpectedResponse}')");
                    else
                        Log.Error($"VERDICT FAIL: {ValidationQuery} returned '{actual}' (expected '{ExpectedResponse}')");

                    PublishString(commandToSend, actual, ExpectedResponse, ExpectedResponse, "strcmp", verdict);
                }
                else
                {
                    Dmm.ExecuteCommand(commandToSend, expectQuery: false);
                    UpgradeVerdict(Verdict.Pass); // command sent with no validation requested — treat as Pass
                }

                Dmm.WaitForIdle();
            }
            catch (Exception ex)
            {
                Log.Error($"Step Failed: {ex.Message}");
                UpgradeVerdict(Verdict.Fail);
            }
        }


        // ── Private helpers ──────────────────────────────────────────────────

        // Resolve final SCPI string — parameterized command takes priority
        private string ResolveCommand()
        {
            if (!string.IsNullOrWhiteSpace(ScpiParamTemplate))
            {
                string resolved = ScpiParamTemplate
                    .Replace("{Value1}", ParameterValue?.Trim() ?? "")  // two-param form
                    .Replace("{Value2}", ParameterValue2?.Trim() ?? "")  // second param
                    .Replace("{Value}", ParameterValue?.Trim() ?? ""); // single-param form
                return resolved;
            }
            return ScpiCommand?.Trim() ?? "";
        }

        // Always overwrites ScpiCommand when a predefined selection changes
        private void SyncScpiFromSelection()
        {
            if (string.IsNullOrWhiteSpace(SelectedCommand)) return;
            var def = DmmScpiRepository.GetDefinition(Dmm?.Model);
            if (def?.Commands == null) return;

            string scpi = SelectedCommand.Contains(" — ")
                ? SelectedCommand.Split(new[] { " — " }, StringSplitOptions.None)[0].Trim()
                : SelectedCommand.Trim();

            var match = def.Commands.FirstOrDefault(c => c.Scpi == scpi);
            if (match != null)
                ScpiCommand = match.Scpi;
        }

        // Always overwrites ScpiParamTemplate when a parameterized selection changes
        private void SyncParamCommandFromSelection()
        {
            if (string.IsNullOrWhiteSpace(SelectedParamCommand))
            {
                ScpiParamTemplate = "";
                return;
            }

            var def = DmmScpiRepository.GetDefinition(Dmm?.Model);
            if (def?.CommandsWithParam == null) return;

            string name = SelectedParamCommand.Contains(" — ")
                ? SelectedParamCommand.Split(new[] { " — " }, StringSplitOptions.None)[0].Trim()
                : SelectedParamCommand.Trim();

            var match = def.CommandsWithParam.FirstOrDefault(c => c.Name == name);
            if (match != null)
                ScpiParamTemplate = match.Scpi; // e.g. "RELSET {Value}"
        }

        // Always overwrites ValidationQuery when a predefined query selection changes
        private void SyncQueryFromSelection()
        {
            if (string.IsNullOrWhiteSpace(SelectedQuery)) return;
            var def = DmmScpiRepository.GetDefinition(Dmm?.Model);
            if (def?.Queries == null) return;

            string scpi = SelectedQuery.Contains(" — ")
                ? SelectedQuery.Split(new[] { " — " }, StringSplitOptions.None)[0].Trim()
                : SelectedQuery.Trim();

            var match = def.Queries.FirstOrDefault(q => q.Scpi == scpi);
            if (match != null)
                ValidationQuery = match.Scpi;
        }
    }
}
