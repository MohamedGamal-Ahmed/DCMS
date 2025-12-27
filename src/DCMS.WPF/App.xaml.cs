using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.EntityFrameworkCore;
using DCMS.Infrastructure.Data;
using System.Windows;
using System.IO;
using DCMS.Infrastructure.Services;
using DCMS.WPF.Services;

namespace DCMS.WPF;

public partial class App : System.Windows.Application
{
    public IServiceProvider ServiceProvider { get; private set; } = null!;
    public IConfiguration Configuration { get; private set; } = null!;

    protected override async void OnStartup(StartupEventArgs e)
    {
        // Global Exception Handling
        DispatcherUnhandledException += (s, args) =>
        {
            MessageBox.Show($"Uncaught UI Exception: {args.Exception.Message}\n\n{args.Exception.StackTrace}", "Critical Error", MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };

        TaskScheduler.UnobservedTaskException += (s, args) =>
        {
            MessageBox.Show($"Uncaught Task Exception: {args.Exception.Message}\n\n{args.Exception.StackTrace}", "Critical Error", MessageBoxButton.OK, MessageBoxImage.Error);
            args.SetObserved();
        };

        AppDomain.CurrentDomain.UnhandledException += (s, args) =>
        {
            var ex = args.ExceptionObject as Exception;
            MessageBox.Show($"Fatal Error: {ex?.Message}\n\n{ex?.StackTrace}", "Fatal Error", MessageBoxButton.OK, MessageBoxImage.Error);
        };

        base.OnStartup(e);

        try
        {
            // Build configuration from Embedded Resource
            var assembly = System.Reflection.Assembly.GetExecutingAssembly();
            // Resource name is typically DefaultNamespace.FileName
            using var stream = assembly.GetManifestResourceStream("DCMS.WPF.appsettings.json");
            
            if (stream == null)
            {
                // Fallback for debugging or if resource name is different
                var builder = new ConfigurationBuilder()
                    .SetBasePath(AppDomain.CurrentDomain.BaseDirectory)
                    .AddJsonFile("appsettings.json", optional: true, reloadOnChange: true);
                Configuration = builder.Build();
            }
            else
            {
                var builder = new ConfigurationBuilder()
                    .AddJsonStream(stream);
                Configuration = builder.Build();
            }

            // Configure services
            var serviceCollection = new ServiceCollection();
            ConfigureServices(serviceCollection);

            ServiceProvider = serviceCollection.BuildServiceProvider();

            // Apply pending database migrations
            using (var scope = ServiceProvider.CreateScope())
            {
                var dbContext = scope.ServiceProvider.GetRequiredService<DCMSDbContext>();
                try
                {
                    // Try to connect and apply migrations
                    if (dbContext.Database.CanConnect())
                    {
                        dbContext.Database.Migrate();
                        System.Diagnostics.Debug.WriteLine("[MIGRATION] Database migrations applied successfully.");
                    }
                    else
                    {
                        System.Diagnostics.Debug.WriteLine("[MIGRATION] Cannot connect to database. Skipping migrations.");
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[MIGRATION ERROR] {ex.Message}");
                    // Don't show error to user - allow app to start anyway
                    // The app will show connection errors when trying to use features
                }
            }

            // Start Notification Service (Moved to MainWindow)
            // var notificationService = ServiceProvider.GetRequiredService<Services.NotificationService>();
            // notificationService.Start();

            // Check for updates (async)
            await CheckForUpdatesAsync();

            // Show login window
            var loginView = ServiceProvider.GetRequiredService<Views.LoginView>();
            loginView.Show();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"خطأ في بدء التطبيق:\n{ex.Message}\n\n{ex.StackTrace}", 
                "خطأ", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown();
        }
    }

    private void ConfigureServices(IServiceCollection services)
    {
        var connectionString = Configuration.GetConnectionString("DefaultConnection");
        
        // Register Interceptors as singleton
        services.AddSingleton<Infrastructure.Interceptors.AuditInterceptor>();
        services.AddSingleton<Infrastructure.Interceptors.NotificationInterceptor>();
        
        // Add DbContext Factory for thread-safe usage in new ViewModels
        services.AddDbContextFactory<DCMSDbContext>((serviceProvider, options) =>
        {
            var auditInterceptor = serviceProvider.GetRequiredService<Infrastructure.Interceptors.AuditInterceptor>();
            var notificationInterceptor = serviceProvider.GetRequiredService<Infrastructure.Interceptors.NotificationInterceptor>();
            options.UseNpgsql(connectionString)
                   .AddInterceptors(auditInterceptor, notificationInterceptor);
        });
        
        // Also add scoped DbContext for backward compatibility with existing ViewModels
        services.AddDbContext<DCMSDbContext>((serviceProvider, options) =>
        {
            var auditInterceptor = serviceProvider.GetRequiredService<Infrastructure.Interceptors.AuditInterceptor>();
            var notificationInterceptor = serviceProvider.GetRequiredService<Infrastructure.Interceptors.NotificationInterceptor>();
            options.UseNpgsql(connectionString)
                   .AddInterceptors(auditInterceptor, notificationInterceptor);
        });

        // Add configuration
        services.AddSingleton(Configuration);

        // Add windows and view models
        services.AddTransient<MainWindow>();
        services.AddTransient<Views.LoginView>();
        services.AddTransient<ViewModels.LoginViewModel>();
        services.AddTransient<Views.DashboardView>();
        services.AddTransient<ViewModels.DashboardViewModel>();
        services.AddTransient<Views.InboundTypeSelectorView>();
        services.AddTransient<ViewModels.InboundTypeSelectorViewModel>();
        services.AddTransient<Views.PostaInboundView>();
        services.AddTransient<ViewModels.PostaInboundViewModel>();
        services.AddTransient<Views.EmailInboundView>();
        services.AddTransient<ViewModels.EmailInboundViewModel>();
        services.AddTransient<Views.RequestInboundView>();
        services.AddTransient<ViewModels.RequestInboundViewModel>();
        services.AddTransient<Views.MissionInboundView>();
        services.AddTransient<ViewModels.MissionInboundViewModel>();
        services.AddTransient<Views.ContractInboundView>();
        services.AddTransient<ViewModels.ContractInboundViewModel>();
        services.AddTransient<Views.PostaOutboundView>();
        services.AddTransient<ViewModels.PostaOutboundViewModel>();
        services.AddTransient<Views.MeetingAgendaView>();
        services.AddTransient<ViewModels.MeetingAgendaViewModel>();
        services.AddTransient<Views.AddMeetingDialog>();
        services.AddTransient<ViewModels.AddMeetingDialogViewModel>();
        services.AddTransient<Views.SearchAndFollowUpView>();
        services.AddTransient<ViewModels.SearchAndFollowUpViewModel>();
        services.AddTransient<Views.UserManagementView>();
        services.AddTransient<ViewModels.UserManagementViewModel>();
        services.AddTransient<Views.AuditLogView>();
        services.AddTransient<Views.AuditLogView>();
        services.AddTransient<ViewModels.AuditLogViewModel>();
        services.AddTransient<Views.BackupView>();
        services.AddTransient<ViewModels.BackupViewModel>();
        services.AddTransient<Views.ImportView>();
        services.AddTransient<ViewModels.ImportViewModel>();
        services.AddTransient<Views.ReportingView>();
        services.AddTransient<ViewModels.ReportingViewModel>();
        services.AddTransient<ViewModels.CodesManagerViewModel>();
        services.AddTransient<ViewModels.ExecutiveAnalysisViewModel>();

        // Services
        services.AddSingleton<Services.CurrentUserService>();
        services.AddSingleton<DCMS.Application.Interfaces.ICurrentUserService>(sp => sp.GetRequiredService<Services.CurrentUserService>());
        services.AddSingleton<Services.NotificationService>();
        services.AddSingleton<Services.ExcelExportService>();
        services.AddSingleton<Services.BackupService>();
        services.AddSingleton<DCMS.WPF.Services.UpdateService>();
        services.AddSingleton<DCMS.Infrastructure.Services.NumberingService>();
        services.AddSingleton<DCMS.WPF.Services.DatabaseExportService>();
        services.AddSingleton<Services.ExcelImportService>();
        services.AddSingleton<Services.ReportingService>();
        services.AddSingleton<Services.CodeLookupService>();
        services.AddSingleton<Services.IdleDetectorService>();
        services.AddSingleton<Services.RecentItemsService>();
        services.AddSingleton<Services.AiRoiReportService>(); // Added
        services.AddSingleton<ViewModels.RecentItemsViewModel>();
        services.AddSingleton<ViewModels.GlobalSearchViewModel>();

        // AI Services
        services.AddSingleton<DCMS.Application.Interfaces.ICorrespondenceService, DCMS.Infrastructure.Services.CorrespondenceService>();
        services.AddSingleton<DCMS.Application.Interfaces.IMeetingService, DCMS.Infrastructure.Services.MeetingService>();
        services.AddSingleton<DCMS.Application.Interfaces.IAiService, DCMS.Infrastructure.Services.AiChatService>();
        services.AddTransient<ViewModels.AiChatViewModel>();
    }

    private async Task CheckForUpdatesAsync()
    {
        try
        {
            // Use local instance or resolve from DI if possible, but here we can just new it up or resolve
            // Since we built ServiceProvider, let's try to get it.
            var updateService = ServiceProvider.GetService<Services.UpdateService>();
            if (updateService == null) return;
            
            var updateInfo = await updateService.CheckForUpdatesAsync();

            if (updateInfo.IsUpdateAvailable)
            {
                var result = MessageBox.Show(
                    $"تحديث جديد متاح: {updateInfo.LatestVersion}\n\nهل تريد الذهاب لصفحة التحميل؟", 
                    "تحديث جديد", 
                    MessageBoxButton.YesNo, 
                    MessageBoxImage.Information);

                if (result == MessageBoxResult.Yes)
                {
                    try
                    {
                        var psi = new System.Diagnostics.ProcessStartInfo
                        {
                            FileName = updateInfo.DownloadUrl,
                            UseShellExecute = true
                        };
                        System.Diagnostics.Process.Start(psi);
                    }
                    catch { }
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Update check failed: {ex.Message}");
        }
    }
}
