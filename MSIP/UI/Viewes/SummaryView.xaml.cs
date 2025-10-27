namespace Microsoft.InformationProtection.App.UI.Viewes
{
    using System.Windows;

    internal partial class SummaryView
    {
        public SummaryView()
        {
            InitializeComponent();
        }

        private void SummaryView_OnLoaded(object sender, RoutedEventArgs e)
        {
            this.WorkFinishedText.Focusable = false;
            //this.WorkFinishedText.Focus();
        }
    }
}