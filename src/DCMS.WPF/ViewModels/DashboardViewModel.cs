using System.Collections.ObjectModel;
using DCMS.Domain.Enums;
using DCMS.Infrastructure.Data;
using LiveCharts;
using LiveCharts.Wpf;
using Microsoft.EntityFrameworkCore;
using System.Windows.Input;
using DCMS.WPF.Services;
using DCMS.Domain.Entities;
using Microsoft.Win32;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace DCMS.WPF.ViewModels;

public class DashboardViewModel : ViewModelBase
{
    private readonly IDbContextFactory<DCMSDbContext> _contextFactory;
    private readonly Services.ReportingService _reportingService;
    private readonly Services.AiRoiReportService _aiRoiReportService;

    private int _totalInboundToday;
    private int _totalInboundMonth;
    private int _totalOutboundToday;
    private int _totalOutboundMonth;
    private int _ongoingTasks;
    private int _closedTasks;
    private int _overdueTasks;
    private int _upcomingMeetings;
    private double _responseRate;
    private double _averageResponseTime;
    
    // AI Analytics
    private double _aiHoursSaved;
    private int _aiTotalTokens;
    private double _aiSuccessRate;
    private string _aiInsights = string.Empty;

    public event EventHandler<SearchNavigationArgs>? RequestNavigation;

    public class SearchNavigationArgs : EventArgs
    {
        public CorrespondenceStatus? Status { get; set; }
        public string? Engineer { get; set; }
        public bool OnlyOverdue { get; set; }
    }

    public ExecutiveAnalysisViewModel ExecutiveAnalysisViewModel { get; }

    public DashboardViewModel(
        IDbContextFactory<DCMSDbContext> contextFactory,
        Services.ReportingService reportingService,
        ExecutiveAnalysisViewModel executiveAnalysisViewModel,
        Services.AiRoiReportService aiRoiReportService) // Inject
    {
        _contextFactory = contextFactory;
        _reportingService = reportingService;
        _aiRoiReportService = aiRoiReportService;
        ExecutiveAnalysisViewModel = executiveAnalysisViewModel;
        
        InboundOutboundSeries = new SeriesCollection();
        InboundOutboundLabels = Array.Empty<string>();
        StatusSeries = new SeriesCollection();
        WorkloadSeries = new SeriesCollection();
        EngineerLabels = Array.Empty<string>();
        TaskAgingSeries = new SeriesCollection();
        AgingLabels = Array.Empty<string>();
        
        // AI Analytics
        AiTaskBreakdownSeries = new SeriesCollection();
        AiUsageTrendSeries = new SeriesCollection();
        AiUsageTrendLabels = Array.Empty<string>();
        AiPerformanceComparisonSeries = new SeriesCollection();
        AiPerformanceLabels = Array.Empty<string>();

        YFormatter = value => value.ToString("N0");

        DataClickCommand = new RelayCommand(OnChartPointClick);
        ExportRoiReportCommand = new RelayCommand(async _ => await ExecuteExportRoiReport());
        RefreshCommand = new RelayCommand(async _ => await ExecuteRefresh());
        
        // Initial load
        _ = LoadDashboardData();
    }

    public int TotalInboundToday { get => _totalInboundToday; set => SetProperty(ref _totalInboundToday, value); }
    public int TotalInboundMonth { get => _totalInboundMonth; set => SetProperty(ref _totalInboundMonth, value); }
    public int TotalOutboundToday { get => _totalOutboundToday; set => SetProperty(ref _totalOutboundToday, value); }
    public int TotalOutboundMonth { get => _totalOutboundMonth; set => SetProperty(ref _totalOutboundMonth, value); }
    public int OngoingTasks { get => _ongoingTasks; set => SetProperty(ref _ongoingTasks, value); }
    public int ClosedTasks { get => _closedTasks; set => SetProperty(ref _closedTasks, value); }
    public int OverdueTasks { get => _overdueTasks; set => SetProperty(ref _overdueTasks, value); }
    public int UpcomingMeetings { get => _upcomingMeetings; set => SetProperty(ref _upcomingMeetings, value); }
    public double ResponseRate { get => _responseRate; set => SetProperty(ref _responseRate, value); }
    public double AverageResponseTime { get => _averageResponseTime; set => SetProperty(ref _averageResponseTime, value); }

