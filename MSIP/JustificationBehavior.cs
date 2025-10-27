namespace Microsoft.InformationProtection.App
{
    using Microsoft.InformationProtection.Common;

    internal class JustificationBehavior
    {
        public string JustificationText { get; set; }

        public bool JustificationApproved => JustificationText != null;

        public JustificationType JustificationType { get; set; } = JustificationType.LoweringLabel;

        public bool IsUserJustification { get; set; } = true;
    }
}