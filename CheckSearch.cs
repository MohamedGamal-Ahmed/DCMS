using Npgsql;
using System;

string connString = "Host=localhost;Database=dcms_db;Username=postgres;Password=postgres";
using var conn = new NpgsqlConnection(connString);
conn.Open();

Console.WriteLine("--- SEARCHING FOR 'الدار' ---");
using (var cmd = new NpgsqlCommand("SELECT subject, subject_number FROM dcms.inbound WHERE subject ILIKE '%الدار%'", conn))
using (var reader = cmd.ExecuteReader())
{
    while (reader.Read())
    {
        Console.WriteLine($"Inbound: {reader.GetString(1)} | Subject: {reader.GetString(0)}");
    }
}

Console.WriteLine("\n--- SEARCHING FOR 'المغرب' ---");
using (var cmd = new NpgsqlCommand("SELECT subject, subject_number, from_entity FROM dcms.inbound WHERE subject ILIKE '%المغرب%' OR from_entity ILIKE '%المغرب%'", conn))
using (var reader = cmd.ExecuteReader())
{
    while (reader.Read())
    {
        Console.WriteLine($"Inbound: {reader.GetString(1)} | From: {reader.GetString(2)} | Subject: {reader.GetString(0)}");
    }
}
