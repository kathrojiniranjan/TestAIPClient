namespace Microsoft.InformationProtection.App
{
    using System;
    using System.Diagnostics.CodeAnalysis;
    using System.IO;
    using System.Text;
    using System.Windows.Forms;
    using Microsoft.InformationProtection.App.Interfaces;
    using Microsoft.InformationProtection.Lib;
    using Microsoft.InformationProtection.Lib.FileNameCreator;
    using Microsoft.InformationProtection.Lib.FileSystem;
    using Microsoft.InformationProtection.Lib.Telemetry;
    using Microsoft.InformationProtection.Lib.Temp;

    internal class MsipAppResultsFile : ResultsFile, IMsipAppResultsFile
    {
        private readonly IProcessFactory _processFactory;

        public MsipAppResultsFile(IProcessFactory processFactory)
        {
            _processFactory = processFactory;
        }

        [SuppressMessage("Microsoft.Globalization", "CA1303:Do not pass literals as localized parameters", MessageId = "System.Windows.Forms.FileDialog.set_Filter(System.String)")]
        public void ShowFileResults()
        {
            using (var showResultsTelemtry = new ShowResultsTelemetryEvent())
            {
                try
                {
                    Flush();
                    showResultsTelemtry.FileSize = _resultsFile.Value.FileDetails.Length;
                    _processFactory.StartProcess(_resultsFile.Value.Location);
                }
                catch (Exception ex)
                {
                    Log.Logger.Warn(ex, "Failed to show result file");
                    using (var saveFileDialog = new SaveFileDialog())
                    {
                        saveFileDialog.FileName = _resultsFile.Value.Location;
                        saveFileDialog.Filter = $@"{Strings.CSVFiles} (*.csv) | *.csv";
                        saveFileDialog.DefaultExt = ".csv";
                        saveFileDialog.AddExtension = true;


                        if (saveFileDialog.ShowDialog() == DialogResult.OK)
                            File.Move(_resultsFile.Value.Location, saveFileDialog.FileName);
                    }
                }
            }
        }

        protected override FileItem CreateResultsFile()
        {
            TempFile resultsFile = null;
            try
            {
                resultsFile = new TempFile(new TimestampFileNameCreator(".csv", "results_" + Guid.NewGuid().ToString("N").Substring(0, 6)));
                File.WriteAllBytes(resultsFile.Location, Encoding.UTF8.GetPreamble());
                resultsFile.DeleteOnDispose = false;

                return resultsFile;
            }
            catch
            {
                resultsFile?.Dispose();
                throw;
            }
        }

        public override void Dispose()
        {
            base.Dispose();
            _resultsFile.Dispose();
        }
    }
}