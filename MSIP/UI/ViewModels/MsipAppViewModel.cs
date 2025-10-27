namespace Microsoft.InformationProtection.App.UI.ViewModels
{
    using System;
    using System.Collections.Concurrent;
    using System.Collections.Generic;
    using System.ComponentModel;
    using System.Diagnostics.CodeAnalysis;
    using System.Diagnostics.Tracing;
    using System.IO;
    using System.Linq;
    using System.Security.Cryptography;
    using System.Text;
    using System.Text.RegularExpressions;
    using System.Threading;
    using System.Threading.Tasks;
    using System.Windows;
    using Microsoft.InformationProtection.App.Interfaces;
    using Microsoft.InformationProtection.App.Telemetry;
    using Microsoft.InformationProtection.App.UI.Interfaces;
    using Microsoft.InformationProtection.App.UI.Viewes;
    using Microsoft.InformationProtection.Common;
    using Microsoft.InformationProtection.Common.Bootstrapping;
    using Microsoft.InformationProtection.Common.EndpointDLP;
    using Microsoft.InformationProtection.Exceptions;
    using Microsoft.InformationProtection.File;
    using Microsoft.InformationProtection.FileProcessor;
    using Microsoft.InformationProtection.FileProcessor.Interfaces;
    using Microsoft.InformationProtection.FileProcessor.Traits;
    using Microsoft.InformationProtection.Lib;
    using Microsoft.InformationProtection.Lib.ConfigurationProperties;
    using Microsoft.InformationProtection.Lib.Enums;
    using Microsoft.InformationProtection.Lib.ErrorMessages;
    using Microsoft.InformationProtection.Lib.Exceptions;
    using Microsoft.InformationProtection.Lib.Extensions;
    using Microsoft.InformationProtection.Lib.FileSystem;
    using Microsoft.InformationProtection.Lib.IoC;
    using Microsoft.InformationProtection.Lib.PInvoke.ErrorCodes;
    using Microsoft.InformationProtection.Lib.PInvoke.SafeNativeMethods;
    using Microsoft.InformationProtection.Protection;
    using Microsoft.InformationProtection.UI.Lib;
    using Microsoft.InformationProtection.UI.Windows;
    using Microsoft.InformationProtection.UI.Windows.Interfaces;
    using Microsoft.InformationProtection.UI.Windows.ViewModels;
    using Microsoft.InformationProtection.WPF.Extensions;
    using Microsoft.InformationProtection.WPF.Windows.Views;
    using static Log;
    using ErrorEventArgs = Microsoft.InformationProtection.UI.Lib.ErrorEventArgs;
    using Log = Microsoft.InformationProtection.Common.Log;
    using Strings = Microsoft.InformationProtection.UI.Strings;

    internal class MsipAppViewModel : WindowViewModel<EditableViewModel>, IFileProtectionState
    {
        #region Private properties

        private readonly IApplication _application;
        private readonly IBootstrapper<IAIPPolicyEngine> _upeBootstrapper;
        private readonly IBootstrapper<IAIPFileEngine> _fileBootstrapper;
        private readonly IBootstrapper<IAIPProtectionEngine> _protectionBootstrapper;

        private ClassifyAndProtectViewModel _classifyAndProtectViewModel;
        private readonly Window _window;
        private string _headerText;
        private readonly string[] _fileNames;
        private readonly RateLimiter _rateLimiter = new RateLimiter(TimeSpan.FromSeconds(0.1));
        private CountdownEvent _countdown = new CountdownEvent(1);
        private bool _cancelCanExcute = true;
        private AIPProtectionHandler _aipProtectionHandler;
        private AIPContentLabel _aipContentLabel;
        private IEndpointDLPLibrary _dlp;

        private MsipAppParameters _parameters;
        private readonly object _justificationLock = new object();
        private readonly object _dlpNotSupportedLock = new object();
        private ConcurrentQueue<string> _justificationRequiredFiles;
        private ConcurrentQueue<string> _dlpNotSupportedFiles;
        private bool _justificationShown;
        private bool _dlpNotSupportedShown;
        private IMsipAppStatistics<MsipAppResult> _msipAppStatistics;
        private Task _scannerTask;
        private CancellationTokenSource _cancellationTokenSource = new CancellationTokenSource();

        private readonly IMsipAppResultsFile _resultFile = UnityFactory.Create<IMsipAppResultsFile>();

        private IMsipFileProcessor _fileProcessor;

        #endregion

        #region C-Tor

        public MsipAppViewModel(IApplication application, Window window, IBootstrapper<IAIPPolicyEngine> upeBootstrapper, IBootstrapper<IAIPFileEngine> fileBootstrapper, IBootstrapper<IAIPProtectionEngine> protectionBootstrapper, string[] fileNames)
            : base(Strings.ClassifyAndProtect, true)
        {
            _application = application;
            _fileNames = fileNames;
            _window = window;
            _upeBootstrapper = upeBootstrapper;
            _fileBootstrapper = fileBootstrapper;
            _protectionBootstrapper = protectionBootstrapper;

            IsSingleFile = _fileNames.Length == 1 && !Directory.Exists(_fileNames[0]);

            HeaderText = IsSingleFile ? Path.GetFileName(_fileNames[0]) : Strings.MultipleFilesHeaderText;

            OkCancelViewModel.InitializeButtons(DialogButtons.OkCancel);

            HelpAndFeedbackCommand = new DelegateCommand(o => OpenHelpAndFeedback());
            PermissionCommand = new DelegateCommand(OpenPermissionsWindow, CanOpenPermissionsWindow);
        }

        #endregion

        #region Binded Properties

        public string HeaderText
        {
            get => _headerText;
            set
            {
                _headerText = value;
                OnPropertyChanged();
            }
        }

        public bool IsFileProtected => (ContentViewModel as IFileProtectionState)?.IsFileProtected ?? false;

        public bool FileWillBeProtected => (ContentViewModel as IFileProtectionState)?.FileWillBeProtected ?? false;

        public bool IsSingleFile { get; }

        public DelegateCommand HelpAndFeedbackCommand { get; }

        public DelegateCommand PermissionCommand { get; }

        private bool CancelCanExcute
        {
            get => _cancelCanExcute;
            set
            {
                _cancelCanExcute = value;
                OkCancelViewModel.CancelCommand.RaiseCanExecuteChanged();
            }
        }

        #endregion

       #region Public Methods

        public async Task Init()
        {
            Logger.Trace($"Initializing for [{_fileNames.Length}] files: \r\n{_fileNames.ToJoinable("\r\n")}");

            ShowLoading();

            using (var appStartTelemetryEvent = new ContextApplicationStartTelemetryEvent(IsSingleFile))
            {
                try
                {
                    _fileBootstrapper.ShouldLimitFileSizeForProtection = true;
                    await _fileBootstrapper.Bootstrap(_application, PromptBehavior.Auto, _window.GetHandle());
                    await _upeBootstrapper.Bootstrap(_application, PromptBehavior.Never, _window.GetHandle());
                    await _protectionBootstrapper.Bootstrap(_application, PromptBehavior.Auto, _window.GetHandle());
                    if (!_upeBootstrapper.HasEngine)
                    {
                        ShowError(new PolicyMissingException());
                        return;
                    }

                    Log.Logger.Trace("EDLP object creation");
                    _dlp = PropertyBag.Get<EnableTrustedContainerFeatureProperty>() ? await EndpointDLPLibrary.CreateInstance() : null;
                    Log.Logger.Info($"ECS for Trusted container: {PropertyBag.Get<EnableTrustedContainerFeatureProperty>()}\n ECS value for feature: {PropertyBag.Get<EnableTrustedContainerFeatureProperty>().Value}");

                    if (ShouldHandleIqp())
                    {
                        Action initIqp = InitIqp;
                        initIqp.InvokeInMTAThread();

                        Func<bool> initIqpFileProcessorIfApplicable = InitIqpFileProcessorIfApplicable;
                        if (IsSingleFile && initIqpFileProcessorIfApplicable.InvokeInMTAThread())
                        {
                            HandleSingleIqpFile();
                            return;
                        }
                    }

                    if (IsSingleFile)
                    {
                        bool isFileProtected = FileHandler.IsProtected(_fileNames[0], _fileBootstrapper.MipContext);
                        Log.Logger.Trace("Single File");
                        string fileExtension = Path.GetExtension(_fileNames[0]);
                        if (_dlp != null)
                        {
                            bool isLegitPExtFileTypeForDlpFlow = await CheckIfFileIsAllowedForDLP(_fileNames[0]);
                            Log.Logger.Trace("EDLP: is not null. checking if initialized correctly for single file");
                            Log.Logger.Info($"EDLP: isfileprotected : {isFileProtected} and isdlpinitialized : {_dlp.IsInitializeSuccess} and islegitfile: {isLegitPExtFileTypeForDlpFlow}");
                            if (!isFileProtected && _dlp.IsInitializeSuccess && isLegitPExtFileTypeForDlpFlow)
                            {
                                Log.Logger.Trace("Inside check condition for new flow");
                                bool isRedirectToOldFlow = await HandleSingleFileInDlpFlow(_fileNames[0], _dlp);
                                if (isRedirectToOldFlow)
                                {
                                    Log.Logger.Trace("EDLP: redirecting file in single mode to old flow");
                                    Logger.Info("Handling single file");
                                    await HandleSingleFile(_fileNames[0]);
                                    _fileProcessor = new MsipFileProcessor(_fileBootstrapper.Engine);
                                }
                                else
                                {
                                    _fileProcessor = new DlpMsipFileProcessor(_fileBootstrapper, _dlp, _protectionBootstrapper, _upeBootstrapper, _aipContentLabel, _aipProtectionHandler);
                                }
                            }
                            else
                            {
                                Log.Logger.Trace("EDLP: isinitialized is false. Going with non-dlp flow for single file");
                                Logger.Info("Handling single file");
                                await HandleSingleFile(_fileNames[0]);
                                _fileProcessor = new MsipFileProcessor(_fileBootstrapper.Engine);
                            }
                        }
                        else
                        {
                            Logger.Info("Handling single file");
                            await HandleSingleFile(_fileNames[0]);
                            _fileProcessor = new MsipFileProcessor(_fileBootstrapper.Engine);
                        }
                    }
                    else
                    {
                        Logger.Info("Handling multiple files");
                        ShowClassifyAndProtect(null, null, false, true, null, _dlp);
                        if (_dlp != null && _dlp.IsInitializeSuccess)
                        {
                            Logger.Trace("Handling multiple files in DLP mode. Calling crawler");
                            var results = CrawlerForMultiFileDLPMode();
                            Logger.Trace($"Number of files getting processed : {results.Count}");
                            bool allFileProtected = results.Select(fileName =>
                            {
                                try
                                {
                                    return FileHandler.IsProtected(fileName.FilePath, _fileBootstrapper.MipContext);
                                }
                                catch (BadInputException ex) when (ex.ErrorCode == BadInputErrorCode.General && ex.Message.Contains("Protecting empty Office files is not supported")) // Ignore 'Abs' exceptions and assume success
                                {
                                    return false;  //Consider it as nonprotected and skip later
                                }
                            }).All(isProtected => isProtected);
                            bool allFilesAreUnsupportedFiles = (await Task.WhenAll(results.Select(async fileName =>
                            {
                                return !await CheckIfFileIsAllowedForDLP(fileName.FilePath);
                            }))).All(isUnsupported => isUnsupported);

                            Log.Logger.Info($"allfilesProtected: {allFileProtected} and allfilesunsupportedext: {allFilesAreUnsupportedFiles}");
                            if (allFileProtected || allFilesAreUnsupportedFiles)
                            {
                                _fileProcessor = new MsipFileProcessor(_fileBootstrapper.Engine);
                            }
                            else { _fileProcessor = _dlp != null ? (_dlp.IsInitializeSuccess ? (IMsipFileProcessor)new DlpMsipFileProcessor(_fileBootstrapper, _dlp, _protectionBootstrapper, _upeBootstrapper, _aipContentLabel, _aipProtectionHandler, true) : new MsipFileProcessor(_fileBootstrapper.Engine)) : new MsipFileProcessor(_fileBootstrapper.Engine); }

                        }
                        else { _fileProcessor = new MsipFileProcessor(_fileBootstrapper.Engine); }
                    }
                }
                catch (Exception ex)
                {
                    appStartTelemetryEvent.Exception = ex;
                    Logger.Warn(ex, "Unexpected error occurred");
                    ShowError(ex);
                }
            }
        }

        private List<CrawlerResult> CrawlerForMultiFileDLPMode()
        {
            try
            {
                //AddCrawler for multiple files or folders selected in this mode
                List<CrawlerResult> crawlerResults = new List<CrawlerResult>();
                var trait = new AndTrait(new FileExtensionsTrait(), new FolderTrait(new SystemFolders()), new DeviceTrait());
                CancellationTokenSource token = new CancellationTokenSource();
                foreach (var path in _fileNames)
                {
                    using (var fileCrawler = UnityFactory.Create<IFileCrawlerFactory>().Create(path))
                    {
                        foreach (var crawlerResult in fileCrawler.Crawl(path, trait, token.Token))
                        {
                            crawlerResults.Add(crawlerResult);
                        }
                    }
                }
                return crawlerResults;
            }
            catch (Exception ex)
            {
                Log.Logger.Error($"Exception caught in Folder mode of DLP: {ex.Message}");
                throw;
            }
        }

        private async Task<bool> CheckIfFileIsAllowedForDLP(string filePath)
        {
            bool isAllowedType = false;
            try
            {
                using (var fileHandler = await AIPFileHandler.Create(_fileBootstrapper.Engine, filePath, InformationTypesDiscovery.None))
                {
                    string fileExtension = Path.GetExtension(filePath);
                    if(Definitions.Extensions.PFILE.Contains(fileExtension, StringComparer.OrdinalIgnoreCase)) 
                    {
                        Log.Logger.Info($"Check if File is already pfile. A file is only allowed for DLP if its encrypted version is .p(extension) or .pfile and it is not already .pfile type. \n Original extension :{fileExtension} isAllowedForDlp :{isAllowedType}");
                        isAllowedType = false; return isAllowedType; 
                    }
                    var encryptedFileExtension = GetEncryptedFileExtension(fileHandler, fileExtension);
                    string pattern = $@"(\.p{fileExtension.TrimStart('.')}$|\.pfile$)";
                    isAllowedType = Regex.IsMatch(encryptedFileExtension, pattern);
                    Log.Logger.Info($"Check if File is allowed for DLP. A file is only allowed for DLP if its encrypted version is .p(extension) only.\nFilename : {filePath} \nencryptedextension: {encryptedFileExtension} and original extension : {fileExtension}. isAllowedForDlp :{isAllowedType}");
                }
                return isAllowedType;
            }
            catch(Exception ex)
            {
                Log.Logger.Error($"Exception caught while determining the output filename for file: {filePath} for DLP flow : {ex.Message}{ex.StackTrace}");
                throw;
            }
        }

        private bool ShouldHandleIqp()
        {
            if (!PropertyBag.Get<EnableIQPFormatProperty>())
            {
                Log.Logger.Info("EnableIQPFormatProperty disabled, not handling as IQP file");
                return false;
            }

            return true;
        }

        // must run from MTA thread (non UI)
        private void InitIqp()
        {
            Logger.Info($"Initializing IqpFileFormatsUtils");
            IqpFileFormatsUtils.Initialize(_fileBootstrapper?.GetRMSTokenSilently());
        }

        private bool InitIqpFileProcessorIfApplicable()
        {
            Logger.Info($"Initializing IqpFileFormatsUtils for: {_fileNames[0]}");
            using (var fileFormatUtils = IqpFileFormatsUtils.GetFileUtils(_fileNames[0]))
            {
                if (!fileFormatUtils.IsIQPFormat())
                    return false;
            }

            Logger.Info($"Found IQP file, setting file IqpFileProssecor, file: {_fileNames[0]}");
            _fileProcessor = new MsipIqpFileProcessor();

            return true;
        }

        private async Task<bool> HandleSingleFileInDlpFlow(string filePath, IEndpointDLPLibrary dlp)
        {
            Log.Logger.Trace("Inside new function for HandleSingleFileInDlpFlow");
            string readOnlyMessage = null;
            _aipContentLabel = null;
            _aipProtectionHandler = null;
            var fileExtension = Path.GetExtension(filePath);
            var plainFileExtension = fileExtension;
            var encryptedFileExtension = fileExtension;

            try
            {
                using (var fileHandler = await AIPFileHandler.Create(_fileBootstrapper.Engine, filePath, InformationTypesDiscovery.None))
                {
                    encryptedFileExtension = GetEncryptedFileExtension(fileHandler, fileExtension);
                }
                Log.Logger.Trace("Non protected file and DLP is enabled. Calling ReadLabelInfo Interface of EDLP flow.");
                bool result = await dlp.DlpTrustContainerReadLabelInfo(filePath, out string labelId, out string rights, out byte[] pubLicense, out bool isRedirectToOldFlow);
                Log.Logger.Info($"Finished calling DlpTrustContainerReadLabelInfo interface.\nResult is {result}.\nLabelId is {labelId} and rights are {rights}.\nPublishing License : {pubLicense?.Length}");
                AIPLabel label = null;
                if (isRedirectToOldFlow)
                {
                    return true;
                }
                else
                {
                    if (result)
                    {
                        if (labelId != null)
                        {
                            Log.Logger.Trace($"Beginning to understand what AIPContentLabel instance to populate the UI with user selected label");
                            label = _upeBootstrapper.Engine.AIPLabels
                                        .SelectMany(item => new[] { item }.Concat(item.Children))
                                        .FirstOrDefault(l => l.Id == labelId);
                        }
                        Log.Logger.Info($"AipContentLabel checks finished. The user selected label is {label?.Id}");
                        if (rights != null && (labelId != null || label != null))//This would ensure protection is only determined if the label is present
                        {
                            Log.Logger.Trace($"Beginning to create AIPProtectionHandler instance to ensure correct rights are associated with the label.");
                            List<byte> pLicense = pubLicense.ToList();
                            var _iProtectionHandler = await _protectionBootstrapper.Engine.GetConsumptionProtectionHandler(pLicense);
                            Log.Logger.Trace($"IProtection Handler created from Serialized License.");
                            _aipProtectionHandler = new AIPProtectionHandler(_iProtectionHandler);
                            Log.Logger.Trace($"ProtectionType in DLP Flow from EA:{_aipProtectionHandler?.ProtectionDescriptor?.ProtectionType.ToString()}");
                            Log.Logger.Trace($"AIP Protection handler created");
                            if (_aipProtectionHandler != null && label != null)//Once the protection is set then we create AIPContentLabel with IsProtectionAppliedFromLabel Property True
                            {
                                _aipContentLabel = new AIPContentLabel(label, ActionSource.Manual, null, AssignmentMethod.Privileged, true);
                            }
                        }
                        else if (_aipProtectionHandler == null && labelId != null)//If the Label is present but no Protection (Non protection label scenario), We display the label with IsProtectionAppliedFromLabel Property False
                        {
                            _aipContentLabel = new AIPContentLabel(label);
                        }
                        else { _aipProtectionHandler = null; Log.Logger.Trace($"Rights or LabelID was null. Hence no protection"); }
                    }
                    else
                    {
                        Logger.Warn("ReadLabel Failed.\nFailed to handle single file inside DLPFlow: [{0}]", filePath);
                        ShowError(new DLPGeneralException());
                        return false;
                    }
                }
            }
            catch (UnauthorizedAccessException ex)
            {
                readOnlyMessage = ChangeWindowToReadOnlyMode(ex);
            }
            catch (NoPermissionsException ex)
            {
                readOnlyMessage = ChangeWindowToReadOnlyMode(ex);
            }
            catch (UnsupportedDeviceException ex)
            {
                readOnlyMessage = ChangeWindowToReadOnlyMode(ex);
            }
            catch (IOException ex) when (ex.HResult == HResult.E_FILE_IN_USE)
            {
                Logger.Debug(ex, "Cannot open the file, file is in use");
                readOnlyMessage = ChangeWindowToReadOnlyMode(ex);
            }
            catch (BadInputException ex) when (ex.ErrorCode == BadInputErrorCode.FileIsTooLargeForProtection)
            {
                var fileInfo = new FileInfo(filePath);
                var fileSizeInMb = FileUtils.ConvertBytesToMegaBytes(fileInfo.Length);
                readOnlyMessage = string.Format(Strings.FileIsTooLarge, PropertyBag.Get<MaxFileSizeInMBForProtectionProperty>().Value, $"{fileSizeInMb:0.00}");
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "Failed to handle single file inside DLPFlow: [{0}]", filePath);
                Logger.Error($"Exception stack trace is {ex.StackTrace}");
                ShowError(ex);
                return false;
            }

            ShowClassifyAndProtect(
                _aipContentLabel,
                _aipProtectionHandler,
                Definitions.Extensions.PFILE.Contains(encryptedFileExtension, StringComparer.OrdinalIgnoreCase),
                false,
                readOnlyMessage);
            return false;
        }
        private async Task HandleSingleFile(string filePath)
        {
            Logger.Info($"Loading file: {filePath}");

            _aipContentLabel = null;
            string readOnlyMessage = null;

            var fileExtension = Path.GetExtension(filePath);
            var plainFileExtension = fileExtension;
            var encryptedFileExtension = fileExtension;

            try
            {
                using (var fileHandler = await AIPFileHandler.Create(_fileBootstrapper.Engine, filePath, InformationTypesDiscovery.None))
                {
                    fileHandler.IgnoreExportCheck = true;
                    _aipContentLabel = fileHandler.Label;
                    Logger.Info($"Found label: [{_aipContentLabel?.GetFullyQualifiedName()}]");

                    using (var protectionHandler = fileHandler.Protection)
                    {
                        if (protectionHandler != null)
                        {
                            _aipProtectionHandler = new AIPProtectionHandler(protectionHandler);

                            Logger.Info($"File is protected, Export Allowed = [{protectionHandler.AccessCheck(Protection.Rights.Export)}]");
                        }
                    }

                    if (FileHandler.IsProtected(filePath, _fileBootstrapper.MipContext))
                    {
                        plainFileExtension = GetPlainFileExtension(fileHandler);
                    }
                    else
                    {
                        encryptedFileExtension = GetEncryptedFileExtension(fileHandler, fileExtension);
                    }
                }

                if (PathUtils.IsWebDav(filePath))
                {
                    Logger.Trace("File '{0}' is located on a WebDAV share", filePath);
                    throw new UnsupportedDeviceException();
                }
            }
            catch (UnauthorizedAccessException ex)
            {
                readOnlyMessage = ChangeWindowToReadOnlyMode(ex);
            }
            catch (NoPermissionsException ex)
            {
                readOnlyMessage = ChangeWindowToReadOnlyMode(ex);
            }
            catch (UnsupportedDeviceException ex)
            {
                readOnlyMessage = ChangeWindowToReadOnlyMode(ex);
            }
            catch (IOException ex) when (ex.HResult == HResult.E_FILE_IN_USE)
            {
                Logger.Debug(ex, "Cannot open the file, file is in use");
                readOnlyMessage = ChangeWindowToReadOnlyMode(ex);
            }
            catch (BadInputException ex) when (ex.ErrorCode == BadInputErrorCode.FileIsTooLargeForProtection)
            {
                var fileInfo = new FileInfo(filePath);
                var fileSizeInMb = FileUtils.ConvertBytesToMegaBytes(fileInfo.Length);
                readOnlyMessage = string.Format(Strings.FileIsTooLarge, PropertyBag.Get<MaxFileSizeInMBForProtectionProperty>().Value, $"{fileSizeInMb:0.00}");
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "failed to handle single file: [{0}]", filePath);
                ShowError(ex);
                return;
            }

            Log.Logger.Warn($"Old method for show CP page : isprotectionappliedfromlabel: {_aipContentLabel?.IsProtectionAppliedFromLabel} and Labelid from PD :{_aipProtectionHandler?.ProtectionDescriptor?.LabelId} and TemplateID form PD: {_aipProtectionHandler?.ProtectionDescriptor?.TemplateId}");


            ShowClassifyAndProtect(
                _aipContentLabel,
                _aipProtectionHandler,
                Definitions.Extensions.PFILE.Contains(encryptedFileExtension, StringComparer.OrdinalIgnoreCase),
                GetLabelOnlyExtensions().Contains(plainFileExtension, StringComparer.OrdinalIgnoreCase),
                readOnlyMessage);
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

        private static string GetPlainFileExtension(IAIPFileHandler fileHandler)
        {
            fileHandler.RemoveProtection(deleteLabelBeforeRemoveProtection: true);
            return Path.GetExtension(fileHandler.OutputFileName);
        }

        private void HandleSingleIqpFile()
        {
            Logger.Trace("Showing ClassifyAndProtect View for single IQP file");

            Func<AIPLabel> getLabelFunc = GetIqpTemplateNameAsLabel;
            var iqpLabel = getLabelFunc.InvokeInMTAThread();

            _classifyAndProtectViewModel = new ClassifyAndProtectViewModel(UnityFactory.Create<IFactory<ICustomProtectionViewModel>>(), IsSingleFile);
            _classifyAndProtectViewModel.InitForIqp(iqpLabel, _fileNames[0]);
            SwitchToClassifyAndProtectView();
        }

        // must run from MTA thread (non UI)
        private AIPLabel GetIqpTemplateNameAsLabel()
        {
            using (var fileFormatUtils = IqpFileFormatsUtils.GetFileUtils(_fileNames[0]))
            {
                var protectionStatus = fileFormatUtils.GetProtectionStatus();
                if (!protectionStatus.IsRMSProtected)
                    return null;

                return new AIPLabel(new Label(protectionStatus.RMSTemplateId.ToString(), ActionSource.Manual)
                {
                    Name = protectionStatus.RMSTemplateName,
                    Description = protectionStatus.RMSTemplateName,
                    Color = null,
                    Sensitivity = 0,
                    Tooltip = protectionStatus.RMSTemplateName,
                    IsActive = true,
                    CustomSettings = null
                });
            }
        }

        /// <summary>
        ///     Changes the window state to read only
        /// </summary>
        /// <returns>the error message based on </returns>
        private string ChangeWindowToReadOnlyMode(Exception ex)
        {
            WindowTitle = string.Format(Strings.WindowTitleReadOnly, Strings.ClassifyAndProtect);
            return UnityFactory.Create<IErrorMessageFactory>().GetMessage(ex);
        }

        #endregion

        #region Private Methods

        private void InitializeJustification()
        {
            _justificationRequiredFiles = new ConcurrentQueue<string>();
            _justificationShown = false;
        }

        private void InitializeDlpNotSupported()
        {
            _dlpNotSupportedFiles = new ConcurrentQueue<string>();
            _dlpNotSupportedShown = false;
        }

        private void ShowClassifyAndProtect(AIPContentLabel aipContentLabel, AIPProtectionHandler aipProtectionHandler, bool isPFile, bool supportsLabelOnly, string readOnlyMessage, IEndpointDLPLibrary dlp = null, bool isLabeledByCustomProperty = false)
        {
            Logger.Trace("Showing ClassifyAndProtect View");

            _classifyAndProtectViewModel = new ClassifyAndProtectViewModel(UnityFactory.Create<IFactory<ICustomProtectionViewModel>>(), IsSingleFile);
            _classifyAndProtectViewModel.Init(_upeBootstrapper.Engine, aipContentLabel, aipProtectionHandler, isPFile, supportsLabelOnly, readOnlyMessage, _window, _fileNames[0], isLabeledByCustomProperty);
            SwitchToClassifyAndProtectView();
        }

        private void SwitchToClassifyAndProtectView()
        {
            OkCancelViewModel.OkButtonVisible = true;
            OkCancelViewModel.OkButtonText = Strings.Apply;
            OkCancelViewModel.CancelButtonVisible = true;
            OkCancelViewModel.CancelButtonText = Strings.Close;

            ContentViewModel = _classifyAndProtectViewModel;
        }

        private void ShowJustification(JustificationType justificationType)
        {
            OkCancelViewModel.OkButtonVisible = true;
            OkCancelViewModel.OkButtonText = Strings.Confirm;
            OkCancelViewModel.CancelButtonVisible = true;
            OkCancelViewModel.CancelButtonText = IsSingleFile ? Strings.Back : Strings.Skip;

            ContentViewModel = new MsipJustificationViewModel(justificationType, IsSingleFile);
        }

        private void NavigateToOldFlow()
        {
            Log.Logger.Info($"dlpnotsupported NavigatetoOldFlow");
            OkCancelViewModel.OkButtonVisible = true;
            OkCancelViewModel.OkButtonText = Strings.Continue;
            OkCancelViewModel.CancelButtonVisible = true;
            OkCancelViewModel.CancelButtonText = IsSingleFile ? Strings.Back : Strings.Skip;

            ContentViewModel = new MsipDlpNotSupportedViewModel();
        }

        private void ShowProgress()
        {
            OkCancelViewModel.OkButtonVisible = false;
            OkCancelViewModel.CancelButtonVisible = true;
            OkCancelViewModel.CancelButtonText = Strings.Cancel;

            ContentViewModel = new ProgressViewModel(IsSingleFile, _msipAppStatistics?.TotalProcessedFiles ?? 0, _msipAppStatistics?.FailedFiles ?? 0);
        }

        private void ShowLoading()
        {
            OkCancelViewModel.OkButtonVisible = false;
            OkCancelViewModel.CancelButtonVisible = true;
            OkCancelViewModel.CancelButtonText = Strings.Cancel;

            ContentViewModel = new LoadingDotsViewModel();
        }

        private void ShowSummary()
        {
            Logger.Trace("");
            bool showDlpMessagesInSummaryVM = false;
            bool deleteLabelInDLPMode = false;
            if (_fileProcessor is DlpMsipFileProcessor)
            {
                showDlpMessagesInSummaryVM = true;
                if (_parameters.RemoveLabel) { deleteLabelInDLPMode = true; }
            }

            OkCancelViewModel.OkButtonVisible = false;
            OkCancelViewModel.CancelButtonVisible = true;
            OkCancelViewModel.CancelButtonText = Strings.Close;

            ContentViewModel = IsSingleFile ? new SummaryViewModel(_msipAppStatistics, UnityFactory.Create<IErrorMessageFactory>(), _upeBootstrapper.SessionId, showDlpMessagesInSummaryVM, deleteLabelInDLPMode) : new SummaryViewModel(_msipAppStatistics, _resultFile, showDlpMessagesInSummaryVM);
        }

        private void ShowError(Exception exception)
        {
            CancelCanExcute = true; // make sure that Close can always execute

            OkCancelViewModel.OkButtonVisible = false;
            OkCancelViewModel.CancelButtonVisible = true;
            OkCancelViewModel.CancelButtonText = Strings.Close;

            ContentViewModel = new ErrorViewModel(exception, UnityFactory.Create<IErrorMessageFactory>(), _upeBootstrapper.SessionId);
        }

        private async Task OnOkPressed()
        {
            try
            {
                if (ContentViewModel is ClassifyAndProtectViewModel)
                {
                    if (_classifyAndProtectViewModel.ShouldApplyCustomProtection && !_classifyAndProtectViewModel.CustomProtectionViewModel.Validate())
                        return;

                    Logger.Trace("Label and Protect action");

                    ShowLoading();

                    InitializeJustification();
                    if(_dlp!=null && _dlp.IsInitializeSuccess) InitializeDlpNotSupported();

                    var parameters = new MsipAppParameters
                    {
                        AIPLabel = _classifyAndProtectViewModel.CurrentLabel,
                        RemoveLabel = _classifyAndProtectViewModel.ClassificationBar.LabelRemoved,
                    };

                    if (_classifyAndProtectViewModel.ShouldApplyCustomProtection)
                    {
                        parameters.ProtectionDescriptor = _classifyAndProtectViewModel.CustomProtectionViewModel.CreateProtectionDescriptor();
                        parameters.KeepCustomProtection = _classifyAndProtectViewModel.CustomProtectionViewModel.UnsupportedCustomPermission;
                    }
                    else if (_classifyAndProtectViewModel.HasExportRight)
                    {
                        parameters.RemoveProtection = _classifyAndProtectViewModel.CustomProtectionViewModel.HadInitialState ||
                                                                     !IsSingleFile && _classifyAndProtectViewModel.ShouldRemoveCustomProtection;
                    }

                    _parameters = parameters;

                    StartScanner();
                }
                else if (ContentViewModel is MsipJustificationViewModel)
                {
                    Logger.Trace("Justification provided");

                    var justificationViewModel = (MsipJustificationViewModel)ContentViewModel;
                    _parameters.JustificationBehavior = new JustificationBehavior
                    {
                        JustificationText = justificationViewModel.Justification,
                        IsUserJustification = justificationViewModel.JustificationSelection == JustificationSelection.UserJustification,
                        JustificationType = justificationViewModel.JustificationType
                    };

                    ShowProgress();

                    await _scannerTask;

                    if (!_cancellationTokenSource.IsCancellationRequested)
                        await CreateScannerTask(_justificationRequiredFiles.ToArray()).ContinueWith(t => SignalAndWait());

                    InitializeJustification();

                    ShowSummary();
                }
                else if (ContentViewModel is MsipDlpNotSupportedViewModel)
                {
                    Logger.Trace($"Not supported error returned from DLP. Going ahead with Old flow for file");

                    var dlpNotSupportedVM = (MsipDlpNotSupportedViewModel)ContentViewModel;
                    _fileProcessor = new MsipFileProcessor(_fileBootstrapper.Engine);

                    ShowProgress();

                    await _scannerTask;

                    if (!_cancellationTokenSource.IsCancellationRequested)
                        await CreateScannerTask(_dlpNotSupportedFiles.ToArray()).ContinueWith(t => SignalAndWait());

                    InitializeDlpNotSupported();

                    ShowSummary();
                }
                else if (ContentViewModel is SummaryViewModel)
                {
                    _parameters = null;
                    _window.Close();
                }
            }
            catch (Exception exception)
            {
                Logger.Error(exception);

                ShowError(exception);
            }
        }

        private async Task OnCancelPressed()
        {
            if (ContentViewModel is MsipJustificationViewModel)
            {
                if (IsSingleFile)
                {
                    await CancelScannerAndWaitForCompletion();
                    SwitchToClassifyAndProtectView();
                }
                else
                {
                    Logger.Trace("Justification Skipped");
                    foreach (var fileName in _justificationRequiredFiles)
                        WriteSkippedJustificationToShowResultsFile(fileName);

                    ShowProgress();
                    await _scannerTask;
                    ShowSummary();
                }
            }
            else if (ContentViewModel is MsipDlpNotSupportedViewModel)
            {
                _window.Close();
            }
            else if ((ContentViewModel is LoadingDotsViewModel || ContentViewModel is ProgressViewModel) && _scannerTask != null) // send cancel to scanner task only if it was init
            {
                await CancelScannerAndWaitForCompletion();
                ShowSummary();
            }
            else if (ContentViewModel is LoadingDotsViewModel && _scannerTask == null) // send cancel to acquireKey
            {
                Logger.Trace("Sending cancel");
                _cancellationTokenSource?.Cancel();
                OkCancelViewModel.CancelButtonText = Strings.Canceling;
                CancelCanExcute = false;
            }
            else
            {
                _window.Close();
            }
        }

        private async Task CancelScannerAndWaitForCompletion()
        {
            Logger.Trace("Operation cancelled");

            _cancellationTokenSource?.Cancel();

            OkCancelViewModel.CancelButtonText = Strings.Canceling;
            CancelCanExcute = false;
            await _scannerTask;
            CancelCanExcute = true;
        }

        private ITaskScanner<MsipAppResult> _scanner;
        private BlockingCollection<ScannerEventArgs<MsipAppResult>> _events;

        private async Task CreateScannerTask(string[] files)
        {
            try
            {
                _countdown = new CountdownEvent(1);
                _cancellationTokenSource = new CancellationTokenSource();

                _scanner = UnityFactory.Create<ITaskScanner<MsipAppResult>>();
                _events = new BlockingCollection<ScannerEventArgs<MsipAppResult>>();
                _scanner.FileEvent += LabelAndProtectScannerOnFileEvent;
                _fileProcessor.SetParameters(_parameters);

                await _scanner.Scan(files,
                                  new AndTrait(new FileExtensionsTrait(), new FolderTrait(new SystemFolders()), new DeviceTrait()),
                                  _fileProcessor.ProcessFile,
                                  _cancellationTokenSource.Token)
                              .ContinueWith(t => _events.CompleteAdding());

                var folders = files.Select(Path.GetDirectoryName).Distinct(StringComparer.OrdinalIgnoreCase);
                folders.ForEach(SafeShell32NativeMethods.RefreshExplorer);
            }
            catch (OperationCanceledException)
            {
                Logger.Trace("User cancelled the scan");
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Failed scanning files");
            }
        }

        private async void StartScanner()
        {
            _msipAppStatistics = UnityFactory.Create<IMsipAppStatistics<MsipAppResult>>();

            ShowProgress();
            _scannerTask = CreateScannerTask(_fileNames).ContinueWith(t => SignalAndWait());

            await _scannerTask;

            if (!_justificationRequiredFiles.Any())
            {
                if(_dlp!=null && _dlp.IsInitializeSuccess)
                {
                    if (!_dlpNotSupportedFiles.Any())
                        ShowSummary();
                }
                else
                    ShowSummary();
            }
        }

        private void SignalAndWait()
        {
            _countdown.Signal();
            try
            {
                _countdown.Wait(_cancellationTokenSource.Token);
            }
            catch (OperationCanceledException)
            {
            }
        }

        private void DispatchToMainThread(Action action)
        {
            _countdown.AddCount();
            _window.Dispatcher.InvokeAsync(() =>
            {
                action();
                _countdown.Signal();
            });
        }

        private void OpenHelpAndFeedback()
        {
            Logger.Trace("");

            try
            {
                var helpAndFeedback = new MsipAppHelpAndFeedbackWindow();
                helpAndFeedback.ShowDialog(_window.ToWin32Window().Handle, _upeBootstrapper);
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Error when trying to open Help and feedback window, MsipApp:[{0}]", HeaderText);
            }
        }

        private void OpenPermissionsWindow(object o)
        {
            Logger.Trace("Showing PermissionsWindow");
            try
            {
                var permisssionsWindow = new PermissionWindow(_aipProtectionHandler);
                permisssionsWindow.ShowDialog(_window.ToWin32Window().Handle);
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Error when trying to open prmisssions window, MsipApp:[{0}]", HeaderText);
            }
        }

        private bool CanOpenPermissionsWindow(object o)
        {
            return IsFileProtected && IsSingleFile && ContentViewModel is ClassifyAndProtectViewModel;
        }

        private string[] GetLabelOnlyExtensions()
        {
            string[] labelOnlyExtensions = Definitions.Extensions.CompoundFile
                                                      .Concat(Definitions.Extensions.Opc)
                                                      .Concat(Definitions.Extensions.XMP)
                                                      .Concat(Definitions.Extensions.PDF).ToArray();
            return labelOnlyExtensions;
        }

        #endregion

        #region Event Handlers

        protected override bool CanExecuteOk(object o)
        {
            bool _canExecute = ContentViewModel?.IsValid ?? true;
            OkCancelViewModel.ShowMessage = !_canExecute;
            OkCancelViewModel.DisplayMessage = Lib.Strings.MandatoryLabelMessage;
            return _canExecute;
        }

        protected override async void ExecuteOk(object o)
        {
            await OnOkPressed();
        }

        protected override bool CanExecuteCancel(object o)
        {
            return CancelCanExcute;
        }

        protected override async void ExecuteCancel(object o)
        {
            await OnCancelPressed();
        }

        protected override void ContentViewModelChanging(EditableViewModel oldValue, EditableViewModel newValue)
        {
            base.ContentViewModelChanging(oldValue, newValue);

            if (oldValue != null)
                oldValue.ErrorEventHandler -= ContentViewModelOnError;

            if (newValue != null)
                newValue.ErrorEventHandler += ContentViewModelOnError;
        }

        [SuppressMessage("Microsoft.Design", "CA1062:Validate arguments of public methods")]
        protected override void ContentViewModelOnPropertyChanged(object sender, PropertyChangedEventArgs args)
        {
            base.ContentViewModelOnPropertyChanged(sender, args);

            if (args.PropertyName == nameof(ContentViewModel.IsValid))
                OkCancelViewModel.OkCommand.RaiseCanExecuteChanged();

            if (ContentViewModel is IFileProtectionState && args.PropertyName == nameof(IFileProtectionState.IsFileProtected))
                // ReSharper disable once ExplicitCallerInfoArgument
                OnPropertyChanged(nameof(IsFileProtected));

            if (ContentViewModel is IFileProtectionState && args.PropertyName == nameof(IFileProtectionState.FileWillBeProtected))
                // ReSharper disable once ExplicitCallerInfoArgument
                OnPropertyChanged(nameof(FileWillBeProtected));
        }

        private void ContentViewModelOnError(object sender, ErrorEventArgs errorEventArgs)
        {
            var messageDialog = new MessageDialog();
            messageDialog.ShowDialog(_window.ToWin32Window().Handle, errorEventArgs.Message, Strings.ProductName, errorEventArgs.MessageType, errorEventArgs.Exception, sessionId: _upeBootstrapper.SessionId);
        }

        [SuppressMessage("Microsoft.Design", "CA1062:Validate arguments of public methods")]
        protected override void OnViewModelPropertyChanged(object sender, PropertyChangedEventArgs args)
        {
            base.OnViewModelPropertyChanged(sender, args);

            if (args.PropertyName == nameof(ContentViewModel))
            {
                OkCancelViewModel.OkCommand.RaiseCanExecuteChanged();
                PermissionCommand.RaiseCanExecuteChanged();

                // ReSharper disable once ExplicitCallerInfoArgument
                OnPropertyChanged(nameof(IsFileProtected));

                // ReSharper disable once ExplicitCallerInfoArgument
                OnPropertyChanged(nameof(FileWillBeProtected));
            }
        }

        private void LabelAndProtectScannerOnFileEvent(object sender, ScannerEventArgs<MsipAppResult> eventArgs)
        {
            Logger.Info(eventArgs.Result.Exception, $"Process result: [{eventArgs.Result}]");
            WriteFileStatusToShowResultsFile(eventArgs);

            _msipAppStatistics.AddFileEvent(eventArgs);
            if (!_rateLimiter.IsLimited())
                DispatchToMainThread(() => (ContentViewModel as ProgressViewModel)?.UpdateProgress(_msipAppStatistics.TotalProcessedFiles, _msipAppStatistics.FailedFiles));

            if (_cancellationTokenSource.IsCancellationRequested)
                return;

            if (eventArgs.Result.Status == ProcessingStatus.DlpNotSupported)
                HandleDLPNotSupportedFiles(eventArgs);

            if (eventArgs.Result.Status==ProcessingStatus.RequireJustification)
                HandleJustificationFiles(eventArgs);

        }

        private void HandleDLPNotSupportedFiles(ScannerEventArgs<MsipAppResult> eventArgs)
        {
            if (_dlp != null && _dlp.IsInitializeSuccess)
            {
                Log.Logger.Info($"Enqueuing in dlpnotsupportedqueue : {eventArgs.Result.FilePath}");
                    _dlpNotSupportedFiles.Enqueue(eventArgs.Result.FilePath);
                    if (_dlpNotSupportedShown)
                        return;

                    lock (_dlpNotSupportedLock)
                    {
                        if (_dlpNotSupportedShown)
                            return;

                        DispatchToMainThread(() => NavigateToOldFlow());
                        _dlpNotSupportedShown = true;
                    }
                    Log.Logger.Info($"Enqueued in dlpnotsupportedqueue : {eventArgs.Result.FilePath}");
            }
        }

        private void HandleJustificationFiles(ScannerEventArgs<MsipAppResult> eventArgs)
        {
            _justificationRequiredFiles.Enqueue(eventArgs.Result.FilePath);
            if (_justificationShown)
                return;

            lock (_justificationLock)
            {
                if (_justificationShown)
                    return;

                DispatchToMainThread(() => ShowJustification(eventArgs.Result.JustificationType));
                _justificationShown = true;
            }
        }

        private void WriteSkippedJustificationToShowResultsFile(string fileName)
        {
            _resultFile.WriteResult(fileName, InformationProtection.Lib.Strings.SkippedResult, InformationProtection.Lib.Strings.JustificationRequired);
        }

        private void WriteFileStatusToShowResultsFile<T>(ScannerEventArgs<T> eventArgs) where T : MsipAppResult
        {
            if (IsSingleFile)
                return;

            var status = "";
            var comment = "";

            switch (eventArgs.Result.Status)
            {
                case ProcessingStatus.Error:
                    status = InformationProtection.Lib.Strings.FailedResult;
                    if (eventArgs.Result.Exception != null)
                        comment = new ErrorMessageFactory().GetMessage(eventArgs.Result.Exception);
                    break;
                case ProcessingStatus.RequireJustification:
                    return;
                case ProcessingStatus.DlpNotSupported:
                    return;
                case ProcessingStatus.Skipped:
                    status = InformationProtection.Lib.Strings.SkippedResult;
                    comment = eventArgs.Result.Exception != null
                        ? new ErrorMessageFactory().GetMessage(eventArgs.Result.Exception)
                        : InformationProtection.Lib.Strings.ExcludedFolderOrFile;
                    break;
                case ProcessingStatus.Success:
                    status = InformationProtection.Lib.Strings.SuccessResult;
                    /* if (eventArgs.Result.GenericProtection)
                        comment = InformationProtection.Lib.Strings.GenericProtectionApplied;*/
                    break;
            }

            _resultFile.WriteResult(eventArgs.Result.FilePath, status, comment);
        }

        #endregion
    }
}