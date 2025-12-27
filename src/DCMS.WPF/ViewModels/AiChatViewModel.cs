using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using DCMS.Application.Interfaces;
using DCMS.WPF.Helpers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore; // Added for IDbContextFactory
using DCMS.Infrastructure.Data;
using CommunityToolkit.Mvvm.Input;
using System.Windows;

namespace DCMS.WPF.ViewModels;

public class AiChatMessageViewModel : ViewModelBase
{
    private string _content = string.Empty;
    private int _logId;
    
    public int LogId 
    { 
        get => _logId;
        set => SetProperty(ref _logId, value);
    }
    
    public string Role { get; set; } = string.Empty; // "user" or "assistant"
    
    public string Content
    {
        get => _content;
        set => SetProperty(ref _content, value);
    }
    
    public DateTime Timestamp { get; set; } = DateTime.Now;
    public bool IsUser => Role == "user";
    public bool IsAssistant => Role == "assistant";

    private ObservableCollection<string> _interactiveButtons = new();
    public ObservableCollection<string> InteractiveButtons
    {
        get => _interactiveButtons;
        set => SetProperty(ref _interactiveButtons, value);
    }
}

public class PendingItemViewModel : ViewModelBase
{
    public string SubjectNumber { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string? TransferredTo { get; set; }
    public int DaysDelayed { get; set; }
    public string DelayType { get; set; } = string.Empty;
    public bool IsCritical => DaysDelayed >= 4;
}

public class AiChatViewModel : ViewModelBase
{
    private readonly IAiService _aiService;
    private readonly IServiceProvider _serviceProvider;
    private readonly IDbContextFactory<DCMSDbContext> _contextFactory;
    private readonly DCMS.WPF.Services.CurrentUserService _currentUserService;
    private string _userInput = string.Empty;
    private bool _isBusy;
    private string _statusText = string.Empty;
    private ObservableCollection<AiChatMessageViewModel> _messages;
    private ObservableCollection<string> _quickCommands;
    
    // Dashboard Stats
    private int _totalInternalTransactions;
    private int _criticalExternalDelays;
    private string _fastestEngineer = "-";
    private int _overallCompletionRate;
    
    // Pending Items Lists
    private ObservableCollection<PendingItemViewModel> _pendingManagerReview;
    private ObservableCollection<PendingItemViewModel> _pendingConsultantResponse;
    
    // Missing Attachments (for FollowUpStaff)
    private ObservableCollection<PendingItemViewModel> _missingAttachments;

    public AiChatViewModel(IAiService aiService, IServiceProvider serviceProvider, IDbContextFactory<DCMSDbContext> contextFactory)
    {
        _aiService = aiService;
        _serviceProvider = serviceProvider;
        _contextFactory = contextFactory;
        _currentUserService = serviceProvider.GetRequiredService<DCMS.WPF.Services.CurrentUserService>();
        _messages = new ObservableCollection<AiChatMessageViewModel>();
        _pendingManagerReview = new ObservableCollection<PendingItemViewModel>();
        _pendingConsultantResponse = new ObservableCollection<PendingItemViewModel>();
        _missingAttachments = new ObservableCollection<PendingItemViewModel>();
        _quickCommands = new ObservableCollection<string>
        {
            "ما هي اجتماعات اليوم؟",
            "عرض آخر المراسلات الواردة",
            "هل يوجد مراسلات متأخرة؟"
        };
        
        SendCommand = new RelayCommand(async _ => await ExecuteSend(), _ => !string.IsNullOrWhiteSpace(UserInput) && !IsBusy);
        ClearCommand = new RelayCommand(_ => Messages.Clear());
        QuickCommand = new RelayCommand(async p => await ExecuteQuickCommand(p?.ToString() ?? ""));
        OpenRecordCommand = new RelayCommand(p => ExecuteOpenRecord(p?.ToString() ?? ""));
        ThumbsUpCommand = new RelayCommand<AiChatMessageViewModel>(msg => ExecuteSetFeedback(msg, true));
        ThumbsDownCommand = new RelayCommand<AiChatMessageViewModel>(msg => ExecuteSetFeedback(msg, false));
        CardClickCommand = new RelayCommand<PendingItemViewModel>(item => ExecuteCardClick(item));
        ToggleDiagnosticsCommand = new RelayCommand(_ => ShowDiagnostics = !ShowDiagnostics);
        DebugMatchCommand = new RelayCommand(async _ => await ExecuteDebugMatch());

        // Add proactive welcome message
        var welcome = new AiChatMessageViewModel 
        { 
            Role = "assistant", 
            Content = "⚡ أهلاً بك في مركز قيادة المتابعة الفنية.\nجاري تحليل حالة النظام..." 
        };
        Messages.Add(welcome);
        
        // Load dashboard data and proactive brief
        _ = LoadDashboardDataAsync();
        _ = LoadProactiveBriefAsync(welcome);
    }
    
