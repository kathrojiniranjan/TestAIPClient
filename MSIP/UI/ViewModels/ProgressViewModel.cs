namespace Microsoft.InformationProtection.App.UI.ViewModels
{
    using Microsoft.InformationProtection.UI;
    using Microsoft.InformationProtection.UI.Lib;

    public class ProgressViewModel : EditableViewModel
    {
        private string _processedProgress;
        private string _failedProgress;

        public ProgressViewModel(bool isSingleFile, int processedFilesCount = 0, int failedFilesCount = 0)
        {
            if (isSingleFile)
            {
                Header = Strings.WorkingOnFile;
                return;
            }

            Header = Strings.WorkingOnFiles;
            UpdateProgress(processedFilesCount, failedFilesCount);
        }

        public void UpdateProgress(int processedFilesCount, int failedFilesCount)
        {
            ProcessedProgress = string.Format(Strings.ProcessedFilesCount, processedFilesCount);
            FailedProgress = failedFilesCount == 0 ? null : string.Format(Strings.FailedFilesCount, failedFilesCount);
        }

        public override bool IsValid => true;

        public string Header { get; }

        public string ProcessedProgress
        {
            get { return _processedProgress; }
            set
            {
                _processedProgress = value;
                OnPropertyChanged();
            }
        }

        public string FailedProgress
        {
            get { return _failedProgress; }
            set
            {
                _failedProgress = value;
                OnPropertyChanged();
            }
        }
    }
}