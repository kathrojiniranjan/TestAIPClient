namespace Microsoft.InformationProtection.App
{
    using System;
    using System.IO;
    using System.Threading.Tasks;
    using Microsoft.InformationProtection.App.UI.Interfaces;
    using Microsoft.InformationProtection.Common;
    using Microsoft.InformationProtection.Common.Telemetry;
    using Microsoft.InformationProtection.Exceptions;
    using Microsoft.InformationProtection.File;
    using Microsoft.InformationProtection.FileProcessor;
    using Microsoft.InformationProtection.Lib;
    using Microsoft.InformationProtection.Lib.Exceptions;
    using Microsoft.InformationProtection.Lib.Extensions;

    internal class MsipFileProcessor : IMsipFileProcessor
    {
        private readonly IAIPFileEngine _engine;
        private MsipAppParameters _parameters;

        public MsipFileProcessor(IAIPFileEngine engine)
        {
            _engine = engine;
        }

        public void SetParameters(MsipAppParameters parameters)
        {
            _parameters = parameters;
        }

        public async Task<MsipAppResult> ProcessFile(CrawlerResult result)
        {
            using (var consumeLabelTelemetryEvent = new ConsumeLabelTelemetryEvent())
            using (var produceLabelTelemetryEvent = new ProduceLabelTelemetryEvent())
            {
                try
                {
                    if (IqpFileFormatsUtils.IsIQPFormat(result.FilePath))
                    {
                        if (_parameters.RemoveProtection || _parameters.RemoveLabel)
                        {
                            Log.Logger.Info($"Removing protection for IQP file: {result.FilePath}");
                            using (var fileFormatUtils = IqpFileFormatsUtils.GetFileUtils(result.FilePath))
                            {
                                fileFormatUtils.RemoveProtection();
                                return new MsipAppResult(result.FilePath, ProcessingStatus.Success);
                            }
                        }

                        return new MsipAppResult(result.FilePath, ProcessingStatus.Error, new IqpFormatLabelingNotSupportedException());
                    }

                    using (var fileHandler = await result.CreateFileHandler(_engine, InformationTypesDiscovery.None))
                    {                       
                        consumeLabelTelemetryEvent.SetConsumeLabelTelemetryEventProperties(fileHandler.Label, fileHandler.Protection?.ProtectionDescriptor, result.FilePath);

                        produceLabelTelemetryEvent.SetProduceLabelTelemetryEventProperties(
                            existingContentLabel: fileHandler.Label,
                            existingProtection: fileHandler.Protection?.ProtectionDescriptor,
                            newContentLabel: _parameters.AIPLabel != null ?  new AIPContentLabel(_parameters.AIPLabel) : null, 
                            objectId: result.FilePath,
                            isUserJustification: GetLabelingOptions().IsDowngradeJustified ? !GetLabelingOptions().JustificationMessage.IsNullOrWhiteSpace() : (bool?)null,
                            justificationType: GetLabelingOptions().IsDowngradeJustified ? _parameters.RemoveLabel ? JustificationType.ClearLabel : JustificationType.LoweringLabel : (JustificationType?)null,
                            origin: ActionSource.Manual,
                            specificOrigin: SpecificLabelOrigin.None);

                        if (_parameters.RemoveLabel)
                            fileHandler.RemoveLabel(GetLabelingOptions());

                        if (_parameters.RemoveProtection) // To check: when we are arriving to this scenario
                            fileHandler.RemoveProtection();

                        var aipLabel = _parameters.AIPLabel;

                        if (aipLabel != null && (aipLabel.IsProtectionLabel || _parameters.ProtectionDescriptor != null) && !PFileProtectionUtils.IsProtectionAllowed(fileHandler.FileItem.Location))
                        {
                            throw new CreatePFileNotSupportedException();
                        }

                        bool setLabelAfterProtection = aipLabel != null && aipLabel.IsUserDefinedPermissionsLabel && _parameters.ProtectionDescriptor != null;
                        var fileExtension = Path.GetExtension(fileHandler.FileItem.Location);
                        if (aipLabel != null && !setLabelAfterProtection)
                            fileHandler.SetLabel(aipLabel.NativeLabel, GetLabelingOptions(), new ProtectionSettings
                            {
                                PFileExtensionBehavior = PFileProtectionUtils.GetBehavior(fileExtension)
                            });

                        if (_parameters.ProtectionDescriptor != null)
                            fileHandler.SetProtection(_parameters.ProtectionDescriptor, new ProtectionSettings
                            {
                                PFileExtensionBehavior = PFileProtectionUtils.GetBehavior(fileExtension)
                            });

                        if (setLabelAfterProtection)
                            fileHandler.SetLabel(aipLabel.NativeLabel, GetLabelingOptions(), new ProtectionSettings
                            {
                                PFileExtensionBehavior = PFileProtectionUtils.GetBehavior(fileExtension)
                            });

                        var outputFileName = fileHandler.OutputFileName;

                        produceLabelTelemetryEvent.NewProtection = fileHandler.Protection?.ProtectionDescriptor;

                        await fileHandler.CommitAndClose(false);
                        return new MsipAppResult(outputFileName, ProcessingStatus.Success);
                    }
                }
                catch (JustificationRequiredException ex)
                {
                    consumeLabelTelemetryEvent.Cancel("File requires justification");
                    produceLabelTelemetryEvent.Cancel("File requires justification");
                    Log.Logger.Info(ex, $"File requires justification: {result.FilePath}");
                    return new MsipAppResult(
                        result.FilePath,
                        ProcessingStatus.RequireJustification,
                        _parameters.RemoveLabel ? JustificationType.ClearLabel : JustificationType.LoweringLabel);
                }

                catch (CreatePFileNotSupportedException ex)
                {
                    produceLabelTelemetryEvent.Cancel(Strings.UnsupportedPFile);

                    return new MsipAppResult(result.FilePath, ProcessingStatus.Skipped, ex);
                }

                catch (Exception ex)
                {
                    produceLabelTelemetryEvent.Exception = ex;
                    Log.Logger.Error(ex, $"Failed processing file: {result.FilePath}");
                    return new MsipAppResult(result.FilePath, ProcessingStatus.Error, ex);
                }
            }
        }

        private LabelingOptions GetLabelingOptions()
        {
            return new LabelingOptions
            {
                AssignmentMethod = AssignmentMethod.Privileged,
                IsDowngradeJustified = _parameters.JustificationBehavior?.JustificationApproved ?? false,
                JustificationMessage = _parameters.JustificationBehavior?.JustificationText
            };
        }
    }
}
