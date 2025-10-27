namespace Microsoft.InformationProtection.App.CustomControl
{
    using System.Windows;
    using System.Windows.Automation.Peers;

    public class CustomTextBlockAutomationPeer : TextBlockAutomationPeer
    {
        private CustomTextBlock myControl;

        public CustomTextBlockAutomationPeer(CustomTextBlock owner) : base(owner)
        {
            myControl = owner;
        }

        protected override bool IsControlElementCore()
        {
            return (myControl.Visibility == Visibility.Visible);
        }

        protected override bool IsContentElementCore()
        {
            return (myControl.Visibility == Visibility.Visible);
        }
    }
}