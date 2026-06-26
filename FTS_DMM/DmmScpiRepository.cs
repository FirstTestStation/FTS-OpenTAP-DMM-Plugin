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
                .Select(s => new DmmSpeed
                {
                    Name = s.Attribute("Name")?.Value,
                    ScpiValue = s.Attribute("ScpiValue")?.Value
                }).ToList() ?? new List<DmmSpeed>();

            // 4. Trigger Sources
            var trig = node.Element("TriggerSettings");
            if (trig != null)
            {
                def.Triggers.Sources = trig.Elements("Source")
                    .Select(s => new DmmTriggerSource
                    {
                        Name = s.Attribute("Name")?.Value,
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
                    g => g.Elements("Range").Select(r => new DmmRange
                    {
                        Name = r.Attribute("Name")?.Value,
                        ScpiValue = r.Attribute("ScpiValue")?.Value
                    }).ToList()
                ) ?? new Dictionary<string, List<DmmRange>>();

            // 7. Functions
            foreach (var f in node.Elements("Function"))
            {
                var func = new DmmFuncSet
                {
                    Name = f.Attribute("Name")?.Value,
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
                    .Select(r => new DmmRange
                    {
                        Name = r.Attribute("Name")?.Value,
                        ScpiValue = r.Attribute("ScpiValue")?.Value
                    }).ToList();

                if (inlineRanges != null && inlineRanges.Count > 0)
                    func.Ranges = inlineRanges;

                func.Speeds = f.Element("SpeedProfiles")?.Elements("Speed")
                    .Select(s => new DmmSpeed
                    {
                        Name = s.Attribute("Name")?.Value,
                        ScpiValue = s.Attribute("ScpiValue")?.Value
                    }).ToList() ?? new List<DmmSpeed>();

                def.Functions.Add(func);
            }

            // 8. Commands
            def.Commands = node.Element("Commands")?.Elements("Command")
                .Select(c => new DmmCommand
                {
                    Name = c.Attribute("Name")?.Value,
                    Scpi = c.Attribute("Scpi")?.Value,
                    Description = c.Attribute("Description")?.Value
                }).ToList() ?? new List<DmmCommand>();

            // 9. CommandsWithParam
            def.CommandsWithParam = node.Element("CommandsWithParam")?.Elements("Command")
                .Select(c => new DmmParamCommand
                {
                    Name = c.Attribute("Name")?.Value,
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

        public static DmmTriggerSequence GetTriggerSequence(string model, string sourceName) =>
            GetDefinition(model)?.Triggers.Sequences.FirstOrDefault(s => s.Name == sourceName);

        public static List<DmmSpeed> GetAvailableSpeeds(string model, string funcName)
        {
            var def = GetDefinition(model);
            if (def == null) return new List<DmmSpeed>();
            var func = def.Functions.FirstOrDefault(f => f.Name == funcName);
            return (func?.Speeds != null && func.Speeds.Any()) ? func.Speeds : def.GlobalSpeeds;
        }

        #endregion
    }
}
