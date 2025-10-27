namespace Microsoft.InformationProtection.App.UI.ViewModels
{
    using Microsoft.InformationProtection.Common;
    using Microsoft.InformationProtection.UI.Windows.ViewModels;

    internal class MsipJustificationViewModel : JustificationViewModel
    {
        public MsipJustificationViewModel(JustificationType justificationType, bool isSingleFile)
            : base(justificationType)
        {
            SingleFile = isSingleFile;
        }

        public object SingleFile { get; }
    }
}