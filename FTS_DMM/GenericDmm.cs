using OpenTap;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;

namespace FTS_DMM
{
    public enum DisplayTarget { Primary, Secondary }

    [Display("Basic DMM", Group: "FTS_DMM", Description: "Driver to communicate with SCPI Digital Multimeter")]
    public class GenericDmm : ScpiInstrument
    {
        #region Private Fields
        private bool _useOpcSync;
        private string _model;
        private bool _hasPrompt = false;
        private string _successPrompt = null;
        private string _commandErrorPrompt = null;
        private string _executionErrorPrompt = null;
        #endregion


        [Browsable(false)]
        public string ActiveFunctionPrimary { get; set; } = "";

        [Browsable(false)]
        public string ActiveFunctionSecondary { get; set; } = "";


        [Browsable(false)]
        public string ActiveTriggerSource { get; set; } = "";

        [Browsable(false)]
        public DisplayTarget ActiveTargetDisplay { get; set; } = DisplayTarget.Primary;

        #region Constructor
        public GenericDmm()
        {
            Name = "DMM";
            InitializeRepository();
        }
        #endregion

        #region Properties
        [Display("DMM Model", Group: "Setup", Order: 1, Description: "The exact model name (e.g., '8808A') used to look up command definitions in the XML repository.")]
        [AvailableValues(nameof(AvailableModelNames))]
        public string Model
        {
            get => _model;
            set
            {
                _model = value;
                OnPropertyChanged(nameof(Model));
            }
        }

        [Display("Send Remote on Open", Group: "Connection", Order: 1.1,Description: "Puts the meter into remote state.")]
        public bool SendRemoteOnOpen { get; set; } = true;

        [Display("Send Local on Close", Group: "Connection", Order: 1.2, Description: "Puts the Meter into Local state.")]
        public bool SendLocalOnClose { get; set; } = true;


        [Browsable(false)]
        public IEnumerable<string> AvailableModelNames => DmmScpiRepository.GetModels();
        #endregion

        #region Repository Initialization
        private void InitializeRepository()
        {
            try
            {
                string pluginDir = Path.GetDirectoryName(typeof(GenericDmm).Assembly.Location);
                string folderPath = Path.Combine(pluginDir ?? AppDomain.CurrentDomain.BaseDirectory, "DmmModels");

                if (!Directory.Exists(folderPath))
                {
                    Log.Warning($"Command folder not found: {folderPath}. Creating directory.");
                    Directory.CreateDirectory(folderPath);
                    return;
                }

                DmmScpiRepository.Initialize(folderPath);
            }
            catch (Exception ex)
            {
                Log.Error("Failed to initialize DMM Repository: " + ex.Message);
            }
        }
        #endregion

        #region Open / Close
        public override void Open()
        {
            base.Open();
            Log.Info($"[Open] Starting Open() for model: {Model}");

            var definition = DmmScpiRepository.GetDefinition(Model);
            if (definition == null)
            {
                Log.Error($"[Open] Model '{Model}' not found in DmmModels folder.");
                throw new Exception($"Model '{Model}' not found in DmmModels folder.");
            }
            Log.Info($"[Open] Definition found for model: {Model}");



            var comm = definition.CommSettings;
            Log.Info($"[Open] CommSettings: {(comm == null ? "NULL" : "OK")}");

            _useOpcSync = comm?.UseOpcSync ?? true;
            _successPrompt = comm?.SuccessPrompt;
            _commandErrorPrompt = comm?.CommandErrorPrompt;
            _executionErrorPrompt = comm?.ExecutionErrorPrompt;
            _hasPrompt = !string.IsNullOrEmpty(_successPrompt);


            if (_hasPrompt)
            {
                QueryErrorAfterCommand = false;
                FlushOutputQueue();
                Log.Info("[Open] FlushOutputQueue() completed");
            }

            if (SendRemoteOnOpen)
            {
                var cmd = DmmScpiRepository.GetDefinition(Model)?.CommonCommands.RemoteCommand;
                if (!string.IsNullOrEmpty(cmd))
                {
                    Log.Info("Setting DMM to Remote mode.");
                    ExecuteCommand(cmd, expectQuery: false);
                }
                else
                {
                    Log.Warning("[Open] RemoteCommand is null or empty, skipping.");
                }
            }
            else
            {
                Log.Info("[Open] SendRemoteOnOpen=false → skipping Remote mode");
            }

            Log.Info("[Open] Open() completed successfully");
        }

