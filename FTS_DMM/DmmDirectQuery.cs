using FTS_DMM;
using OpenTap;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Xml.Serialization;

namespace FTS_DMM
{
    /// <summary>How the DMM response is compared with the expected value.</summary>
    public enum ResponseMatchMode
    {
        /// <summary>Text search (case-insensitive).</summary>
        Substring,
        /// <summary>Parse the response as a number and compare with an absolute tolerance.</summary>
        Numeric
    }

    [Display("DMM Query", Group: "FTS_DMM", Description: "Queries the DMM and optionally validates the response.")]
    public class DmmDirectQuery : BaseTestStep
    {
        [Display("DMM Instrument", Group: "Resources", Order: 1.1, Description: "The DMM instrument to communicate with.")]
        public GenericDmm Dmm { get; set; }

        // Stored in the TapPlan: DMM-independent alias (hidden)
        [Browsable(false)]
        public string QueryAlias { get; set; } = "";

        private DmmDefinition Definition => DmmScpiRepository.GetDefinition(Dmm?.Model);

        // Populated from XML <Queries> section of the selected DMM — shows "SCPI — Description"
        [Display("Predefined Query", Group: "Command", Order: 2.1,
            Description: "Select a predefined query of the selected DMM.")]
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

        [Display("Custom SCPI Query", Group: "Command", Order: 2.2,
            Description: "Raw SCPI query (NOT portable between DMMs). Used only when no predefined query is selected.")]
        [EnabledIf(nameof(NoAliasSelected), true)]
        public string ScpiQuery { get; set; } = "";

        [Display("Actual SCPI", Group: "Command", Order: 2.3,
            Description: "SCPI that will really be sent to the selected DMM (read-only).")]
        [Browsable(true)] // XmlIgnore hides a setting from the editor unless Browsable(true) is explicit
        [XmlIgnore]
        public string ActualScpi
        {
            get
            {
                if (Dmm == null) return "";
                return ResolveQuery(out string query, out string error) ? query : error;
            }
        }

        [Display("Check Response?", Group: "Verdict Logic", Order: 3.1,
            Description: "Enable to compare response against expected value.")]
        public bool CheckResponse { get; set; } = false;

        [EnabledIf(nameof(CheckResponse), true)]
        [Display("Match Mode", Group: "Verdict Logic", Order: 3.15,
            Description: "Substring: text search. Numeric: parse the response as a number and check it is between Low Limit and High Limit.")]
        public ResponseMatchMode MatchMode { get; set; } = ResponseMatchMode.Substring;

        [EnabledIf(nameof(UseSubstring), true, HideIfDisabled = true)]
        [Display("Expected Substring", Group: "Verdict Logic", Order: 3.2,
            Description: "Validation passes if this substring is found in the response.")]
        public string Expected { get; set; } = "";

        [EnabledIf(nameof(UseNumeric), true, HideIfDisabled = true)]
        [Display("Low Limit", Group: "Verdict Logic", Order: 3.3,
            Description: "Numeric response must be >= this value.")]
        public double LowLimit { get; set; } = 0;

        [EnabledIf(nameof(UseNumeric), true, HideIfDisabled = true)]
        [Display("High Limit", Group: "Verdict Logic", Order: 3.4,
            Description: "Numeric response must be <= this value.")]
        public double HighLimit { get; set; } = 0;

        // Legacy settings of older TapPlans (Expected Value +/- Absolute Tolerance): hidden,
        // only used to convert them to Low/High limits while the plan is loaded.
        private double? _legacyExpected, _legacyTolerance;

        [Browsable(false)]
        public double? ExpectedNumber
        {
            get => null;
            set { _legacyExpected = value; ApplyLegacyLimits(); }
        }

        [Browsable(false)]
        public double? Tolerance
        {
            get => null;
            set { _legacyTolerance = value; ApplyLegacyLimits(); }
        }

        private void ApplyLegacyLimits()
        {
            if (!_legacyExpected.HasValue) return;
            double tol = _legacyTolerance ?? 1e-6;
            LowLimit = _legacyExpected.Value - tol;
            HighLimit = _legacyExpected.Value + tol;
        }

        [Output]
        [Display("Response Output", Group: "Output", Order: 4.1,
            Description: "The string returned by the DMM.")]
        public string Response { get; private set; }

