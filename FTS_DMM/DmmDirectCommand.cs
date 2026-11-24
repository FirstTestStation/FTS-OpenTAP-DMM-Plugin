using FTS_DMM;
using OpenTap;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Xml.Serialization;

namespace FTS_DMM
{
    [Display("DMM Command", Group: "FTS_DMM", Description: "Sends a SCPI command to the DMM. Select from the predefined list of the DMM (stored as a DMM-independent alias in the TapPlan) or enter a custom command.")]
    public class DmmDirectCommand : BaseTestStep
    {
        [Display("DMM", Group: "Resources", Order: 1.1, Description: "The DMM instrument to communicate with.")]
        public GenericDmm Dmm { get; set; }

        // ── Stored in the TapPlan: DMM-independent ALIASES (hidden) ───────────
        [Browsable(false)] public string CommandAlias { get; set; } = "";
        [Browsable(false)] public string ParamCommandAlias { get; set; } = "";
        [Browsable(false)] public string QueryAlias { get; set; } = "";

        private DmmDefinition Definition => DmmScpiRepository.GetDefinition(Dmm?.Model);

        // ── SECTION: Fixed command (no parameter) ────────────────────────────

        [Display("Command", Group: "Command", Order: 2.1,
            Description: "Select a predefined command of the selected DMM.")]
        [AvailableValues(nameof(AvailableCommands))]
        [Browsable(true)] // XmlIgnore hides a setting from the editor unless Browsable(true) is explicit
        [XmlIgnore]
        public string SelectedCommand
        {
            get
            {
                var c = DmmScpiRepository.FindCommand(Definition, CommandAlias);
                return c != null ? DmmScpiRepository.CommandLabel(c) : CommandAlias;
            }
            set => CommandAlias = DmmScpiRepository.ToAlias(Definition?.Commands, DmmScpiRepository.CommandLabel, c => c.Alias, value);
        }

        [Display("Custom SCPI Command", Group: "Command", Order: 2.2,
            Description: "Raw SCPI sent as-is (NOT portable between DMMs). Used only when no predefined command is selected.")]
        [EnabledIf(nameof(NoAliasSelected), true)]
        public string ScpiCommand { get; set; } = "";

        [Display("Actual SCPI", Group: "Command", Order: 2.3,
            Description: "SCPI that will really be sent to the selected DMM (read-only).")]
        [Browsable(true)] // XmlIgnore hides a setting from the editor unless Browsable(true) is explicit
        [XmlIgnore]
        public string ActualScpi
        {
            get
            {
                if (Dmm == null) return "";
                return ResolveCommand(out string cmd, out string error) ? cmd : error;
            }
        }

        // ── SECTION: Parameterized command ───────────────────────────────────

        [Display("Command w/ Parameter", Group: "Command w/ Parameter", Order: 3.1,
            Description: "Select a parameterized command — a Value field will appear below.")]
        [AvailableValues(nameof(AvailableParamCommands))]
        [Browsable(true)] // XmlIgnore hides a setting from the editor unless Browsable(true) is explicit
        [XmlIgnore]
        public string SelectedParamCommand
        {
            get
            {
                var c = DmmScpiRepository.FindParamCommand(Definition, ParamCommandAlias);
                return c != null ? DmmScpiRepository.ParamCommandLabel(c) : ParamCommandAlias;
            }
            set => ParamCommandAlias = DmmScpiRepository.ToAlias(Definition?.CommandsWithParam, DmmScpiRepository.ParamCommandLabel, c => c.Alias, value);
        }

        // Read-only: resolved from the DMM definition, never stored in the TapPlan
        [Display("SCPI Template", Group: "Command w/ Parameter", Order: 3.2,
            Description: "SCPI template of the selected DMM (read-only). Placeholders are replaced by the values below.")]
        [Browsable(true)] // XmlIgnore hides a setting from the editor unless Browsable(true) is explicit
        [XmlIgnore]
        public string ScpiParamTemplate =>
            DmmScpiRepository.FindParamCommand(Definition, ParamCommandAlias)?.Scpi ?? "";

