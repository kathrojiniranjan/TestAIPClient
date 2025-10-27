namespace Microsoft.InformationProtection.App.UI.ViewModels
{
    using System;
    using System.ComponentModel;
    using System.Diagnostics.CodeAnalysis;
    using System.IO;
    using System.Linq;
    using System.Windows;
    using Microsoft.InformationProtection.App.UI.Interfaces;
    using Microsoft.InformationProtection.Lib.ConfigurationProperties;
    using Microsoft.InformationProtection.Lib.Extensions;
    using Microsoft.InformationProtection.Lib.IoC;
    using Microsoft.InformationProtection.Common;
    using Microsoft.InformationProtection.FileProcessor;
    using Microsoft.InformationProtection.Lib;
    using Microsoft.InformationProtection.UI.Lib;
    using Microsoft.InformationProtection.UI.Windows.Interfaces;
    using Microsoft.InformationProtection.WPF;
    using Log = Microsoft.InformationProtection.UI.Log;
    using Strings = Microsoft.InformationProtection.UI.Strings;

    internal class ClassifyAndProtectViewModel : EditableViewModel, IFileProtectionState
    {
        #region Private members

        private AIPLabel _currentLabel;
        private bool _shouldApplyCustomProtection;
        private bool _hasExportRight;
        private MsipAppClassificationBarViewModel _classificationBar;
        private IAIPPolicyEngine _policyEngine;
        private bool _supportsLabelOnly;
        private bool _showTip;
        private string _tipLabel;
        private bool _readOnlyMode;
        private bool _shouldRemoveCustomProtection;
        private bool _mustChooseCustomPermission;
        private bool _isCustomPermissionsEnabled;
        private bool _enableRemoveCustomPermissionButton;
        private AIPLabel _initialLabel;
        private string _originalFileExtension;
        private bool _showApplyLabelMessage;
        private bool _isCustomPermissionClicked;
        private bool _isLabelClicked;
        private bool _showUDPMessage;

        #endregion

        #region C-Tor

        public ClassifyAndProtectViewModel(
            IFactory<ICustomProtectionViewModel> customProtectionViewModelFactory,
            bool isSingleFile)
        {
            CustomProtectionViewModel = customProtectionViewModelFactory.Create();

            IsSingleFile = isSingleFile;
        }

        #endregion

        #region Properties

        public MsipAppClassificationBarViewModel ClassificationBar
        {
            get => _classificationBar;
            set
            {
                _classificationBar = value;
                OnPropertyChanged();
            }
        }

        public string ShouldApplyCustomProtectionTip => ShouldApplyCustomProtection ? Strings.ClickToRemoveCustomPermissions : Strings.ClickToSetCustomPermissions;

        public ICustomProtectionViewModel CustomProtectionViewModel { get; }

        public AIPLabel CurrentLabel
        {
            get => _currentLabel;
            private set
            {
                _currentLabel = value;
                ShowApplyLabelMessage = showMandatoryLabelMessage;
                OnPropertyChanged();
            }
        }

        public bool ShouldApplyCustomProtection
        {
            get => _shouldApplyCustomProtection;
            set
            {
                _shouldApplyCustomProtection = value;
                ShowApplyLabelMessage = showMandatoryLabelMessage;
                OnPropertyChanged();

                _isCustomPermissionClicked = true;
                SetButtonEnableStates();
            }
        }

        public bool IsCustomPermissionsEnabled
        {
            get => _isCustomPermissionsEnabled;
            set
            {
                _isCustomPermissionsEnabled = value;
                OnPropertyChanged();
            }
        }

        public bool ShouldRemoveCustomProtection
        {
            get => _shouldRemoveCustomProtection;
            set
            {
                _shouldRemoveCustomProtection = value;
                OnPropertyChanged();
            }
        }

        public bool IsSingleFile { get; }

        public bool EnableRemoveCustomPermissionButton
        {
            get => _enableRemoveCustomPermissionButton;
            set
            {
                _enableRemoveCustomPermissionButton = value;
                OnPropertyChanged();
            }
        }

        public bool HasExportRight
        {
            get => _hasExportRight;
            set
            {
                _hasExportRight = value;
                OnPropertyChanged();
            }
        }

        private AIPProtectionHandler _protectionHandler;

        private bool IsCustomProtected { get; set; }

        public string TipLabel
        {
            get => _tipLabel;
            set
            {
                _tipLabel = value;
                OnPropertyChanged();
            }
        }

        public bool ShowTip
        {
            get => _showTip;
            set
            {
                _showTip = value;
                OnPropertyChanged();
            }
        }

        public bool ReadOnlyMode
        {
            get => _readOnlyMode;
            set
            {
                _readOnlyMode = value;
                OnPropertyChanged();
            }
        }

        public bool MustChooseCustomPermission
        {
            get => _mustChooseCustomPermission;
            set
            {
                _mustChooseCustomPermission = value;
                OnPropertyChanged();
            }
        }

        public bool ShowApplyLabelMessage
        {
            get
            {
                return _showApplyLabelMessage;
            }
            set
            {
                if (_showApplyLabelMessage != value)
                {
                    _showApplyLabelMessage = value;
                    OnPropertyChanged();
                }
            }
        }

        public bool ShowADPMessage
        {
            get
            {
                return showADPMessage;
            }
            set
            {
                if (_showUDPMessage != value)
                {
                    _showUDPMessage = value;
                    OnPropertyChanged();
                }
            }
        }


        public bool IsFileProtected => CustomProtectionViewModel.HadInitialState || _protectionHandler != null;

        public bool FileWillBeProtected => ShouldApplyCustomProtection || ClassificationBar.CurrentLabelAppliesRMS;

        public override bool HadInitialState => ClassificationBar.HadInitialState || CustomProtectionViewModel.HadInitialState;

        private bool showMandatoryLabelMessage => ShouldApplyCustomProtection && CurrentLabel == null;

        private bool showADPMessage => CurrentLabel?.IsProtectionLabel == true && !CurrentLabel?.IsUserDefinedPermissionsLabel == true;

        public override bool IsValid
        {
            get
            {
                if (!HasExportRight)
                    return false;

                var isValid = false;

                // do not allow to protect PFiles
                if (ClassificationBar.CurrentLabelAppliesRMS && !IsProtectionAllowed)
                    return false;

                if (ClassificationBar.IsValid)
                    isValid = !IsSingleFile || ClassificationBar.LabelRemoved || _supportsLabelOnly || ClassificationBar.CurrentLabelAppliesRMS || ShouldApplyCustomProtection;

                if (!ShouldApplyCustomProtection)
                    return ClassificationBar.LabelRemoved
                        ? isValid || CustomProtectionViewModel.HadInitialState || ShouldRemoveCustomProtection && !IsSingleFile
                        : ShouldRemoveCustomProtection
                            ? isValid || CustomProtectionViewModel.HadInitialState || ShouldRemoveCustomProtection && !IsSingleFile
                            : CurrentLabel != null && (isValid || CustomProtectionViewModel.HadInitialState || ShouldRemoveCustomProtection && !IsSingleFile);
                return CustomProtectionViewModel.IsValid && CurrentLabel != null && (isValid || CustomProtectionViewModel.IsDirty);
            }
        }

        // for unit tests
        public bool IsProtectionAllowed { get; set; }

        public bool IsCustomPermissionClicked
        {
            get => _isCustomPermissionClicked;
            set
            {
                if (_isCustomPermissionClicked != value)
                {
                    _isCustomPermissionClicked = value;
                    OnPropertyChanged();
                }
            }
        }

        public bool IsLabelClicked
        {
            get => _isLabelClicked;
            set
            {
                if (_isLabelClicked != value)
                {
                    _isLabelClicked = value;
                    OnPropertyChanged();
                }
            }
        }

        #endregion

        #region Methods

        public void Init(IAIPPolicyEngine policyEngine, AIPContentLabel aipContentLabel, AIPProtectionHandler aipProtectionHandler, bool isPFile, bool supportsLabelOnly, string readOnlyTipLabel, Window ownerWindow, string filePath, bool isLabeledByCustomProperty = false)
        {
            policyEngine.ValidateNullArgument(nameof(policyEngine));
            PFileProtectionUtils.DisabledByDefault = false;

            _policyEngine = policyEngine;
            _supportsLabelOnly = supportsLabelOnly;
            _protectionHandler = aipProtectionHandler;
            _originalFileExtension = Path.GetExtension(filePath);
            IsProtectionAllowed = !IsSingleFile || PFileProtectionUtils.IsProtectionAllowed(filePath);
            CurrentLabel = _initialLabel = GetLabel(aipContentLabel);

            HasExportRight = !IsSingleFile || (aipProtectionHandler?.ExportRight ?? true);

            ClassificationBar = new MsipAppClassificationBarViewModel(_policyEngine, IsSingleFile, _initialLabel) { IsLabeledByCustomProperty = isLabeledByCustomProperty };
            ClassificationBar.SetEngine(_policyEngine);
            SetButtonEnableStates();

            ClassificationBar.LabelSelected += (sender, args) =>
            {
                ClassificationBar.SetClassification(args.Label);
                CurrentLabel = args.Label;
                IsLabelClicked = true;

                HandleApplyUserDefinedPermissionAction();
            };

            ClassificationBar.ClearLabel += (sender, args) =>
            {
                ClassificationBar.SetClassification(null);
                CurrentLabel = null;
                MustChooseCustomPermission = false;
                IsLabelClicked = false;
                ShowADPMessage = false;
            };

            IsCustomProtected = aipProtectionHandler?.ProtectionDescriptor?.ProtectionType == ProtectionType.Custom;

            MustChooseCustomPermission = CurrentLabel?.IsUserDefinedPermissionsLabel == true;
            IsCustomPermissionsEnabled = ((IsCustomProtected && PropertyBag.Get<EnableCustomPermissionsForCustomProtectedFiles>()) || PropertyBag.Get<EnableCustomPermissionsProperty>() || MustChooseCustomPermission) && IsProtectionAllowed;
            EnableRemoveCustomPermissionButton = !IsSingleFile && (PropertyBag.Get<EnableCustomPermissionsProperty>() || PropertyBag.Get<EnableCustomPermissionsForCustomProtectedFiles>());
            
            ShouldApplyCustomProtection = CustomProtectionViewModel.Initialize(
                aipProtectionHandler,
                aipContentLabel,
                null,
                isPFile,
                new WindowOwner(ownerWindow));
            IsCustomPermissionClicked = false;

            if (IsSingleFile)
                ClassificationBar.SetClassification(_initialLabel);

            if (readOnlyTipLabel != null)
            {
                ReadOnlyMode = true;
                TipLabel = readOnlyTipLabel;
                ShowTip = true;
            }
            else if (!HasExportRight)
            {
                TipLabel = Strings.NoPermissionToPerformActionsOnFile;
                ShowTip = true;
            }
            else if (!supportsLabelOnly && !ShouldApplyCustomProtection)
            {
                TipLabel = !IsProtectionAllowed ? Strings.ThisFileFormatIsNotSupportedByAdministrator : Strings.ThisFileFormatSupportsOnlyLabelsThatApplyProtection;
                ShowTip = ClassificationBar.IsOneOrMoreNotSupportedButtons;
            }

            ClassificationBar.PropertyChanged += ClassificationBarOnPropertyChanged;

            CustomProtectionViewModel.PropertyChanged += CustomProtectionViewModelOnPropertyChanged;
            CustomProtectionViewModel.ErrorEventHandler += RaiseError;

            ShowADPMessage = showADPMessage;
            if (ShowADPMessage)
            {
                IsCustomPermissionsEnabled = false;
                ShouldApplyCustomProtection = false;
            }

            Log.Logger.Info($"Loaded Label: {CurrentLabel?.GetFullyQualifiedName() ?? "none"}");
        }

        public void SetCurrentLabel(AIPLabel aipLabel)
        {
            CurrentLabel = aipLabel;
        }

        private AIPLabel GetLabel(AIPContentLabel aipContentLabel)
        {
            if (aipContentLabel == null)
            {
                return null;
            }

            return _policyEngine.GetLabelById(aipContentLabel.Id) ?? new AIPLabel(aipContentLabel.NativeLabel.Label);
        }

        private void SetButtonEnableStates()
        {
            if (_shouldApplyCustomProtection && IsCustomPermissionClicked && !IsLabelClicked)//(CurrentLabel?.IsProtectionLabel == true) && (CurrentLabel?.IsUserDefinedPermissionsLabel == false)
                ClassificationBar.EnableButtons(IsButtonEnabledByUDP);
            else
                ClassificationBar.EnableButtons(IsButtonEnabled);
        }

        public void InitForIqp(AIPLabel iqpLabel, string filePath)
        {
            PFileProtectionUtils.DisabledByDefault = false;

            _supportsLabelOnly = false;
            _originalFileExtension = Path.GetExtension(filePath);
            _initialLabel = iqpLabel;

            CurrentLabel = _initialLabel;
            HasExportRight = true;
            IsProtectionAllowed = false;

            ClassificationBar = new MsipAppClassificationBarViewModel(null, true, _initialLabel);

            ClassificationBar.ClearLabel += (sender, args) =>
            {
                ClassificationBar.SetClassification(null);
                CurrentLabel = null;
                MustChooseCustomPermission = false;
            };

            ClassificationBar.SetIqpClassification(_initialLabel);
        }

        public bool IsButtonEnabled(AIPLabel lbl)
        {
            if (!_supportsLabelOnly && !ShouldApplyCustomProtection && !lbl.IsProtectionLabel)
            {
                Log.Logger.Info($"Disabling button:{lbl.GetFullyQualifiedName()}, file extension '${_originalFileExtension}' doesn't support label without protection");
                return false;
            }

            if (!IsProtectionAllowed && lbl.IsProtectionLabel && !Definitions.Extensions.NativeProtection.Contains(_originalFileExtension, StringComparer.OrdinalIgnoreCase))
            {
                Log.Logger.Info($"Disabling button:{lbl.GetFullyQualifiedName()}, file extension '${_originalFileExtension}' is not configured for native protection");
                return false;
            }

            return true;
        }

        public bool IsButtonEnabledByUDP(AIPLabel lbl)
        {
            var isButtonEnabled = IsButtonEnabled(lbl);

            if (lbl.IsProtectionLabel && !lbl.IsUserDefinedPermissionsLabel)
            {
                Log.Logger.Info($"Disabling button:{lbl.GetFullyQualifiedName()}, file extension '${_originalFileExtension}' has admin defined permissions");
                return false;
            }

            return isButtonEnabled;
        }

        private void HandleApplyUserDefinedPermissionAction()
        {
            bool oldLabelWithCustomPermissionAction = MustChooseCustomPermission;

            // MustChooseCustomPermission is true if label has action of ApplyUserDefinedPermission
            MustChooseCustomPermission = CurrentLabel?.IsUserDefinedPermissionsLabel == true;
            IsCustomPermissionsEnabled = ((IsCustomProtected && PropertyBag.Get<EnableCustomPermissionsForCustomProtectedFiles>()) || PropertyBag.Get<EnableCustomPermissionsProperty>() || MustChooseCustomPermission) && IsProtectionAllowed;
            EnableRemoveCustomPermissionButton = !MustChooseCustomPermission && !IsSingleFile && (PropertyBag.Get<EnableCustomPermissionsProperty>() || PropertyBag.Get<EnableCustomPermissionsForCustomProtectedFiles>());

            // If new label has no custom permission action and old label had, check box should be unchecked.
            if (oldLabelWithCustomPermissionAction && !MustChooseCustomPermission)
            {
                ShouldApplyCustomProtection = false;
                IsCustomPermissionClicked = false;
            }

            // If new label has custom permission action, check box should be checked
            if (MustChooseCustomPermission)
            {
                ShouldApplyCustomProtection = true;
                IsCustomPermissionClicked = false;
            }

            //If new label has admin defined permissions, then custom permission must be disabled
            ShowADPMessage = showADPMessage;
            if (ShowADPMessage)
            {
                IsCustomPermissionsEnabled = false;
                ShouldApplyCustomProtection = false;
                if (!IsSingleFile)
                {
                    EnableRemoveCustomPermissionButton = false;
                }
            }

        }

        #endregion

        #region EventHandlers

        [SuppressMessage("Microsoft.Design", "CA1062:Validate arguments of public methods")]
        protected override void OnViewModelPropertyChanged(object sender, PropertyChangedEventArgs args)
        {
            base.OnViewModelPropertyChanged(sender, args);

            if (args.PropertyName == nameof(ShouldApplyCustomProtection))
            {
                // ReSharper disable once ExplicitCallerInfoArgument
                OnPropertyChanged(nameof(FileWillBeProtected));
                // ReSharper disable once ExplicitCallerInfoArgument
                OnPropertyChanged(nameof(ShouldApplyCustomProtectionTip));

                if (!_readOnlyMode)
                {
                    if (!_supportsLabelOnly && _policyEngine != null)
                    {
                        if (CurrentLabel != null && !CurrentLabel.IsProtectionLabel)
                        {
                            ClassificationBar.SetClassification(_initialLabel);
                            CurrentLabel = _initialLabel;
                        }

                        SetButtonEnableStates();

                        // If protection is not allowed and the file format can't apply labels without protection - the message will change
                        TipLabel = !IsProtectionAllowed ? Strings.ThisFileFormatIsNotSupportedByAdministrator : Strings.ThisFileFormatSupportsOnlyLabelsThatApplyProtection;
                        ShowTip = ClassificationBar.IsOneOrMoreNotSupportedButtons;
                    }
                }

                if (ShouldApplyCustomProtection && ShouldRemoveCustomProtection)
                    ShouldRemoveCustomProtection = false;
            }

            if (args.PropertyName == nameof(ShouldRemoveCustomProtection))
                if (ShouldApplyCustomProtection && ShouldRemoveCustomProtection)
                {
                    IsCustomPermissionClicked = false;
                    ShouldApplyCustomProtection = false;
                }

            if (args.PropertyName == nameof(CurrentLabel) ||
                args.PropertyName == nameof(ShouldApplyCustomProtection) ||
                args.PropertyName == nameof(ShouldRemoveCustomProtection))
            {
                // ReSharper disable once ExplicitCallerInfoArgument
                OnPropertyChanged(nameof(IsValid));
            }
        }

        private void CustomProtectionViewModelOnPropertyChanged(object sender, PropertyChangedEventArgs propertyChangedEventArgs)
        {
            if (propertyChangedEventArgs.PropertyName == nameof(CustomProtectionViewModel.IsValid))
            {
                // ReSharper disable once ExplicitCallerInfoArgument
                OnPropertyChanged(nameof(IsValid));
            }

            if (propertyChangedEventArgs.PropertyName == nameof(CustomProtectionViewModel.IsDirty))
            {
                // ReSharper disable once ExplicitCallerInfoArgument
                OnPropertyChanged(nameof(IsValid));
            }

            if (propertyChangedEventArgs.PropertyName == nameof(CustomProtectionViewModel.HadInitialState))
            {
                // ReSharper disable once ExplicitCallerInfoArgument
                OnPropertyChanged(nameof(IsFileProtected));
            }
        }

        private void ClassificationBarOnPropertyChanged(object sender, PropertyChangedEventArgs propertyChangedEventArgs)
        {
            if (propertyChangedEventArgs.PropertyName == nameof(MsipAppClassificationBarViewModel.IsValid))
            {
                // ReSharper disable once ExplicitCallerInfoArgument
                OnPropertyChanged(nameof(IsValid));
            }

            if (propertyChangedEventArgs.PropertyName == string.Empty ||
                propertyChangedEventArgs.PropertyName == nameof(MsipAppClassificationBarViewModel.CurrentLabelAppliesRMS))
            {
                // ReSharper disable once ExplicitCallerInfoArgument
                OnPropertyChanged(nameof(FileWillBeProtected));
            }

            if (propertyChangedEventArgs.PropertyName == string.Empty)
            {
                // ReSharper disable once ExplicitCallerInfoArgument
                OnPropertyChanged(nameof(IsFileProtected));
            }
        }

        #endregion
    }
}