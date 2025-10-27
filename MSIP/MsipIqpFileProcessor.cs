namespace Microsoft.InformationProtection.App
{
    using System;
    using System.Threading.Tasks;
    using Microsoft.InformationProtection.App.UI.Interfaces;
    using Microsoft.InformationProtection.Common;
    using Microsoft.InformationProtection.FileProcessor;

    internal class MsipIqpFileProcessor : IMsipFileProcessor
    {
        private MsipAppParameters _parameters;

        public void SetParameters(MsipAppParameters parameters)
        {
            _parameters = parameters;
        }

        public Task<MsipAppResult> ProcessFile(CrawlerResult result)
        {
            try
            {
                if (!_parameters.RemoveLabel && !_parameters.RemoveProtection)
                    throw new Exception("IQP operation must be remove protection or remove label");

                Log.Logger.Info($"Removing protection for IQP file: {result.FilePath}");
                using (var fileFormatUtils = IqpFileFormatsUtils.GetFileUtils(result.FilePath))
                {
                    fileFormatUtils.RemoveProtection();
                }

                return Task.FromResult(new MsipAppResult(result.FilePath, ProcessingStatus.Success));
            }
            catch (Exception ex)
            {
                Log.Logger.Error(ex, $"Failed processing file: {result.FilePath}");
                return Task.FromResult(new MsipAppResult(result.FilePath, ProcessingStatus.Error, ex));
            }
        }

    }
}
