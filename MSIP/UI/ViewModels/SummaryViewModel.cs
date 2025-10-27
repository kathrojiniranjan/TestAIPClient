namespace Microsoft.InformationProtection.App.UI.ViewModels
{
    using Microsoft.InformationProtection.App.Interfaces;
    using Microsoft.InformationProtection.Lib.ErrorMessages;
    using Microsoft.InformationProtection.UI;
    using Microsoft.InformationProtection.UI.Lib;

    internal class SummaryViewModel : EditableViewModel
    {
        private readonly IMsipAppResultsFile _resultsFile;

        public SummaryViewModel(IMsipAppStatistics statistics, IMsipAppResultsFile resultsFile, bool showDlpMessagesInSummaryVM=false)//MultiFileSummary
        {
            Log.Logger.Info($"Showing DLP flow messages in summary view: {showDlpMessagesInSummaryVM}");
            _resultsFile = resultsFile;
            ProcessedFilesCount = string.Format((showDlpMessagesInSummaryVM? Strings.ProcessedFilesCountDLP : Strings.ProcessedFilesCount), statistics.TotalProcessedFiles);

            if (statistics.FailedFiles > 0)
                FailedFilesCount = string.Format((showDlpMessagesInSummaryVM? Strings.FailedFilesCountDLP : Strings.FailedFilesCount), statistics.FailedFiles);

            HadError = statistics.FailedFiles > 0;

            ShowResultsButtonText = Strings.ShowResults;
            ShowResultsCommand = new DelegateCommand(ShowResults);
        }

        public SummaryViewModel(IMsipAppStatistics statistics, IErrorMessageFactory messageFactory, string sessionId = null, bool showDlpMessagesInSummaryVM=false, bool deleteLabelInDLP = false)//SingleFileSummary
        {
            Log.Logger.Info($"Showing DLP flow messages in summary view: {showDlpMessagesInSummaryVM}");
            if (statistics.SucceededFiles > 0)
            {
                ProcessedFilesCount = showDlpMessagesInSummaryVM? (deleteLabelInDLP? Strings.ActionCompletedSuccessfully : Strings.ActionCompletedSuccessfullyDLP) : Strings.ActionCompletedSuccessfully;
            }
            else if (statistics.SkippedFiles > 0)
            {
                // In case of a single file, statistics.SkippedFiles may be positive if and only if file is of an unsupported type. should behave as an error
                ProcessedFilesCount = string.Format((showDlpMessagesInSummaryVM? Strings.ActionFailedDLP : Strings.ActionFailed), Strings.FileFormatNotSupportedForLabelingOnly);
            }
            else
            {
                // action failed
                ProcessedFilesCount = string.Format((showDlpMessagesInSummaryVM ? Strings.ActionFailedDLP : Strings.ActionFailed), messageFactory.GetMessage(statistics.FirstError));
            }

            HadError = statistics.FailedFiles > 0 || statistics.SkippedFiles > 0;
            SessionId = HadError && sessionId != null ? string.Format(Strings.SessionID, sessionId) : null;
        }

        public override bool IsValid => true;

        public string ProcessedFilesCount { get; }

        public string FailedFilesCount { get; }

        public string SessionId { get; }

        public string ActionSummary => $"{Strings.WorkFinished} {ProcessedFilesCount} {FailedFilesCount} ";

        public string ShowResultsButtonText { get; }

        public bool HadError { get; }

        public DelegateCommand ShowResultsCommand { get; }

        private void ShowResults(object obj)
        {
            _resultsFile.ShowFileResults();
        }
    }
}