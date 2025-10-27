namespace Microsoft.InformationProtection.App
{
    using System;
    using Microsoft.InformationProtection.Lib;
    using NLog;

    internal static class Log
    {
        private static readonly Lazy<Logger> _logger = new Lazy<Logger>(NLogConfiguration.GetAssemblyLogger);

        internal static Logger Logger => _logger.Value;
    }
}