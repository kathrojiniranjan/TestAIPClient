namespace Microsoft.InformationProtection.App.CustomControl
{
    using System.Windows;
    using System.Windows.Controls;
    using System.Windows.Automation.Peers;
    using NLog;

    /// <summary>
    /// Class added to fix Bug id : 27510146
    /// </summary>
    public class CustomTextBlock : TextBlock
    {
        private CustomTextBlockAutomationPeer _peer;

        public CustomTextBlock()
        {
            IsVisibleChanged += CustomTextBlock_IsVisibleChanged;
        }

        private void CustomTextBlock_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            Log.Logger.Info("Custom Text Block visibility changed");

            // Whenever the visibility of the CustomTextBlock changes, the CustomTextBlock effectively moves 
            // either into or out of the Control view of the UIA tree. As such, raise a UIA 
            // PropertyChanged event to make any UIA clients listening aware of this change.
            if (_peer != null)
            {
                Log.Logger.Info("Custom Text Block Live Region changed");

                _peer.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            }
        }

        protected override AutomationPeer OnCreateAutomationPeer()
        {
            if (_peer == null)
            {
                _peer = new CustomTextBlockAutomationPeer(this);
            }

            return _peer;
        }
    }
}