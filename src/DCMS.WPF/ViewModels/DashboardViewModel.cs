using System.Collections.ObjectModel;
using DCMS.Domain.Enums;
using DCMS.Infrastructure.Data;
using LiveCharts;
using LiveCharts.Wpf;
using Microsoft.EntityFrameworkCore;
using System.Windows.Input;
using DCMS.WPF.Services;

namespace DCMS.WPF.ViewModels;

public class DashboardViewModel : ViewModelBase
{
    private readonly IDbContextFactory<DCMSDbContext> _contextFactory;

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

    public event EventHandler<SearchNavigationArgs>? RequestNavigation;

    public class SearchNavigationArgs : EventArgs
    {
        public CorrespondenceStatus? Status { get; set; }
        public string? Engineer { get; set; }
        public bool OnlyOverdue { get; set; }
    }

    public DashboardViewModel(IDbContextFactory<DCMSDbContext> contextFactory)
    {
        _contextFactory = contextFactory;
        
        InboundOutboundSeries = new SeriesCollection();
        StatusSeries = new SeriesCollection();
        InboundOutboundSeries = new SeriesCollection();
        StatusSeries = new SeriesCollection();
        WorkloadSeries = new SeriesCollection();
        TaskAgingSeries = new SeriesCollection();

        DataClickCommand = new RelayCommand(OnChartPointClick);
        
        YFormatter = value => value.ToString("N0");
        
        YFormatter = value => value.ToString("N0");

        // Load data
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
    
    public ICommand DataClickCommand { get; }

    private void OnChartPointClick(object p)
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
            // Handle Workload Chart Click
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
        }
        catch (Exception ex)
        {
            // Handle error
            System.Diagnostics.Debug.WriteLine($"Dashboard Load Error: {ex.Message}");
            System.Diagnostics.Debug.WriteLine($"Stack Trace: {ex.StackTrace}");
        }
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
}
