using System.Windows.Threading;
using DCMS.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using DCMS.Domain.Entities;
using DCMS.Domain.Enums;

namespace DCMS.WPF.Services;

public class NotificationService
{
    private readonly IServiceProvider _serviceProvider;
    private readonly DispatcherTimer _timer;

    public NotificationService(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
        _timer = new DispatcherTimer();
        _timer.Interval = TimeSpan.FromMinutes(1);
        _timer.Tick += CheckForReminders;
    }

    public void Start()
    {
        _timer.Start();
    }

    public void Stop()
    {
        _timer.Stop();
    }

    public event EventHandler? NotificationAdded;

    public async Task AddNotification(string message, string? relatedRecordId = null, NotificationType type = NotificationType.Info)
    {
        try
        {
            using (var scope = _serviceProvider.CreateScope())
            {
                var context = scope.ServiceProvider.GetRequiredService<DCMSDbContext>();
                
                // For now, we'll assign to the first admin user or current user if we had auth context.
                // Since we don't have a robust auth context passed here, let's assume User ID 1 for MVP or fetch all users.
                // The requirement says "notify users", so maybe we notify all active users?
                
                var users = await context.Users.Where(u => u.IsActive).ToListAsync();
                
                foreach (var user in users)
                {
                    var notification = new Notification
                    {
                        UserId = user.Id,
                        Message = message,
                        RelatedRecordId = relatedRecordId,
                        Type = type,
                        IsRead = false,
                        CreatedAt = DateTime.UtcNow
                    };
                    context.Notifications.Add(notification);
                }
                
                await context.SaveChangesAsync();
            }
            
            // Trigger event to update UI
            NotificationAdded?.Invoke(this, EventArgs.Empty);
            
            // Show toast for immediate feedback
            ShowNotification("تنبيه جديد", message);
        }
        catch (Exception ex)
        {
            // Log error
            System.Diagnostics.Debug.WriteLine($"Error adding notification: {ex.Message}");
        }
    }

    public async Task<List<Notification>> GetUnreadNotifications(int userId)
    {
        using (var scope = _serviceProvider.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<DCMSDbContext>();
            return await context.Notifications
                .Where(n => n.UserId == userId && !n.IsRead)
                .OrderByDescending(n => n.CreatedAt)
                .Take(10)
                .ToListAsync();
        }
    }

    public async Task MarkAsRead(int notificationId)
    {
        using (var scope = _serviceProvider.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<DCMSDbContext>();
            var notification = await context.Notifications.FindAsync(notificationId);
            if (notification != null)
            {
                notification.IsRead = true;
                await context.SaveChangesAsync();
                NotificationAdded?.Invoke(this, EventArgs.Empty); // Refresh UI
            }
        }
    }

