namespace Microsoft.InformationProtection.App.UI.ViewModels
{
    using System;
    using System.Windows;
    using Microsoft.InformationProtection.Lib.ErrorMessages;
    using Microsoft.InformationProtection.UI;
    using Microsoft.InformationProtection.UI.Lib;

    internal class ErrorViewModel : EditableViewModel
    {
        public override bool IsValid => true;

        public string ErrorMessage { get; }

        public string ExceptionMessage { get; }

        public string SessionId { get; }

        public string Link { get; }

        public Visibility HyperlinkVisibility => HyperlinkEnabled ? Visibility.Visible : Visibility.Collapsed;

        public bool HyperlinkEnabled => !string.IsNullOrWhiteSpace(Link);

        public ErrorViewModel(Exception exception, IErrorMessageFactory errorFactory, string sessionId)
        {
            ErrorMessage = errorFactory.GetMessage(exception);
            SessionId = sessionId != null ? String.Format(Strings.SessionID, sessionId) : null;
            ExceptionMessage = exception.Message;
        }
    }
}