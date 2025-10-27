namespace Microsoft.InformationProtection.App.UI.Interfaces
{
    internal interface IFileProtectionState
    {
        bool IsFileProtected { get; }
        bool FileWillBeProtected { get; }
    }
}