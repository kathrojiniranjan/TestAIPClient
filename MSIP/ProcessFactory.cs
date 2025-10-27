namespace Microsoft.InformationProtection.App
{
    using System.Diagnostics;
    using Microsoft.InformationProtection.App.Interfaces;

    internal class ProcessFactory : IProcessFactory
    {
        public void StartProcess(string fileName)
        {
            Process.Start(fileName);
        }
    }
}