    public async Task MarkAllAsRead(int userId)
    {
        try
        {
            using (var scope = _serviceProvider.CreateScope())
            {
                var context = scope.ServiceProvider.GetRequiredService<DCMSDbContext>();
                
                // Directly update database without fetching entities
                await context.Notifications
                    .Where(n => n.UserId == userId && !n.IsRead)
                    .ExecuteUpdateAsync(s => s.SetProperty(n => n.IsRead, true));

                // Always trigger UI refresh
                NotificationAdded?.Invoke(this, EventArgs.Empty);
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error marking all as read: {ex.Message}");
            throw; // Re-throw to be caught by UI
        }
    }

    private async void CheckForReminders(object? sender, EventArgs e)
    {
        try
        {
            using (var scope = _serviceProvider.CreateScope())
            {
                var context = scope.ServiceProvider.GetRequiredService<DCMSDbContext>();
                var now = DateTime.UtcNow;
                var threshold = now.AddMinutes(30); // Check meetings starting in the next 30 mins

                var upcomingMeetings = await context.Meetings
                    .Where(m => !m.IsNotificationSent && 
                                m.ReminderMinutesBefore.HasValue &&
                                m.StartDateTime > now && 
                                m.StartDateTime <= threshold)
                    .ToListAsync();

                foreach (var meeting in upcomingMeetings)
                {
                    // Check if it's time to notify (Start - Reminder <= Now)
                    if (meeting.ReminderMinutesBefore.HasValue)
                    {
                        var reminderTime = meeting.StartDateTime.AddMinutes(-meeting.ReminderMinutesBefore.Value);
                        if (now >= reminderTime)
                        {
                            ShowNotification(meeting.Title, $"الاجتماع يبدأ الساعة {meeting.StartDateTime.ToLocalTime():HH:mm}");
                            meeting.IsNotificationSent = true;
                            
                            // Also add to DB history
                            // We can't await inside void, so we fire and forget or use a separate method
                            // For safety in this timer loop, we just modify the entity and save at end.
                            // If we want to persist a notification record:
                            var users = await context.Users.Where(u => u.IsActive).ToListAsync();
                            foreach (var user in users)
                            {
                                context.Notifications.Add(new Notification
                                {
                                    UserId = user.Id,
                                    Message = $"تذكير: اجتماع '{meeting.Title}' يبدأ الساعة {meeting.StartDateTime.ToLocalTime():HH:mm}",
                                    Type = NotificationType.Alert,
                                    CreatedAt = DateTime.UtcNow
                                });
                            }
                        }
                    }
                }

                if (upcomingMeetings.Any())
                {
                    await context.SaveChangesAsync();
                    NotificationAdded?.Invoke(this, EventArgs.Empty);
                }
            }
        }
        catch
        {
            // Log error (silently fail to not crash app)
        }
    }

    private void ShowNotification(string title, string message)
    {
        // Using Windows Toast Notifications (requires Microsoft.Toolkit.Uwp.Notifications nuget)
        // Or fallback to MessageBox for simplicity if package not present.
        // For this environment, let's try a simple approach or just a console/debug output if UI is tricky.
        // But user asked for notifications.
        
        // Simple fallback:
        System.Windows.Application.Current.Dispatcher.Invoke(() =>
        {
            // In a real app, use a Toast library. Here, maybe a non-blocking popup or just a sound?
            // Let's use a custom Toast window or just MessageBox for MVP.
            // MessageBox blocks thread, which is bad for a timer.
            // Ideally we'd have a ToastService.
            // For now, let's assume we can use a simple custom window or just print to debug.
            // But to satisfy the user, let's try to show a small window in the corner.
            
            var toast = new System.Windows.Window
            {
                Title = "تنبيه",
                Content = new System.Windows.Controls.Border 
                { 
                    Background = System.Windows.Media.Brushes.White,
                    BorderBrush = System.Windows.Media.Brushes.Orange,
                    BorderThickness = new System.Windows.Thickness(1),
                    Padding = new System.Windows.Thickness(10),
                    Child = new System.Windows.Controls.StackPanel
                    {
                        Children = 
                        {
                            new System.Windows.Controls.TextBlock { Text = title, FontWeight = System.Windows.FontWeights.Bold, FontSize = 14, Margin = new System.Windows.Thickness(0,0,0,5) },
                            new System.Windows.Controls.TextBlock { Text = message, FontSize = 12, TextWrapping = System.Windows.TextWrapping.Wrap }
                        }
                    }
                },
                Width = 300,
                Height = 100,
                WindowStyle = System.Windows.WindowStyle.None,
                ResizeMode = System.Windows.ResizeMode.NoResize,
                Topmost = true,
                ShowInTaskbar = false,
                Left = System.Windows.SystemParameters.PrimaryScreenWidth - 320,
                Top = System.Windows.SystemParameters.PrimaryScreenHeight - 140
            };
            toast.Show();
            
            // Close after 5 seconds
            var closeTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            closeTimer.Tick += (s, args) => { toast.Close(); closeTimer.Stop(); };
            closeTimer.Start();
        });
    }
}