    // Dashboard Stats Properties
    public int TotalInternalTransactions
    {
        get => _totalInternalTransactions;
        set => SetProperty(ref _totalInternalTransactions, value);
    }
    
    public int CriticalExternalDelays
    {
        get => _criticalExternalDelays;
        set => SetProperty(ref _criticalExternalDelays, value);
    }
    
    public string FastestEngineer
    {
        get => _fastestEngineer;
        set => SetProperty(ref _fastestEngineer, value);
    }
    
    public int OverallCompletionRate
    {
        get => _overallCompletionRate;
        set => SetProperty(ref _overallCompletionRate, value);
    }

    private string _diagnosticLog = string.Empty;
    public string DiagnosticLog
    {
        get => _diagnosticLog;
        set => SetProperty(ref _diagnosticLog, value);
    }
    
    private bool _showDiagnostics;
    public bool ShowDiagnostics
    {
        get => _showDiagnostics;
        set => SetProperty(ref _showDiagnostics, value);
    }
    
    // Pending Items Collections
    public ObservableCollection<PendingItemViewModel> PendingManagerReview
    {
        get => _pendingManagerReview;
        set => SetProperty(ref _pendingManagerReview, value);
    }
    
    public ObservableCollection<PendingItemViewModel> PendingConsultantResponse
    {
        get => _pendingConsultantResponse;
        set => SetProperty(ref _pendingConsultantResponse, value);
    }
    
    public ObservableCollection<PendingItemViewModel> MissingAttachments
    {
        get => _missingAttachments;
        set => SetProperty(ref _missingAttachments, value);
    }
    
    // User Role Properties
    public string UserRole => _currentUserService.CurrentUserRole ?? "Unknown";
    public bool IsFollowUpStaff => UserRole == "FollowUpStaff";
    public bool IsTechnicalManager => UserRole == "TechnicalManager";
    public bool IsOfficeManager => UserRole == "OfficeManager";
    public bool IsAdmin => UserRole == "Admin";
    
    // Inclusive visibility properties
    public bool ShowTechnicalColumns => IsAdmin || IsTechnicalManager || IsOfficeManager;
    public bool ShowFollowUpColumns => IsAdmin || IsFollowUpStaff || IsOfficeManager;
    
    // Commands
    public ICommand CardClickCommand { get; }
    public ICommand ToggleDiagnosticsCommand { get; }
    public ICommand DebugMatchCommand { get; }

    private string? _lastContextSubjectNumber;

