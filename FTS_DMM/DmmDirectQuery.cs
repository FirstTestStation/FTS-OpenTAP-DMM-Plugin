using FTS_DMM;
using OpenTap;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;

namespace FTS_DMM
{
    [Display("DMM Query", Group: "FTS_DMM", Description: "Queries the DMM and optionally validates the response.")]
    public class DmmDirectQuery : BaseTestStep
    {
        [Display("DMM Instrument", Group: "Resources", Order: 1.1, Description: "The DMM instrument to communicate with.")]
        public GenericDmm Dmm { get; set; }

        // Populated from XML <Queries> section — shows "SCPI — Description"
        [Display("Predefined Query", Group: "Command", Order: 2.1,
            Description: "Select a predefined query from the instrument definition.")]
        [AvailableValues(nameof(AvailableQueries))]
        public string SelectedQuery
        {
            get => _selectedQuery;
            set { _selectedQuery = value; SyncQueryFromSelection(); }
        }
        private string _selectedQuery = "";

        // Auto-filled from predefined selection, or enter a custom SCPI query
        [Display("SCPI Query", Group: "Command", Order: 2.2,
            Description: "The SCPI query to send. Auto-filled from predefined selection, or enter a custom query.")]
        public string ScpiQuery { get; set; } = "";

        [Display("Check Response?", Group: "Verdict Logic", Order: 3.1,
            Description: "Enable to compare response against expected value.")]
        public bool CheckResponse { get; set; } = false;

        [EnabledIf(nameof(CheckResponse), true)]
        [Display("Expected Substring", Group: "Verdict Logic", Order: 3.2,
            Description: "Validation passes if this substring is found in the response.")]
        public string Expected { get; set; } = "";

        [Output]
        [Display("Response Output", Group: "Output", Order: 4.1,
            Description: "The string returned by the DMM.")]
        public string Response { get; private set; }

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

        public override void Run()
        {
            if (Dmm == null) throw new ArgumentNullException("Dmm");

            // Resolve SCPI from predefined selection if ScpiQuery is empty
            SyncQueryFromSelection();

            if (string.IsNullOrWhiteSpace(ScpiQuery))
            {
                Log.Warning("No query specified — step skipped.");
                return;
            }

            // Execute query and store in Output property
            string rawResponse = Dmm.ExecuteCommand(ScpiQuery, expectQuery: true) ?? "";
            Response = rawResponse.Trim();
            Log.Info($"DMM Response: '{Response}'");

            if (CheckResponse)
            {
                bool isMatch = Response.Contains(Expected.Trim(), StringComparison.OrdinalIgnoreCase);
                Verdict verdict = isMatch ? Verdict.Pass : Verdict.Fail;
                UpgradeVerdict(verdict);

                if (isMatch)
                    Log.Info($"VERDICT PASS: Found '{Expected}' in response.");
                else
                    Log.Error($"VERDICT FAIL: Could not find '{Expected}' in '{Response}'");


                PublishString(ScpiQuery, Response, Expected, Expected, "strcmp", verdict);

            }

        }

        // Extract SCPI string from "SCPI — Description" selection format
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
                ScpiQuery = match.Scpi; // Always overwrite on selection change
        }
    }
}
