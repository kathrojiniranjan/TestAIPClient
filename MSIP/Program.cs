namespace Microsoft.InformationProtection.App
{
    using System;
    using System.ComponentModel;
    using System.Linq;
    using System.Runtime.InteropServices;
    using System.Threading;
    using System.Windows;
    using Microsoft.InformationProtection.App.Interfaces;
    using Microsoft.InformationProtection.Auth;
    using Microsoft.InformationProtection.Common;
    using Microsoft.InformationProtection.Common.Bootstrapping;
    using Microsoft.InformationProtection.FileProcessor;
    using Microsoft.InformationProtection.Lib;
    using Microsoft.InformationProtection.Lib.IoC;
    using Microsoft.InformationProtection.UI;
    using Microsoft.InformationProtection.UI.Lib;
    using Microsoft.InformationProtection.UI.Lib.EventArguments;
    using static Log;

    public class Program
    {
        public static ManualResetEvent WaitHandle { get; } = new ManualResetEvent(false);

        [STAThread]
        public static void Main(string[] args)
        {
            LibRegistrator.Register(UnityFactory.IocContainer);
            AuthRegistrator.Register(UnityFactory.IocContainer);
            CommonRegistrator.Register(UnityFactory.IocContainer);
            UIRegistrator.Register(UnityFactory.IocContainer);
            ScannerRegistrator.Register(UnityFactory.IocContainer);

            UnityFactory.IocContainer.RegisterType<IMsipAppStatistics<MsipAppResult>, MsipAppStatistics>();
            UnityFactory.IocContainer.RegisterSingleton<IMsipAppResultsFile, MsipAppResultsFile>();
            UnityFactory.IocContainer.RegisterType<IProcessFactory, ProcessFactory>();
            UnityFactory.IocContainer.RegisterSingleton<IBootstrapper<IAIPEngine>, FileBootstrapper>();
            UnityFactory.IocContainer.RegisterSingleton<IEngineProvider<IAIPEngine>, FileBootstrapper>();

            NLogConfiguration.AddFileAndTelemetryTargets(KnownLogNames.RightClick);
            SystemParameters.StaticPropertyChanged += SystemParameters_StaticPropertyChanged;

            // need to check specifically for path because when right clicking a file, it sends -Embedding as parameter
            if (string.Equals(args.FirstOrDefault(), "-Path", StringComparison.OrdinalIgnoreCase))
            {
                var classifyAndProtect = new ClassifyAndProtect();
                classifyAndProtect.Execute(args.Skip(1).ToArray());
                return;
            }

            int cookie1 = 0;
            var registrationServices = new RegistrationServices();
            try
            {
                // Registering the com clients to be called by the drop target interface set to the registry.
                cookie1 = registrationServices.RegisterTypeForComClients(typeof(ClassifyAndProtect), RegistrationClassContext.LocalServer, RegistrationConnectionType.MultipleUse);

                WaitHandle.WaitOne(5000);
                Logger.Trace("COM clients registered successfully");

            }
            finally
            {
                // Un-registering the com clients, to get new application for the next right click and not use the same one.
                registrationServices.UnregisterTypeForComClients(cookie1);
                Logger.Trace("COM clients unregistered successfully");
            }
        }

        private static void SystemParameters_StaticPropertyChanged(object sender, PropertyChangedEventArgs propertyChangedEventArgs)
        {
            EventAggregator.PublishEvent(new HighContrastChangedEventArgs(AppsThemesConfigurations.AppsThemedApplication));
        }
    }
}