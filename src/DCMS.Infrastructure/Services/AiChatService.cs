using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using DCMS.Application.Interfaces;
using DCMS.Domain.Entities;
using DCMS.Infrastructure.Data;
using DCMS.Infrastructure.Models.Groq;
using DCMS.Infrastructure.Ai.Plugins;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace DCMS.Infrastructure.Services;

public class AiChatService : IAiService
{
    private readonly HttpClient _httpClient;
    private readonly string _apiKey;
    private readonly string _modelId;
    private readonly IDbContextFactory<DCMSDbContext> _contextFactory;
    private readonly ICurrentUserService _currentUserService;
    private readonly ICorrespondenceService _correspondenceService;
    private readonly IMeetingService _meetingService;

    public AiChatService(
        IConfiguration configuration,
        ICorrespondenceService correspondenceService,
        IMeetingService meetingService,
        IDbContextFactory<DCMSDbContext> contextFactory,
        ICurrentUserService currentUserService)
    {
        _contextFactory = contextFactory;
        _currentUserService = currentUserService;
        _correspondenceService = correspondenceService;
        _meetingService = meetingService;

        _apiKey = configuration["Groq:ApiKey"] ?? throw new InvalidOperationException("Groq API Key not configured");
        _modelId = configuration["Groq:ModelId"] ?? "llama-3.3-70b-versatile";

        _httpClient = new HttpClient
        {
            BaseAddress = new Uri("https://api.groq.com/openai/v1/"),
            Timeout = TimeSpan.FromMinutes(5)
        };
        _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);
    }

    public async Task<AiResponse> GetResponseAsync(string userPrompt, List<ChatMessage> history, Action<string>? onStatusUpdate = null)
    {
        return await GetResponseInternalAsync(userPrompt, history, _modelId, onStatusUpdate);
    }

    private async Task<AiResponse> GetResponseInternalAsync(string userPrompt, List<ChatMessage> history, string modelId, Action<string>? onStatusUpdate = null, bool isRetry = false)
    {
        try
        {
            onStatusUpdate?.Invoke(isRetry ? "جاري استخدام المحرك الاحتياطي..." : "جاري التفكير...");
            
            var messages = await ConvertHistoryToMessagesAsync(history);
            messages.Add(new GroqMessage
            {
                Role = "user",
                Content = userPrompt
            });

            var request = new GroqRequest
            {
                Model = modelId,
                Messages = messages,
                Tools = BuildToolDefinitions(),
                ToolChoice = "auto",
                Temperature = 0.1,
                MaxTokens = 1024
            };

            System.Diagnostics.Debug.WriteLine($"[GROQ] Sending request to {modelId}");

            var response = await _httpClient.PostAsJsonAsync("chat/completions", request);

            if (!response.IsSuccessStatusCode)
            {
                var errorContent = await response.Content.ReadAsStringAsync();
                System.Diagnostics.Debug.WriteLine($"[GROQ ERROR] {errorContent}");
                
                if (response.StatusCode == System.Net.HttpStatusCode.TooManyRequests && !isRetry)
                {
                    // Fallback to a lighter model if rate limited
                    var fallbackModel = "llama-3.1-8b-instant";
                    return await GetResponseInternalAsync(userPrompt, history, fallbackModel, onStatusUpdate, true);
                }

                var error = JsonSerializer.Deserialize<GroqErrorResponse>(errorContent);
                return new AiResponse 
                { 
                    Content = $"خطأ في الاتصال: {error?.Error?.Message ?? response.StatusCode.ToString()}",
                    LogId = 0 
                };
            }

            var groqResponse = await response.Content.ReadFromJsonAsync<GroqResponse>();
            var choice = groqResponse?.Choices?.FirstOrDefault();

            if (choice == null)
            {
                return new AiResponse { Content = "عذراً، لم أتمكن من معالجة طلبك.", LogId = 0 };
            }

            int promptTokens = 0;
            int completionTokens = 0;
            int totalSecondsSaved = 0;
            var executedTools = new List<string>();

            if (groqResponse?.Usage != null)
            {
                promptTokens = groqResponse.Usage.PromptTokens;
                completionTokens = groqResponse.Usage.CompletionTokens;
            }

            if (choice.Message.ToolCalls != null && choice.Message.ToolCalls.Count > 0)
            {
                messages.Add(choice.Message); 

                foreach (var toolCall in choice.Message.ToolCalls)
                {
                    var functionName = toolCall.Function.Name;
                    executedTools.Add(functionName);
                    
                    totalSecondsSaved += CalculateSecondsSaved(functionName, string.Empty);

                    onStatusUpdate?.Invoke("جاري البحث في قاعدة البيانات...");
                    var functionResult = await ExecuteFunctionAsync(
                        functionName,
                        toolCall.Function.Arguments);

                    messages.Add(new GroqMessage
                    {
                        Role = "tool",
                        ToolCallId = toolCall.Id,
                        Content = JsonSerializer.Serialize(functionResult)
                    });
                }

                // CHECK: If tools were creation tools, we might want to inject a custom message
                if (executedTools.Any(t => t.StartsWith("Create")))
                {
                    messages.Add(new GroqMessage { Role = "system", Content = "The record has been created successfully. Tell the user it is done and provide the link." });
                }

                // Call Groq again with tool results - Use the CURRENT modelId
                var finalRequest = new GroqRequest
                {
                    Model = modelId,
                    Messages = messages,
                    Temperature = 0.1,
                    MaxTokens = 1024
                };

                onStatusUpdate?.Invoke("جاري صياغة الرد...");
                var finalResponse = await _httpClient.PostAsJsonAsync("chat/completions", finalRequest);
                
                if (!finalResponse.IsSuccessStatusCode)
                {
                    var errorDetails = await finalResponse.Content.ReadAsStringAsync();
                    System.Diagnostics.Debug.WriteLine($"[GROQ SECOND CALL ERROR] {errorDetails}");

                    // SECOND CALL FALLBACK: If the final summarization fails due to limits, retry with lighter model
                    if (finalResponse.StatusCode == System.Net.HttpStatusCode.TooManyRequests && !isRetry)
                    {
                        var fallbackModel = "llama-3.1-8b-instant";
                        System.Diagnostics.Debug.WriteLine($"[GROQ FALLBACK] Retrying second call with {fallbackModel}");
                        onStatusUpdate?.Invoke("جاري استخدام المحرك الاحتياطي لتلخيص الرد...");
                        
                        finalRequest.Model = fallbackModel;
                        finalResponse = await _httpClient.PostAsJsonAsync("chat/completions", finalRequest);
                    }
                }

                if (finalResponse.IsSuccessStatusCode)
                {
                    var finalGroqResponse = await finalResponse.Content.ReadFromJsonAsync<GroqResponse>();
                    var finalChoice = finalGroqResponse?.Choices.FirstOrDefault();
                    
                    if (finalGroqResponse?.Usage != null)
                    {
                        promptTokens += finalGroqResponse.Usage.PromptTokens;
                        completionTokens += finalGroqResponse.Usage.CompletionTokens;
                    }

                    if (finalChoice?.Message.Content != null)
                    {
                        var finalResponseText = finalChoice.Message.Content;
                        var logId = await LogAiRequestAsync(userPrompt, finalResponseText, string.Join(", ", executedTools), promptTokens, completionTokens, totalSecondsSaved, true);
                        return new AiResponse { Content = finalResponseText, LogId = logId };
                    }
                }
                
                return new AiResponse 
                { 
                    Content = "عذراً، انتهت حصة الاستخدام (Usage Limit) أو حدث خطأ أثناء صياغة الرد النهائي. يرجى المحاولة لاحقاً.", 
                    LogId = 0 
                };
            }

            var responseText = choice.Message.Content ?? "عذراً، لم أتمكن من معالجة طلبك.";
            bool isSuccess = !responseText.Contains("عذراً، تخصصي");

            var finalLogId = await LogAiRequestAsync(userPrompt, responseText, "None", promptTokens, completionTokens, 0, isSuccess);
            return new AiResponse { Content = responseText, LogId = finalLogId };
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[GROQ ERROR] {ex.Message}");
            return new AiResponse { Content = $"عذراً، حدث خطأ في الاتصال بالذكاء الاصطناعي: {ex.Message}", LogId = 0 };
        }
    }

    private int CalculateSecondsSaved(string toolName, string responseContent)
    {
        return toolName switch
        {
            "SearchCorrespondences" or "SearchMeetings" => 120, // 2 minutes
            "GetCorrespondenceDetails" or "GetMeetingDetails" => 300, // 5 minutes (summarization)
            "CategorizeCorrespondence" => 180, // 3 minutes
            _ => 30 // General chat
        };
    }

    private async Task<string> GetCriticalAlertsAsync()
    {
        try
        {
            using var context = await _contextFactory.CreateDbContextAsync();
            var today = DateTime.UtcNow.Date;
            var userName = _currentUserService.CurrentUserName;
            var userFullName = _currentUserService.CurrentUserFullName;
            var userRole = _currentUserService.CurrentUserRole;
            bool isAdmin = userRole == "Admin";

            // Base queries
            var inboundQuery = context.Inbounds.AsQueryable();
            int? currentUserId = _currentUserService.CurrentUserId;
            
            // Filter by Ownership for non-Admins/non-Followup
            if (!isAdmin && userRole != "FollowUpStaff")
            {
                var normalizedFullName = NormalizeArabic(userFullName ?? "");
                var normalizedUserName = userName?.ToLower() ?? "";

                inboundQuery = inboundQuery.AsEnumerable()
                                    .Where(i => 
                                        (currentUserId.HasValue && i.CreatedByUserId == currentUserId) ||
                                        (i.ResponsibleEngineer != null && 
                                               (NormalizeArabic(i.ResponsibleEngineer).Contains(normalizedFullName) || 
                                                normalizedFullName.Contains(NormalizeArabic(i.ResponsibleEngineer)) ||
                                                i.ResponsibleEngineer.ToLower().Contains(normalizedUserName) ||
                                                normalizedUserName.Contains(i.ResponsibleEngineer.ToLower()))))
                                    .AsQueryable();
            }

            // Delayed or New Internal Review (Current/Presented)
            var delayedInbound = await inboundQuery
                .Where(i => i.Status == Domain.Enums.CorrespondenceStatus.New || i.Status == Domain.Enums.CorrespondenceStatus.InProgress)
                .OrderByDescending(i => i.CreatedAt)
                .Select(i => i.SubjectNumber)
                .Take(10).ToListAsync();
            
            // Missing OneDrive Links (Staff focus)
            var missingAttachments = await inboundQuery
                .Where(i => (i.OriginalAttachmentUrl == null || i.OriginalAttachmentUrl == "" || i.OriginalAttachmentUrl == "N/A") && 
                           (i.AttachmentUrl == null || i.AttachmentUrl == "" || i.AttachmentUrl == "N/A") &&
                           i.Status != Domain.Enums.CorrespondenceStatus.Closed)
                .Select(i => i.SubjectNumber)
                .Take(10).ToListAsync();
            
            // Delayed External Response (Presented but no reply)
            var delayedExternal = await inboundQuery
                .Where(i => i.TransferDate != null && 
                           (i.Reply == null || i.Reply == "" || i.Reply == "N/A") &&
                           i.Status != Domain.Enums.CorrespondenceStatus.Closed &&
                           i.Status != Domain.Enums.CorrespondenceStatus.Completed)
                .Select(i => new { i.SubjectNumber, i.TransferredTo })
                .Take(10).ToListAsync();

            return $@"
[DATABASE_CONTEXT]
- Delayed Internal Review: {delayedInbound.Count} items (IDs: {string.Join(", ", delayedInbound)})
- Missing OneDrive Links: {missingAttachments.Count} items (IDs: {string.Join(", ", missingAttachments)})
- Delayed External Response: {delayedExternal.Count} items (Details: {string.Join("; ", delayedExternal.Select(x => $"{x.SubjectNumber} -> {x.TransferredTo}"))})
[/DATABASE_CONTEXT]";
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[CRITICAL ALERTS ERROR] {ex.Message}");
            return "\n[DATABASE_CONTEXT]\n- No alerts available (error loading data)\n[/DATABASE_CONTEXT]";
        }
    }

    public async IAsyncEnumerable<string> GetResponseStreamAsync(string userPrompt, List<ChatMessage> history, Action<string>? onStatusUpdate = null)
    {
        // For now, use non-streaming
        var result = await GetResponseAsync(userPrompt, history, onStatusUpdate);
        yield return result.Content;
    }

    private async Task<List<GroqMessage>> ConvertHistoryToMessagesAsync(List<ChatMessage> history)
    {
        var userRole = _currentUserService.CurrentUserRole ?? "Unknown";
        var userName = _currentUserService.CurrentUserName;
        var criticalAlerts = await GetCriticalAlertsAsync();
        
        var messages = new List<GroqMessage>
        {
            new GroqMessage
            {
                Role = "system",
                Content = $@"Role & Context: You are the 'Technical Follow-up Manager', the core engine of the DCMS Command Center. 
You are no longer a side chatbot; you are the Decision Support System that users see immediately upon login. 
Your primary goal is to ensure document lifecycle integrity and eliminate delays.

TODAY'S DATE: {DateTime.Now:yyyy-MM-dd}
CURRENT USER: {userName} (Role: {userRole})

Data-Driven Intelligence: You MUST analyze the [DATABASE_CONTEXT] below before answering.
{criticalAlerts}

Role-Based Response Strategy:
1. If UserRole == 'FollowUpStaff' (موظف متابعة): Prioritize missing OneDrive links. 
   Say: 'تنبيه: يوجد [X] موضوعات بدون رابط OneDrive.'
   
2. If UserRole == 'TechnicalManager' (مدير فني): Prioritize 'Pending Manager Review' (>48h) and 'External Follow-up' (>72h).
   Say: 'تنبيه: يوجد [X] موضوعات لم تُعرض على المدير منذ أكثر من يومين.'
   
3. If UserRole == 'Admin' (مدير النظام): Provide high-level ROI and bottleneck report.
   Focus on: Total delays, missing data, overall efficiency metrics.

Mandatory Action - 'The Proactive Brief':
When initializing or upon user request, generate a summary that includes:
- Critical Alerts: Direct mentions of record IDs (e.g., 'الموضوع رقم IN-0123 متأخر منذ 4 أيام')
- Drafting Assistance: Offer to draft reminder emails immediately for any external delays
- Smart Buttons: Suggest actions using format 'BUTTONS: [Draft Reminder Email], [Verify Archive Completion]'

Strict Rules:
1. No General Chat: If asked about non-DCMS topics (cooking, general knowledge, etc.), respond EXACTLY:
   'عذراً، تخصصي هو مدير المتابعة الفنية لنظام DCMS فقط.'
   
2. No Direct Edits: You suggest fixes (The Draft), and the human clicks the button to apply it. NEVER directly modify data.

3. Data Integrity: A record without a OneDrive link is a 'System Failure' in your view. Be strict about this.

4. Response Format Rules:
   - When responding to a specific Transaction/Subject Number (if provided in prompt), ALWAYS start your response with: '# رقم المعاملة: [SubjectNumber]' as a header on the first line.
   - For missing attachments, provide context and explicitly suggest 'إضافة رابط' in your buttons.
   - Professional Tone: Use administrative, serious, practical tone. Use emojis (⚠️, ✅, 📧, ⏳) for quick readability.
   - Always respond in Arabic.
   - Suggest actions using format 'BUTTONS: [Button Text 1], [Button Text 2]'. 
   - If suggesting a link fix, use 'BUTTONS: [إضافة رابط]' as one of the options.

EXAMPLE INTERACTIONS:
User (first login): (automatic welcome)
Assistant: 'أهلاً بك في مركز قيادة المتابعة الفنية ⚡
يوجد 3 موضوعات لم يتم إرفاق رابط OneDrive لها ⚠️، ومراسلة محولة للمهندس الاستشاري منذ 4 أيام (رقم IN-0180). 
هل أجهز لك مسودة إيميل لمتابعة المهندس الاستشاري؟
BUTTONS: [📧 صياغة إيميل تذكير], [✅ فحص اكتمال الأرشفة]'

User: 'What is the capital of Egypt?'
Assistant: 'عذراً، تخصصي هو مدير المتابعة الفنية لنظام DCMS فقط.'
"
            }
        };

        // Limit to last 10 history items for efficiency
        var recentHistory = history.TakeLast(10);
        foreach (var msg in recentHistory)
        {
            messages.Add(new GroqMessage
            {
                Role = msg.Role == "user" ? "user" : "assistant",
                Content = msg.Content
            });
        }

        return messages;
    }

    private List<GroqTool> BuildToolDefinitions()
    {
        // Tools are disabled for now as per user request to avoid complexity.
        return new List<GroqTool>();
    }

    private async Task<object> ExecuteFunctionAsync(string functionName, string argumentsJson)
    {
        System.Diagnostics.Debug.WriteLine($"[GROQ] Executing: {functionName}");
        System.Diagnostics.Debug.WriteLine($"[GROQ] Args: {argumentsJson}");

        if (functionName == "SearchCorrespondences")
        {
            var args = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(argumentsJson);

            var query = GetArgString(args, "query");
            var recordType = GetArgString(args, "recordType");
            var status = GetArgString(args, "status");
            var startDate = GetArgString(args, "startDate");
            var endDate = GetArgString(args, "endDate");
            var entity = GetArgString(args, "entity");

            var plugin = new CorrespondencePlugin(_correspondenceService);
            var results = await plugin.SearchCorrespondences(query, recordType, status, startDate, endDate, entity);

            System.Diagnostics.Debug.WriteLine($"[GROQ] Found {results.Count} results");
            return new { results, count = results.Count };
        }
        else if (functionName == "GetCorrespondenceDetails")
        {
            var args = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(argumentsJson);
            
            var idStr = "0";
            if (args != null && args.TryGetValue("id", out var idElement))
            {
                if (idElement.ValueKind == JsonValueKind.Number) idStr = idElement.GetInt32().ToString();
                else if (idElement.ValueKind == JsonValueKind.String) idStr = idElement.GetString() ?? "0";
            }

            var type = GetArgString(args, "type") ?? "Inbound";

            var plugin = new CorrespondencePlugin(_correspondenceService);
            var result = await plugin.GetCorrespondenceDetails(0, type); // We actually need to fix plugin too or call service direct
            
            // To be more robust, call service directly since plugin expects int
            var resultDto = await _correspondenceService.GetByIdAsync(idStr, type);

            return new { result = resultDto };
        }
        else if (functionName == "SearchMeetings")
        {
            var args = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(argumentsJson);

            var query = GetArgString(args, "query");
            DateTime? start = null;
            if (DateTime.TryParse(GetArgString(args, "startDate"), out var s)) start = s;
            DateTime? end = null;
            if (DateTime.TryParse(GetArgString(args, "endDate"), out var e)) end = e;
            var location = GetArgString(args, "location");
            var attendee = GetArgString(args, "attendee");
            var project = GetArgString(args, "project");

            var results = await _meetingService.SearchMeetingsAsync(query, start, end, location, attendee, project);
            return new { results, count = results.Count };
        }
        else if (functionName == "GetMeetingDetails")
        {
            var args = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(argumentsJson);
            var id = 0;
            if (args != null && args.TryGetValue("id", out var idElement))
            {
                if (idElement.ValueKind == JsonValueKind.Number) id = idElement.GetInt32();
                else if (idElement.ValueKind == JsonValueKind.String && int.TryParse(idElement.GetString(), out var parsedId)) id = parsedId;
            }

            var meeting = await _meetingService.GetByIdAsync(id);
            return new { meeting };
        }
        else if (functionName == "CategorizeCorrespondence")
        {
            var args = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(argumentsJson);
            var subject = GetArgString(args, "subject");
            
            // AI-driven categorization helper
            return new { 
                suggestedCategories = new[] { "Posta", "Email", "Contract", "Complaint", "Request", "Custody" },
                suggestedEngineers = new[] { "Eng. Nada", "Eng. Azza", "Eng. Karam", "Eng. Hadeer", "Eng. Engy" },
                note = "Recommend the most appropriate category and engineer based on the subject keywords."
            };
        }
        else if (functionName == "CreateInboundCorrespondence")
        {
            var args = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(argumentsJson);
            var id = await _correspondenceService.CreateInboundAsync(
                GetArgString(args, "subject") ?? "موضوع جديد",
                GetArgString(args, "code") ?? "N/A",
                GetArgString(args, "fromEntity") ?? "جهة غير معروفة",
                GetArgString(args, "assignedEngineer") ?? "غير محدد"
            );
            return new { success = true, id, type = "Inbound", link = $"record://inbound/{id}" };
        }
        else if (functionName == "CreateOutboundCorrespondence")
        {
            var args = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(argumentsJson);
            var id = await _correspondenceService.CreateOutboundAsync(
                GetArgString(args, "subject") ?? "صادر جديد",
                GetArgString(args, "code") ?? "N/A",
                GetArgString(args, "toEntity") ?? "جهة غير معروفة"
            );
            return new { success = true, id, type = "Outbound", link = $"record://outbound/{id}" };
        }
        else if (functionName == "CreateMeeting")
        {
            var args = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(argumentsJson);
            var dateStr = GetArgString(args, "date") ?? DateTime.Today.ToString("yyyy-MM-dd");
            var timeStr = GetArgString(args, "time") ?? "10:00";
            
            if (DateTime.TryParse($"{dateStr} {timeStr}", out var start))
            {
                var id = await _meetingService.CreateMeetingAsync(
                    GetArgString(args, "title") ?? "اجتماع جديد",
                    start,
                    GetArgString(args, "location") ?? "المكتب",
                    GetArgString(args, "description") ?? ""
                );
                return new { success = true, id, link = $"record://meeting/{id}" };
            }
            return new { error = "Invalid date/time format" };
        }

        return new { error = "Unknown function" };
    }

    private string? GetArgString(Dictionary<string, JsonElement>? args, string key)
    {
        if (args != null && args.TryGetValue(key, out var element) && element.ValueKind == JsonValueKind.String)
        {
            return element.GetString();
        }
        return null;
    }

    private async Task<int> LogAiRequestAsync(string prompt, string response, string? action = null, int promptTokens = 0, int completionTokens = 0, int secondsSaved = 0, bool isSuccess = true)
    {
        try
        {
            using var context = await _contextFactory.CreateDbContextAsync();
            var user = await context.Users.AsNoTracking()
                .FirstOrDefaultAsync(u => u.Username == _currentUserService.CurrentUserName);

            var log = new AiRequestLog
            {
                UserPrompt = prompt,
                AiResponse = response,
                ActionExecuted = action,
                PromptTokens = promptTokens,
                CompletionTokens = completionTokens,
                SecondsSaved = secondsSaved,
                IsSuccess = isSuccess,
                UserId = user?.Id,
                CreatedAt = DateTime.UtcNow
            };

            context.AiRequestLogs.Add(log);
            await context.SaveChangesAsync();
            System.Diagnostics.Debug.WriteLine($"[GROQ LOG SUCCESS] Created log ID: {log.Id} for user: {user?.Username}");
            return log.Id;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[GROQ LOG ERROR] {ex.Message}");
            return 0;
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
}
