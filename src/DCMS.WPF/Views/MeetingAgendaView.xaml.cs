using System.Windows.Controls;
using DCMS.WPF.ViewModels;

namespace DCMS.WPF.Views;

public partial class MeetingAgendaView : UserControl
{
    public MeetingAgendaView(MeetingAgendaViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}