    public SeriesCollection InboundOutboundSeries { get; set; }
    public string[] InboundOutboundLabels { get; set; }
    public Func<double, string> YFormatter { get; set; }

    public SeriesCollection StatusSeries { get; set; }

    public SeriesCollection WorkloadSeries { get; set; }
    public string[] EngineerLabels { get; set; }

    public SeriesCollection TaskAgingSeries { get; set; }
    public string[] AgingLabels { get; set; }

    // AI Analytics
    public double AiHoursSaved { get => _aiHoursSaved; set { if (SetProperty(ref _aiHoursSaved, value)) OnPropertyChanged(nameof(FteImpact)); } }
    public int AiTotalTokens { get => _aiTotalTokens; set => SetProperty(ref _aiTotalTokens, value); }
    public double AiSuccessRate { get => _aiSuccessRate; set => SetProperty(ref _aiSuccessRate, value); }
    public string AiInsights { get => _aiInsights; set => SetProperty(ref _aiInsights, value); }
    public double FteImpact => AiHoursSaved / 176.0; // Monthly baseline

    public SeriesCollection AiTaskBreakdownSeries { get; set; }
    public SeriesCollection AiUsageTrendSeries { get; set; }
    public string[] AiUsageTrendLabels { get; set; }
    public SeriesCollection AiPerformanceComparisonSeries { get; set; }
    public string[] AiPerformanceLabels { get; set; }
    
    public ICommand DataClickCommand { get; }
    public ICommand ExportRoiReportCommand { get; }
    public ICommand RefreshCommand { get; }

    private async Task ExecuteRefresh()
    {
        await LoadDashboardData();
    }

    private void OnChartPointClick(object? p)
    {
        if (p is ChartPoint point)
        {
            // Handle Status Chart Click
            if (point.SeriesView is PieSeries pieSeries)
            {
                var statusTitle = pieSeries.Title;
                var status = GetStatusFromArabicName(statusTitle);
                RequestNavigation?.Invoke(this, new SearchNavigationArgs { Status = status });
            }
            else if (point.SeriesView is ColumnSeries colSeries && WorkloadSeries.Contains(colSeries))
            {
                // This is trickier because X-Axis is labels, not series title.
                // For ColumnSeries in Cartesian, the point.X is the index in Labels array.
                // But here we have 2 series (Open, Closed) sharing X-axis labels.
                
                int engineerIndex = (int)point.X;
                if (engineerIndex >= 0 && engineerIndex < EngineerLabels.Length)
                {
                    var engineerName = EngineerLabels[engineerIndex];
                    RequestNavigation?.Invoke(this, new SearchNavigationArgs { Engineer = engineerName });
                }
            }
        }
    }

    private CorrespondenceStatus? GetStatusFromArabicName(string arabicName)
    {
        return arabicName switch
        {
            "جديد" => CorrespondenceStatus.New,
            "جاري" => CorrespondenceStatus.InProgress,
            "مكتمل" => CorrespondenceStatus.Completed,
            "مغلق" => CorrespondenceStatus.Closed,
            _ => null
        };
    }

