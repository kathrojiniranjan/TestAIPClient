namespace Microsoft.InformationProtection.App
{
    using System;
    using System.IO;
    using System.Threading.Tasks;
    using System.Collections.Generic;
    using Microsoft.InformationProtection.App.UI.Interfaces;
    using Microsoft.InformationProtection.Common;
    using Microsoft.InformationProtection.Common.EndpointDLP;
    using Microsoft.InformationProtection.Common.Telemetry;
    using Microsoft.InformationProtection.Exceptions;
    using Microsoft.InformationProtection.File;
    using Microsoft.InformationProtection.FileProcessor;
    using Microsoft.InformationProtection.Lib;
    using Microsoft.InformationProtection.Common.Bootstrapping;
    using Microsoft.InformationProtection.Lib.Exceptions;
    using Microsoft.InformationProtection.Lib.Extensions;
    using Microsoft.InformationProtection.Protection;
    using System.Linq;
    using Microsoft.InformationProtection.Policy.Actions;
    using Microsoft.InformationProtection.Policy;
    using Microsoft.InformationProtection.Lib.PInvoke.ErrorCodes;
    using NLog;
    using System.Windows.Navigation;
    using System.Text.RegularExpressions;
    using Microsoft.InformationProtection.FileProcessor.Interfaces;
    using Microsoft.InformationProtection.Lib.Interfaces;
    using System.Collections.ObjectModel;

    internal class DlpMsipFileProcessor : IMsipFileProcessor
    {
        private readonly IBootstrapper<IAIPFileEngine> _engine;
        private MsipAppParameters _parameters;
        private IEndpointDLPLibrary _dlp;
        private readonly IBootstrapper<IAIPProtectionEngine> _protectionEngine;
        private readonly IBootstrapper<IAIPPolicyEngine> _policyEngine;
        private string _labelIdRMS = null;
        private string[] _rightsRMS = null;
        private List<byte> _pubLicenseRMS = null;
        private AIPContentLabel _prevContentLabel = null;
        private AIPProtectionHandler _prevProtectionHandler = null;
        private ProtectionDescriptor _newProtectionDescriptorForAudit = null;
        private bool _multifileDLPmode;

        public DlpMsipFileProcessor(IBootstrapper<IAIPFileEngine> engine, IEndpointDLPLibrary dlp, IBootstrapper<IAIPProtectionEngine> protectionEngine, IBootstrapper<IAIPPolicyEngine> policyEngine, AIPContentLabel prevContentLabel, AIPProtectionHandler prevProtectionHandler, bool multifileDLPmode = false)
        {
            _engine = engine;
            _dlp = dlp;
            _protectionEngine = protectionEngine;
            _policyEngine = policyEngine;
            _prevContentLabel = prevContentLabel;
            _prevProtectionHandler = prevProtectionHandler;
            _multifileDLPmode = multifileDLPmode;
        }

        public void SetParameters(MsipAppParameters parameters)
        {
            _parameters = parameters;
        }

        public async Task<MsipAppResult> ProcessFile(CrawlerResult result)
        {
        string fileExtension = Path.GetExtension(result.FilePath);
            try
            {
                bool isFileProtected = FileHandler.IsProtected(result.FilePath, _engine.MipContext);
                bool isLegitPExtFileTypeForDlpFlow = await CheckIfFileIsAllowedForDLP(result.FilePath);
                if (isFileProtected || !isLegitPExtFileTypeForDlpFlow)
                {
                    Log.Logger.Warn($"Is file Protected:{isFileProtected}");
                    Log.Logger.Warn($"Skipping file {result.FilePath} because either its MIP SDK Protected file or an office file and is unsupported in DLP flow. Please ask User to open them individually in labeler or decrypt them using Viewer");
                    return new MsipAppResult(result.FilePath, ProcessingStatus.Error, new DLPFlowUnsupportedOfficeAndPfilesFileException());
                }
            }
            catch(BadInputException ex) when (ex.ErrorCode == BadInputErrorCode.General && ex.Message.Contains("Protecting empty Office files is not supported"))
            {
                return new MsipAppResult(result.FilePath, ProcessingStatus.Error, new BadInputEmptyOfficeFileException());
            }
            using (var consumeLabelTelemetryEvent = new ConsumeLabelTelemetryEvent())
            using (var produceLabelTelemetryEvent = new ProduceLabelTelemetryEvent())
            {

                try
                {
                    Log.Logger.Info($"Inside DLP Flow for RmsLabelingEvent. IsDlpInitialized:{_dlp.IsInitializeSuccess}, FilePath: {result.FilePath}");

                    _labelIdRMS = _parameters.AIPLabel?.Id;
                    using (var policyHandler = new AIPPolicyHandler(_policyEngine.Engine, false))
                    {
                        if (_multifileDLPmode)
                        {
                            (bool readLabelSuccess, bool isDlpNotSupported) = await ReadLabelSetOldProtectionOfFileForJustificationScenario(result.FilePath);
                            if (!readLabelSuccess && !isDlpNotSupported) { 
                                Log.Logger.Error($"ReadLabelFromDLPFailed"); 
                                return new MsipAppResult(Path.GetFileName(result.FilePath), ProcessingStatus.Error, new DLPGeneralException()); 
                            }
                            if(!readLabelSuccess && isDlpNotSupported)
                            {
                                Log.Logger.Error($"ReadLabelFromDLPFailed with not device supported from dlp");
                                return new MsipAppResult(Path.GetFileName(result.FilePath), ProcessingStatus.Error, new DlpNotSupportedForMultiFilesException());
                            }
                            Log.Logger.Info($"Parameter chosen label id : {_parameters.AIPLabel?.Id} and previous  label id : {_prevContentLabel?.Id}");
                            if (_parameters.AIPLabel?.Id == _prevContentLabel?.Id) _prevProtectionHandler = null;
                        }
                        Log.Logger.Info($"New label : {_parameters.AIPLabel?.Id} and previous protection: {_prevProtectionHandler?.ProtectionDescriptor}");
                        Log.Logger.Info("Starting with DLP flow after checks");

                        var executionState = new AIPExecutionState(BaseExecutionState.LabelSupportedActions) { NewLabel = _parameters.AIPLabel?.NativeLabel, NewLabelAssignmentMethod = AssignmentMethod.Privileged, ProtectionDescriptor = _prevProtectionHandler?.ProtectionDescriptor};

                        List<Policy.Actions.Action> actionTypes = GetActionValueFromMIPComputeActions(executionState, policyHandler);

                        CheckASpecificActionOrNot(actionTypes, out bool justificationRequired, out string templateID);

                        consumeLabelTelemetryEvent.SetConsumeLabelTelemetryEventProperties(_prevContentLabel, _prevProtectionHandler != null ? _prevProtectionHandler.ProtectionDescriptor : null, result.FilePath);
                        produceLabelTelemetryEvent.SetProduceLabelTelemetryEventProperties(
                        existingContentLabel: _prevContentLabel != null ? _prevContentLabel : null,
                        existingProtection: _prevProtectionHandler != null ? _prevProtectionHandler.ProtectionDescriptor : null,
                        newContentLabel: _parameters.AIPLabel != null ? new AIPContentLabel(_parameters.AIPLabel) : null,
                        objectId: result.FilePath,
                        isUserJustification: (_parameters.JustificationBehavior?.JustificationApproved ?? false) ? !_parameters.JustificationBehavior?.JustificationText.IsNullOrWhiteSpace() : (bool?)null,
                        justificationType: (_parameters.JustificationBehavior?.JustificationApproved ?? false) ? _parameters.RemoveLabel ? JustificationType.ClearLabel : JustificationType.LoweringLabel : (JustificationType?)null,
                        origin: ActionSource.Manual,
                        specificOrigin: SpecificLabelOrigin.None,
                        ProcessFeatureName: "MSIP.App DLP Protected");

                        if (_parameters.AIPLabel != null && (_parameters.AIPLabel.IsProtectionLabel || _parameters.ProtectionDescriptor != null) && !PFileProtectionUtils.IsProtectionAllowed(result.FilePath))
                        {
                            throw new CreatePFileNotSupportedException();
                        }

                        if (justificationRequired)
                        {
                            produceLabelTelemetryEvent.Cancel("File requires Justification");
                            consumeLabelTelemetryEvent.Cancel("File requires Justification");
                            Log.Logger.Info($"Label is downgraded/removed.\nInitiating Justification View");
                            return new MsipAppResult(
                            result.FilePath,
                            ProcessingStatus.RequireJustification,
                            _parameters.RemoveLabel ? JustificationType.ClearLabel : JustificationType.LoweringLabel);
                        }

                        if (_parameters.RemoveLabel)
                        {
                            Log.Logger.Trace($"Label is removed. DLP RMSLabelingEvent will be called with null value for Label/Rights/PL.");
                            produceLabelTelemetryEvent.NewProtection = null;
                            _labelIdRMS = null; _rightsRMS = null; _pubLicenseRMS = null;
                        }

                        else if (_parameters.RemoveProtection)
                        {
                            Log.Logger.Trace($"Remove protection is true. Hence rights and PL are null");
                            if (templateID != null)
                            {
                                Log.Logger.Trace($"Remove protection block : Template id is found. Proceed to create PD");
                                ProtectionDescriptor protectionDescriptor = new ProtectionDescriptor(templateID);
                                Log.Logger.Trace($"Remove protection block : Protection Descriptor created.");
                                IProtectionHandler handler = await _protectionEngine.Engine.GetPublishingProtectionHandler(protectionDescriptor);
                                Log.Logger.Trace($"Remove protection block : Publishing handler created");
                                _pubLicenseRMS = handler.GetSerializedPublishingLicense();
                                Log.Logger.Trace($"Remove protection block : Serialized License retrieved: {_pubLicenseRMS?.Count}");
                                _rightsRMS = handler.Rights.ToArray();
                                produceLabelTelemetryEvent.NewProtection = protectionDescriptor;
                                _newProtectionDescriptorForAudit = protectionDescriptor;
                            }
                            else { Log.Logger.Trace($"Remove protection block : Remove protection is true. Custom protection removed. No template id found for protection"); produceLabelTelemetryEvent.NewProtection = null; _rightsRMS = null; _pubLicenseRMS = null; }
                        }

                        else if (_parameters.ProtectionDescriptor != null)
                        {
                            Log.Logger.Trace($"Protection Descriptor is NOT null, Protection exists. Beginning to create publishing handler ");
                            IProtectionHandler handler = await _protectionEngine.Engine.GetPublishingProtectionHandler(_parameters.ProtectionDescriptor);
                            Log.Logger.Trace($"Publishing handler created.");
                            var serializedPublishingLicense = handler.GetSerializedPublishingLicense();
                            Log.Logger.Trace($"SerializedLicense retrieved is:{serializedPublishingLicense}");
                            _pubLicenseRMS = serializedPublishingLicense;
                            _rightsRMS = handler.Rights.ToArray();
                            _newProtectionDescriptorForAudit = _parameters.ProtectionDescriptor;
                            produceLabelTelemetryEvent.NewProtection = _parameters.ProtectionDescriptor;
                        }
                        else
                        {
                            Log.Logger.Trace($"Protection Descriptor IS Null. Custom Protection not applied.");
                            if (!_parameters.RemoveProtection)
                            {
                                Log.Logger.Trace($"Remove Protection is false. Proceed to check label protection type");
                                if (_parameters.AIPLabel.IsProtectionLabel)
                                {
                                    Log.Logger.Trace($"Selected label is protection label. Create PD from templateID associated with the Label");
                                    if (templateID != null)
                                    {
                                        Log.Logger.Trace($"Template id is found. Proceed to create PD");
                                        ProtectionDescriptor protectionDescriptor = new ProtectionDescriptor(templateID);
                                        Log.Logger.Trace($"Protection Descriptor created.");
                                        IProtectionHandler handler = await _protectionEngine.Engine.GetPublishingProtectionHandler(protectionDescriptor);
                                        Log.Logger.Trace($"Publishing handler created");
                                        _pubLicenseRMS = handler.GetSerializedPublishingLicense();
                                        Log.Logger.Trace($"Serialized License retrieved: {_pubLicenseRMS?.Count}");
                                        _rightsRMS = handler.Rights.ToArray();
                                        _newProtectionDescriptorForAudit = protectionDescriptor;
                                        produceLabelTelemetryEvent.NewProtection = protectionDescriptor;
                                    }
                                    else { Log.Logger.Trace($"No Template ID associated with this label"); produceLabelTelemetryEvent.NewProtection = null; _rightsRMS = null; _pubLicenseRMS = null; }
                                }
                                else { Log.Logger.Trace($"Non Protection label is selected, hence rights are null and PL is null"); produceLabelTelemetryEvent.NewProtection = null; _rightsRMS = null; _pubLicenseRMS = null; }
                            }
                        }

                        Log.Logger.Trace($"Parameter check before calling RMS Labeling Event. FilePath: {result.FilePath}, LabelID:{_labelIdRMS?.ToString()}, Rights:{_rightsRMS?.ToString()}, PL:{_pubLicenseRMS?.Count} ");
                        var isRmsLabellingSuccess = _dlp.DlpGenerateRmsLabelingEvent(result.FilePath, _labelIdRMS, _rightsRMS, _pubLicenseRMS?.ToArray(), out bool isRedirectToMIPSDK);
                        Log.Logger.Info($"eDLP GenerateRmsLabelingEvent Called and returned: {isRmsLabellingSuccess}");

                        if (isRmsLabellingSuccess)
                        {
                            Log.Logger.Info("Calling NotifyCommitedActions to log audit events");
                            executionState.ContentIdentifier = result.FilePath;
                            executionState.NewLabelActionSource = ActionSource.Manual;
                            executionState.ProtectionDescriptor = _newProtectionDescriptorForAudit;
                            executionState.DatastateMapped = DataState.Rest;
                            policyHandler.NotifyCommittedActions(executionState);
                            Log.Logger.Info($"DLPRmsLabeling is success. DLP is now protecting this file : {result.FilePath}");
                            return new MsipAppResult(Path.GetFileName(result.FilePath), ProcessingStatus.Success);
                        }
                        else
                        {
                            if (isRedirectToMIPSDK)
                            {
                                if (_multifileDLPmode)
                                {
                                    Log.Logger.Warn($"Dlp sent an error for navigate to old flow but user is in multifile mode - so redirection to old flow not possible");
                                    throw new DLPGeneralException(); 
                                }
                                else
                                {
                                    Log.Logger.Warn($"Dlp sent an error for navigate to old flow in single file mode - redirecting to old flow sent for file : {result.FilePath}");
                                    return new MsipAppResult(ProcessingStatus.DlpNotSupported, result.FilePath); 
                                }
                            }
                            else
                            {
                                Log.Logger.Warn($"Dlp sent an error code (not redirect error codes) - throwing general exception for file : {result.FilePath}");
                                throw new DLPGeneralException();
                            }

                        }
                    }
                }
                catch (DLPGeneralException ex)
                {
                    produceLabelTelemetryEvent.Cancel("DlpGeneralException");
                    Log.Logger.Error(ex, $"Failed processing file (DLP general exception): {result.FilePath}.\nError logged is: {ex.Message}");
                    return new MsipAppResult(result.FilePath, ProcessingStatus.Error, ex);
                }
                catch (CreatePFileNotSupportedException ex)
                {
                    produceLabelTelemetryEvent.Cancel(Strings.UnsupportedPFile);

                    return new MsipAppResult(result.FilePath, ProcessingStatus.Error, ex);
                }
                catch (Exception ex)
                {
                    produceLabelTelemetryEvent.Exception = ex;
                    Log.Logger.Error(ex, $"Failed processing file: {result.FilePath}.\nError logged is: {ex.Message}");
                    return new MsipAppResult(result.FilePath, ProcessingStatus.Error, new DLPGeneralException());
                }
            }
        }

        private void CheckASpecificActionOrNot(List<Policy.Actions.Action> actions, out bool justificatonReq, out string templateID)
        {
            justificatonReq = false;
            templateID = null;
            try
            {
                if (actions.Count > 0)
                {
                    foreach (var action in actions)
                    {
                        Log.Logger.Info($"ActionType:{action.ActionType.ToString()}");
                        if (action.ActionType == ActionType.Justify)
                        {
                            Log.Logger.Info("Justify action is true. User to provide justification.");
                            justificatonReq = true;
                        }

                        if (action.ActionType == ActionType.ProtectByTemplate)
                        {
                            Log.Logger.Info("Protect by template is true");
                            ProtectByTemplateAction templateAction = (ProtectByTemplateAction)action;
                            templateID = templateAction.TemplateId;
                            Log.Logger.Trace($"TemplateId : {templateID}");

                        }
                    }
                }
                else { Log.Logger.Trace("No actions found on this label."); }
            }
            catch (Exception ex) { Log.Logger.Error(ex); justificatonReq = false; templateID = null; throw ex; }
        }
        private List<Policy.Actions.Action> GetActionValueFromMIPComputeActions(AIPExecutionState executionState, AIPPolicyHandler policyHandler)
        {
            List<Policy.Actions.Action> actionTypes = null;
            try
            {
                if (_parameters.JustificationBehavior != null)
                {
                    if (_parameters.JustificationBehavior.JustificationApproved) { executionState.SetDowngradeWasJustified(_parameters.JustificationBehavior.JustificationText); }
                }
                actionTypes = policyHandler.ComputeActions(executionState);
                Log.Logger.Trace($"Computed actions types: [{actionTypes}]");
            }
            catch (Exception ex) { Log.Logger.Error(ex); throw ex; }
            return actionTypes;
        }

        private async Task<(bool success, bool isDlpNotSupportedForMultifile)> ReadLabelSetOldProtectionOfFileForJustificationScenario(string filePath)
        {
            bool success = true;
            bool isDlpNotSupportedForMultifile = false;
            try
            {
                bool result = await _dlp.DlpTrustContainerReadLabelInfo(filePath, out string labelId, out string rights, out byte[] pubLicense, out bool isDlpNotSupported);
                Log.Logger.Info($"Multifile:Finished calling DlpTrustContainerReadLabelInfo interface.\nResult is {result}.\nLabelId is {labelId} and rights are {rights}.\nPublishing License : {pubLicense?.Length}");
                AIPLabel label = null;
                AIPProtectionHandler aipProtectionHandler = null;
                if (isDlpNotSupported)
                {
                    isDlpNotSupportedForMultifile = true;
                    success = false;
                    return (success, isDlpNotSupportedForMultifile);
                }
                else
                {
                    if (result)
                    {
                        if (labelId != null)
                        {
                            Log.Logger.Trace($"Multifile:Beginning to understand what AIPContentLabel instance to populate the UI with user selected label");
                            label = _policyEngine.Engine.AIPLabels
                                        .SelectMany(item => new[] { item }.Concat(item.Children))
                                        .FirstOrDefault(l => l.Id == labelId);
                        }
                        if (rights != null && (labelId != null || label != null) && pubLicense != null)//This would ensure protection is only determined if the label is present
                        {
                            Log.Logger.Trace($"Multifile:Beginning to create AIPProtectionHandler instance to ensure correct rights are associated with the label.");
                            List<byte> pLicense = pubLicense.ToList();
                            var iProtectionHandler = await _protectionEngine.Engine.GetConsumptionProtectionHandler(pLicense);
                            Log.Logger.Trace($"Multifile:IProtection Handler created from Serialized License.");
                            aipProtectionHandler = new AIPProtectionHandler(iProtectionHandler);
                            Log.Logger.Trace($"Multifile:ProtectionType in DLP Flow from EA:{aipProtectionHandler?.ProtectionDescriptor?.ProtectionType.ToString()}");
                            Log.Logger.Trace($"Multifile:AIP Protection handler created");
                            if (aipProtectionHandler != null && label != null)
                            {
                                Log.Logger.Trace($"Multifile: Previous protection set from RMS labeling event : {aipProtectionHandler}");
                                _prevProtectionHandler = aipProtectionHandler;
                                _prevContentLabel = new AIPContentLabel(label, ActionSource.Manual, null, AssignmentMethod.Privileged, true);
                                return (success, isDlpNotSupportedForMultifile);
                            }
                        }
                        else if (aipProtectionHandler == null && labelId != null)//If the Label is present but no Protection (Non protection label scenario), We display the label with IsProtectionAppliedFromLabel Property False
                        {
                            Log.Logger.Trace($"Multifile: Previous protection is null, label is present no protection");
                            _prevProtectionHandler = null;
                            _prevContentLabel = new AIPContentLabel(label);
                            Log.Logger.Trace($"Multifile:label but no protection: {_prevContentLabel.Name}");
                            return (success, isDlpNotSupportedForMultifile);
                        }
                        return (success, isDlpNotSupportedForMultifile); //we return true in case we don't have rights and labelID: This means file is fresh
                    }
                    else
                    {
                        success = false;
                        Log.Logger.Warn($"DLP returned an error code. Throwing the file as erroneous");
                        return (success, isDlpNotSupportedForMultifile);
                    }
                }
            }
            catch (Exception ex)
            {
                success = false;
                Log.Logger.Error($"Exception occurred while computing old protection in multifile mode for DLP scenario : {ex.Message}");
                throw;
            }
        }

        private async Task<bool> CheckIfFileIsAllowedForDLP(string filePath)
        {
            bool isAllowedType = false;
            try
            {
                using (var fileHandler = await AIPFileHandler.Create(_engine.Engine, filePath, InformationTypesDiscovery.None))
                {
                    string fileExtension = Path.GetExtension(filePath);
                    if (Definitions.Extensions.PFILE.Contains(fileExtension, StringComparer.OrdinalIgnoreCase))
                    {
                        Log.Logger.Info($"Check if File is already pfile. A file is only allowed for DLP if its encrypted version is .p(extension) or .pfile and it is not already .pfile type.\n Original extension : {fileExtension}. isAllowedForDlp :{isAllowedType}");
                        isAllowedType = false; return isAllowedType;
                    }
                    var encryptedFileExtension = GetEncryptedFileExtension(fileHandler, fileExtension);
                    string pattern = $@"(\.p{fileExtension.TrimStart('.')}$|\.pfile$)";//$@"\.p{fileExtension.Split('.')[1]}$";
                    isAllowedType = Regex.IsMatch(encryptedFileExtension, pattern);
                    Log.Logger.Info($"Check if File is allowed for DLP. A file is only allowed for DLP if its encrypted version is .p(extension) only.\nFilename : {filePath} \nencryptedextension: {encryptedFileExtension} and original extension : {fileExtension}. isAllowedForDlp :{isAllowedType}");
                }
                return isAllowedType;
            }
            catch (Exception ex)
            {
                Log.Logger.Error($"Exception caught while determining the output filename for file: {filePath} for DLP flow : {ex.Message}{ex.StackTrace}");
                throw;
            }
        }
        private static string GetEncryptedFileExtension(IAIPFileHandler fileHandler, string fileExtension)
        {
            // set the protection so the API will return the file name when the file is protected
            fileHandler.SetProtection(new ProtectionDescriptor(""), new ProtectionSettings()
            {
                PFileExtensionBehavior = PFileProtectionUtils.GetBehavior(fileExtension)
            });
            return Path.GetExtension(fileHandler.OutputFileName);
        }
    }
}
