namespace Microsoft.InformationProtection.App.UI.Viewes
{
    using System.Windows.Navigation;
    using Microsoft.InformationProtection.Lib.Extensions;

    internal partial class ErrorView
    {
        public ErrorView()
        {
            InitializeComponent();
        }

        private void Hyperlink_OnRequestNavigate(object sender, RequestNavigateEventArgs e)
        {
            e.Uri.BrowseLinkSafe();
            e.Handled = true;
        }
    }
}