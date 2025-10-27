namespace Microsoft.InformationProtection.App.UI.Viewes
{
    using System;
    using System.Windows;
    using System.Windows.Interop;
    using Microsoft.InformationProtection.Common;
    using Microsoft.InformationProtection.Common.Bootstrapping;
    using Microsoft.InformationProtection.Lib.Interfaces;
    using Microsoft.InformationProtection.UI.Lib;
    using Microsoft.InformationProtection.UI.Windows.ViewModels;
    using Microsoft.InformationProtection.WPF.Lib;

    internal partial class MsipAppHelpAndFeedbackWindow
    {
        public MsipAppHelpAndFeedbackWindow() : base(AppsThemesConfigurations.AppsThemeName, AppsThemesConfigurations.AppsThemedApplication)
        {
            InitializeComponent();

            HelpAndFeedbackView.CloseButton.Click += OkButton_Click;

            SourceInitialized += OnSourceInitialized;
        }

        private void OnSourceInitialized(object sender, EventArgs eventArgs)
        {
            WindowUtils.DropShadow(this);
        }

        public void ShowDialog(IntPtr owner, IBootstrapper<IAIPPolicyEngine> bootstrapper)
        {
            DataContext = new HelpAndFeedbackViewModel(this, bootstrapper);

            ShowDialog(owner);
        }

        #region View Events

        private void HelpAndFeedbackWindow_OnLoaded(object sender, RoutedEventArgs e)
        {
            HelpAndFeedbackView.CloseButton.Focus();
        }

        #endregion

        private void OkButton_Click(object sender, RoutedEventArgs e)
        {
            if (ComponentDispatcher.IsThreadModal)
                DialogResult = true;
            else
                Close();
        }
    }
}