    private async Task LoadDashboardData()
    {
        try 
        {
            using var context = await _contextFactory.CreateDbContextAsync();
            var now = DateTime.UtcNow;
            var today = now.Date;
            var startOfMonth = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);

            // Isolate AI Analytics loading to ensure it works even if regular KPIs have issues
            try 
            {
                await LoadAiAnalyticsData(context, now);
            }
            catch (Exception aiEx)
            {
                System.Diagnostics.Debug.WriteLine($"AI Analytics Load Error: {aiEx.Message}");
            }

            // KPIs
            TotalInboundToday = await context.Inbounds.CountAsync(i => i.InboundDate >= today);
            TotalInboundMonth = await context.Inbounds.CountAsync(i => i.InboundDate >= startOfMonth);
            TotalOutboundToday = await context.Outbounds.CountAsync(o => o.OutboundDate >= today);
            TotalOutboundMonth = await context.Outbounds.CountAsync(o => o.OutboundDate >= startOfMonth);
            
            OngoingTasks = await context.Inbounds.CountAsync(i => i.Status == CorrespondenceStatus.New || i.Status == CorrespondenceStatus.InProgress);
            ClosedTasks = await context.Inbounds.CountAsync(i => i.Status == CorrespondenceStatus.Completed || i.Status == CorrespondenceStatus.Closed);
            
            // Overdue tasks (older than 7 days and still open)
            var sevenDaysAgo = now.AddDays(-7);
            OverdueTasks = await context.Inbounds.CountAsync(i => 
                i.InboundDate < sevenDaysAgo && 
                (i.Status == CorrespondenceStatus.New || i.Status == CorrespondenceStatus.InProgress));
            
            // Upcoming meetings (next 7 days)
            var sevenDaysLater = now.AddDays(7);
            UpcomingMeetings = await context.Meetings.CountAsync(m => 
                m.StartDateTime >= now && m.StartDateTime <= sevenDaysLater);
            
            // Response rate (closed tasks / total tasks)
            var totalTasks = await context.Inbounds.CountAsync();
            ResponseRate = totalTasks > 0 ? (double)ClosedTasks / totalTasks * 100 : 0;

            // Average Response Time (Days) - for completed/closed items
            // We calculate avg of (UpdatedAt - InboundDate) for Closed/Completed items
            // Note: TransferDate might be better start time, but InboundDate is safer as TransferDate is nullable
            var completedItems = await context.Inbounds
                .Where(i => i.Status == CorrespondenceStatus.Completed || i.Status == CorrespondenceStatus.Closed)
                .Select(i => new { i.InboundDate, i.UpdatedAt })
                .ToListAsync();

            if (completedItems.Any())
            {
                var totalDays = completedItems.Sum(i => (i.UpdatedAt - i.InboundDate).TotalDays);
                AverageResponseTime = totalDays / completedItems.Count;
            }
            else
            {
                AverageResponseTime = 0;
            }

            // Charts: Inbound vs Outbound (Last 6 Months)
            var last6Months = Enumerable.Range(0, 6).Select(i => now.AddMonths(-i)).OrderBy(d => d).ToList();
            var inboundValues = new ChartValues<int>();
            var outboundValues = new ChartValues<int>();
            var labels = new List<string>();

            foreach (var date in last6Months)
            {
                var start = new DateTime(date.Year, date.Month, 1, 0, 0, 0, DateTimeKind.Utc);
                var end = start.AddMonths(1).AddTicks(-1);
                
                inboundValues.Add(await context.Inbounds.CountAsync(i => i.InboundDate >= start && i.InboundDate <= end));
                outboundValues.Add(await context.Outbounds.CountAsync(o => o.OutboundDate >= start && o.OutboundDate <= end));
                labels.Add(date.ToString("MMM"));
            }

            InboundOutboundSeries.Clear();
            InboundOutboundSeries.Add(new ColumnSeries { Title = "وارد", Values = inboundValues });
            InboundOutboundSeries.Add(new ColumnSeries { Title = "صادر", Values = outboundValues });
            InboundOutboundLabels = labels.ToArray();
            OnPropertyChanged(nameof(InboundOutboundLabels));

            // Pie Chart: Status Distribution
            var statusGroups = await context.Inbounds
                .GroupBy(i => i.Status)
                .Select(g => new { Status = g.Key, Count = g.Count() })
                .ToListAsync();

            StatusSeries.Clear();
            foreach (var item in statusGroups)
            {
                StatusSeries.Add(new PieSeries
                {
                    Title = GetStatusArabicName(item.Status),
                    Values = new ChartValues<int> { item.Count },
                    DataLabels = true
                });
            }

            // Workload: Engineers - Only show the 5 main responsible engineers
            // Engineer names mapping (English and Arabic variants)
            var engineerMapping = new Dictionary<string, List<string>>
            {
                { "Eng. Nada", new List<string> { "Eng. Nada", "ندي", "نادي" } },
                { "Eng. Azza", new List<string> { "Eng. Azza", "عزة" } },
                { "Eng. Karam", new List<string> { "Eng. Karam", "احمد كرم", "كرم" } },
                { "Eng. Hadeer", new List<string> { "Eng. Hadeer", "هدير" } },
                { "Eng. Engy", new List<string> { "Eng. Engy", "انجي", "إنجي" } }
            };

            var engineers = await context.Engineers
                .Where(e => engineerMapping.Keys.Contains(e.FullName))
                .OrderBy(e => e.FullName)
                .ToListAsync();
            
            System.Diagnostics.Debug.WriteLine($"Found {engineers.Count} main engineers");

            var openValues = new ChartValues<int>();
            var closedValues = new ChartValues<int>();
            var engLabels = new List<string>();

            foreach (var engineer in engineers)
            {
                // Get all name variants for this engineer
                var nameVariants = engineerMapping[engineer.FullName];
                
                // Count Open tasks (New + InProgress) - by junction table
                var openTasksByJunction = await context.InboundResponsibleEngineers
                    .Include(ire => ire.Inbound)
                    .CountAsync(ire => ire.EngineerId == engineer.Id && 
                        (ire.Inbound.Status == CorrespondenceStatus.New || ire.Inbound.Status == CorrespondenceStatus.InProgress));
                
                // Count Open tasks (New + InProgress) - by ResponsibleEngineer field
                var openTasksByField = await context.Inbounds
                    .CountAsync(i => i.ResponsibleEngineer != null && nameVariants.Contains(i.ResponsibleEngineer) && 
                        (i.Status == CorrespondenceStatus.New || i.Status == CorrespondenceStatus.InProgress));
                
                var openTasks = openTasksByJunction + openTasksByField;
                
                // Count Closed tasks (Completed + Closed) - by junction table
                var closedTasksByJunction = await context.InboundResponsibleEngineers
                    .Include(ire => ire.Inbound)
                    .CountAsync(ire => ire.EngineerId == engineer.Id && 
                        (ire.Inbound.Status == CorrespondenceStatus.Completed || ire.Inbound.Status == CorrespondenceStatus.Closed));
                
                // Count Closed tasks (Completed + Closed) - by ResponsibleEngineer field
                var closedTasksByField = await context.Inbounds
                    .CountAsync(i => i.ResponsibleEngineer != null && nameVariants.Contains(i.ResponsibleEngineer) && 
                        (i.Status == CorrespondenceStatus.Completed || i.Status == CorrespondenceStatus.Closed));
                
                var closedTasks = closedTasksByJunction + closedTasksByField;
                
                System.Diagnostics.Debug.WriteLine($"Engineer: {engineer.FullName}, Open: {openTasks} (Junction: {openTasksByJunction}, Field: {openTasksByField}), Closed: {closedTasks} (Junction: {closedTasksByJunction}, Field: {closedTasksByField})");

                engLabels.Add(engineer.FullName);
                openValues.Add(openTasks);
                closedValues.Add(closedTasks);
            }

            System.Diagnostics.Debug.WriteLine($"Total labels: {engLabels.Count}");
            
            WorkloadSeries.Clear();
            WorkloadSeries.Add(new ColumnSeries { Title = "مفتوحة", Values = openValues });
            WorkloadSeries.Add(new ColumnSeries { Title = "مغلقة", Values = closedValues });
            EngineerLabels = engLabels.ToArray();
            OnPropertyChanged(nameof(EngineerLabels));
            OnPropertyChanged(nameof(WorkloadSeries));
            
            System.Diagnostics.Debug.WriteLine($"Workload chart updated with {WorkloadSeries.Count} series");

            // Task Aging Chart (0-3, 4-7, >7 days)
            var openTasksList = await context.Inbounds
                .Where(i => i.Status == CorrespondenceStatus.New || i.Status == CorrespondenceStatus.InProgress)
                .Select(i => i.InboundDate)
                .ToListAsync();

            var normalCount = 0; // 0-3 days
            var warningCount = 0; // 4-7 days
            var criticalCount = 0; // > 7 days

            foreach (var date in openTasksList)
            {
                var age = (now - date).TotalDays;
                if (age <= 3) normalCount++;
                else if (age <= 7) warningCount++;
                else criticalCount++;
            }

            TaskAgingSeries.Clear();
            TaskAgingSeries.Add(new ColumnSeries 
            { 
                Title = "طبيعي (0-3 أيام)", 
                Values = new ChartValues<int> { normalCount },
                Fill = System.Windows.Media.Brushes.Green
            });
            TaskAgingSeries.Add(new ColumnSeries 
            { 
                Title = "متوسط (4-7 أيام)", 
                Values = new ChartValues<int> { warningCount },
                Fill = System.Windows.Media.Brushes.Orange
            });
            TaskAgingSeries.Add(new ColumnSeries 
            { 
                Title = "متأخر (> 7 أيام)", 
                Values = new ChartValues<int> { criticalCount },
                Fill = System.Windows.Media.Brushes.Red
            });
            
            AgingLabels = new[] { "توزيع الأعمار" }; // Just one X-axis group
            OnPropertyChanged(nameof(AgingLabels));
            OnPropertyChanged(nameof(TaskAgingSeries));

            // Elite AI Analytics - Already called above for isolation
            // await LoadAiAnalyticsData(context, now);
        }
        catch (Exception ex)
        {
            // Handle error
            System.Diagnostics.Debug.WriteLine($"Dashboard Load Error: {ex.Message}");
            System.Diagnostics.Debug.WriteLine($"Stack Trace: {ex.StackTrace}");
        }
    }

    private async Task LoadAiAnalyticsData(DCMSDbContext context, DateTime now)
    {
        var logs = await context.AiRequestLogs.ToListAsync();
        if (!logs.Any()) return;

        // KPI Calculations
        AiHoursSaved = logs.Sum(l => l.SecondsSaved) / 3600.0;
        AiTotalTokens = logs.Sum(l => l.PromptTokens + l.CompletionTokens);
        AiSuccessRate = (double)logs.Count(l => l.IsSuccess) / logs.Count * 100;

        // 1. Task Breakdown (Pie Chart)
        AiTaskBreakdownSeries.Clear();
        var toolGroups = logs
            .Where(l => l.ActionExecuted != "None" && l.ActionExecuted != null)
            .SelectMany(l => l.ActionExecuted!.Split(", "))
            .GroupBy(a => a)
            .OrderByDescending(g => g.Count());

        foreach (var group in toolGroups)
        {
            AiTaskBreakdownSeries.Add(new PieSeries
            {
                Title = GetToolArabicName(group.Key),
                Values = new ChartValues<int> { group.Count() },
                DataLabels = true
            });
        }

        // 2. Usage Trend (Last 30 Days)
        AiUsageTrendSeries.Clear();
        var usageValues = new ChartValues<int>();
        var trendLabels = new List<string>();
        for (int i = 29; i >= 0; i--)
        {
            var date = now.AddDays(-i).Date;
            var startOfDate = new DateTime(date.Year, date.Month, date.Day, 0, 0, 0, DateTimeKind.Utc);
            var endOfDate = startOfDate.AddDays(1).AddTicks(-1);
            
            usageValues.Add(logs.Count(l => l.CreatedAt >= startOfDate && l.CreatedAt <= endOfDate));
            if (i % 5 == 0) trendLabels.Add(date.ToString("MM/dd"));
            else trendLabels.Add("");
        }
        AiUsageTrendSeries.Add(new LineSeries { Title = "عدد التفاعلات", Values = usageValues });
        AiUsageTrendLabels = trendLabels.ToArray();
        OnPropertyChanged(nameof(AiUsageTrendLabels));

        // 3. Performance Comparison (Before vs After)
        // Average manual time (baseline) vs AI response time
        // We'll show a comparison of "Time to Outcome"
        AiPerformanceComparisonSeries.Clear();
        AiPerformanceLabels = new[] { "متوسط وقت الوصول للمعلومة (ثواني)" };
        
        AiPerformanceComparisonSeries.Add(new RowSeries 
        { 
            Title = "البحث اليدوي (تقديري)", 
            Values = new ChartValues<double> { 300 }, // 5 minutes
            Fill = System.Windows.Media.Brushes.Gray
        });
        AiPerformanceComparisonSeries.Add(new RowSeries 
        { 
            Title = "البحث بالذكاء الاصطناعي", 
            Values = new ChartValues<double> { 5 }, // 5 seconds average
            Fill = System.Windows.Media.Brushes.Teal
        });
        OnPropertyChanged(nameof(AiPerformanceLabels));

        // Insights Narrative
        AiInsights = $"لقد وفر النظام ذكاءً اصطناعياً قام بتوفير {AiHoursSaved:F1} ساعة عمل. محرك البحث الذكي عالج {logs.Count} طلب بنسبة نجاح {AiSuccessRate:F0}%.";
    }

    private string GetToolArabicName(string toolName)
    {
        return toolName switch
        {
            "SearchCorrespondences" => "بحث مراسلات",
            "SearchMeetings" => "بحث اجتماعات",
            "GetCorrespondenceDetails" => "تلخيص مراسلة",
            "GetMeetingDetails" => "تلخيص اجتماع",
            "CategorizeCorrespondence" => "تصنيف آلي",
            _ => toolName
        };
    }

    private string GetStatusArabicName(CorrespondenceStatus status)
    {
        return status switch
        {
            CorrespondenceStatus.New => "جديد",
            CorrespondenceStatus.InProgress => "جاري",
            CorrespondenceStatus.Completed => "مكتمل",
            CorrespondenceStatus.Closed => "مغلق",
            _ => status.ToString()
        };
    }

    private async Task ExecuteExportRoiReport()
    {
        try
        {
            var saveFileDialog = new SaveFileDialog
            {
                Filter = "PDF Files (*.pdf)|*.pdf",
                FileName = $"DCMS_AI_ROI_Report_{DateTime.Now:yyyyMMdd}.pdf",
                Title = "تصدير تقرير الإنجاز"
            };

            if (saveFileDialog.ShowDialog() == true)
            {
                using var context = await _contextFactory.CreateDbContextAsync();
                var now = DateTime.UtcNow;
                var monthStart = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
                
                var logs = await context.AiRequestLogs
                    .Where(l => l.CreatedAt >= monthStart)
                    .ToListAsync();

                var toolUsage = logs
                    .Where(l => l.ActionExecuted != "None" && l.ActionExecuted != null)
                    .SelectMany(l => l.ActionExecuted!.Split(", "))
                    .GroupBy(a => a)
                    .Select(g => new ToolUsageStats
                    {
                        ToolNameAR = GetToolArabicName(g.Key),
                        Count = g.Count(),
                        HoursSaved = blogs_saved_time(logs, g.Key) / 3600.0
                    })
                    .ToList();

                var reportData = new RoiReportData
                {
                    TotalHoursSaved = AiHoursSaved,
                    FteImpact = FteImpact,
                    SuccessRate = AiSuccessRate,
                    Narrative = AiInsights,
                    ToolUsage = toolUsage
                };

                _aiRoiReportService.GenerateReport(saveFileDialog.FileName, reportData);
                
                System.Windows.MessageBox.Show("تم تصدير التقرير بنجاح!", "نجاح", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
                
                // Open the file
                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(saveFileDialog.FileName) { UseShellExecute = true });
                }
                catch { }
            }
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show($"خطأ أثناء تصدير التقرير: {ex.Message}", "خطأ", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
        }
    }

    private double blogs_saved_time(List<AiRequestLog> logs, string toolKey)
    {
        // Calculate seconds saved for a specific tool key across all logs
        return logs.Where(l => l.ActionExecuted != null && l.ActionExecuted.Contains(toolKey))
                   .Sum(l => l.SecondsSaved);
    }
}
