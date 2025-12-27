using System;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using DCMS.Infrastructure.Data;
using DCMS.Domain.Entities;
using System.IO;

var builder = new ConfigurationBuilder()
    .SetBasePath(Directory.GetCurrentDirectory())
    .AddJsonFile("src/DCMS.Api/appsettings.json", optional: false);

var configuration = builder.Build();
var connectionString = configuration.GetConnectionString("DefaultConnection");

var services = new ServiceCollection();
services.AddDbContext<DCMSDbContext>(options =>
    options.UseNpgsql(connectionString));

var serviceProvider = services.BuildServiceProvider();
using var scope = serviceProvider.CreateScope();
var db = scope.ServiceProvider.GetRequiredService<DCMSDbContext>();

var record = await db.Inbounds
    .Where(i => i.SubjectNumber.Contains("1871"))
    .FirstOrDefaultAsync();

if (record == null)
{
    Console.WriteLine("Record 1871 not found.");
}
else
{
    Console.WriteLine($"Found Record: {record.SubjectNumber}");
    Console.WriteLine($"OriginalAttachmentUrl: '{record.OriginalAttachmentUrl}'");
    Console.WriteLine($"ReplyAttachmentUrl: '{record.ReplyAttachmentUrl}'");
    Console.WriteLine($"AttachmentUrl (OLD): '{record.AttachmentUrl}'");
    Console.WriteLine($"Subject: {record.Subject}");
}
