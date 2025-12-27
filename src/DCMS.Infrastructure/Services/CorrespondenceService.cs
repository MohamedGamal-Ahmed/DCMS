using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using DCMS.Application.DTOs;
using DCMS.Application.Interfaces;
using DCMS.Domain.Entities;
using DCMS.Domain.Enums;
using DCMS.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace DCMS.Infrastructure.Services;

public class CorrespondenceService : ICorrespondenceService
{
    private readonly IDbContextFactory<DCMSDbContext> _contextFactory;
    private readonly ICurrentUserService _currentUserService;
    private readonly NumberingService _numberingService;

    public CorrespondenceService(IDbContextFactory<DCMSDbContext> contextFactory, ICurrentUserService currentUserService, NumberingService numberingService)
    {
        _contextFactory = contextFactory;
        _currentUserService = currentUserService;
        _numberingService = numberingService;
    }

    public async Task<List<AiSearchResultDto>> SearchAsync(
        string? query = null,
        string? recordType = null,
        CorrespondenceStatus? status = null,
        DateTime? startDate = null,
        DateTime? endDate = null,
        string? subject = null,
        string? code = null,
        string? fromEntity = null,
        string? toEntity = null,
        string? transferredTo = null)
    {
        var results = new List<AiSearchResultDto>();
        using var context = await _contextFactory.CreateDbContextAsync();

        // 1. Search Inbounds
        if (recordType == null || recordType.Equals("Inbound", StringComparison.OrdinalIgnoreCase))
        {
            var inQuery = context.Inbounds.AsNoTracking().AsQueryable();

            if (!string.IsNullOrEmpty(query))
            {
                // Primary Filter: Subject or SubjectNumber or Code
                inQuery = inQuery.Where(i => EF.Functions.ILike(i.Subject, $"%{query}%") || 
                                             EF.Functions.ILike(i.SubjectNumber, $"%{query}%") ||
                                             (i.Code != null && EF.Functions.ILike(i.Code, $"%{query}%")) ||
                                             (i.FromEntity != null && EF.Functions.ILike(i.FromEntity, $"%{query}%")));
                
                var keywords = query.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                                    .Where(k => k.Length > 2)
                                    .ToList();
                
                if (keywords.Count > 1)
                {
                    foreach (var k in keywords)
                    {
                        var keyword = k;
                        inQuery = inQuery.Where(i => EF.Functions.ILike(i.Subject, $"%{keyword}%") || 
                                                     EF.Functions.ILike(i.SubjectNumber, $"%{keyword}%") ||
                                                     (i.FromEntity != null && EF.Functions.ILike(i.FromEntity, $"%{keyword}%")));
                    }
                }
            }
            if (status.HasValue)
                inQuery = inQuery.Where(i => i.Status == status.Value);
            if (startDate.HasValue)
                inQuery = inQuery.Where(i => i.InboundDate >= startDate.Value.ToUniversalTime());
            if (endDate.HasValue)
                inQuery = inQuery.Where(i => i.InboundDate <= endDate.Value.ToUniversalTime());
            if (!string.IsNullOrEmpty(subject))
                inQuery = inQuery.Where(i => EF.Functions.ILike(i.Subject, $"%{subject}%"));
            if (!string.IsNullOrEmpty(fromEntity))
                inQuery = inQuery.Where(i => i.FromEntity != null && EF.Functions.ILike(i.FromEntity, $"%{fromEntity}%"));

            var inbounds = await inQuery.OrderByDescending(i => i.InboundDate).Take(10).ToListAsync();
            results.AddRange(inbounds.Select(i => new AiSearchResultDto
            {
                Id = i.Id.ToString(),
                Type = "Inbound",
                SubjectNumber = i.SubjectNumber,
                Subject = i.Subject,
                Date = i.InboundDate.ToString("yyyy-MM-dd"),
                FromOrTo = i.FromEntity,
                Status = i.Status.ToString(),
                AttachmentUrl = i.OriginalAttachmentUrl ?? i.ReplyAttachmentUrl ?? i.AttachmentUrl,
                Summary = $"وارد من {i.FromEntity} بتاريخ {i.InboundDate:yyyy-MM-dd}"
            }));
        }

        // 2. Search Outbounds
        if (recordType == null || recordType.Equals("Outbound", StringComparison.OrdinalIgnoreCase))
        {
            var outQuery = context.Outbounds.AsNoTracking().AsQueryable();

            if (!string.IsNullOrEmpty(query))
            {
                outQuery = outQuery.Where(o => EF.Functions.ILike(o.Subject, $"%{query}%") || 
                                               EF.Functions.ILike(o.SubjectNumber, $"%{query}%") ||
                                               (o.Code != null && EF.Functions.ILike(o.Code, $"%{query}%")) ||
                                               (o.ToEntity != null && EF.Functions.ILike(o.ToEntity, $"%{query}%")));

                var keywords = query.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                                    .Where(k => k.Length > 2)
                                    .ToList();

                if (keywords.Count > 1)
                {
                    foreach (var k in keywords)
                    {
                        var keyword = k;
                        outQuery = outQuery.Where(o => EF.Functions.ILike(o.Subject, $"%{keyword}%") || 
                                                       EF.Functions.ILike(o.SubjectNumber, $"%{keyword}%") ||
                                                       (o.ToEntity != null && EF.Functions.ILike(o.ToEntity, $"%{keyword}%")));
                    }
                }
            }
            if (startDate.HasValue)
                outQuery = outQuery.Where(o => o.OutboundDate >= startDate.Value.ToUniversalTime());
            if (endDate.HasValue)
                outQuery = outQuery.Where(o => o.OutboundDate <= endDate.Value.ToUniversalTime());
            if (!string.IsNullOrEmpty(subject))
                outQuery = outQuery.Where(o => EF.Functions.ILike(o.Subject, $"%{subject}%"));
            if (!string.IsNullOrEmpty(toEntity))
                outQuery = outQuery.Where(o => o.ToEntity != null && EF.Functions.ILike(o.ToEntity, $"%{toEntity}%"));

            var outbounds = await outQuery.OrderByDescending(o => o.OutboundDate).Take(10).ToListAsync();
            results.AddRange(outbounds.Select(o => new AiSearchResultDto
            {
                Id = o.Id.ToString(),
                Type = "Outbound",
                SubjectNumber = o.SubjectNumber,
                Subject = o.Subject,
                Date = o.OutboundDate.ToString("yyyy-MM-dd"),
                FromOrTo = o.ToEntity,
                Status = "N/A",
                AttachmentUrl = o.AttachmentUrls != null && o.AttachmentUrls.Count > 0 ? o.AttachmentUrls[0] : null,
                Summary = $"صادر إلى {o.ToEntity} بتاريخ {o.OutboundDate:yyyy-MM-dd}"
            }));
        }

        // 3. Search Emails
        if (recordType == null || recordType.Equals("Email", StringComparison.OrdinalIgnoreCase))
        {
            var emailQuery = context.Emails.AsNoTracking().AsQueryable();
            if (!string.IsNullOrEmpty(query))
            {
                emailQuery = emailQuery.Where(e => EF.Functions.ILike(e.Subject, $"%{query}%"));

                var keywords = query.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                                    .Where(k => k.Length > 2)
                                    .ToList();

                if (keywords.Count > 1)
                {
                    foreach (var k in keywords)
                    {
                        var keyword = k;
                        emailQuery = emailQuery.Where(e => EF.Functions.ILike(e.Subject, $"%{keyword}%"));
                    }
                }
            }
            var emails = await emailQuery.OrderByDescending(e => e.ReceivedDate).Take(10).ToListAsync();
            results.AddRange(emails.Select(e => new AiSearchResultDto
            {
                Id = e.Id.ToString(),
                Type = "Email",
                SubjectNumber = $"Email-{e.Id}",
                Subject = e.Subject,
                Date = e.ReceivedDate.ToString("yyyy-MM-dd"),
                FromOrTo = e.FromEmail,
                Status = e.Status,
                AttachmentUrl = e.AttachmentUrls != null && e.AttachmentUrls.Count > 0 ? e.AttachmentUrls[0] : null,
                Summary = $"إيميل من {e.FromEmail} إلى {e.ToEmail}"
            }));
        }

        // 4. Search Contracts
        if (recordType == null || recordType.Equals("Contract", StringComparison.OrdinalIgnoreCase))
        {
            var contractQuery = context.Contracts.AsNoTracking().AsQueryable();
            if (!string.IsNullOrEmpty(query))
            {
                contractQuery = contractQuery.Where(c => EF.Functions.ILike(c.ProjectName, $"%{query}%"));

                var keywords = query.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                                    .Where(k => k.Length > 2)
                                    .ToList();

                if (keywords.Count > 1)
                {
                    foreach (var k in keywords)
                    {
                        var keyword = k;
                        contractQuery = contractQuery.Where(c => EF.Functions.ILike(c.ProjectName, $"%{keyword}%"));
                    }
                }
            }
            var contracts = await contractQuery.OrderByDescending(c => c.SigningDate).Take(10).ToListAsync();
            results.AddRange(contracts.Select(c => new AiSearchResultDto
            {
                Id = c.Id.ToString(),
                Type = "Contract",
                SubjectNumber = $"CONT-{c.Id}",
                Subject = c.ProjectName,
                Date = c.SigningDate.ToString("yyyy-MM-dd"),
                FromOrTo = "N/A",
                Status = c.Status.ToString(),
                AttachmentUrl = c.AttachmentUrls != null && c.AttachmentUrls.Count > 0 ? c.AttachmentUrls[0] : null,
                Summary = $"عقد: {c.ProjectName} بتاريخ {c.SigningDate:yyyy-MM-dd}"
            }));
        }

        return results.OrderByDescending(r => r.Date).ToList();
    }