        public override void Close()
        {
            _hasPrompt = false;
            if (SendLocalOnClose)
            {
                var cmd = DmmScpiRepository.GetDefinition(Model)?.CommonCommands.LocalCommand;
                if (!string.IsNullOrEmpty(cmd))
                {
                    Log.Info("Setting DMM to Local mode.");
                    ExecuteCommand(cmd, expectQuery: false);
                }
            }

            base.Close();
        }
        #endregion

        #region Validation & Execution

        /// <summary>
        /// Sends a command and then queries the hardware to verify the value matches.
        /// Throws an exception if validation fails.
        /// </summary>
        public bool ScpiCommandValidated(string setCommand, string validateQuery, string expectedValue)
        {
            if (string.IsNullOrEmpty(setCommand)) return true; // nothing to do, not a failure

            // 1. Send Command
            ExecuteCommand(setCommand);

            // 2. Skip validation if no query provided
            if (string.IsNullOrEmpty(validateQuery)) return true;

            TapThread.Sleep(50); // Processing delay

            // 3. Query Hardware
            string actualValue = ExecuteCommand(validateQuery, expectQuery: true);

            // 4. Compare
            if (!string.Equals(actualValue?.Trim(), expectedValue?.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                Log.Error($"Validation Failed! Cmd: {setCommand} | Expected: {expectedValue} | Actual: {actualValue}");
                return false;
            }

            Log.Debug($"Validated: {setCommand} -> {actualValue}");
            return true;
        }

        public string ExecuteCommand(string command, bool expectQuery = false)
        {
            string response = null;

            if (expectQuery)
            {
                response = ScpiQuery(command).Trim();
                if (_hasPrompt)
                {
                    CheckPromptForErrors(command, response);
                    ReadSinglePromptRaw();
                }
            }
            else
            {
                if (_useOpcSync)
                {
                    string opcResponse = ScpiQuery($"{command};*OPC?").Trim();
                    if (opcResponse != "1")
                        Log.Warning("OPC Sync failed for command '{0}'. Received: '{1}'", command, opcResponse);
                }
                else
                {
                    ScpiCommand(command);
                    if (_hasPrompt)
                    {
                        string prompt = ReadSinglePromptRaw();
                        CheckPromptForErrors(command, prompt);
                    }
                }
            }
            return response;
        }

        private void CheckPromptForErrors(string command, string prompt)
        {
            if (string.IsNullOrEmpty(prompt)) return;

            bool isCmdError = !string.IsNullOrEmpty(_commandErrorPrompt) && prompt.Contains(_commandErrorPrompt);
            bool isExecError = !string.IsNullOrEmpty(_executionErrorPrompt) && prompt.Contains(_executionErrorPrompt);

            if (isCmdError || isExecError)
            {
                string errorType = isCmdError ? "Command Error (Syntax)" : "Execution Error (Logic)";
                string msg = $"DMM Hardware {errorType} on '{command}'. Received Prompt: '{prompt}'";
               // Log.Error(msg);
                throw new Exception(msg); // Halt execution on hardware error
            }
        }

        #endregion

        #region Low-Level IO

        public bool WaitForIdle()
        {
            try
            {
                string result = ExecuteCommand("*OPC?", expectQuery: true);
                if (result?.Trim() != "1")
                {
                    Log.Warning("Instrument did not return '1' for *OPC?. Status might be uncertain.");
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                Log.Error($"Synchronization failed: {ex.Message}");
                return false;
            }
        }

        private string ReadSinglePromptRaw()
        {
            try
            {
                var io = ((IScpiInstrument)this).IO;
                byte[] buffer = new byte[256];
                int bytesRead = 0;
                bool eoi = false;
                io.Read(new ArraySegment<byte>(buffer), buffer.Length, ref eoi, ref bytesRead);
                return bytesRead > 0 ? System.Text.Encoding.ASCII.GetString(buffer, 0, bytesRead).Trim() : null;
            }
            catch { return null; }
        }

        private void FlushOutputQueue()
        {
            int originalTimeout = IoTimeout;
            IoTimeout = 200;
            for (int i = 0; i < 5; i++)
            {
                if (ReadSinglePromptRaw() == null) break;
            }
            IoTimeout = originalTimeout;
            Log.Info("Flush Output Queue.");
        }
        #endregion
    }
}