        [Browsable(false)]
        public bool NoAliasSelected => string.IsNullOrWhiteSpace(QueryAlias);

        [Browsable(false)]
        public bool UseSubstring => CheckResponse && MatchMode == ResponseMatchMode.Substring;

        [Browsable(false)]
        public bool UseNumeric => CheckResponse && MatchMode == ResponseMatchMode.Numeric;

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

        public override void Run()
        {
            if (Dmm == null) throw new ArgumentNullException("Dmm");

            // Resolve alias -> SCPI of the DMM currently assigned
            if (!ResolveQuery(out string scpiQuery, out string error))
            {
                Log.Error(error);
                UpgradeVerdict(Verdict.Fail);
                return;
            }

            if (string.IsNullOrWhiteSpace(scpiQuery))
            {
                Log.Warning("No query specified — step skipped.");
                return;
            }

            // Execute query and store in Output property
            string rawResponse = Dmm.ExecuteCommand(scpiQuery, expectQuery: true) ?? "";
            Response = rawResponse.Trim();
            Log.Info($"DMM Response: '{Response}'");

            if (CheckResponse)
            {
                bool isMatch;
                string expectedText, limitText, comparisonType;
                double parsedValue = 0;
                bool hasNumber = false;

                if (MatchMode == ResponseMatchMode.Numeric)
                {
                    comparisonType = "numcmp";
                    limitText = $"[{LowLimit.ToString("G", CultureInfo.InvariantCulture)}, {HighLimit.ToString("G", CultureInfo.InvariantCulture)}]";
                    expectedText = LowLimit.ToString("G", CultureInfo.InvariantCulture);

                    // First comma-separated field, culture-independent
                    // (handles +100.00E-3, -0.06E-3, trailing spaces)
                    string token = Response.Split(',')[0].Trim();

                    if (LowLimit > HighLimit)
                    {
                        Log.Error($"VERDICT FAIL: Low Limit ({LowLimit.ToString("G", CultureInfo.InvariantCulture)}) is greater than High Limit ({HighLimit.ToString("G", CultureInfo.InvariantCulture)}).");
                        isMatch = false;
                    }
                    else if (!double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
                    {
                        Log.Error($"VERDICT FAIL: cannot parse '{Response}' as a number.");
                        isMatch = false;
                    }
                    else
                    {
                        parsedValue = value;
                        hasNumber = true;
                        isMatch = value >= LowLimit && value <= HighLimit;
                        if (isMatch)
                            Log.Info($"VERDICT PASS: {value.ToString("G", CultureInfo.InvariantCulture)} is within {limitText}.");
                        else
                            Log.Error($"VERDICT FAIL: {value.ToString("G", CultureInfo.InvariantCulture)} is outside {limitText}.");
                    }
                }
                else
                {
                    comparisonType = "strcmp";
                    expectedText = Expected;
                    limitText = Expected;

                    isMatch = Response.Contains(Expected.Trim(), StringComparison.OrdinalIgnoreCase);
                    if (isMatch)
                        Log.Info($"VERDICT PASS: Found '{Expected}' in response.");
                    else
                        Log.Error($"VERDICT FAIL: Could not find '{Expected}' in '{Response}'");
                }

                Verdict verdict = isMatch ? Verdict.Pass : Verdict.Fail;
                UpgradeVerdict(verdict);

                // Alias in the result file so results are identical whatever the DMM
                string resultName = string.IsNullOrWhiteSpace(QueryAlias) ? scpiQuery : QueryAlias;

                if (MatchMode == ResponseMatchMode.Numeric && hasNumber)
                {
                    // Numeric Value / LowerLimit / UpperLimit columns, same as the measure steps.
                    PublishDouble(resultName, parsedValue, LowLimit, HighLimit, comparisonType, verdict);
                }
                else if (MatchMode == ResponseMatchMode.Numeric)
                {
                    // Unparsable response or inverted limits: keep the raw text, limits as numbers in text form.
                    PublishString(resultName, Response, expectedText,
                                  HighLimit.ToString("G", CultureInfo.InvariantCulture), comparisonType, verdict);
                }
                else
                {
                    PublishString(resultName, Response, expectedText, limitText, comparisonType, verdict);
                }
            }
        }

        // Alias > custom query
        private bool ResolveQuery(out string query, out string error)
        {
            query = ScpiQuery?.Trim() ?? ""; error = null;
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