    public async Task<AiSearchResultDto?> GetByIdAsync(int id, string type)
    {
        return await GetByIdAsync(id.ToString(), type);
    }

    public async Task<AiSearchResultDto?> GetByIdAsync(string idOrNumber, string type)
    {
        using var context = await _contextFactory.CreateDbContextAsync();
        if (type.Equals("Inbound", StringComparison.OrdinalIgnoreCase))
        {
            // Try numeric ID first
            Inbound? i = null;
            if (int.TryParse(idOrNumber, out var numericId))
            {
                i = await context.Inbounds.AsNoTracking().FirstOrDefaultAsync(x => x.Id == numericId);
            }
            
            // Fallback: search by SubjectNumber
            if (i == null)
            {
                i = await context.Inbounds.AsNoTracking()
                    .FirstOrDefaultAsync(x => x.SubjectNumber.Contains(idOrNumber) || (x.Code != null && x.Code.Contains(idOrNumber)));
            }

            if (i == null) return null;
            return new AiSearchResultDto
            {
                Id = i.Id.ToString(),
                Type = "Inbound",
                SubjectNumber = i.SubjectNumber,
                Subject = i.Subject,
                Date = i.InboundDate.ToString("yyyy-MM-dd"),
                FromOrTo = i.FromEntity,
                Status = i.Status.ToString(),
                AttachmentUrl = i.OriginalAttachmentUrl ?? i.ReplyAttachmentUrl ?? i.AttachmentUrl,
                Summary = i.Reply
            };
        }
        else
        {
            Outbound? o = null;
            if (int.TryParse(idOrNumber, out var numericId))
            {
                o = await context.Outbounds.AsNoTracking().FirstOrDefaultAsync(x => x.Id == numericId);
            }
            
            // Fallback: search by SubjectNumber
            if (o == null)
            {
                o = await context.Outbounds.AsNoTracking()
                    .FirstOrDefaultAsync(x => x.SubjectNumber.Contains(idOrNumber) || (x.Code != null && x.Code.Contains(idOrNumber)));
            }

            if (o == null) return null;
            return new AiSearchResultDto
            {
                Id = o.Id.ToString(),
                Type = "Outbound",
                SubjectNumber = o.SubjectNumber,
                Subject = o.Subject,
                Date = o.OutboundDate.ToString("yyyy-MM-dd"),
                FromOrTo = o.ToEntity,
                Status = "N/A",
                AttachmentUrl = o.AttachmentUrls != null && o.AttachmentUrls.Count > 0 ? o.AttachmentUrls[0] : null
            };
        }
    }