    private async void ExecuteCardClick(PendingItemViewModel? item)
    {
        if (item == null) return;
        _lastContextSubjectNumber = item.SubjectNumber;
        
        // Build prompt based on card type with prominent Transaction ID header
        string prompt;
        var transactionHeader = $"# رقم المعاملة: {item.SubjectNumber}";
        var subjectInfo = $"**الموضوع:** {item.Subject}";
        
        if (!string.IsNullOrEmpty(item.TransferredTo))
        {
            prompt = $"{transactionHeader}\n{subjectInfo}\n\n🔄 محولة إلى: {item.TransferredTo}\n⏰ {item.DelayType}\n\n❓ هل أجهز لك مسودة إيميل تذكير الآن؟";
        }
        else if (item.DelayType.Contains("رابط") || item.DelayType.Contains("OneDrive"))
        {
            prompt = $"{transactionHeader}\n{subjectInfo}\n\n⚠️ {item.DelayType}\n\n❓ هل تريد إضافة رابط OneDrive لها الآن؟ يمكنك الضغط على 'إضافة رابط' بالأسفل للذهاب لصفحة التعديل.";
        }
        else
        {
            prompt = $"{transactionHeader}\n{subjectInfo}\n\n⏰ {item.DelayType}\n\n❓ ما هو الإجراء المطلوب؟";
        }
        
        UserInput = prompt;
        await ExecuteSend();
    }

    
    private async Task LoadDashboardDataAsync()
    {
        try
        {
            using var context = await _contextFactory.CreateDbContextAsync();
            var today = DateTime.UtcNow.Date;
            
            // Total internal transactions (New status)
            TotalInternalTransactions = await context.Inbounds
                .CountAsync(i => i.Status == DCMS.Domain.Enums.CorrespondenceStatus.New);
            
            // Critical external delays (>3 days from transfer)
            CriticalExternalDelays = await context.Inbounds
                .CountAsync(i => i.TransferDate != null && 
                           i.TransferDate.Value.Date <= today.AddDays(-3) &&
                           i.Status != DCMS.Domain.Enums.CorrespondenceStatus.Closed);
            
            // Overall completion rate
            var total = await context.Inbounds.CountAsync();
            var closed = await context.Inbounds.CountAsync(i => i.Status == DCMS.Domain.Enums.CorrespondenceStatus.Closed);
            OverallCompletionRate = total > 0 ? (int)((closed * 100.0) / total) : 0;
            
            // Fastest engineer (most closed items)
            var fastestEng = await context.Inbounds
                .Where(i => i.Status == DCMS.Domain.Enums.CorrespondenceStatus.Closed && i.ResponsibleEngineer != null)
                .GroupBy(i => i.ResponsibleEngineer)
                .OrderByDescending(g => g.Count())
                .Select(g => g.Key)
                .FirstOrDefaultAsync();
            FastestEngineer = fastestEng ?? "-";
            
            // Column 1: Topics Presented/Owned by User (بانتظار عرض المدير / موضوعاتي)
            var userId = _currentUserService.CurrentUserId;
            var currentUserFullName = _currentUserService.CurrentUserFullName; 
            var currentUserName = _currentUserService.CurrentUserName;
            var userRole = _currentUserService.CurrentUserRole;
            var userIsAdmin = userRole == "Admin";
            var userIsFollowUp = userRole == "FollowUpStaff";
            var userIsOfficeManager = userRole == "OfficeManager";

            List<PendingItemViewModel> managerResults = new();
            try 
            {
                // Retrieve all active items (New or InProgress)
                var managerData = await context.Inbounds
                    .Where(i => i.Status == DCMS.Domain.Enums.CorrespondenceStatus.New || 
                               i.Status == DCMS.Domain.Enums.CorrespondenceStatus.InProgress)
                    .ToListAsync();
                
                // Filter by Ownership for non-Admins/non-Followup/non-OfficeManagers
                if (!userIsAdmin && !userIsFollowUp && !userIsOfficeManager)
                {
                    var normalizedFullName = NormalizeArabic(currentUserFullName ?? "");
                    var normalizedUserName = currentUserName.ToLower();

                    managerData = managerData.Where(i => 
                        (i.CreatedByUserId == userId) || 
                        (i.ResponsibleEngineer != null && 
                         (NormalizeArabic(i.ResponsibleEngineer).Contains(normalizedFullName) || 
                          normalizedFullName.Contains(NormalizeArabic(i.ResponsibleEngineer)) ||
                          i.ResponsibleEngineer.ToLower().Contains(normalizedUserName) ||
                          normalizedUserName.Contains(i.ResponsibleEngineer.ToLower()))))
                        .ToList();
                }

                foreach (var item in managerData.OrderByDescending(i => i.CreatedAt).Take(15))
                {
                    var daysDelayed = (today - item.CreatedAt.Date).Days;
                    managerResults.Add(new PendingItemViewModel
                    {
                        SubjectNumber = item.SubjectNumber,
                        Subject = item.Subject,
                        DaysDelayed = daysDelayed,
                        DelayType = daysDelayed > 0 ? $"متأخرة منذ {daysDelayed} يوم" : "وارد اليوم"
                    });
                }
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"[MANAGER_QUERY_ERROR] {ex.Message}"); }
            
            // Column 2: Topics Presented but Pending External Response (بانتظار رد الاستشاري)
            List<PendingItemViewModel> consultantResults = new();
            try 
            {
                // Topics with a TransferDate but no Reply (explicitly checking null/Empty/N/A)
                var consultantData = await context.Inbounds
                    .Where(i => i.TransferDate != null && 
                               (i.Reply == null || i.Reply == "" || i.Reply == "N/A") &&
                               i.Status != DCMS.Domain.Enums.CorrespondenceStatus.Closed &&
                               i.Status != DCMS.Domain.Enums.CorrespondenceStatus.Completed)
                    .ToListAsync();

                // Filter by Ownership for non-Admins/non-Followup/non-OfficeManagers
                if (!userIsAdmin && !userIsFollowUp && !userIsOfficeManager)
                {
                    var normalizedFullName = NormalizeArabic(currentUserFullName ?? "");
                    var normalizedUserName = currentUserName.ToLower();

                    consultantData = consultantData.Where(i => 
                        (i.CreatedByUserId == userId) || 
                        (i.ResponsibleEngineer != null && 
                         (NormalizeArabic(i.ResponsibleEngineer).Contains(normalizedFullName) || 
                          normalizedFullName.Contains(NormalizeArabic(i.ResponsibleEngineer)) ||
                          i.ResponsibleEngineer.ToLower().Contains(normalizedUserName) ||
                          normalizedUserName.Contains(i.ResponsibleEngineer.ToLower()))))
                        .ToList();
                }

                foreach (var item in consultantData.OrderByDescending(i => i.TransferDate).Take(15))
                {
                    var daysDelayed = item.TransferDate.HasValue ? (today - item.TransferDate.Value.Date).Days : 0;
                    consultantResults.Add(new PendingItemViewModel
                    {
                        SubjectNumber = item.SubjectNumber,
                        Subject = item.Subject,
                        TransferredTo = item.TransferredTo,
                        DaysDelayed = daysDelayed,
                        DelayType = $"تم العرض منذ {daysDelayed} أيام"
                    });
                }
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"[CONSULTANT_QUERY_ERROR] {ex.Message}"); }

