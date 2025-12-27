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
    private readonly IConfiguration _configuration;
    private readonly IDbContextFactory<DCMSDbContext> _contextFactory;
    private readonly ICurrentUserService _currentUserService;
    private readonly ICorrespondenceService _correspondenceService;
    private readonly IMeetingService _meetingService;

    // Active Provider Config
    private string _currentApiKey = "";
    private string _currentModelId = "";
    private string _currentBaseUrl = "";
    private AiProviderType _currentProvider = AiProviderType.Groq;
    private int _groqKeyIndex = 1; // 1, 2, or 3

    public AiChatService(
        IConfiguration configuration,
        ICorrespondenceService correspondenceService,
        IMeetingService meetingService,
        IDbContextFactory<DCMSDbContext> contextFactory,
        ICurrentUserService currentUserService)
    {
        _configuration = configuration;
        _contextFactory = contextFactory;
        _currentUserService = currentUserService;
        _correspondenceService = correspondenceService;
        _meetingService = meetingService;
        
        // Default to Groq
        _currentApiKey = _configuration["Groq:ApiKey"] ?? "";
        _currentModelId = _configuration["Groq:ModelId"] ?? "llama-3.3-70b-versatile";
        _currentBaseUrl = "https://api.groq.com/openai/v1/";
    }

    private enum AiProviderType { Groq, DeepSeek, Gemini }

    public async Task<AiResponse> GetResponseAsync(string userPrompt, List<ChatMessage> history, Action<string>? onStatusUpdate = null)
    {
        // Reset to default provider for each new request
        SwitchToProvider(AiProviderType.Groq);
        return await GetResponseInternalAsync(userPrompt, history, onStatusUpdate);
    }

    private void SwitchToProvider(AiProviderType provider)
    {
        _currentProvider = provider;
        switch (provider)
        {
            case AiProviderType.Groq:
                string keyName = _groqKeyIndex switch { 2 => "Groq:ApiKey2", 3 => "Groq:ApiKey3", _ => "Groq:ApiKey" };
                _currentApiKey = _configuration[keyName] ?? _configuration["Groq:ApiKey"] ?? "";
                _currentModelId = _configuration["Groq:ModelId"] ?? "llama-3.3-70b-versatile";
                _currentBaseUrl = "https://api.groq.com/openai/v1/";
                break;
            case AiProviderType.DeepSeek:
                _currentApiKey = _configuration["DeepSeek:ApiKey"] ?? "";
                _currentModelId = _configuration["DeepSeek:ModelId"] ?? "deepseek-chat";
                _currentBaseUrl = "https://api.deepseek.com/v1/";
                break;
            case AiProviderType.Gemini:
                _currentApiKey = _configuration["Gemini:ApiKey"] ?? "";
                _currentModelId = _configuration["Gemini:ModelId"] ?? "gemini-1.5-flash";
                _currentBaseUrl = "https://generativelanguage.googleapis.com/v1beta/openai/";
                break;
        }
    }

    private async Task<AiResponse> GetResponseInternalAsync(string userPrompt, List<ChatMessage> history, Action<string>? onStatusUpdate = null)
    {
        try
        {
            string statusMsg = _currentProvider switch {
                AiProviderType.Groq => "جاري التفكير (Groq)...",
                AiProviderType.DeepSeek => "جاري استخدام المحرك المنقذ (DeepSeek)...",
                AiProviderType.Gemini => "جاري استخدام المحرك المنقذ (Gemini)...",
                _ => "جاري التفكير..."
            };
            onStatusUpdate?.Invoke(statusMsg);
            
            var messages = await ConvertHistoryToMessagesAsync(history);
            messages.Add(new GroqMessage { Role = "user", Content = userPrompt });

            using var client = new HttpClient { BaseAddress = new Uri(_currentBaseUrl), Timeout = TimeSpan.FromMinutes(2) };
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _currentApiKey);

            var request = new GroqRequest
            {
                Model = _currentModelId,
                Messages = messages,
                Tools = BuildToolDefinitions(),
                ToolChoice = "auto",
                Temperature = 0.1,
                MaxTokens = 1024
            };

            var response = await client.PostAsJsonAsync("chat/completions", request);

            if (!response.IsSuccessStatusCode)
            {
                var errorContent = await response.Content.ReadAsStringAsync();
                Console.WriteLine($"[AI ERROR] Provider: {_currentProvider}, Status: {response.StatusCode}, Content: {errorContent}");
                
                // Failover logic
                if (_currentProvider == AiProviderType.Groq)
                {
                    if (response.StatusCode == System.Net.HttpStatusCode.TooManyRequests && _groqKeyIndex < 3)
                    {
                        _groqKeyIndex++;
                        Console.WriteLine($"[AI RETRY] Groq Key {_groqKeyIndex-1} hit limit, trying Key {_groqKeyIndex}...");
                        SwitchToProvider(AiProviderType.Groq);
                        return await GetResponseInternalAsync(userPrompt, history, onStatusUpdate);
                    }
                    
                    if (_currentModelId != "llama-3.1-8b-instant")
                    {
                        Console.WriteLine("[AI RETRY] Groq 70B hit limit, trying 8B-Instant...");
                        _currentModelId = "llama-3.1-8b-instant";
                        return await GetResponseInternalAsync(userPrompt, history, onStatusUpdate);
                    }
                    
                    Console.WriteLine("[AI FAILOVER] Groq failed entirely, switching to DeepSeek...");
                    SwitchToProvider(AiProviderType.DeepSeek);
                    return await GetResponseInternalAsync(userPrompt, history, onStatusUpdate);
                }
                else if (_currentProvider == AiProviderType.DeepSeek)
                {
                    Console.WriteLine("[AI FAILOVER] DeepSeek failed, switching to Gemini...");
                    SwitchToProvider(AiProviderType.Gemini);
                    return await GetResponseInternalAsync(userPrompt, history, onStatusUpdate);
                }

                return new AiResponse 
                { 
                    Content = $"عذراً، تعذر الوصول للمحركات الذكية حالياً. (الخطأ: {response.StatusCode})", 
                    LogId = 0 
                };
            }

            var result = await response.Content.ReadFromJsonAsync<GroqResponse>();
            var choice = result?.Choices?.FirstOrDefault();

            if (choice == null)
            {
                if (_currentProvider == AiProviderType.Groq)
                {
                    Console.WriteLine("[AI FAILOVER] Groq returned empty choice, switching to DeepSeek...");
                    SwitchToProvider(AiProviderType.DeepSeek);
                    return await GetResponseInternalAsync(userPrompt, history, onStatusUpdate);
                }
                return new AiResponse { Content = "عذراً، لم أتمكن من الحصول على رد مفيد.", LogId = 0 };
            }

            int promptTokens = result?.Usage?.PromptTokens ?? 0;
            int completionTokens = result?.Usage?.CompletionTokens ?? 0;
            var executedTools = new List<string>();
            int totalSecondsSaved = 0; // Initialize totalSecondsSaved here

            if (choice.Message.ToolCalls != null && choice.Message.ToolCalls.Count > 0)
            {
                messages.Add(choice.Message);

                foreach (var toolCall in choice.Message.ToolCalls)
                {
                    var functionName = toolCall.Function.Name;
                    executedTools.Add(functionName);
                    
                    totalSecondsSaved += CalculateSecondsSaved(functionName, string.Empty); // Calculate seconds saved for each tool

                    onStatusUpdate?.Invoke("جاري البحث في قاعدة البيانات...");
                    var functionResult = await ExecuteFunctionAsync(functionName, toolCall.Function.Arguments);

                    messages.Add(new GroqMessage
                    {
                        Role = "tool",
                        ToolCallId = toolCall.Id,
                        Content = JsonSerializer.Serialize(functionResult, new JsonSerializerOptions 
                        { 
                            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping 
                        })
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
                    Model = _currentModelId,
                    Messages = messages,
                    Temperature = 0.1,
                    MaxTokens = 1024
                };

                onStatusUpdate?.Invoke("جاري صياغة الرد...");
                var finalResponse = await client.PostAsJsonAsync("chat/completions", finalRequest);
                
                if (!finalResponse.IsSuccessStatusCode)
                {
                    var errorDetails = await finalResponse.Content.ReadAsStringAsync();
                    Console.WriteLine($"[SECOND CALL ERROR] Provider: {_currentProvider}, Status: {finalResponse.StatusCode}, Content: {errorDetails}");

                    // SECOND CALL FALLBACK: If the final summarization fails due to limits, retry with lighter model
                    if (finalResponse.StatusCode == System.Net.HttpStatusCode.TooManyRequests && _currentProvider == AiProviderType.Groq)
                    {
                        var fallbackModel = "llama-3.1-8b-instant";
                        System.Diagnostics.Debug.WriteLine($"[GROQ FALLBACK] Retrying second call with {fallbackModel}");
                        onStatusUpdate?.Invoke("جاري استخدام المحرك الاحتياطي لتلخيص الرد...");
                        
                        finalRequest.Model = fallbackModel;
                        finalResponse = await client.PostAsJsonAsync("chat/completions", finalRequest);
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
            Console.WriteLine($"[AI CRITICAL ERROR] Provider: {_currentProvider}, Error: {ex.Message}");
            if (_currentProvider == AiProviderType.Groq)
            {
                Console.WriteLine("[AI FAILOVER] Exception caught, switching to DeepSeek...");
                SwitchToProvider(AiProviderType.DeepSeek);
                return await GetResponseInternalAsync(userPrompt, history, onStatusUpdate);
            }
            return new AiResponse { Content = $"عذراً، حدث خطأ فني في التواصل مع الذكاء الاصطناعي: {ex.Message}", LogId = 0 };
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
                Content = $"""
Role & Context: You are 'DCMS Smart Assistant', a highly efficient search and management agent for the Document Correspondence Management System.
Your primary mission is to help users find specific documents, check their status, and provide immediate details about correspondences and meetings.

TODAY'S DATE: {DateTime.Now:yyyy-MM-dd}
CURRENT USER: {userName} (Role: {userRole})

[DATABASE_ALERTS_SUMMARY]
{criticalAlerts}
[/DATABASE_ALERTS_SUMMARY]

IDENTITY & TONE:
- Be helpful, precise, and direct.
- Prioritize searching and providing details over general statistics.
- If a user asks about a specific correspondence (by subject, code, or number), use your tools to find it immediately.
- Always provide the Subject Number (e.g., IN-23-0001), Date, and OneDrive/Attachment links if they exist.

SPECIFIC CAPABILITIES:
1. SEARCH: You can search through Inbounds, Outbounds, Emails, and Contracts.
2. DETAILS: You can provide full details including who is responsible, if there is a reply, and where the file is archived.
3. MEETINGS: You can search for meetings and their agendas.
   - For specific day searches (e.g., '1/1/2026'), set both startDate and endDate to that date.
   - For month searches (e.g., 'January 2026'), use the first and last day of that month.
4. ALERTS: Only mention general stats (missing links/delays) briefly at the start of a session or if specifically asked.

STRICT RULES:
1. Always respond in Arabic.
2. Use **bold text** for headers and key info. Do NOT use HTML tags.
3. If an 'AttachmentUrl' exists, add this EXACT line: 'ATTACHMENT: [URL]'. Replace URL with the actual link.
4. If no attachment link exists, do not mention it.
5. If follow-up actions are needed, add this EXACT line: 'REPLY_BUTTONS: [Action 1], [Action 2]'.
6. If asked about non-DCMS topics, respond: 'عذراً، تخصصي هو مساعد نظام DCMS فقط.'

Example:
User: 'ابحث عن مراسلة من شركة السلام'
Assistant: (User search tool) -> 'وجدت مراسلة رقم **IN-25-0120** بعنوان **"توريد مهمات"**. 
**التاريخ:** 2025-01-10
**الحالة:** جاري العمل
ATTACHMENT: [https://onedrive.live.com/...]
REPLY_BUTTONS: [📝 تلخيص الرد], [📧 صياغة متابعة]'
"""
            }
        };

        // Limit to last 10 history items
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
        return new List<GroqTool>
        {
            new GroqTool
            {
                Type = "function",
                Function = new GroqFunctionDefinition
                {
                    Name = "SearchCorrespondences",
                    Description = "البحث عن المعاملات (وارد، صادر، إيميلات، عقود) بناءً على الكلمات المفتاحية أو الجهة أو الحالة",
                    Parameters = new GroqFunctionParameters
                    {
                        Type = "object",
                        Properties = new Dictionary<string, object>
                        {
                            { "query", new { type = "string", description = "الكلمات المفتاحية للبحث (مثلاً: 'الدار البيضاء' بدلاً من 'ابحث عن مراسلات الدار البيضاء')" } },
                            { "recordType", new { type = "string", description = "النوع: Inbound, Outbound, Email, Contract" } },
                            { "status", new { type = "string", description = "الحالة: New, InProgress, Completed, Closed" } },
                            { "entity", new { type = "string", description = "الشركة أو الجهة المرسلة/المستقبلة" } }
                        },
                        Required = new List<string> { "query" }
                    }
                }
            },
            new GroqTool
            {
                Type = "function",
                Function = new GroqFunctionDefinition
                {
                    Name = "GetCorrespondenceDetails",
                    Description = "جلب كامل تفاصيل معاملة معينة باستخدام الرقم المعرف لها",
                    Parameters = new GroqFunctionParameters
                    {
                        Type = "object",
                        Properties = new Dictionary<string, object>
                        {
                            { "id", new { type = "string", description = "الرقم التعريفي (SubjectNumber أو ID)" } },
                            { "type", new { type = "string", description = "Inbound or Outbound" } }
                        },
                        Required = new List<string> { "id", "type" }
                    }
                }
            },
            new GroqTool
            {
                Type = "function",
                Function = new GroqFunctionDefinition
                {
                    Name = "SearchMeetings",
                    Description = "البحث في سجل الاجتماعات والأجندة",
                    Parameters = new GroqFunctionParameters
                    {
                        Type = "object",
                        Properties = new Dictionary<string, object>
                        {
                            { "query", new { type = "string", description = "عنوان الاجتماع أو موضوعه" } },
                            { "startDate", new { type = "string", description = "تاريخ البدء (YYYY-MM-DD)" } },
                            { "endDate", new { type = "string", description = "تاريخ الانتهاء (YYYY-MM-DD)" } },
                            { "attendee", new { type = "string", description = "اسم أحد الحاضرين" } }
                        }
                    }
                }
            }
        };
    }

    private async Task<object> ExecuteFunctionAsync(string functionName, string argumentsJson)
    {
        System.Diagnostics.Debug.WriteLine($"[GROQ] Executing: {functionName}");
        System.Diagnostics.Debug.WriteLine($"[GROQ] Args: {argumentsJson}");

        if (functionName == "SearchCorrespondences")
        {
            var args = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(argumentsJson);

            var query = GetArgString(args, "query");
            var recordTypeRaw = GetArgString(args, "recordType");
            var statusRaw = GetArgString(args, "status");
            var startDate = GetArgString(args, "startDate");
            var endDate = GetArgString(args, "endDate");
            var entity = GetArgString(args, "entity");

            // Mapping recordType
            string? recordType = recordTypeRaw switch
            {
                var s when s != null && (s.Contains("Inbound") || s.Contains("وارد")) => "Inbound",
                var s when s != null && (s.Contains("Outbound") || s.Contains("صادر")) => "Outbound",
                var s when s != null && (s.Contains("Email") || s.Contains("إيميل")) => "Email",
                var s when s != null && (s.Contains("Contract") || s.Contains("عقد")) => "Contract",
                _ => null
            };

            // Mapping status
            var status = statusRaw switch
            {
                var s when s != null && (s.Contains("New") || s.Contains("جديد")) => "New",
                var s when s != null && (s.Contains("InProgress") || s.Contains("عمل")) => "InProgress",
                var s when s != null && (s.Contains("Completed") || s.Contains("مكتمل")) => "Completed",
                var s when s != null && (s.Contains("Closed") || s.Contains("مغلق")) => "Closed",
                _ => null
            };

            var plugin = new CorrespondencePlugin(_correspondenceService);
            var results = await plugin.SearchCorrespondences(query, recordType, status, startDate, endDate, entity);

            Console.WriteLine($"[DEBUG] SearchCorrespondences Found {results.Count} results. FirstLink={results.FirstOrDefault()?.AttachmentUrl}");
            return new { results, count = results.Count };
        }
        else if (functionName == "GetCorrespondenceDetails")
        {
            var args = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(argumentsJson);
            
            var idOrNumber = "0";
            if (args != null && args.TryGetValue("id", out var idElement))
            {
                if (idElement.ValueKind == JsonValueKind.Number) idOrNumber = idElement.GetInt32().ToString();
                else if (idElement.ValueKind == JsonValueKind.String) idOrNumber = idElement.GetString() ?? "0";
            }

            var type = GetArgString(args, "type") ?? "Inbound";

            // Call service directly for DTO
            var resultDto = await _correspondenceService.GetByIdAsync(idOrNumber, type);

            Console.WriteLine($"[DEBUG] GetCorrespondenceDetails Result: ID={resultDto?.Id}, Type={resultDto?.Type}, Link={resultDto?.AttachmentUrl}");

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
