namespace Microsoft.InformationProtection.App.UI.Interfaces
{
    using System.Threading.Tasks;
    using Microsoft.InformationProtection.FileProcessor;

    internal interface IMsipFileProcessor
    {
        void SetParameters(MsipAppParameters parameters);

        Task<MsipAppResult> ProcessFile(CrawlerResult result);
    }
}
