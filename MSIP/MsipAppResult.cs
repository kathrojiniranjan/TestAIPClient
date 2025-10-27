namespace Microsoft.InformationProtection.App
{
    using System;
    using Microsoft.InformationProtection.Common;
    using Microsoft.InformationProtection.FileProcessor;

    internal class MsipAppResult : FileProcessorResult
    {
        public JustificationType JustificationType { get; } = JustificationType.None;

        public MsipAppResult()
            : this(string.Empty)
        {
        }

        public MsipAppResult(string filePath)
            : this(filePath, ProcessingStatus.Skipped)
        {
        }

        public MsipAppResult(string filePath, ProcessingStatus status)
            : this(filePath, status, null)
        {
        }

        public MsipAppResult(string filePath, ProcessingStatus status, Exception exception)
            : base(filePath, status, exception)
        {
        }

        public MsipAppResult(string filePath, ProcessingStatus status, JustificationType justificationType)
            : base(filePath, status)
        {
            JustificationType = justificationType;
        }

        public MsipAppResult(ProcessingStatus status, string filePath)
            : base(filePath, status)
        {
        }
    }
}