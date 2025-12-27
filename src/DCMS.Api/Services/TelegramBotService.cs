using DCMS.Application.Interfaces;
using DCMS.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Telegram.Bot;
using Telegram.Bot.Polling;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using Telegram.Bot.Types.ReplyMarkups;

namespace DCMS.Api.Services;

public class TelegramBotService : BackgroundService
{
    private readonly ITelegramBotClient _botClient;
    private readonly ILogger<TelegramBotService> _logger;
    private readonly IServiceProvider _serviceProvider;
    private readonly string _botToken;

    public TelegramBotService(
        IConfiguration configuration,
        ILogger<TelegramBotService> logger,
        IServiceProvider serviceProvider)
    {
        _logger = logger;
        _serviceProvider = serviceProvider;
        _botToken = configuration["Telegram:BotToken"] ?? string.Empty;
        
        if (!string.IsNullOrEmpty(_botToken))
        {
            _botClient = new TelegramBotClient(_botToken);
        }
        else
        {
            _logger.LogWarning("Telegram Bot Token is missing in appsettings.json");
            _botClient = null!;
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (_botClient == null) return;

        var me = await _botClient.GetMe(stoppingToken);
        _logger.LogInformation("Bot started: @{Username}", me.Username);

        var receiverOptions = new ReceiverOptions
        {
            AllowedUpdates = Array.Empty<UpdateType>() // Receive all update types
        };

        _botClient.StartReceiving(
            updateHandler: HandleUpdateAsync,
            errorHandler: HandlePollingErrorAsync,
            receiverOptions: receiverOptions,
            cancellationToken: stoppingToken
        );
    }

    private async Task HandleUpdateAsync(ITelegramBotClient botClient, Update update, CancellationToken cancellationToken)
    {
        if (update.Message is not { Text: { } messageText } message)
            return;

        var chatId = message.Chat.Id.ToString();
        _logger.LogInformation("Received message from {ChatId}: {Text}", chatId, messageText);

        using var scope = _serviceProvider.CreateScope();
        var contextFactory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<DCMSDbContext>>();
        var aiService = scope.ServiceProvider.GetRequiredService<IAiService>();
        var userService = (RemoteCurrentUserService)scope.ServiceProvider.GetRequiredService<ICurrentUserService>();

        using var dbContext = await contextFactory.CreateDbContextAsync(cancellationToken);
        var user = await dbContext.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.TelegramChatId == chatId, cancellationToken);

        if (user == null)
        {
            await botClient.SendMessage(
                chatId: message.Chat.Id,
                text: $"⚠️ عذراً، هذا الحساب غير مسجل في نظام DCMS.\nرقم التعريف الخاص بك هو: `{chatId}`\nيرجى تزويد مدير النظام بهذا الرقم لتفعيل الخدمة لك.",
                parseMode: ParseMode.Markdown,
                cancellationToken: cancellationToken);
            return;
        }

        if (!user.IsActive)
        {
            await botClient.SendMessage(
                chatId: message.Chat.Id,
                text: "🚫 حسابك معطل حالياً. يرجى التواصل مع الإدارة.",
                cancellationToken: cancellationToken);
            return;
        }

        // Set user context for the AI service
        userService.SetUser(user.Id, user.Username, user.FullName ?? user.Username, user.Role.ToString());

        try
        {
            await botClient.SendChatAction(message.Chat.Id, ChatAction.Typing, cancellationToken: cancellationToken);
            
            // Get AI response
            var response = await aiService.GetResponseAsync(messageText, new List<DCMS.Application.Interfaces.ChatMessage>(), status => {
                _logger.LogInformation("AI Status: {Status}", status);
            });

            // 1. Process Markers before Encoding
            var content = response.Content;
            
            // PREEMPTIVE SAFETY: Remove any <a> tags the AI might have stubbornly included
            content = System.Text.RegularExpressions.Regex.Replace(content, @"<a\s+.*?>", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            content = System.Text.RegularExpressions.Regex.Replace(content, @"</a>", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

            string? attachmentUrl = null;
            var replyButtons = new List<string>();

            // Extract Attachment URL
            // Very robust regex: catches ATTACHMENT: URL or ATTACHMENT: [URL]
            var attachMatch = System.Text.RegularExpressions.Regex.Match(content, @"ATTACHMENT:\s*\[?(\s*https?://[^\s\]]+)\]?", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (attachMatch.Success)
            {
                attachmentUrl = attachMatch.Groups[1].Value.Trim();
                content = content.Replace(attachMatch.Value, "").Trim();
            }

            // Extract Reply Buttons
            var buttonsMatch = System.Text.RegularExpressions.Regex.Match(content, @"REPLY_BUTTONS:\s*(.*)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (buttonsMatch.Success)
            {
                var buttonsPart = buttonsMatch.Groups[1].Value;
                replyButtons = System.Text.RegularExpressions.Regex.Matches(buttonsPart, @"\[(.*?)\]")
                    .Select(m => m.Groups[1].Value.Trim())
                    .ToList();
                content = content.Replace(buttonsMatch.Value, "").Trim();
            }

            // 2. Escape only necessary characters to avoid Arabic text corruption
            var cleanContent = content
                .Replace("&", "&amp;")
                .Replace("<", "&lt;")
                .Replace(">", "&gt;");
            
            // 3. Convert **bold** to <b>
            cleanContent = System.Text.RegularExpressions.Regex.Replace(cleanContent, @"\*\*(.*?)\*\*", "<b>$1</b>");

            // 4. Build Keyboard
            var inlineButtons = new List<List<InlineKeyboardButton>>();

            if (!string.IsNullOrEmpty(attachmentUrl))
            {
                inlineButtons.Add(new List<InlineKeyboardButton> 
                { 
                    InlineKeyboardButton.WithUrl("🔗 عرض المرفق (OneDrive)", attachmentUrl) 
                });
            }

            if (replyButtons.Any())
            {
                var row = replyButtons.Select(txt => InlineKeyboardButton.WithCallbackData(txt, $"action_{txt}")).ToList();
                inlineButtons.Add(row);
            }

            var keyboard = inlineButtons.Any() ? new InlineKeyboardMarkup(inlineButtons) : null;

            Console.WriteLine($"[VERSION 5.5] Final Text Sent: {cleanContent}");
            if (attachmentUrl != null) Console.WriteLine($"[DEBUG] Attachment URL: {attachmentUrl}");

            await botClient.SendMessage(
                chatId: message.Chat.Id,
                text: cleanContent,
                parseMode: ParseMode.Html,
                replyMarkup: keyboard,
                cancellationToken: cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error processing AI request");
            await botClient.SendMessage(
                chatId: message.Chat.Id,
                text: "❌ عذراً، حدث خطأ أثناء معالجة طلبك. يرجى المحاولة لاحقاً.",
                cancellationToken: cancellationToken);
        }
    }

    private Task HandlePollingErrorAsync(ITelegramBotClient botClient, Exception exception, CancellationToken cancellationToken)
    {
        _logger.LogError(exception, "Telegram Bot Polling Error");
        return Task.CompletedTask;
    }
}
