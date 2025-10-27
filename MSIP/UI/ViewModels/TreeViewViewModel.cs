namespace Microsoft.InformationProtection.App.UI.ViewModels
{
    using System.Windows.Controls;
    using Microsoft.InformationProtection.UI.Lib;

    internal class TreeViewViewModel : EditableViewModel
    {
        public override bool IsValid => false;

        public TreeViewItem[] Items { get; }

        public TreeViewViewModel(TreeViewItem[] items)
        {
            Items = items;
        }
    }
}