namespace Microsoft.InformationProtection.App.Telemetry
{
    using Microsoft.InformationProtection.Lib.Telemetry;

    internal class ContextApplicationStartTelemetryEvent : ApplicationStartTelemetryEvent
    {
        public ContextApplicationStartTelemetryEvent(bool isSingleFile)
        {
            TelemetryManager.Logger.SetContext("AppInfo.Workload", new PropertyValue("Right click", isUsageProperty: true));
            Properties["AppInfo.ContextType"] = new PropertyValue(isSingleFile ? "Single file" : "Multiple files");
        }
    }
}