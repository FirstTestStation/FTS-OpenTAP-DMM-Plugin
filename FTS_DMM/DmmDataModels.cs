using System.Collections.Generic;

namespace FTS_DMM
{
    public class DmmDefinition
    {
        public string Model { get; set; }
        public bool IsDualDisplay { get; set; }
        public DmmCommSettings CommSettings { get; set; } = new DmmCommSettings();
        public DmmCommonCommands CommonCommands { get; set; } = new DmmCommonCommands();
        public List<DmmSpeed> GlobalSpeeds { get; set; } = new List<DmmSpeed>();
        public DmmTriggerSettings Triggers { get; set; } = new DmmTriggerSettings();
        public Dictionary<string, List<DmmRange>> RangeGroups { get; set; } = new Dictionary<string, List<DmmRange>>();
        public List<DmmFuncSet> Functions { get; set; } = new List<DmmFuncSet>();
        public List<DmmCommand> Commands { get; set; } = new List<DmmCommand>();
        public List<DmmParamCommand> CommandsWithParam { get; set; } = new List<DmmParamCommand>();
        public List<DmmQuery> Queries { get; set; } = new List<DmmQuery>();
    }

    public class DmmCommand
    {
        public string Name { get; set; }         // Short label e.g. "CLR2"
        public string Alias { get; set; }        // standard name stored in the TapPlan (defaults to Name)
        public string Scpi { get; set; }         // Actual SCPI string e.g. "CLR2"
        public string Description { get; set; }  // Human-readable e.g. "Turn off secondary display"
    }

    public class DmmParamCommand
    {
        public string Name { get; set; }         // Short label e.g. "RELSET"
        public string Alias { get; set; }        // standard name stored in the TapPlan (defaults to Name)
        public string Scpi { get; set; }         // Template with {Value} or {Value1},{Value2} e.g. "MNMXSET {Value1},{Value2}"
        public string Description { get; set; }  // Human-readable e.g. "Set Min/Max with preset values"
        public string ParamLabel { get; set; }   // Label for first value field e.g. "Max Value"
        public string ParamLabel2 { get; set; }  // Label for second value field (only if {Value2} present) e.g. "Min Value"

        // True if this command uses two parameters
        public bool HasTwoParams => !string.IsNullOrEmpty(Scpi) && Scpi.Contains("{Value2}");
    }

    public class DmmQuery
    {
        public string Name { get; set; }         // Short label e.g. "FUNC1?"
        public string Alias { get; set; }        // standard name stored in the TapPlan (defaults to Name)
        public string Scpi { get; set; }         // Actual SCPI string e.g. "FUNC1?"
        public string Description { get; set; }  // Human-readable e.g. "Get primary display function"
    }

    public class DmmCommSettings
    {
        public string SuccessPrompt { get; set; }
        public bool UseOpcSync { get; set; }
        public string CommandErrorPrompt { get; set; }
        public string ExecutionErrorPrompt { get; set; }
    }

    public class DmmCommonCommands
    {
        public string RangeCommand { get; set; }           // "RANGE {Range}" or "SENS:{Func}:RANG {Range}"
        public string RangeQuery { get; set; }             // "RANGE{Display}?" or "SENS:{Func}:RANG?"
        public string RateCommand { get; set; }            // "RATE {Speed}" or "SENS:{Func}:NPLC {Speed}"
        public string RateQuery { get; set; }              // "RATE?" or "SENS:{Func}:NPLC?"
        public string FuncQuery { get; set; }              // "FUNC{Display}?" or "FUNC?"
        public string TriggerQuery { get; set; }           // "TRIGGER?" or "TRIG:SOUR?"
        public string AutoRangeCommand { get; set; }       // "AUTO" or "SENS:{Func}:RANG:AUTO ON"
        public string AutoRangeQuery { get; set; }         // "AUTO?" or "SENS:{Func}:RANG:AUTO?"
        public string AutoRangeExpectedValue { get; set; } // "1"
        public string RemoteCommand { get; set; }          // "REMS" or "" if not needed
        public string LocalCommand { get; set; }           // "LOCS" or "SYST:LOC"
        public string DisableSecondaryCommand { get; set; }// "CLR2" or ""
    }

    public class DmmFuncSet
    {
        public string Name { get; set; }
        public string Alias { get; set; }                 // standard name stored in the TapPlan (defaults to Name)
        public string Unit { get; set; }
        public string ConfigCommandPrimary { get; set; }   // "VDC" or "CONF:VOLT:DC"
        public string ConfigCommandSecondary { get; set; } // "VDC2" or ""
        public string ScpiValue { get; set; }              // expected return from FuncQuery
        public string FuncScpiToken { get; set; }          // token for {Func} in RangeCommand/RateCommand e.g. "VOLT:DC"
        public string RangeGroup { get; set; }             // references a RangeGroups key
        public string RangeCommand { get; set; }           // overrides CommonCommands.RangeCommand if set
        public List<DmmRange> Ranges { get; set; } = new List<DmmRange>();
        public List<DmmSpeed> Speeds { get; set; } = new List<DmmSpeed>();
    }

    public class DmmRange
    {
        public string Name { get; set; }
        public string Alias { get; set; }                 // standard name stored in the TapPlan (defaults to Name)
        public string ScpiValue { get; set; }
    }

    public class DmmSpeed
    {
        public string Name { get; set; }
        public string Alias { get; set; }                 // standard name stored in the TapPlan (defaults to Name)
        public string ScpiValue { get; set; }
    }

    public class DmmTriggerSettings
    {
        public List<DmmTriggerSource> Sources { get; set; } = new List<DmmTriggerSource>();
        public List<DmmTriggerSequence> Sequences { get; set; } = new List<DmmTriggerSequence>();
    }

    public class DmmTriggerSource
    {
        public string Name { get; set; }
        public string Alias { get; set; }                 // standard name stored in the TapPlan (defaults to Name)
        public string Command { get; set; }
        public string ScpiValue { get; set; }
    }

    public class DmmTriggerSequence
    {
        public string Name { get; set; }
        public List<DmmTriggerStep> Steps { get; set; } = new List<DmmTriggerStep>();
    }

    public class DmmTriggerStep
    {
        public int Order { get; set; }
        public string Name { get; set; }      // "Initiate", "Force", "Fetch"
        public string Command { get; set; }   // may contain {Display}
    }
}