            // Column 3: Missing OneDrive Attachments
            List<PendingItemViewModel> missingResults = new();
            if (userIsAdmin || userIsFollowUp || userIsOfficeManager)
            {
                try 
                {
                    var missingData = await context.Inbounds
                        .Where(i => (i.OriginalAttachmentUrl == null || i.OriginalAttachmentUrl == "" || i.OriginalAttachmentUrl == "N/A") && 
                                   (i.AttachmentUrl == null || i.AttachmentUrl == "" || i.AttachmentUrl == "N/A") &&
                                   i.Status != DCMS.Domain.Enums.CorrespondenceStatus.Closed)
                        .OrderByDescending(i => i.CreatedAt)
                        .Take(15)
                        .ToListAsync();
                    
                    foreach (var item in missingData)
                    {
                        missingResults.Add(new PendingItemViewModel
                        {
                            SubjectNumber = item.SubjectNumber,
                            Subject = item.Subject,
                            DelayType = "⚠️ مفقود رابط OneDrive"
                        });
                    }
                }
                catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"[MISSING_ATTACH_ERROR] {ex.Message}"); }
            }

            // Finalize Diagnostics Log
            var log = new System.Text.StringBuilder();
            log.AppendLine("🔍 [بيانات التشخيص والفحص]");
            log.AppendLine($"• المستخدم الحالي: {currentUserName} (ID: {userId})");
            log.AppendLine($"• الدور: {userRole}");
            log.AppendLine($"• الاسم الكامل: {currentUserFullName ?? "غير مسجل"}");
            log.AppendLine("---");
            log.AppendLine($"🟢 بانتظار العرض: {managerResults.Count} سجل");
            log.AppendLine($"🔴 بانتظار الرد: {consultantResults.Count} سجل");
            log.AppendLine($"🟠 روابط مفقودة: {missingResults.Count} سجل");
            log.AppendLine("---");
            log.AppendLine($"• إجمالي السجلات المعروضة: {managerResults.Count + consultantResults.Count + missingResults.Count}");
            log.AppendLine($"• معايير البحث: {(userId.ToString() ?? "N/A")} | {currentUserFullName ?? "N/A"} | {currentUserName ?? "N/A"}");
            log.AppendLine($"• حالة الفلترة: {( (!userIsAdmin && !userIsFollowUp) ? "مهندس (فلترة حسب الملكية)" : "إداري (عرض كامل)" )}");
            
            // Update UI collections and log
            System.Windows.Application.Current.Dispatcher.Invoke(() => 
            {
                DiagnosticLog = log.ToString();
                
                PendingManagerReview.Clear();
                foreach (var item in managerResults) PendingManagerReview.Add(item);

                PendingConsultantResponse.Clear();
                foreach (var item in consultantResults) PendingConsultantResponse.Add(item);

                MissingAttachments.Clear();
                foreach (var item in missingResults) MissingAttachments.Add(item);
            });
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[GLOBAL_DASHBOARD_ERROR] {ex.Message}");
        }
    }

    public ObservableCollection<AiChatMessageViewModel> Messages
    {
        get => _messages;
        set => SetProperty(ref _messages, value);
    }

    public string UserInput
    {
        get => _userInput;
        set => SetProperty(ref _userInput, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        set 
        {
            if (SetProperty(ref _isBusy, value))
                OnPropertyChanged(nameof(StatusVisibility));
        }
    }

    public string StatusText
    {
        get => _statusText;
        set => SetProperty(ref _statusText, value);
    }

    public System.Windows.Visibility StatusVisibility => IsBusy ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;

    public ObservableCollection<string> QuickCommands => _quickCommands;

    public ICommand SendCommand { get; }
    public ICommand ClearCommand { get; }
    public ICommand QuickCommand { get; }
    public ICommand OpenRecordCommand { get; }
    public ICommand ThumbsUpCommand { get; }
    public ICommand ThumbsDownCommand { get; }

    private async Task ExecuteQuickCommand(string parameter)
    {
        if (parameter == "إضافة رابط" && !string.IsNullOrEmpty(_lastContextSubjectNumber))
        {
            await OpenRecordBySubjectNumber(_lastContextSubjectNumber);
            return;
        }

        UserInput = parameter;
        await ExecuteSend();
    }

    private async Task OpenRecordBySubjectNumber(string subjectNumber)
    {
        try
        {
            StatusText = "جاري البحث عن المعاملة...";
            using var context = await _contextFactory.CreateDbContextAsync();
            var record = await context.Inbounds.FirstOrDefaultAsync(i => i.SubjectNumber == subjectNumber);
            
            if (record != null)
            {
                ExecuteOpenRecord($"record://inbound/{record.Id}");
            }
            else
            {
                MessageBox.Show($"عذراً، لم يتم العثور على المعاملة رقم {subjectNumber}", "خطأ", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"خطأ أثناء فتح المعاملة: {ex.Message}");
        }
        finally
        {
            StatusText = string.Empty;
        }
    }

    private string NormalizeArabic(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        return text
            .Replace("أ", "ا")
            .Replace("إ", "ا")
            .Replace("آ", "ا")
            .Replace("ة", "ه")
            .Replace("ى", "ي");
    }

    private async Task ExecuteSend()
    {
        if (string.IsNullOrWhiteSpace(UserInput) || IsBusy) return;

        var userPrompt = UserInput.Trim();
        UserInput = string.Empty;
        IsBusy = true;
        StatusText = "جاري التفكير...";

        // Add user message to UI
        var userMessage = new AiChatMessageViewModel { Role = "user", Content = userPrompt };
        Messages.Add(userMessage);

        // Prepare context for AI
        var history = Messages.Select(m => new ChatMessage 
        { 
            Role = m.Role, 
            Content = m.Content 
        }).TakeLast(11).SkipLast(1).ToList();

        try
        {
            // Get AI Response
            var assistantMessage = new AiChatMessageViewModel { Role = "assistant", Content = string.Empty };
            Messages.Add(assistantMessage);

            var response = await _aiService.GetResponseAsync(userPrompt, history, (status) =>
            {
                StatusText = status;
            });

            var content = response.Content;
            
            // Parse Interactive Buttons
            if (content.Contains("BUTTONS:"))
            {
                var lines = content.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);
                var buttonsLine = lines.FirstOrDefault(l => l.Trim().StartsWith("BUTTONS:"));
                if (buttonsLine != null)
                {
                    var buttonsPart = buttonsLine.Substring(buttonsLine.IndexOf('[')).Trim();
                    var buttonLabels = buttonsPart.Split(new[] { '[', ']', ',' }, StringSplitOptions.RemoveEmptyEntries)
                                                 .Select(b => b.Trim())
                                                 .Where(b => !string.IsNullOrEmpty(b));
                    
                    foreach (var label in buttonLabels)
                    {
                        assistantMessage.InteractiveButtons.Add(label);
                    }
                    
                    // Remove buttons line from content
                    content = string.Join("\n", lines.Where(l => l != buttonsLine)).Trim();
                }
            }

            assistantMessage.Content = content;
            assistantMessage.LogId = response.LogId;
        }
        catch (Exception ex)
        {
            Messages.Add(new AiChatMessageViewModel { Role = "assistant", Content = $"عذراً، حدث خطأ: {ex.Message}" });
        }
        finally
        {
            IsBusy = false;
            StatusText = string.Empty;
        }
    }

    private async Task LoadProactiveBriefAsync(AiChatMessageViewModel welcomeMessage)
    {
        try
        {
            // Get proactive brief from AI with empty user prompt
            var history = new List<ChatMessage>();
            var response = await _aiService.GetResponseAsync("مرحباً", history, null);
            
            var content = response.Content;
            
            // Parse Interactive Buttons if present
            if (content.Contains("BUTTONS:"))
            {
                var lines = content.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);
                var buttonsLine = lines.FirstOrDefault(l => l.Trim().StartsWith("BUTTONS:"));
                if (buttonsLine != null)
                {
                    var buttonsPart = buttonsLine.Substring(buttonsLine.IndexOf('['));
                    var buttonMatches = System.Text.RegularExpressions.Regex.Matches(buttonsPart, @"\[([^\]]+)\]");
                    
                    foreach (System.Text.RegularExpressions.Match match in buttonMatches)
                    {
                        var label = match.Groups[1].Value.Trim();
                        if (!string.IsNullOrEmpty(label))
                        {
                            welcomeMessage.InteractiveButtons.Add(label);
                        }
                    }
                    
                    // Remove buttons line from content
                    content = string.Join("\n", lines.Where(l => !l.Trim().StartsWith("BUTTONS:"))).Trim();
                }
            }

            // Update welcome message with proactive brief
            welcomeMessage.Content = content;
            welcomeMessage.LogId = response.LogId;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error loading proactive brief: {ex.Message}");
            welcomeMessage.Content = "مرحباً! أنا مساعدك الذكي في نظام DCMS. كيف يمكنني مساعدتك اليوم؟";
        }
    }

    private async void ExecuteSetFeedback(AiChatMessageViewModel? message, bool isPositive)
    {
        System.Diagnostics.Debug.WriteLine($"[FEEDBACK CLICKED] Message: {message?.Content.Substring(0, Math.Min(10, message?.Content.Length ?? 0))}..., Pos: {isPositive}, LogId: {message?.LogId}");
        
        if (message != null && message.LogId > 0)
        {
            try
            {
                using var context = await _contextFactory.CreateDbContextAsync();
                var log = await context.AiRequestLogs.FindAsync(message.LogId);
                if (log != null)
                {
                    log.UserFeedback = isPositive;
                    log.IsSuccess = isPositive;
                    await context.SaveChangesAsync();
                    
                    StatusText = isPositive ? "تم إرسال تقييم إيجابي، شكراً لك!" : "شكراً لملاحظاتك، سنعمل على تحسين الردود.";
                    System.Diagnostics.Debug.WriteLine($"[FEEDBACK SUCCESS] Log {message.LogId} set to {isPositive}");
                    
                    _ = Task.Run(async () => {
                        await Task.Delay(3000);
                        if (StatusText.Contains("شكراً")) StatusText = string.Empty;
                    });
                }
                else
                {
                    System.Diagnostics.Debug.WriteLine($"[FEEDBACK ERROR] Log {message.LogId} not found in DB.");
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[FEEDBACK ERROR] {ex.Message}");
                StatusText = "عذراً، فشل إرسال التقييم.";
            }
        }
        else
        {
            System.Diagnostics.Debug.WriteLine("[FEEDBACK SKIP] Message is null or LogId is 0. Cannot set feedback.");
        }
    }

    private void ExecuteOpenRecord(string? url)
    {
        if (string.IsNullOrEmpty(url)) return;

        try
        {
            // url format: record://type/id
            var uri = new Uri(url);
            if (uri.Scheme != "record") return;

            var type = uri.Host.ToLower(); // "inbound" or "outbound" or "meeting"
            var idStr = uri.AbsolutePath.Trim('/');
            if (!int.TryParse(idStr, out int id)) return;

            // Use Dispatcher to open windows
            System.Windows.Application.Current.Dispatcher.Invoke(async () =>
            {
                using var scope = _serviceProvider.CreateScope();
                var contextFactory = scope.ServiceProvider.GetRequiredService<Microsoft.EntityFrameworkCore.IDbContextFactory<DCMSDbContext>>();
                var notificationService = scope.ServiceProvider.GetRequiredService<Services.NotificationService>();
                var currentUserService = scope.ServiceProvider.GetRequiredService<Services.CurrentUserService>();

                using var context = await contextFactory.CreateDbContextAsync();

                if (type == "inbound")
                {
                    var record = await context.Inbounds.FindAsync(id);
                    if (record != null)
                    {
                        var detailsVm = new InboundDetailsViewModel(contextFactory, _serviceProvider, notificationService, currentUserService, currentUserService.CurrentUser, record);
                        var detailsView = new DCMS.WPF.Views.InboundDetailsView { DataContext = detailsVm };
                        detailsVm.RequestClose += () => detailsView.Close();
                        detailsView.Show();
                    }
                }
                else if (type == "outbound")
                {
                    MessageBox.Show("يرجى فتح المراسلات الصادرة من القائمة الرئيسية للنظام.", "تنبيه", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                else if (type == "meeting")
                {
                    var record = await context.Meetings.FindAsync(id);
                    if (record != null)
                    {
                        var editVm = scope.ServiceProvider.GetRequiredService<AddMeetingDialogViewModel>();
                        editVm.LoadMeeting(record);
                        var editDialog = new DCMS.WPF.Views.AddMeetingDialog(editVm);
                        editDialog.Show();
                    }
                }
                else
                {
                    MessageBox.Show($"فتح سجل من نوع {type} غير مدعوم حالياً بشكل مباشر من الشات.", "تنبيه");
                }
            });
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error opening record: {ex.Message}");
        }
    }

    private async Task ExecuteDebugMatch()
    {
        IsBusy = true;
        StatusText = "جاري فحص قاعدة البيانات...";
        try
        {
            using var scope = _serviceProvider.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<DCMSDbContext>();
            var userId = _currentUserService.CurrentUserId;
            var fullName = _currentUserService.CurrentUserFullName ?? "";
            
            var allNames = await context.Inbounds
                .Where(i => i.ResponsibleEngineer != null && i.ResponsibleEngineer != "")
                .Select(i => i.ResponsibleEngineer)
                .Distinct()
                .ToListAsync();

            var message = new System.Text.StringBuilder();
            message.AppendLine("🔍 **متطابق أسماء المهندسين:**");
            message.AppendLine($"اسمك الحالي: `{fullName}`");
            message.AppendLine("---");
            message.AppendLine("الأسماء المسجلة في قاعدة البيانات حالياً:");
            foreach(var name in allNames.Take(30))
            {
                message.AppendLine($"- {name}");
            }
            message.AppendLine("---");
            message.AppendLine("💡 إذا وجد اسمك بالعربي في هذه القائمة، قم بتغيير 'الاسم الكامل' في إعدادات حسابك بالتطابق التام مع الاسم في القائمة.");
            
            Messages.Add(new AiChatMessageViewModel { Role = "assistant", Content = message.ToString() });
        }
        catch (Exception ex) { Messages.Add(new AiChatMessageViewModel { Role = "assistant", Content = $"Error: {ex.Message}" }); }
        finally { IsBusy = false; StatusText = string.Empty; }
    }
}