        [EnabledIf(nameof(HasParamCommand), true, HideIfDisabled = true)]
        [Display("Parameter Value", Group: "Command w/ Parameter", Order: 3.3,
            Description: "Value substituted into {Value} or {Value1} placeholder.")]
        public string ParameterValue { get; set; } = "";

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
            Description: "Select a predefined query of the selected DMM. Only its alias is saved in the TapPlan.")]
        [AvailableValues(nameof(AvailableQueries))]
        [Browsable(true)] // XmlIgnore hides a setting from the editor unless Browsable(true) is explicit
        [XmlIgnore]
        public string SelectedQuery
        {
            get
            {
                var q = DmmScpiRepository.FindQuery(Definition, QueryAlias);
                return q != null ? DmmScpiRepository.QueryLabel(q) : QueryAlias;
            }
            set => QueryAlias = DmmScpiRepository.ToAlias(Definition?.Queries, DmmScpiRepository.QueryLabel, q => q.Alias, value);
        }

        [EnabledIf(nameof(CanEditCustomQuery), true)]
        [Display("Custom Validation Query", Group: "Validation", Order: 4.3,
            Description: "Raw SCPI query (NOT portable between DMMs). Used only when no predefined query is selected.")]
        public string ValidationQuery { get; set; } = "";

        [EnabledIf(nameof(Validate), true)]
        [Display("Expected Response", Group: "Validation", Order: 4.4,
            Description: "Expected string from the validation query.")]
        public string ExpectedResponse { get; set; } = "";

        // ── Available value lists (labels of the selected DMM) ───────────────

        [Browsable(false)]
        public IEnumerable<string> AvailableCommands
        {
            get
            {
                var list = new List<string> { "" };
                var cmds = Definition?.Commands;
                if (cmds != null) list.AddRange(cmds.Select(DmmScpiRepository.CommandLabel));
                return list.Distinct();
            }
        }

        [Browsable(false)]
        public IEnumerable<string> AvailableParamCommands
        {
            get
            {
                var list = new List<string> { "" };
                var cmds = Definition?.CommandsWithParam;
                if (cmds != null) list.AddRange(cmds.Select(DmmScpiRepository.ParamCommandLabel));
                return list.Distinct();
            }
        }

        [Browsable(false)]
        public IEnumerable<string> AvailableQueries
        {
            get
            {
                var list = new List<string> { "" };
                var queries = Definition?.Queries;
                if (queries != null) list.AddRange(queries.Select(DmmScpiRepository.QueryLabel));
                return list.Distinct();
            }
        }

        [Browsable(false)]
        public bool NoAliasSelected =>
            string.IsNullOrWhiteSpace(CommandAlias) && string.IsNullOrWhiteSpace(ParamCommandAlias);

        [Browsable(false)]
        public bool CanEditCustomQuery => Validate && string.IsNullOrWhiteSpace(QueryAlias);

        // True when a parameterized command is selected
        [Browsable(false)]
        public bool HasParamCommand => !string.IsNullOrWhiteSpace(ScpiParamTemplate);

        // True when the selected template requires two parameters (contains {Value2})
        [Browsable(false)]
        public bool HasTwoParams => HasParamCommand && ScpiParamTemplate.Contains("{Value2}");

        // ── Run ──────────────────────────────────────────────────────────────
        public override void Run()
        {
            try
            {
                if (Dmm == null) throw new ArgumentNullException("Dmm");

                // Resolve everything BEFORE sending, so an incompatible TapPlan sends nothing.
                if (!ResolveCommand(out string commandToSend, out string error))
                {
                    Log.Error(error);
                    UpgradeVerdict(Verdict.Fail);
                    return;
                }

                if (string.IsNullOrWhiteSpace(commandToSend))
                {
                    Log.Warning("No command specified — step skipped.");
                    UpgradeVerdict(Verdict.Fail);
                    return;
                }

                string validationQuery = "";
                if (Validate && !ResolveQuery(out validationQuery, out error))
                {
                    Log.Error(error);
                    UpgradeVerdict(Verdict.Fail);
                    return;
                }

                Log.Info($"Sending: {commandToSend}");

                if (Validate)
                {
                    // Send command
                    Dmm.ExecuteCommand(commandToSend, expectQuery: false);

                    // Send validation query and compare response
                    string actual = (Dmm.ExecuteCommand(validationQuery, expectQuery: true) ?? "").Trim();
                    bool isMatch = actual.Equals(ExpectedResponse.Trim(), StringComparison.OrdinalIgnoreCase);
                    Verdict verdict = isMatch ? Verdict.Pass : Verdict.Fail;
                    UpgradeVerdict(verdict);

                    if (isMatch)
                        Log.Info($"VERDICT PASS: {validationQuery} returned '{actual}' (expected '{ExpectedResponse}')");
                    else
                        Log.Error($"VERDICT FAIL: {validationQuery} returned '{actual}' (expected '{ExpectedResponse}')");

                    // Alias in the result file so results are identical whatever the DMM
                    string resultName = !string.IsNullOrWhiteSpace(ParamCommandAlias) ? ParamCommandAlias
                                      : !string.IsNullOrWhiteSpace(CommandAlias) ? CommandAlias
                                      : commandToSend;
                    PublishString(resultName, actual, ExpectedResponse, ExpectedResponse, "strcmp", verdict);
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

        // Parameterized alias > fixed alias > custom SCPI
        private bool ResolveCommand(out string command, out string error)
        {
            command = ""; error = null;

            if (!string.IsNullOrWhiteSpace(ParamCommandAlias))
            {
                var pc = DmmScpiRepository.FindParamCommand(Definition, ParamCommandAlias);
                if (pc == null)
                {
                    error = $"Command alias '{ParamCommandAlias}' is not available on {Dmm?.Model}.";
                    return false;
                }
                command = pc.Scpi
                    .Replace("{Value1}", ParameterValue?.Trim() ?? "")   // two-param form
                    .Replace("{Value2}", ParameterValue2?.Trim() ?? "")  // second param
                    .Replace("{Value}", ParameterValue?.Trim() ?? "")    // single-param form
                    .Trim();
                return true;
            }

            if (!string.IsNullOrWhiteSpace(CommandAlias))
            {
                var c = DmmScpiRepository.FindCommand(Definition, CommandAlias);
                if (c == null)
                {
                    error = $"Command alias '{CommandAlias}' is not available on {Dmm?.Model}.";
                    return false;
                }
                command = c.Scpi?.Trim() ?? "";
                return true;
            }

            command = ScpiCommand?.Trim() ?? "";
            return true;
        }

        // Query alias > custom query
        private bool ResolveQuery(out string query, out string error)
        {
            query = ValidationQuery?.Trim() ?? ""; error = null;
            if (string.IsNullOrWhiteSpace(QueryAlias)) return true;

            var q = DmmScpiRepository.FindQuery(Definition, QueryAlias);
            if (q == null)
            {
                error = $"Query alias '{QueryAlias}' is not available on {Dmm?.Model}.";
                return false;
            }
            query = q.Scpi?.Trim() ?? "";
            return true;
        }
    }
}