    public async Task<int> CreateInboundAsync(string subject, string code, string fromEntity, string assignedEngineer)
    {
        using var context = await _contextFactory.CreateDbContextAsync();
        var generatedNumber = await _numberingService.GenerateNextInboundNumberAsync();

        var inbound = new Inbound
        {
            SubjectNumber = generatedNumber,
            Subject = subject,
            Code = code,
            FromEntity = fromEntity,
            FromEngineer = assignedEngineer,
            Category = InboundCategory.Posta,
            InboundDate = DateTime.UtcNow,
            Status = CorrespondenceStatus.New,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
            CreatedByUserId = _currentUserService.CurrentUserId
        };

        context.Inbounds.Add(inbound);
        await context.SaveChangesAsync();
        return inbound.Id;
    }

    public async Task<int> CreateOutboundAsync(string subject, string code, string toEntity)
    {
        using var context = await _contextFactory.CreateDbContextAsync();
        var generatedNumber = await _numberingService.GenerateNextOutboundNumberAsync();

        var outbound = new Outbound
        {
            SubjectNumber = generatedNumber,
            Subject = subject,
            Code = code,
            ToEntity = toEntity,
            OutboundDate = DateTime.UtcNow,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
            CreatedByUserId = _currentUserService.CurrentUserId
        };

        context.Outbounds.Add(outbound);
        await context.SaveChangesAsync();
        return outbound.Id;
    }
}
