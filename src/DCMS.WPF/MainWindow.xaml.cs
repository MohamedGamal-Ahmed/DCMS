using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DCMS.Domain.Entities;
using DCMS.Domain.Enums;
using DCMS.Infrastructure.Data;
using DCMS.WPF.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;

namespace DCMS.WPF;

public partial class MainWindow : Window
{
    private readonly IServiceProvider _serviceProvider;
    private readonly NotificationService _notificationService;
    private readonly IdleDetectorService _idleDetector;
    private readonly ViewModels.GlobalSearchViewModel _globalSearchVm;
    private readonly ViewModels.RecentItemsViewModel _recentItemsVm;
    private readonly User _currentUser;




    public MainWindow(IServiceProvider serviceProvider, User currentUser, IdleDetectorService idleDetector, 
        ViewModels.GlobalSearchViewModel globalSearchVm, ViewModels.RecentItemsViewModel recentItemsVm)
    {
        InitializeComponent();
        _serviceProvider = serviceProvider;
        _notificationService = serviceProvider.GetRequiredService<NotificationService>();
        _idleDetector = idleDetector;
        _globalSearchVm = globalSearchVm;
        _recentItemsVm = recentItemsVm;
        _currentUser = currentUser;

        // Setup Global Search
        searchControl.DataContext = _globalSearchVm;
        _globalSearchVm.ResultSelected += OnSearchResultSelected;
        
        // Setup Recent Items
        recentItemsControl.DataContext = _recentItemsVm;
        _recentItemsVm.ItemSelected += OnRecentItemSelected;

        // Start Services for this session
        _notificationService.Start();
        
        _idleDetector.IdleDetected += OnIdleDetected;
        _idleDetector.Start();
        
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
        
        // Load Command Center by default (main landing page after login)
        LoadCommandCenter();
        
        // Initial check
        UpdateNotifications();
    }

