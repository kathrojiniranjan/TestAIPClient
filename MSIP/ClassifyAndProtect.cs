namespace Microsoft.InformationProtection.App
{
    using System;
    using System.Globalization;
    using System.Runtime.InteropServices;
    using Microsoft.InformationProtection.App.UI.Viewes;
    using Microsoft.InformationProtection.Common;
    using Microsoft.InformationProtection.Common.Bootstrapping;
    using Microsoft.InformationProtection.Common.EndpointDLP;
    using Microsoft.InformationProtection.Common.Telemetry;
    using Microsoft.InformationProtection.Lib;
    using Microsoft.InformationProtection.Lib.ConfigurationProperties;
    using Microsoft.InformationProtection.Lib.IoC;
    using Microsoft.InformationProtection.Lib.PInvoke.ComImports;
    using Microsoft.InformationProtection.Lib.Telemetry;
    using Microsoft.InformationProtection.Lib.Utilities;
    using Microsoft.InformationProtection.Policy.Actions;
    using NLog;

    [ClassInterface(ClassInterfaceType.None)]
    [ComSourceInterfaces(typeof(IDropTarget))]
    [Guid(Definitions.AddinGuids.RightClick), ComVisible(true)]
    public class ClassifyAndProtect : MenuItem
    {
        private static CultureInfo InitializeUILanguage()
        {
            var cultureInfo = CultureInfo.CurrentUICulture;
            CultureInfoUtils.ConsiderLanguageOverride(ref cultureInfo);

            Log.Logger.Trace($"Setting UI language to: [{cultureInfo.Name}]");

            Strings.Culture = cultureInfo;
            InformationProtection.UI.Strings.Culture = cultureInfo;
            return cultureInfo;
        }

        internal override void Execute(string[] fileNames)
        { 
            Log.Logger.Trace($"Executing called on [{fileNames.Length}] files");
            try
            {
                using (var fileBootstrapper = UnityFactory.Create<IBootstrapper<IAIPFileEngine>>())
                using (var upeBootstrapper = UnityFactory.Create<IBootstrapper<IAIPPolicyEngine>>())
                using (var protectionBootstrapper= UnityFactory.Create<IBootstrapper<IAIPProtectionEngine>>())
                {
                    upeBootstrapper.UICulture = fileBootstrapper.UICulture = InitializeUILanguage();
                    upeBootstrapper.CanUseOfflinePolicy = fileBootstrapper.CanUseOfflinePolicy = true;
                    new MsipAppWindow().ShowDialog(new DefaultApplication($"{Definitions.ApplicationName} Explorer Extension"), upeBootstrapper, fileBootstrapper, protectionBootstrapper, fileNames);
                }
            }
            catch (Exception ex)
            {
                Log.Logger.Error(ex, "Unexpected error occured");
            }
            finally
            {
                Log.Logger.Trace("Releasing MIP resources");
                MipManager.ReleaseMIP();

                // Window is already closed, this shouldn't affect the user
                TelemetryManager.Logger.Terminate(TimeSpan.FromSeconds(1));
                Log.Logger.Trace("Terminated Telemetry, terminating trace logger");

                LogManager.Flush(TimeSpan.FromSeconds(1));
            }
        }
    }
}