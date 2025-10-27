namespace Microsoft.InformationProtection.App.UI.ViewModels
{
    using System;
    using Microsoft.InformationProtection.Lib.Extensions;
    using Microsoft.InformationProtection.Common;
    using Microsoft.InformationProtection.UI.Classification.ViewModels;
    using Microsoft.InformationProtection.UI.Telemetry;
    using Microsoft.InformationProtection.Policy.Actions;

    internal class MsipAppClassificationBarViewModel : ClassificationBarViewModel
    {
        #region Private Members

        private readonly AIPLabel _initialLabel;
        private readonly IAIPEngine _engine;
        private readonly bool _isSingleFile;

        #endregion

        #region C-Tor

        public MsipAppClassificationBarViewModel(IAIPEngine engine, bool isSingleFile, AIPLabel initialLabel)
            : base(true)
        {
            _engine = engine;
            _isSingleFile = isSingleFile;
            _initialLabel = initialLabel;
        }

        #endregion

        protected override LabelButtonsHost LabelButtonsHost => LabelButtonsHost.RightClick;

        public override bool IsValid => !_isSingleFile || IsLabeledByCustomProperty || (HadInitialState || _label != null) && !Equals(_initialLabel, _label);

        public override bool HadInitialState => _initialLabel != null;

        public bool IsLabeledByCustomProperty { get; set; }

        public bool LabelRemoved => _isSingleFile && _initialLabel != null && _label == null || _removeLabel;

        public bool CurrentLabelAppliesRMS => _label != null && (_label is AIPLabel newLabel && newLabel.IsProtectionLabel);

        protected override void EnsureClearLabelButtonExistence()
        {
            if (_engine?.IsLabelingRequired ?? false)
            {
                IsClearLabelShown = false;
                return;
            }

            if (!_isSingleFile)
            {
                IsClearLabelShown = true;
                return;
            }

            base.EnsureClearLabelButtonExistence();
        }

        public void EnableButtons(Predicate<AIPLabel> predicate)
        {
            Buttons.ForEach(button => button.SetEnabledState(predicate));
        }
    }
}