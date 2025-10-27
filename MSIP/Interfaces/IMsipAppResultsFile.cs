namespace Microsoft.InformationProtection.App.Interfaces
{
    using Microsoft.InformationProtection.Lib.Interfaces;

    internal interface IMsipAppResultsFile : IDisposableWithFlag
    {
        void ShowFileResults();
        void WriteResult(string fileName, string status, string comment);
    }
}