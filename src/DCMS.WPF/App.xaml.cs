using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.EntityFrameworkCore;
using DCMS.Infrastructure.Data;
using System.Windows;
using System.IO;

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
                    dbContext.Database.Migrate();
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"خطأ في تطبيق تحديثات قاعدة البيانات:\n{ex.Message}", 
                        "خطأ", MessageBoxButton.OK, MessageBoxImage.Warning);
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

        // Services
        services.AddSingleton<Services.CurrentUserService>();
        services.AddSingleton<DCMS.Application.Interfaces.ICurrentUserService>(sp => sp.GetRequiredService<Services.CurrentUserService>());
        services.AddSingleton<Services.NotificationService>();
        services.AddSingleton<Services.ExcelExportService>();
        services.AddSingleton<Services.BackupService>();
        services.AddSingleton<Services.AutoUpdateService>();
        services.AddSingleton<Services.NumberingService>();
        services.AddSingleton<Services.DatabaseExportService>();
        services.AddSingleton<Services.ExcelImportService>();
        services.AddSingleton<Services.ReportingService>();
        services.AddSingleton<Services.CodeLookupService>();
        services.AddSingleton<Services.IdleDetectorService>();
        services.AddSingleton<Services.RecentItemsService>();
        services.AddSingleton<ViewModels.GlobalSearchViewModel>();
        services.AddSingleton<ViewModels.RecentItemsViewModel>();
    }

    private async Task CheckForUpdatesAsync()
    {
        try
        {
            var updateService = new Services.AutoUpdateService();
            var updateInfo = await updateService.CheckForUpdatesAsync();

            if (updateInfo != null)
            {
                // Show mandatory update dialog
                var updateDialog = new Views.Dialogs.UpdateDialog(updateInfo);
                updateDialog.ShowDialog();
                // If we get here without shutdown, the user cancelled somehow
                // Force shutdown for mandatory updates
                Shutdown();
            }
        }
        catch (Exception ex)
        {
            // Log error but don't block app startup
            System.Diagnostics.Debug.WriteLine($"Update check failed: {ex.Message}");
        }
    }
}
