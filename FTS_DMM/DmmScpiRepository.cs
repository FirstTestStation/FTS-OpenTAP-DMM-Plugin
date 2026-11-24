using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace FTS_DMM
{
    public static class DmmScpiRepository
    {
        private static Dictionary<string, DmmDefinition> _cache = new Dictionary<string, DmmDefinition>();

        public static void Initialize(string folderPath)
        {
            if (!Directory.Exists(folderPath)) return;

            _cache.Clear();
            foreach (var file in Directory.GetFiles(folderPath, "*.xml"))
            {
                try
                {
                    foreach (var node in XDocument.Load(file).Descendants("Dmm"))
                    {
                        var def = ParseDmmNode(node);
                        if (def != null && !string.IsNullOrEmpty(def.Model))
                            _cache[def.Model] = def;
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[DmmRepo] Failed to load {file}: {ex.Message}");
                }
            }
        }

        // Alias = standard name stored in the TapPlan. Falls back to Name when absent
        // (so existing XML files / TapPlans keep working).
        private static string AliasOf(XElement e) =>
            e.Attribute("Alias")?.Value ?? e.Attribute("Name")?.Value;

        private static DmmRange ParseRange(XElement r) => new DmmRange
        {
            Name = r.Attribute("Name")?.Value,
            Alias = AliasOf(r),
            ScpiValue = r.Attribute("ScpiValue")?.Value
        };

        private static DmmSpeed ParseSpeed(XElement s) => new DmmSpeed
        {
            Name = s.Attribute("Name")?.Value,
            Alias = AliasOf(s),
            ScpiValue = s.Attribute("ScpiValue")?.Value
        };

        private static DmmDefinition ParseDmmNode(XElement node)
        {
            var def = new DmmDefinition
            {
                Model = node.Attribute("Model")?.Value,
                IsDualDisplay = bool.TryParse(node.Attribute("IsDualDisplay")?.Value, out bool dual) && dual
            };

            // 1. Communication Settings
            var comm = node.Element("CommunicationSettings");
            if (comm != null)
            {
                def.CommSettings.UseOpcSync = bool.TryParse(comm.Element("UseOpcSync")?.Value, out bool opc) && opc;
                def.CommSettings.SuccessPrompt = comm.Element("SuccessPrompt")?.Value;
                def.CommSettings.CommandErrorPrompt = comm.Element("CommandErrorPrompt")?.Value;
                def.CommSettings.ExecutionErrorPrompt = comm.Element("ExecutionErrorPrompt")?.Value;
            }

            // 2. Common Commands
            var common = node.Element("CommonCommands");
            if (common != null)
            {
                def.CommonCommands.RangeCommand = common.Element("RangeCommand")?.Value;
                def.CommonCommands.RangeQuery = common.Element("RangeQuery")?.Value;
                def.CommonCommands.RateCommand = common.Element("RateCommand")?.Value;
                def.CommonCommands.RateQuery = common.Element("RateQuery")?.Value;
                def.CommonCommands.FuncQuery = common.Element("FuncQuery")?.Value;
                def.CommonCommands.TriggerQuery = common.Element("TriggerQuery")?.Value;
                def.CommonCommands.AutoRangeCommand = common.Element("AutoRangeCommand")?.Value;
                def.CommonCommands.AutoRangeQuery = common.Element("AutoRangeQuery")?.Value;
                def.CommonCommands.AutoRangeExpectedValue = common.Element("AutoRangeExpectedValue")?.Value;
                def.CommonCommands.RemoteCommand = common.Element("RemoteCommand")?.Value;
                def.CommonCommands.LocalCommand = common.Element("LocalCommand")?.Value;
                def.CommonCommands.DisableSecondaryCommand = common.Element("DisableSecondaryCommand")?.Value;
            }

            // 3. Global Speeds
            def.GlobalSpeeds = node.Element("GlobalSpeeds")?.Elements("Speed")
                .Select(ParseSpeed).ToList() ?? new List<DmmSpeed>();

            // 4. Trigger Sources
            var trig = node.Element("TriggerSettings");
            if (trig != null)
            {
                def.Triggers.Sources = trig.Elements("Source")
                    .Select(s => new DmmTriggerSource
                    {
                        Name = s.Attribute("Name")?.Value,
                        Alias = AliasOf(s),
                        Command = s.Attribute("Command")?.Value,
                        ScpiValue = s.Attribute("ScpiValue")?.Value
                    }).ToList();
            }

            // 5. Trigger Sequences
            def.Triggers.Sequences = node.Elements("TriggerSequence")
                .Select(seq => new DmmTriggerSequence
                {
                    Name = seq.Attribute("Name")?.Value,
                    Steps = seq.Elements("Step")
                        .Select(s => new DmmTriggerStep
                        {
                            Order = int.TryParse(s.Attribute("Order")?.Value, out int o) ? o : 0,
                            Name = s.Attribute("Name")?.Value,
                            Command = s.Attribute("Command")?.Value
                        })
                        .OrderBy(s => s.Order)
                        .ToList()
                }).ToList();

            // 6. Range Groups
            def.RangeGroups = node.Element("RangeGroups")?.Elements("RangeGroup")
                .ToDictionary(
                    g => g.Attribute("Name")?.Value ?? "",
                    g => g.Elements("Range").Select(ParseRange).ToList()
                ) ?? new Dictionary<string, List<DmmRange>>();

            // 7. Functions
            foreach (var f in node.Elements("Function"))
            {
                var func = new DmmFuncSet
                {
                    Name = f.Attribute("Name")?.Value,
                    Alias = AliasOf(f),
                    Unit = f.Attribute("Unit")?.Value,
                    ConfigCommandPrimary = f.Attribute("ConfigCommandPrimary")?.Value,
                    ConfigCommandSecondary = f.Attribute("ConfigCommandSecondary")?.Value,
                    ScpiValue = f.Attribute("ScpiValue")?.Value,
                    FuncScpiToken = f.Attribute("FuncScpiToken")?.Value,
                    RangeGroup = f.Attribute("RangeGroup")?.Value,
                    RangeCommand = f.Attribute("RangeCommand")?.Value
                };

                // Inline ranges override RangeGroup
                var inlineRanges = f.Element("Ranges")?.Elements("Range")
                    .Select(ParseRange).ToList();

                if (inlineRanges != null && inlineRanges.Count > 0)
                    func.Ranges = inlineRanges;

                func.Speeds = f.Element("SpeedProfiles")?.Elements("Speed")
                    .Select(ParseSpeed).ToList() ?? new List<DmmSpeed>();

                def.Functions.Add(func);
            }

            // 8. Commands
            def.Commands = node.Element("Commands")?.Elements("Command")
                .Select(c => new DmmCommand
                {
                    Name = c.Attribute("Name")?.Value,
                    Alias = AliasOf(c),
                    Scpi = c.Attribute("Scpi")?.Value,
                    Description = c.Attribute("Description")?.Value
                }).ToList() ?? new List<DmmCommand>();

            // 9. CommandsWithParam
            def.CommandsWithParam = node.Element("CommandsWithParam")?.Elements("Command")
                .Select(c => new DmmParamCommand
                {
                    Name = c.Attribute("Name")?.Value,
                    Alias = AliasOf(c),
                    Scpi = c.Attribute("Scpi")?.Value,
                    Description = c.Attribute("Description")?.Value,
                    ParamLabel = c.Attribute("ParamLabel")?.Value ?? "Value",
                    ParamLabel2 = c.Attribute("ParamLabel2")?.Value ?? "Value 2"
                }).ToList() ?? new List<DmmParamCommand>();

            // 10. Queries
            def.Queries = node.Element("Queries")?.Elements("Query")
                .Select(q => new DmmQuery
                {
                    Name = q.Attribute("Name")?.Value,
                    Alias = AliasOf(q),
                    Scpi = q.Attribute("Scpi")?.Value,
                    Description = q.Attribute("Description")?.Value
                }).ToList() ?? new List<DmmQuery>();

            // 11. Resolve RangeGroup references → func.Ranges
            foreach (var func in def.Functions)
                if (func.Ranges.Count == 0 && !string.IsNullOrEmpty(func.RangeGroup))
                    if (def.RangeGroups.TryGetValue(func.RangeGroup, out var shared))
                        func.Ranges = shared;

            return def;
        }

        #region Public API

        public static IEnumerable<string> GetModels() => _cache.Keys;

        public static DmmDefinition GetDefinition(string model) =>
            (!string.IsNullOrEmpty(model) && _cache.TryGetValue(model, out var def)) ? def : null;

        public static List<DmmFuncSet> GetFunctions(string model) =>
            GetDefinition(model)?.Functions ?? new List<DmmFuncSet>();

        public static DmmCommSettings GetCommSettings(string model) =>
            GetDefinition(model)?.CommSettings;

        // ---- Display <-> Alias mapping -------------------------------------------------
        // The test steps SHOW the labels of the DMM currently assigned, but only the Alias is
        // stored in the TapPlan. ToAlias converts the label picked in the UI back to its alias.

        public static string CommandLabel(DmmCommand c) => $"{c.Scpi} — {c.Description}";
        public static string ParamCommandLabel(DmmParamCommand c) => $"{c.Name} — {c.Description}";
        public static string QueryLabel(DmmQuery q) => $"{q.Scpi} — {q.Description}";

        /// <summary>Label picked in the UI -> alias to store. Unknown text is kept as is (treated as an alias).</summary>
        public static string ToAlias<T>(IEnumerable<T> items, Func<T, string> label, Func<T, string> alias, string value)
            where T : class
        {
            if (string.IsNullOrEmpty(value)) return "";
            var item = items?.FirstOrDefault(i => label(i) == value);
            return item != null ? alias(item) : value;
        }

        // "SCPI — Description" was the stored format before aliases existed: keep old TapPlans readable.
        private static string StripLegacy(string key) =>
            key != null && key.Contains(" — ")
                ? key.Split(new[] { " — " }, StringSplitOptions.None)[0].Trim()
                : key?.Trim();

        /// <summary>Finds a command by Alias (then Name, then raw SCPI).</summary>
        public static DmmCommand FindCommand(DmmDefinition def, string key)
        {
            key = StripLegacy(key);
            if (def == null || string.IsNullOrEmpty(key)) return null;
            return def.Commands.FirstOrDefault(c => c.Alias == key)
                ?? def.Commands.FirstOrDefault(c => c.Name == key)
                ?? def.Commands.FirstOrDefault(c => c.Scpi == key);
        }

        /// <summary>Finds a parameterized command by Alias (then Name).</summary>
        public static DmmParamCommand FindParamCommand(DmmDefinition def, string key)
        {
            key = StripLegacy(key);
            if (def == null || string.IsNullOrEmpty(key)) return null;
            return def.CommandsWithParam.FirstOrDefault(c => c.Alias == key)
                ?? def.CommandsWithParam.FirstOrDefault(c => c.Name == key);
        }

        /// <summary>Finds a query by Alias (then Name, then raw SCPI).</summary>
        public static DmmQuery FindQuery(DmmDefinition def, string key)
        {
            key = StripLegacy(key);
            if (def == null || string.IsNullOrEmpty(key)) return null;
            return def.Queries.FirstOrDefault(q => q.Alias == key)
                ?? def.Queries.FirstOrDefault(q => q.Name == key)
                ?? def.Queries.FirstOrDefault(q => q.Scpi == key);
        }

        /// <summary>Finds a function by its standard Alias (falls back to the instrument Name).</summary>
        public static DmmFuncSet FindFunction(DmmDefinition def, string key)
        {
            if (def == null || string.IsNullOrEmpty(key)) return null;
            return def.Functions.FirstOrDefault(f => f.Alias == key)
                ?? def.Functions.FirstOrDefault(f => f.Name == key);
        }

        public static DmmFuncSet FindFunction(string model, string key) =>
            FindFunction(GetDefinition(model), key);

        /// <summary>Finds a trigger source by its standard Alias (falls back to the instrument Name).</summary>
        public static DmmTriggerSource FindTriggerSource(DmmDefinition def, string key)
        {
            var sources = def?.Triggers?.Sources;
            if (sources == null || string.IsNullOrEmpty(key)) return null;
            return sources.FirstOrDefault(s => s.Alias == key)
                ?? sources.FirstOrDefault(s => s.Name == key);
        }

        /// <summary>Accepts an Alias or an instrument-specific source Name.</summary>
        public static DmmTriggerSequence GetTriggerSequence(string model, string sourceKey)
        {
            var def = GetDefinition(model);
            if (def == null) return null;
            string name = FindTriggerSource(def, sourceKey)?.Name ?? sourceKey;
            return def.Triggers.Sequences.FirstOrDefault(s => s.Name == name);
        }

        /// <summary>Accepts a function Alias or an instrument-specific function Name.</summary>
        public static List<DmmSpeed> GetAvailableSpeeds(string model, string funcKey)
        {
            var def = GetDefinition(model);
            if (def == null) return new List<DmmSpeed>();
            var func = FindFunction(def, funcKey);
            return (func?.Speeds != null && func.Speeds.Any()) ? func.Speeds : def.GlobalSpeeds;
        }

        #endregion
    }
}
