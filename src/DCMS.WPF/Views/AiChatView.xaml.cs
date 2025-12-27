using System;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace DCMS.WPF.Views;

public partial class AiChatView : UserControl
{
    public AiChatView()
    {
        InitializeComponent();
        
        DataContextChanged += (s, e) => 
        {
            if (e.NewValue is ViewModels.AiChatViewModel vm)
            {
                vm.Messages.CollectionChanged += (sender, args) => 
                {
                    if (args.Action == NotifyCollectionChangedAction.Add)
                    {
                        // Use Dispatcher to ensure the UI has processed the new item
                        Dispatcher.BeginInvoke(new Action(() => ChatScrollViewer.ScrollToEnd()));
                    }
                };
            }
        };
    }

    private void MarkdownViewer_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        // Walk up the tree to find if a Hyperlink was clicked
        var element = e.OriginalSource as DependencyObject;
        
        for (int i = 0; i < 20 && element != null; i++) // Max 20 levels to prevent infinite loop
        {
            if (element is System.Windows.Documents.Hyperlink hyperlink)
            {
                var url = hyperlink.NavigateUri?.ToString();
                System.Diagnostics.Debug.WriteLine($"[HYPERLINK CLICKED] URL: {url}");
                
                if (!string.IsNullOrEmpty(url) && url.StartsWith("record://"))
                {
                    e.Handled = true;
                    var viewModel = this.DataContext as ViewModels.AiChatViewModel;
                    viewModel?.OpenRecordCommand?.Execute(url);
                }
                return;
            }
            
            // Try to get parent safely - use LogicalTreeHelper for non-Visual elements
            try
            {
                if (element is Visual)
                    element = VisualTreeHelper.GetParent(element);
                else
                    element = LogicalTreeHelper.GetParent(element);
            }
            catch
            {
                element = null;
            }
        }
    }

    private void TxtInput_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            if (Keyboard.Modifiers == ModifierKeys.Shift)
            {
                // Let Shift+Enter do its default behavior (newline)
                return;
            }
            
            // Enter without Shift -> Trigger command and prevent default
            var textBox = (TextBox)sender;
            var viewModel = (ViewModels.AiChatViewModel)this.DataContext;
            
            if (viewModel.SendCommand.CanExecute(null))
            {
                viewModel.SendCommand.Execute(null);
                e.Handled = true;
            }
        }
    }

    private void ThumbsUp_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is ViewModels.AiChatMessageViewModel message)
        {
            var viewModel = this.DataContext as ViewModels.AiChatViewModel;
            if (viewModel != null)
            {
                // Visual feedback first
                btn.Content = "✅";
                viewModel.ThumbsUpCommand.Execute(message);
            }
        }
    }

    private void ThumbsDown_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is ViewModels.AiChatMessageViewModel message)
        {
            var viewModel = this.DataContext as ViewModels.AiChatViewModel;
            if (viewModel != null)
            {
                // Visual feedback first
                btn.Content = "❌";
                viewModel.ThumbsDownCommand.Execute(message);
            }
        }
    }
}