    private void ApplyRoleBasedPermissions()
    {
        var role = _currentUser.Role;

        // Hide User Management button for non-Admin
        if (!_currentUser.CanManageUsers())
        {
            btnUsers.Visibility = Visibility.Collapsed;
        }

        // Hide Engineer Management button if user cannot manage engineers
        if (!_currentUser.CanManageEngineers())
        {
            btnEngineers.Visibility = Visibility.Collapsed;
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

        // Hide Audit Log for users who shouldn't see it (Only Admin/OfficeManager can see Audit Log)
        if (role != UserRole.Admin && role != UserRole.OfficeManager)
        {
            btnAuditLog.Visibility = Visibility.Collapsed;
        }

        // Only Admin and OfficeManager can see reporting
        if (role != UserRole.Admin && role != UserRole.OfficeManager)
        {
            btnReporting.Visibility = Visibility.Collapsed;
        }

        // Hide Backup for non-Admin
        if (role != UserRole.Admin)
        {
            btnBackup.Visibility = Visibility.Collapsed;
            btnImport.Visibility = Visibility.Collapsed;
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

    private async void BtnClearNotifications_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var btn = sender as Button;
            if (btn != null) btn.IsEnabled = false;

            await _notificationService.MarkAllAsRead(_currentUser.Id);
            
            // Explicitly update UI immediately
            UpdateNotifications();

            if (btn != null) btn.IsEnabled = true;
        }
        catch (Exception ex)
        {
            MessageBox.Show($"حدث خطأ أثناء مسح الإشعارات: {ex.Message}", "خطأ", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void LoadDashboard()
    {
        var dashboardView = _serviceProvider.GetRequiredService<Views.DashboardView>();
        
        // Subscribe to Dashboard Drill-down Events
        if (dashboardView.DataContext is ViewModels.DashboardViewModel vm)
        {
            vm.RequestNavigation += (s, args) => 
            {
                // Ensure UI thread
                Dispatcher.Invoke(() => NavigateToSearchWithFilters(args));
            };
        }

        ContentArea.Content = dashboardView;
        HighlightButton(btnDashboard);
    }

    private void NavigateToSearchWithFilters(ViewModels.DashboardViewModel.SearchNavigationArgs args)
    {
        var searchView = _serviceProvider.GetRequiredService<Views.SearchAndFollowUpView>();
        if (searchView.DataContext is ViewModels.SearchAndFollowUpViewModel searchVm)
        {
            searchVm.ApplyDashboardFilters(args.Status, args.Engineer, args.OnlyOverdue, args.FromDate, args.ToDate, args.Entity, args.OnlyOutbound);
        }
        ContentArea.Content = searchView;
        HighlightButton(btnSearch);
    }

    private void LoadCommandCenter()
    {
        var aiChatView = _serviceProvider.GetRequiredService<Views.AiChatView>();
        ContentArea.Content = aiChatView;
        HighlightButton(btnCommandCenter);
    }

    private void BtnDashboard_Click(object sender, RoutedEventArgs e)
    {
        LoadDashboard();
    }

    private void BtnCommandCenter_Click(object sender, RoutedEventArgs e)
    {
        LoadCommandCenter();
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

    private void BtnEngineers_Click(object sender, RoutedEventArgs e)
    {
        var view = _serviceProvider.GetRequiredService<Views.EngineerManagementView>();
        ContentArea.Content = view;
        HighlightButton(btnEngineers);
    }

    private void BtnAuditLog_Click(object sender, RoutedEventArgs e)
    {
        var view = _serviceProvider.GetRequiredService<Views.AuditLogView>();
        var viewModel = _serviceProvider.GetRequiredService<ViewModels.AuditLogViewModel>();
        view.DataContext = viewModel;
        ContentArea.Content = view;
        HighlightButton(btnAuditLog);
    }

    private void BtnReporting_Click(object sender, RoutedEventArgs e)
    {
        // Double check permission
        if (_currentUser.Role != Domain.Enums.UserRole.Admin && _currentUser.Role != Domain.Enums.UserRole.OfficeManager)
        {
            MessageBox.Show("عذراً، التقارير متاحة للمسؤولين فقط", "صلاحيات غير كافية", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var view = _serviceProvider.GetRequiredService<Views.ReportingView>();
        var viewModel = _serviceProvider.GetRequiredService<ViewModels.ReportingViewModel>();
        view.DataContext = viewModel;
        ContentArea.Content = view;
        HighlightButton(btnReporting);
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

    private void BtnHelp_Click(object sender, RoutedEventArgs e)
    {
        var view = new Views.HelpView();
        ContentArea.Content = view;
        HighlightButton(btnHelp);
    }

    private void BtnImport_Click(object sender, RoutedEventArgs e)
    {
        // Only admins can access import
        if (_currentUser.Role != Domain.Enums.UserRole.Admin)
        {
            MessageBox.Show("عذراً، استيراد البيانات متاح للمسؤولين فقط", "صلاحيات غير كافية", 
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var view = _serviceProvider.GetRequiredService<Views.ImportView>();
        ContentArea.Content = view;
        HighlightButton(btnBackup); // Highlight backup since it's related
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
        btnCommandCenter.Background = System.Windows.Media.Brushes.Transparent;
        btnDashboard.Background = System.Windows.Media.Brushes.Transparent;
        btnInbound.Background = System.Windows.Media.Brushes.Transparent;
        btnOutbound.Background = System.Windows.Media.Brushes.Transparent;
        btnCalendar.Background = System.Windows.Media.Brushes.Transparent;
        btnSearch.Background = System.Windows.Media.Brushes.Transparent;
        btnUsers.Background = System.Windows.Media.Brushes.Transparent;
        btnEngineers.Background = System.Windows.Media.Brushes.Transparent;
        btnAuditLog.Background = System.Windows.Media.Brushes.Transparent;
        btnReporting.Background = System.Windows.Media.Brushes.Transparent;
        btnBackup.Background = System.Windows.Media.Brushes.Transparent;
        btnImport.Background = System.Windows.Media.Brushes.Transparent;
        btnHelp.Background = System.Windows.Media.Brushes.Transparent;
        
        if (selectedButton == null) return;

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

    private void OnSearchResultSelected(ViewModels.GlobalSearchResultItem item)
    {
        Dispatcher.Invoke(() =>
        {
            if (item.Type == ViewModels.SearchResultType.Inbound && item.OriginalObject is Inbound inbound)
            {
                var detailsVm = new ViewModels.InboundDetailsViewModel(_serviceProvider.GetRequiredService<IDbContextFactory<DCMS.Infrastructure.Data.DCMSDbContext>>(), 
                    _serviceProvider, _notificationService, _serviceProvider.GetRequiredService<Services.CurrentUserService>(), _currentUser, inbound);
                
                var detailsView = new Views.InboundDetailsView();
                detailsView.DataContext = detailsVm;
                detailsView.Owner = this;
                
                detailsVm.RequestClose += () => detailsView.Close();
                detailsView.ShowDialog();
                
                // Add to Recent Items
                _recentItemsVm.AddToRecent(inbound.Id.ToString(), inbound.Subject, Services.RecentItemType.Inbound);
            }
            else if (item.Type == ViewModels.SearchResultType.Outbound && item.OriginalObject is Outbound outbound)
            {
                 // Create View and ViewModel
                 var vm = new ViewModels.OutboundDetailsViewModel(
                     _serviceProvider.GetRequiredService<IDbContextFactory<DCMS.Infrastructure.Data.DCMSDbContext>>(),
                     _serviceProvider,
                     _serviceProvider.GetRequiredService<Services.CurrentUserService>(),
                     outbound);
                     
                 var view = new Views.OutboundDetailsView { DataContext = vm, Owner = this };
                 
                 vm.RequestClose += () => view.Close();
                 vm.RequestNavigationToInbound += (inboundId) => 
                 {
                     view.Close();
                     OpenInboundDetailsById(inboundId.ToString());
                 };
                 
                 view.ShowDialog();

                 // Add to Recent Items
                 _recentItemsVm.AddToRecent(outbound.Id.ToString(), outbound.Subject, Services.RecentItemType.Outbound);
            }
        });
    }

    private void OnRecentItemSelected(Services.RecentItem item)
    {
        Dispatcher.Invoke(() => 
        {
            if (item.Type == Services.RecentItemType.Inbound)
            {
                // We need to fetch the full object. For now we might need a method to get by ID.
                // Or we can just use the ID to open details if the DetailsViewModel supports loading by ID.
                // Currently InboundDetailsViewModel takes an Inbound object.
                // We should fetch it using EF.
                
                OpenInboundDetailsById(item.Id);
            }
            else if (item.Type == Services.RecentItemType.Outbound)
            {
                 // Outbound details are just a messagebox currently, implemented inline
                 // But we don't have the full object here.
                 // Ideally we should implement OpenOutboundDetailsById
            }
        });
    }

    private async void OpenInboundDetailsById(string idString)
    {
        try
        {
            if (!int.TryParse(idString, out int id)) return;

            using var scope = _serviceProvider.CreateScope();
            var contextFactory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<DCMS.Infrastructure.Data.DCMSDbContext>>();
            using var context = await contextFactory.CreateDbContextAsync();
            
            var inbound = await context.Inbounds
                .Include(i => i.Transfers).ThenInclude(t => t.Engineer)
                .Include(i => i.ResponsibleEngineers).ThenInclude(r => r.Engineer)
                .FirstOrDefaultAsync(i => i.Id == id);

            if (inbound != null)
            {
                var detailsVm = new ViewModels.InboundDetailsViewModel(_serviceProvider.GetRequiredService<IDbContextFactory<DCMS.Infrastructure.Data.DCMSDbContext>>(), 
                    _serviceProvider, _notificationService, _serviceProvider.GetRequiredService<Services.CurrentUserService>(), _currentUser, inbound);
                
                var detailsView = new Views.InboundDetailsView();
                detailsView.DataContext = detailsVm;
                detailsView.Owner = this;
                
                detailsVm.RequestClose += () => detailsView.Close();
                detailsView.ShowDialog();
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"خطأ في فتح التفاصيل: {ex.Message}", "خطأ", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OnIdleDetected(object? sender, EventArgs e)
    {
        Dispatcher.Invoke(() => 
        {
            // Stop services
            _notificationService.Stop();
            _idleDetector.Stop();

            // Logout
            var loginView = _serviceProvider.GetRequiredService<Views.LoginView>();
            loginView.Show();
            
            this.Close();
            MessageBox.Show("تم تسجيل الخروج تلقائياً بسبب عدم النشاط (5 دقائق).", "تنبيه أمني", MessageBoxButton.OK, MessageBoxImage.Information);
        });
    }

    protected override void OnClosed(EventArgs e)
    {
        // Unsubscribe from events to prevent memory leaks and crashes when Singleton ViewModels fire events for closed windows
        if (_globalSearchVm != null)
            _globalSearchVm.ResultSelected -= OnSearchResultSelected;
            
        if (_recentItemsVm != null)
            _recentItemsVm.ItemSelected -= OnRecentItemSelected;

        _notificationService.Stop();
        _idleDetector.Stop();
        _idleDetector.IdleDetected -= OnIdleDetected;
        base.OnClosed(e);
    }
}
