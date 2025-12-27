using System;
using Npgsql;

string connString = "Host=ep-young-art-aecz9due-pooler.c-2.us-east-2.aws.neon.tech;Database=neondb;Username=neondb_owner;Password=npg_oYJCpu73ersf;SSL Mode=Require;Trust Server Certificate=true";

using (var conn = new NpgsqlConnection(connString))
{
    conn.Open();
    using (var cmd = new NpgsqlCommand("SELECT \"SubjectNumber\", \"AttachmentUrl\", \"OriginalAttachmentUrl\", \"ReplyAttachmentUrl\", \"Subject\" FROM \"Inbounds\" WHERE \"SubjectNumber\" LIKE '%1871%'", conn))
    using (var reader = cmd.ExecuteReader())
    {
        while (reader.Read())
        {
            Console.WriteLine($"Record: {reader["SubjectNumber"]}");
            Console.WriteLine($"  AttachmentUrl: '{reader["AttachmentUrl"]}'");
            Console.WriteLine($"  Original: '{reader["OriginalAttachmentUrl"]}'");
            Console.WriteLine($"  Reply: '{reader["ReplyAttachmentUrl"]}'");
            Console.WriteLine($"  Subject: {reader["Subject"]}");
        }
    }
}
