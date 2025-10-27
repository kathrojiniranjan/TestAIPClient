namespace Microsoft.InformationProtection.App.UI.ViewModels
{
    using System;
    using System.Collections.Generic;
    using System.ComponentModel;
    using System.Diagnostics.CodeAnalysis;
    using System.IO;
    using System.Linq;
    using System.Threading.Tasks;
    using System.Windows;
    using System.Windows.Controls;
    using System.Windows.Forms;
    using System.Windows.Media;
    using Microsoft.InformationProtection.Common;
    using Microsoft.InformationProtection.FileProcessor.Interfaces;
    using Microsoft.InformationProtection.Lib;
    using Microsoft.InformationProtection.Lib.Enums;
    using Microsoft.InformationProtection.Lib.IoC;
    using Microsoft.InformationProtection.Common.Bootstrapping;
    using Microsoft.InformationProtection.FileProcessor;
    using Microsoft.InformationProtection.Lib.Extensions;
    using Microsoft.InformationProtection.Protection;
    using Microsoft.InformationProtection.UI.Lib;
    using Microsoft.InformationProtection.UI.Windows.ViewModels;
    using Microsoft.InformationProtection.WPF.Extensions;
    using Microsoft.InformationProtection.WPF.Windows.Views;
    using static Log;
    using ErrorEventArgs = Microsoft.InformationProtection.UI.Lib.ErrorEventArgs;
    using ProtectionType = Microsoft.InformationProtection.ProtectionType;
    using Strings = Microsoft.InformationProtection.UI.Strings;

    internal class InspectViewModel : WindowViewModel<EditableViewModel>
    {
        #region Private properties

        private static readonly string _windowTitle = "Inspect";
        private readonly string _fileName;
        private readonly Window _window;
        private string _headerText;

        #endregion

        #region Constructor

        public InspectViewModel(Window window, string fileName)
            : base(_windowTitle, true)
        {
            _window = window;
            _fileName = fileName;
            HeaderText = Path.GetFileName(fileName);
        }

        #endregion

        #region Binded Properties

        public string HeaderText
        {
            get => _headerText;
            set
            {
                _headerText = value;
                OnPropertyChanged();
            }
        }

        #endregion

        #region Events

        protected override void ContentViewModelChanging(EditableViewModel oldValue, EditableViewModel newValue)
        {
            base.ContentViewModelChanging(oldValue, newValue);

            if (oldValue != null)
                oldValue.ErrorEventHandler -= ContentViewModelOnError;

            if (newValue != null)
                newValue.ErrorEventHandler += ContentViewModelOnError;
        }

        [SuppressMessage("Microsoft.Design", "CA1062:Validate arguments of public methods")]
        protected override void ContentViewModelOnPropertyChanged(object sender, PropertyChangedEventArgs args)
        {
            base.ContentViewModelOnPropertyChanged(sender, args);

            if (args.PropertyName == nameof(ContentViewModel.IsValid))
                OkCancelViewModel.OkCommand.RaiseCanExecuteChanged();
        }

        private void ContentViewModelOnError(object sender, ErrorEventArgs errorEventArgs)
        {
            new MessageDialog().ShowDialog(_window.ToWin32Window().Handle, errorEventArgs.Message, Strings.ProductName, errorEventArgs.MessageType, errorEventArgs.Exception);
        }

        #endregion

        [SuppressMessage("Microsoft.Globalization", "CA1303:Do not pass literals as localized parameters")]
        public async Task Init()
        {
            Logger.Trace($"Initializing for {_fileName}");

            ShowLoading();

            var items = await ParseFile();

            ShowTreeView(items);
        }

        private void ShowLoading()
        {
            OkCancelViewModel.OkButtonVisible = false;
            OkCancelViewModel.CancelButtonVisible = true;
            OkCancelViewModel.CancelButtonText = Strings.Cancel;

            ContentViewModel = new LoadingDotsViewModel();
        }

        private void ShowTreeView(TreeNode[] items)
        {
            OkCancelViewModel.OkButtonVisible = false;
            OkCancelViewModel.CancelButtonVisible = true;
            OkCancelViewModel.CancelButtonText = Strings.Cancel;

            ContentViewModel = new TreeViewViewModel(items.Select(TreeNodeToTreeViewItem).ToArray());
        }

        [SuppressMessage("Microsoft.Globalization", "CA1303:Do not pass literals as localized parameters")]
        private async Task<TreeNode[]> ParseFile()
        {
            var nodes = new List<TreeNode>();

            try
            {
                var fileHandlerWatch = MSIPStopwatch.StartNew();
                using (var bootstrapper = UnityFactory.Create<FileBootstrapper>())
                {
                    await bootstrapper.Bootstrap( new DefaultApplication("MIP Inspect"), PromptBehavior.Auto, _window.GetHandle());
                    using (var fileHandler = await AIPFileHandler.Create(bootstrapper.Engine, _fileName, InformationTypesDiscovery.All))
                    {
                        var labelNode = GetLabelInfo(fileHandler);
                        var fileNode = new TreeNode($"File [{fileHandlerWatch.Elapsed.TotalMilliseconds}ms]");
                        fileNode.Nodes.Add($"File Path: {_fileName}");
                        nodes.Add(fileNode);
                        nodes.Add(labelNode ?? new TreeNode("No Label on found"));

                        var protectionWatch = MSIPStopwatch.StartNew();
                        using (var protectionHandler = fileHandler.Protection)
                        {
                            if (protectionHandler != null)
                            {
                                using (fileHandler.GetPlainStream()) // cause decryption to happen
                                {
                                    var info = await GetProtectionInfo(protectionHandler);
                                    var protectionNode = new TreeNode($"Protection [{protectionWatch.Elapsed.TotalMilliseconds}ms]");
                                    protectionNode.Nodes.AddRange(info);
                                    nodes.Add(protectionNode);
                                }
                            }
                        }

                        var namedEntitiesWatch = MSIPStopwatch.StartNew();
                        var classificationNode = GetClassifications(fileHandler);
                        var detectionsNode = new TreeNode($"Detections [{namedEntitiesWatch.Elapsed.TotalMilliseconds}ms]");
                        nodes.Add(detectionsNode);
                        if (classificationNode.IsNullOrEmpty())
                            detectionsNode.Nodes.Add(new TreeNode("No entities"));
                        else
                            detectionsNode.Nodes.AddRange(classificationNode);
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Error(ex);
                nodes.Add(new TreeNode("Exceptions", new[] { new TreeNode(ex.Message), new TreeNode(ex.StackTrace) }));
            }

            return nodes.ToArray();
        }

        private static TreeNode[] GetClassifications(IAIPFileHandler fileHandler)
        {
            var nodes = new List<TreeNode>();

            foreach (var detection in fileHandler.DiscoveredInformationTypes)
            {
                var node = new TreeNode(detection.Name ?? detection.RuleId.ToString());

                node.Nodes.Add($"{nameof(detection.Count)}: {detection.Count}");
                node.Nodes.Add($"{nameof(detection.UniqueCount)}: {detection.UniqueCount}");
                node.Nodes.Add($"{nameof(detection.Confidence)}: {detection.Confidence}");

                var contents = new TreeNode("Content");
                foreach (var sensitiveContent in detection.SensitiveContents)
                    contents.Nodes.Add(sensitiveContent.Value);

                node.Nodes.Add(contents);

                nodes.Add(node);
            }

            return nodes.ToArray();
        }

        private static TreeNode GetLabelInfo(IAIPFileHandler fileHandler)
        {
            var contentLabel = fileHandler.Label; // to include this time in the stopwatch
            if (contentLabel == null)
                return null;

            var labelsNode = new TreeNode("Label");
            var labelNode = new TreeNode(contentLabel.Name)
            {
                Nodes =
                {
                    new TreeNode("Id: " + contentLabel.Id),
                    new TreeNode("IsActive: " + contentLabel.IsActive),
                    new TreeNode("Tooltip: " + contentLabel.Tooltip), 
                    new TreeNode("CreationTime: " + contentLabel.CreationTime),
                    new TreeNode("AssignmentMethod: " + contentLabel.AssignmentMethod),
                    new TreeNode("IsProtectionAppliedFromLabel: " + contentLabel.IsProtectionAppliedFromLabel)
                }
            };
            
            if (contentLabel.ParentId != null)
            {
                labelNode.Nodes.Add(new TreeNode("Parent name: " + contentLabel.ParentName));
                labelNode.Nodes.Add(new TreeNode("Parent Id: " + contentLabel.ParentId));
            }

            labelsNode.Nodes.Add(labelNode);

            return labelsNode;
        }

        private static TreeViewItem TreeNodeToTreeViewItem(TreeNode node)
        {
            return new TreeViewItem
            {
                Header = node.Text,
                ItemsSource = node.Nodes.OfType<TreeNode>().Select(TreeNodeToTreeViewItem),
                Tag = node.Tag,
                Foreground = node.Text == @"Exceptions" ? Brushes.Red : Brushes.Black,
                FontSize = node.Level == 0 ? 14 : 12
            };
        }

        [SuppressMessage("Microsoft.Globalization", "CA1303:Do not pass literals as localized parameters")]
        public async Task<TreeNode[]> GetProtectionInfo(IProtectionHandler protectionHandler)
        {
            return await Task.Run(() => // fake async
            {
                var nodes = new List<TreeNode>
                {
                    new TreeNode($"ProtectionType: {protectionHandler.ProtectionDescriptor.ProtectionType}")
                };

                if (protectionHandler.ProtectionDescriptor.ProtectionType == ProtectionType.TemplateBased)
                {
                    nodes.Add(new TreeNode("TemplateId: " + protectionHandler.ProtectionDescriptor.TemplateId));
                    nodes.Add(new TreeNode("LabelId: " + protectionHandler.ProtectionDescriptor.LabelId));
                }

                nodes.AddRange(new[]
                {
                    new TreeNode("Name: " + protectionHandler.ProtectionDescriptor.Name),
                    new TreeNode("Description: " + protectionHandler.ProtectionDescriptor.Description),
                    new TreeNode("Referrer: " + protectionHandler.ProtectionDescriptor.Referrer),
                    new TreeNode("IssuedTo: " + protectionHandler.IssuedTo),
                    new TreeNode("Owner: " + protectionHandler.Owner),
                    new TreeNode("ContentId: " + protectionHandler.ContentId),
                    new TreeNode("User Rights", GetUserRights(protectionHandler)),
                    new TreeNode("Effective Rights", GetEffectiveRights(protectionHandler)),
                });

                nodes.Add(protectionHandler.ProtectionDescriptor.ContentValidUntil.HasValue ? new TreeNode($"ContentValidity: {protectionHandler.ProtectionDescriptor.ContentValidUntil?.ToLocalTime()}") : new TreeNode("ContentValidity: N/A"));

                return nodes.ToArray();
            });
        }

        [SuppressMessage("Microsoft.Globalization", "CA1303:Do not pass literals as localized parameters")]
        private static TreeNode[] GetUserRights(IProtectionHandler protectionHandler)
        {
            var nodes = new List<TreeNode>();

            var usersRights = protectionHandler.ProtectionDescriptor.UserRights;
            if (usersRights == null)
                return nodes.ToArray();

            foreach (var userRights in usersRights)
            {
                foreach (var user in userRights.Users)
                {
                    var node = new TreeNode($"{user}");
                    node.Nodes.AddRange(userRights.Rights.Select(right => new TreeNode(right)).ToArray());

                    nodes.Add(node);
                }
            }

            return nodes.ToArray();
        }

        private static TreeNode[] GetEffectiveRights(IProtectionHandler protectionHandler)
        {
            return protectionHandler.Rights.Select(right => new TreeNode(right)).ToArray();
        }
    }
}