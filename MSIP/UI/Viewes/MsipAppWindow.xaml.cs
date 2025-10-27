namespace Microsoft.InformationProtection.App.UI.Viewes
{
    using System;
    using System.ComponentModel;
    using System.Windows;
    using Microsoft.InformationProtection.App.Interfaces;
    using Microsoft.InformationProtection.App.UI.ViewModels;
    using Microsoft.InformationProtection.Lib.IoC;
    using Microsoft.InformationProtection.Common;
    using Microsoft.InformationProtection.Common.Bootstrapping;
    using Microsoft.InformationProtection.UI.Lib;
    using Microsoft.InformationProtection.WPF.Lib;
    using Microsoft.InformationProtection.Common.EndpointDLP;

    internal partial class MsipAppWindow
    {
        private MsipAppViewModel _viewModel;

        public MsipAppWindow() : base(AppsThemesConfigurations.AppsThemeName, AppsThemesConfigurations.AppsThemedApplication)
        {
            InitializeComponent();

            Loaded += (sender, args) => Activate();
            SourceInitialized += OnSourceInitialized;
            Closed += OnClosed;
            Closing += OnClosing;

            WindowUtils.InitializeDropAlignment();
        }

        public void ShowDialog(IApplication application, IBootstrapper<IAIPPolicyEngine> upeBootstrapper, IBootstrapper<IAIPFileEngine> fileBootstrapper, IBootstrapper<IAIPProtectionEngine> protectionBootstrapper, string[] fileNames)
        {
            DataContext = _viewModel = new MsipAppViewModel(application, this, upeBootstrapper, fileBootstrapper, protectionBootstrapper, fileNames);

            ShowDialog(IntPtr.Zero);
        }

        #region UI Events

        private void ClassifyAndProtectWindow_OnContentRendered(object sender, EventArgs e)
        {
            InvalidateVisual();
        }

        private async void MsipAppWindow_OnLoaded(object sender, RoutedEventArgs e)
        {
            await _viewModel.Init();
        }

        private void OnSourceInitialized(object sender, EventArgs eventArgs)
        {
            WindowUtils.RegisterMaximizeBalancer(this);
            WindowUtils.DropShadow(this);
        }

        private void OnClosed(object sender, EventArgs cancelEventArgs)
        {
            UnityFactory.Create<IMsipAppResultsFile>().Dispose();
        }

        private void OnClosing(object sender, CancelEventArgs cancelEventArgs)
        {
            WindowUtils.UnregisterMaximizeBalancer(this);
        }

        #endregion
    }
}