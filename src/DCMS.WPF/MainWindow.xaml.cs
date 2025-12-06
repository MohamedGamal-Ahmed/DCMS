using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DCMS.Domain.Entities;
using DCMS.WPF.Services;
using Microsoft.Extensions.DependencyInjection;

namespace DCMS.WPF;

public partial class MainWindow : Window
{
    private readonly IServiceProvider _serviceProvider;
    private readonly NotificationService _notificationService;
    private readonly User _currentUser;


    public MainWindow(IServiceProvider serviceProvider, User currentUser)
    {
        InitializeComponent();
        _serviceProvider = serviceProvider;
        _notificationService = serviceProvider.GetRequiredService<NotificationService>();
        _currentUser = currentUser;
        
        // Set username
        txtUserName.Text = _currentUser.FullName ?? _currentUser.Username;
        
        // Apply RBAC permissions
        ApplyRoleBasedPermissions();
        
        // Subscribe to notifications
        _notificationService.NotificationAdded += (s, e) => Dispatcher.Invoke(UpdateNotifications);
        
        // Setup auto-refresh timer for notifications (every 30 seconds)
        var notificationTimer = new System.Windows.Threading.DispatcherTimer();
        notificationTimer.Interval = TimeSpan.FromSeconds(30);
        notificationTimer.Tick += (s, e) => UpdateNotifications();
        notificationTimer.Start();
        
        // Load Dashboard by default
        LoadDashboard();
        
        // Initial check
        UpdateNotifications();
    }

    private void ApplyRoleBasedPermissions()
    {
        // Hide User Management button for non-Admin
        if (!_currentUser.CanManageUsers())
        {
            btnUsers.Visibility = Visibility.Collapsed;
        }
        
        // Hide Inbound and Outbound buttons for users who cannot add correspondence
        // Technical Managers should not add inbound/outbound mail
        if (!_currentUser.CanAddInbound())
        {
            btnInbound.Visibility = Visibility.Collapsed;
        }
        
        if (!_currentUser.CanAddOutbound())
        {
            btnOutbound.Visibility = Visibility.Collapsed;
        }

        // Hide Audit Log for non-Admin
        if (!_currentUser.CanManageUsers())
        {
            btnAuditLog.Visibility = Visibility.Collapsed;
        }

        // Hide Backup for non-Admin
        if (_currentUser.Role != Domain.Enums.UserRole.Admin)
        {
            btnBackup.Visibility = Visibility.Collapsed;
        }
    }

