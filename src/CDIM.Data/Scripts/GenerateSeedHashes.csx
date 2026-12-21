#!/usr/bin/env dotnet-script
// Run with:  dotnet script GenerateSeedHashes.csx
// Requires:  dotnet-script global tool (dotnet tool install -g dotnet-script)
//            BCrypt.Net-Next NuGet package
//
// Purpose: re-generate the BCrypt hashes for 001_InitialSchema.sql seed users.
//          Update the SQL file with the printed hashes before the first deployment.

#r "nuget: BCrypt.Net-Next, 4.0.3"

using BCrypt.Net;

var accounts = new[]
{
    ("admin@secova.com",  "Admin@123"),
    ("jane@secova.com",   "Manager@123"),
    ("bob@secova.com",    "Processor@123"),
};

Console.WriteLine("-- BCrypt hashes (work factor 12) --");
foreach (var (email, pwd) in accounts)
{
    string hash = BCrypt.HashPassword(pwd, workFactor: 12);
    Console.WriteLine($"{email,-28} {hash}");
}
