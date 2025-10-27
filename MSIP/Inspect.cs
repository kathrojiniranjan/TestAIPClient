namespace Microsoft.InformationProtection.App
{
    using System;
    using System.Linq;
    using System.Runtime.InteropServices;
    using Microsoft.InformationProtection.App.UI.Viewes;
    using Microsoft.InformationProtection.Lib.PInvoke.ComImports;
    using Microsoft.InformationProtection.Lib.Telemetry;
    using Microsoft.InformationProtection.RMS.MSIPC;

    [ClassInterface(ClassInterfaceType.None)]
    [ComSourceInterfaces(typeof(IDropTarget))]
    [Guid("19F44638-5E54-4C95-B65E-05B14FD345FF"), ComVisible(true)]
    public class Inspect : MenuItem
    {
        internal override void Execute(string[] fileNames)
        {
            Msipc.Instance.Initialize();
            try
            {
                Msipc.Instance.SetDefaultStoreName();
                Log.Logger.Trace("Ipc initialized successfully");

                new InspectWindow().ShowDialog(fileNames.FirstOrDefault());
            }
            catch (Exception ex)
            {
                Log.Logger.Error(ex, "Unexpected error occured");
            }
            finally
            {
                Msipc.Instance.Uninitialize();
                // Window is already closed, this shouldn't affect the user
                TelemetryManager.Logger.Terminate(TimeSpan.FromSeconds(1));
            }
        }
    }
}