    private async void UpdateNotifications()
    {
        try
        {
            var notifications = await _notificationService.GetUnreadNotifications(_currentUser.Id);
            var count = notifications.Count;
            
            txtNotificationCount.Text = count > 9 ? "9+" : count.ToString();
            bdrNotificationBadge.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
            
            // Update popup content
            stkNotificationsList.Children.Clear();
            
            if (count == 0)
            {
                stkNotificationsList.Children.Add(new TextBlock 
                { 
                    Text = "لا توجد إشعارات جديدة", 
                    HorizontalAlignment = HorizontalAlignment.Center, 
                    Margin = new Thickness(0, 20, 0, 0),
                    Foreground = Brushes.Gray
                });
            }
            else
            {
                foreach (var note in notifications)
                {
                    var border = new Border
                    {
                        BorderBrush = Brushes.LightGray,
                        BorderThickness = new Thickness(0, 0, 0, 1),
                        Padding = new Thickness(10),
                        Background = Brushes.White
                    };
                    
                    var grid = new Grid();
                    grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    
                    var msgText = new TextBlock 
                    { 
                        Text = note.Message, 
                        TextWrapping = TextWrapping.Wrap, 
                        FontWeight = FontWeights.SemiBold 
                    };
                    
                    var timeText = new TextBlock 
                    { 
                        Text = GetTimeAgo(note.CreatedAt), 
                        FontSize = 10, 
                        Foreground = Brushes.Gray, 
                        Margin = new Thickness(0, 5, 0, 0) 
                    };
                    
                    Grid.SetRow(msgText, 0);
                    Grid.SetRow(timeText, 1);
                    
                    grid.Children.Add(msgText);
                    grid.Children.Add(timeText);
                    
                    border.Child = grid;
                    
                    // Mark as read on click (optional, or separate button)
                    border.MouseLeftButtonUp += async (s, e) => 
                    {
                        await _notificationService.MarkAsRead(note.Id);
                        UpdateNotifications();
                    };
                    border.Cursor = System.Windows.Input.Cursors.Hand;
                    
                    stkNotificationsList.Children.Add(border);
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error updating notifications: {ex.Message}");
        }
    }

    private string GetTimeAgo(DateTime dateTime)
    {
        var span = DateTime.UtcNow - dateTime;
        if (span.TotalMinutes < 1) return "الآن";
        if (span.TotalMinutes < 60) return $"منذ {span.TotalMinutes:0} دقيقة";
        if (span.TotalHours < 24) return $"منذ {span.TotalHours:0} ساعة";
        return $"منذ {span.TotalDays:0} يوم";
    }

    private void BtnNotifications_Click(object sender, RoutedEventArgs e)
    {
        popNotifications.IsOpen = !popNotifications.IsOpen;
    }

    private void LoadDashboard()
    {
        var dashboardView = _serviceProvider.GetRequiredService<Views.DashboardView>();
        ContentArea.Content = dashboardView;
        HighlightButton(btnDashboard);
    }

    private void BtnDashboard_Click(object sender, RoutedEventArgs e)
    {
        LoadDashboard();
    }

    private void BtnInbound_Click(object sender, RoutedEventArgs e)
    {
        var typeSelectorView = _serviceProvider.GetRequiredService<Views.InboundTypeSelectorView>();
        
        // Subscribe to navigation event
        typeSelectorView.NavigateToForm += (s, formControl) =>
        {
            ContentArea.Content = formControl;
        };
        
        ContentArea.Content = typeSelectorView;
        HighlightButton(btnInbound);
    }

    private void BtnOutbound_Click(object sender, RoutedEventArgs e)
    {
        var outboundView = _serviceProvider.GetRequiredService<Views.PostaOutboundView>();
        ContentArea.Content = outboundView;
        HighlightButton(btnOutbound);
    }

    private void BtnCalendar_Click(object sender, RoutedEventArgs e)
    {
        var meetingView = _serviceProvider.GetRequiredService<Views.MeetingAgendaView>();
        ContentArea.Content = meetingView;
        HighlightButton(btnCalendar);
    }

    private void BtnSearch_Click(object sender, RoutedEventArgs e)
    {
        var searchView = _serviceProvider.GetRequiredService<Views.SearchAndFollowUpView>();
        ContentArea.Content = searchView;
        HighlightButton(btnSearch);
    }

    private void BtnUsers_Click(object sender, RoutedEventArgs e)
    {
        var userManagementView = _serviceProvider.GetRequiredService<Views.UserManagementView>();
        ContentArea.Content = userManagementView;
        HighlightButton(btnUsers);
    }

    private void BtnAuditLog_Click(object sender, RoutedEventArgs e)
    {
        var view = _serviceProvider.GetRequiredService<Views.AuditLogView>();
        var viewModel = _serviceProvider.GetRequiredService<ViewModels.AuditLogViewModel>();
        view.DataContext = viewModel;
        ContentArea.Content = view;
        HighlightButton(btnAuditLog);
    }

    private void BtnBackup_Click(object sender, RoutedEventArgs e)
    {
        // Only admins can access backup
        if (_currentUser.Role != Domain.Enums.UserRole.Admin)
        {
            MessageBox.Show("عذراً، النسخ الاحتياطي متاح للمسؤولين فقط", "صلاحيات غير كافية", 
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var view = _serviceProvider.GetRequiredService<Views.BackupView>();
        var viewModel = _serviceProvider.GetRequiredService<ViewModels.BackupViewModel>();
        view.DataContext = viewModel;
        ContentArea.Content = view;
        HighlightButton(btnBackup);
    }

    private void BtnLogout_Click(object sender, RoutedEventArgs e)
    {
        var result = MessageBox.Show("هل تريد تسجيل الخروج؟", "تأكيد", 
            MessageBoxButton.YesNo, MessageBoxImage.Question);
        
        if (result == MessageBoxResult.Yes)
        {
            var loginView = _serviceProvider.GetRequiredService<Views.LoginView>();
            loginView.Show();
            this.Close();
        }
    }

    private void ShowPlaceholder(string title)
    {
        var placeholder = new TextBlock
        {
            Text = $"{title}\n\n(قيد التطوير)",
            FontSize = 24,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            Foreground = System.Windows.Media.Brushes.Gray
        };
        ContentArea.Content = placeholder;
    }

    private void HighlightButton(Button selectedButton)
    {
        // Reset all buttons
        btnDashboard.Background = System.Windows.Media.Brushes.Transparent;
        btnInbound.Background = System.Windows.Media.Brushes.Transparent;
        btnOutbound.Background = System.Windows.Media.Brushes.Transparent;
        btnCalendar.Background = System.Windows.Media.Brushes.Transparent;
        btnSearch.Background = System.Windows.Media.Brushes.Transparent;
        btnUsers.Background = System.Windows.Media.Brushes.Transparent;
        btnAuditLog.Background = System.Windows.Media.Brushes.Transparent;

        // Highlight selected
        selectedButton.Background = new System.Windows.Media.SolidColorBrush(
            System.Windows.Media.Color.FromArgb(50, 52, 152, 219));
    }

    private void BtnAbout_Click(object sender, RoutedEventArgs e)
    {
        var aboutDialog = new Views.Dialogs.AboutDialog
        {
            Owner = this
        };
        aboutDialog.ShowDialog();
    }
}
