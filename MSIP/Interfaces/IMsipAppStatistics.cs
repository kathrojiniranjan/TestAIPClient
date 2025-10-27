namespace Microsoft.InformationProtection.App.Interfaces
{
    using System;
    using Microsoft.InformationProtection.FileProcessor;

    internal interface IMsipAppStatistics
    {
        int SucceededFiles { get; }

        int FailedFiles { get; }

        int SkippedFiles { get; }

        int JustificationFiles { get; }

        int TotalProcessedFiles { get; }

        Exception FirstError { get; }
    }

    internal interface IMsipAppStatistics<TResult> : IMsipAppStatistics
        where TResult : FileProcessorResult
    {
        void AddFileEvent(ScannerEventArgs<TResult> e);
    }
}