namespace Microsoft.InformationProtection.App
{
    using System;
    using System.ComponentModel;
    using System.Threading;
    using Microsoft.InformationProtection.App.Interfaces;
    using Microsoft.InformationProtection.FileProcessor;
    using Microsoft.InformationProtection.FileProcessor.Interfaces;
    using Microsoft.InformationProtection.Lib.Extensions;

    internal sealed class MsipAppStatistics : IMsipAppStatistics<MsipAppResult>
    {
        private int _succeededFiles;
        public int SucceededFiles => _succeededFiles;

        private int _failedFiles;
        public int FailedFiles => _failedFiles;

        private int _skippedFiles;
        public int SkippedFiles => _skippedFiles;

        private int _justificationFiles;
        public int JustificationFiles => _justificationFiles;

        private int _dlpNotSupportedFiles;
        public int DlpNotSupportedFiles => _dlpNotSupportedFiles;

        public int TotalProcessedFiles => SucceededFiles + FailedFiles + SkippedFiles;

        public Exception FirstError { get; private set; }

        public void AddFileEvent(ScannerEventArgs<MsipAppResult> e)
        {
            e.ValidateNullArgument(nameof(e));
            e.ValidateNullArgument(nameof(e));
            if (e.Result == null)
                return;

            switch (e.Result.Status)
            {
                case ProcessingStatus.Success:
                    Interlocked.Increment(ref _succeededFiles);
                    break;
                case ProcessingStatus.Error:
                    if (Interlocked.Increment(ref _failedFiles) == 1)
                        FirstError = e.Result.Exception;
                    break;
                case ProcessingStatus.Skipped:
                    Interlocked.Increment(ref _skippedFiles);
                    break;
                case ProcessingStatus.RequireJustification:
                    Interlocked.Increment(ref _justificationFiles);
                    break;
                case ProcessingStatus.DlpNotSupported:
                    Interlocked.Increment(ref _dlpNotSupportedFiles);
                    break;
                default:
                    throw new InvalidEnumArgumentException($@"Invalid value for ProcessingStatus: [{e.Result.Status}]");
            }
        }

        public override string ToString()
        {
            return $"Succeeded Files: {SucceededFiles}, Failed Files: {FailedFiles}, Skipped Files: {SkippedFiles}";
        }
    }
}