namespace Microsoft.InformationProtection.App
{
    using Microsoft.InformationProtection.Common;
    using Microsoft.InformationProtection.FileProcessor;

    internal class MsipAppParameters
    {
        public bool KeepCustomProtection { get; set; }

        public AIPLabel AIPLabel { get; set; }

        public bool RemoveLabel { get; set; }

        public JustificationBehavior JustificationBehavior { get; set; }

        public bool RemoveProtection { get; set; }

        public ProtectionDescriptor ProtectionDescriptor { get; set; }
    }
}