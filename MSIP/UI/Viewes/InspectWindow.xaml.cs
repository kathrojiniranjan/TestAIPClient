namespace Microsoft.InformationProtection.App.UI.Viewes
{
    using System;
    using System.ComponentModel;
    using System.Globalization;
    using System.Windows;
    using Microsoft.InformationProtection.App.UI.ViewModels;
    using Microsoft.InformationProtection.Lib.Extensions;
    using Microsoft.InformationProtection.Lib.Utilities;
    using Microsoft.InformationProtection.UI;
    using Microsoft.InformationProtection.UI.Lib;
    using Microsoft.InformationProtection.WPF.Lib;

    internal partial class InspectWindow
    {
        private InspectViewModel _viewModel;

        public InspectWindow() :
            base(AppsThemesConfigurations.AppsThemeName, AppsThemesConfigurations.AppsThemedApplication)
        {
            InitializeUILanguage();
            InitializeComponent();

            Loaded += (sender, args) => Activate();
            SourceInitialized += OnSourceInitialized;
            Closing += OnClosing;

            WindowUtils.InitializeDropAlignment();
        }

        private static void InitializeUILanguage()
        {
            var cultureInfo = CultureInfo.CurrentUICulture;
            CultureInfoUtils.ConsiderLanguageOverride(ref cultureInfo);

            Strings.Culture = cultureInfo;
            InformationProtection.Lib.Strings.Culture = cultureInfo;
        }

        public void ShowDialog(string fileName)
        {
            DataContext = _viewModel = new InspectViewModel(this, fileName);

            ShowDialog(IntPtr.Zero);
        }

        #region UI Events

        private void OnContentRendered(object sender, EventArgs e)
        {
            InvalidateVisual();
        }

        private async void OnLoaded(object sender, RoutedEventArgs e)
        {
            await _viewModel.Init();
        }

        private void OnSourceInitialized(object sender, EventArgs eventArgs)
        {
            WindowUtils.RegisterMaximizeBalancer(this);
            WindowUtils.DropShadow(this);
        }

        private void OnClosing(object sender, CancelEventArgs cancelEventArgs)
        {
            WindowUtils.UnregisterMaximizeBalancer(this);
        }

        #endregion
    }
}