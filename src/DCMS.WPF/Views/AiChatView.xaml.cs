using System;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace DCMS.WPF.Views;

public partial class AiChatView : UserControl
{
    public AiChatView(ViewModels.AiChatViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}
