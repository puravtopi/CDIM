using System.Security.Cryptography;
using System.Text;
using CDIM.Core.Interfaces.Services;
using CDIM.Data;
using Dapper;
using Renci.SshNet;
using Renci.SshNet.Common;
using ClosedXML.Excel;

namespace CDIM.Infrastructure.Services;

public class SftpTestService : ISftpTestService
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);
    private readonly IDbConnectionFactory _db;

    private class TestRow
    {
        public DateTime TestedAt    { get; set; }
        public bool     Success     { get; set; }
        public string   SettingsHash { get; set; } = string.Empty;
    }

    public SftpTestService(IDbConnectionFactory db) => _db = db;

    // ── saved (encrypted) password ───────────────────────────────────────────
    // A password typed in the form wins; otherwise the saved one is used for Password logins.
    private async Task UseSavedPasswordAsync(SftpTestRequest r)
    {
        if (!string.IsNullOrEmpty(r.Password) || r.ClientPackageId <= 0) return;
        if (!string.Equals(r.AuthType, "Password", StringComparison.OrdinalIgnoreCase)) return;
        r.Password = await GetPasswordAsync(r.ClientPackageId);
    }

    public async Task SavePasswordAsync(int clientPackageId, string password, string? updatedBy)
    {
        if (clientPackageId <= 0 || string.IsNullOrEmpty(password)) return;
        using var conn = await _db.CreateAsync();
        await conn.ExecuteAsync("""
            INSERT INTO PackageSftpCredential (ClientPackageId, PasswordCipher, UpdatedAt, UpdatedBy)
            VALUES (@id, @cipher, @at, @by)
            ON DUPLICATE KEY UPDATE PasswordCipher = VALUES(PasswordCipher), UpdatedAt = VALUES(UpdatedAt), UpdatedBy = VALUES(UpdatedBy)
            """,
            new { id = clientPackageId, cipher = Protect(password), at = DateTime.Now, by = updatedBy });
    }

    public async Task<bool> HasPasswordAsync(int clientPackageId)
    {
        try
        {
            using var conn = await _db.CreateAsync();
            return await conn.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM PackageSftpCredential WHERE ClientPackageId = @clientPackageId", new { clientPackageId }) > 0;
        }
        catch { return false; }   // script 014 not run yet
    }

    public async Task ClearPasswordAsync(int clientPackageId)
    {
        using var conn = await _db.CreateAsync();
        await conn.ExecuteAsync("DELETE FROM PackageSftpCredential WHERE ClientPackageId = @clientPackageId", new { clientPackageId });
    }

    public async Task<string?> GetPasswordAsync(int clientPackageId)
    {
        try
        {
            using var conn = await _db.CreateAsync();
            var cipher = await conn.QueryFirstOrDefaultAsync<string>(
                "SELECT PasswordCipher FROM PackageSftpCredential WHERE ClientPackageId = @clientPackageId", new { clientPackageId });
            return string.IsNullOrEmpty(cipher) ? null : Unprotect(cipher);
        }
        catch { return null; }    // missing table, or the key changed
    }

    // AES-256-GCM. The key lives outside the database: env var CDIM_SFTP_KEY, else a key file that is
    // created once in C:\ProgramData\CDIM\sftp-secret.key (back that file up with the application).
    private static byte[]? _key;
    private static readonly object KeyLock = new();

    private static byte[] GetKey()
    {
        if (_key != null) return _key;
        lock (KeyLock)
        {
            if (_key != null) return _key;

            var env = Environment.GetEnvironmentVariable("CDIM_SFTP_KEY");
            if (!string.IsNullOrWhiteSpace(env))
                return _key = SHA256.HashData(Encoding.UTF8.GetBytes(env.Trim()));

            var dirs = new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "CDIM"),
                Path.Combine(AppContext.BaseDirectory, "App_Data")
            };
            foreach (var dir in dirs)
            {
                try
                {
                    var file = Path.Combine(dir, "sftp-secret.key");
                    if (File.Exists(file))
                        return _key = Convert.FromBase64String(File.ReadAllText(file).Trim());
                }
                catch { /* try the next location */ }
            }
            foreach (var dir in dirs)
            {
                try
                {
                    Directory.CreateDirectory(dir);
                    var file = Path.Combine(dir, "sftp-secret.key");
                    var fresh = RandomNumberGenerator.GetBytes(32);
                    File.WriteAllText(file, Convert.ToBase64String(fresh));
                    return _key = fresh;
                }
                catch { /* try the next location */ }
            }
            throw new InvalidOperationException("No place to store the SFTP encryption key. Set the CDIM_SFTP_KEY environment variable.");
        }
    }

    private static string Protect(string plain)
    {
        var data   = Encoding.UTF8.GetBytes(plain);
        var nonce  = RandomNumberGenerator.GetBytes(12);
        var tag    = new byte[16];
        var cipher = new byte[data.Length];
        using var aes = new AesGcm(GetKey(), 16);
        aes.Encrypt(nonce, data, cipher, tag);
        return Convert.ToBase64String(nonce.Concat(tag).Concat(cipher).ToArray());
    }

    private static string Unprotect(string text)
    {
        var all    = Convert.FromBase64String(text);
        var nonce  = all[..12];
        var tag    = all[12..28];
        var cipher = all[28..];
        var plain  = new byte[cipher.Length];
        using var aes = new AesGcm(GetKey(), 16);
        aes.Decrypt(nonce, cipher, tag, plain);
        return Encoding.UTF8.GetString(plain);
    }

    // ── reading the header row of the sample file (read-only) ───────────────
    public async Task<SftpHeaderResult> ReadHeaderAsync(SftpTestRequest request, string filePath, string? fileType,
                                                        string? delimiter, string? sheetName)
    {
        await UseSavedPasswordAsync(request);
        return await Task.Run(() => ReadHeader(request, filePath, fileType, delimiter, sheetName));
    }

    private const long MaxExcelBytes = 50L * 1024 * 1024;

    private static SftpHeaderResult ReadHeader(SftpTestRequest r, string filePath, string? fileType,
                                               string? delimiter, string? sheetName)
    {
        var res = new SftpHeaderResult();
        SftpHeaderResult Fail(string m) { res.Success = false; res.Message = m; return res; }

        var host = (r.Host ?? "").Trim();
        var user = (r.Username ?? "").Trim();
        var port = r.Port is > 0 and <= 65535 ? r.Port : 22;
        var path = (filePath ?? "").Trim().Replace('\\', '/');
        if (path.Length == 0) return Fail("No sample file is set. Choose one in Package Settings with Browse SFTP.");
        if (host.Length == 0 || user.Length == 0) return Fail("Enter the SFTP Host and Username in Package Settings first.");
        res.FileName = path[(path.LastIndexOf('/') + 1)..];

        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext is ".gpg" or ".pgp") return Fail("The sample file is encrypted (.gpg). Pick an unencrypted sample file to read its header.");
        if (ext == ".xls")           return Fail(".xls (old Excel format) cannot be read. Save the sample as .xlsx or .csv.");

        bool excel = ext is ".xlsx" or ".xlsm";
        bool text  = ext is ".csv" or ".txt" or ".tsv" or ".psv" or ".dat";
        if (!excel && !text)
        {
            if (string.Equals(fileType, "Excel", StringComparison.OrdinalIgnoreCase)) excel = true;
            else if (string.Equals(fileType, "CSV", StringComparison.OrdinalIgnoreCase)) text = true;
            else return Fail("This file type is not supported for reading a header (use .xlsx, .csv, .txt, .tsv or .psv).");
        }

        AuthenticationMethod method;
        try
        {
            if (!string.Equals(r.AuthType, "Password", StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(r.PrivateKey)) return Fail("Paste the private key in the SFTP test box to read the file.");
                using var ms = new MemoryStream(Encoding.UTF8.GetBytes(r.PrivateKey.Trim() + "\n"));
                var key = string.IsNullOrEmpty(r.Passphrase) ? new PrivateKeyFile(ms) : new PrivateKeyFile(ms, r.Passphrase);
                method = new PrivateKeyAuthenticationMethod(user, key);
            }
            else
            {
                if (string.IsNullOrEmpty(r.Password)) return Fail("Enter the SFTP password to read the file.");
                method = new PasswordAuthenticationMethod(user, r.Password);
            }
        }
        catch (Exception ex) { return Fail("The private key could not be read: " + ex.Message); }

        var info = new ConnectionInfo(host, port, user, method) { Timeout = Timeout };
        using var client = new SftpClient(info) { OperationTimeout = Timeout };
        client.HostKeyReceived += (_, e) => e.CanTrust = true;

        try
        {
            client.Connect();
            if (!client.Exists(path)) return Fail($"{path} was not found on the server.");
            var attrs = client.GetAttributes(path);
            if (attrs.IsDirectory) return Fail($"{path} is a folder, not a file.");

            using var remote = client.OpenRead(path);
            List<string> cols;

            if (excel)
            {
                if (attrs.Size > MaxExcelBytes) return Fail("The sample file is larger than 50 MB.");
                using var mem = new MemoryStream();
                remote.CopyTo(mem);
                mem.Position = 0;
                using var wb = new XLWorkbook(mem);
                IXLWorksheet? ws = null;
                if (!string.IsNullOrWhiteSpace(sheetName))
                    wb.TryGetWorksheet(sheetName.Trim(), out ws);
                if (ws == null && !string.IsNullOrWhiteSpace(sheetName))
                    return Fail($"Sheet \"{sheetName.Trim()}\" was not found in the file. Sheets: " +
                                string.Join(", ", wb.Worksheets.Select(w => w.Name)) + ".");
                ws ??= wb.Worksheets.First();
                res.Sheet = ws.Name;

                var first = ws.FirstRowUsed();
                if (first == null) return Fail("The sheet is empty.");
                int last = first.LastCellUsed()?.Address.ColumnNumber ?? 0;
                cols = new List<string>();
                for (int c = 1; c <= last; c++)
                {
                    var t = first.Cell(c).GetFormattedString().Trim();
                    if (t.Length > 0) cols.Add(t);
                }
            }
            else
            {
                using var reader = new StreamReader(remote, Encoding.UTF8, true, 65536);
                string? line;
                do { line = reader.ReadLine(); } while (line != null && line.Trim().Length == 0);
                if (line == null) return Fail("The file is empty.");
                line = line.TrimStart('\uFEFF');

                char d;
                var dl = delimiter ?? "";
                if (dl.Length > 0) d = dl[0];
                else if (ext == ".tsv") d = '\t';
                else if (ext == ".psv") d = '|';
                else d = new[] { ',', '\t', '|', ';' }.OrderByDescending(x => line.Count(ch => ch == x)).First();

                cols = SplitLine(line, d).Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
            }

            try { client.Disconnect(); } catch { /* ignore */ }

            if (cols.Count == 0) return Fail("No header columns were found in the first row.");
            res.Columns = cols;
            res.Success = true;
            res.Message = $"Found {cols.Count} column{(cols.Count == 1 ? "" : "s")} in {res.FileName}" +
                          (res.Sheet != null ? $" (sheet {res.Sheet})" : "") + ".";
            return res;
        }
        catch (SshAuthenticationException) { return Fail("Login refused - check the username and password."); }
        catch (SftpPermissionDeniedException) { return Fail("Permission denied reading " + path); }
        catch (Exception ex) when (ex is System.Net.Sockets.SocketException or SshConnectionException
                                      or SshOperationTimeoutException or TimeoutException or ProxyException)
        { return Fail($"Could not connect to {host}:{port}. {ex.Message}"); }
        catch (InvalidDataException) { return Fail("The file could not be read as an Excel workbook."); }
        catch (Exception ex) { return Fail("Could not read the header: " + ex.Message); }
    }

    private static List<string> SplitLine(string line, char delimiter)
    {
        var result = new List<string>();
        var sb = new StringBuilder();
        bool quoted = false;
        for (int i = 0; i < line.Length; i++)
        {
            char ch = line[i];
            if (quoted)
            {
                if (ch == '"' && i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; }
                else if (ch == '"') quoted = false;
                else sb.Append(ch);
            }
            else if (ch == '"') quoted = true;
            else if (ch == delimiter) { result.Add(sb.ToString()); sb.Clear(); }
            else sb.Append(ch);
        }
        result.Add(sb.ToString());
        return result;
    }

    // ── browsing (read-only) ─────────────────────────────────────────────────
    public async Task<SftpBrowseResult> BrowseAsync(SftpTestRequest request, string? path)
    {
        await UseSavedPasswordAsync(request);
        return await Task.Run(() => Browse(request, path));
    }

    private static SftpBrowseResult Browse(SftpTestRequest r, string? path)
    {
        var res = new SftpBrowseResult();
        SftpBrowseResult Fail(string m) { res.Success = false; res.Message = m; return res; }

        var host = (r.Host ?? "").Trim();
        var user = (r.Username ?? "").Trim();
        var port = r.Port is > 0 and <= 65535 ? r.Port : 22;
        if (host.Length == 0) return Fail("Enter the Host first.");
        if (user.Length == 0) return Fail("Enter the Username first.");

        AuthenticationMethod method;
        try
        {
            if (!string.Equals(r.AuthType, "Password", StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(r.PrivateKey))
                    return Fail("Paste the private key in the test box to browse with key authentication.");
                using var ms = new MemoryStream(Encoding.UTF8.GetBytes(r.PrivateKey.Trim() + "\n"));
                var key = string.IsNullOrEmpty(r.Passphrase) ? new PrivateKeyFile(ms) : new PrivateKeyFile(ms, r.Passphrase);
                method = new PrivateKeyAuthenticationMethod(user, key);
            }
            else
            {
                if (string.IsNullOrEmpty(r.Password))
                    return Fail("Enter the password in the test box to browse the server.");
                method = new PasswordAuthenticationMethod(user, r.Password);
            }
        }
        catch (Exception ex) { return Fail("The private key could not be read: " + ex.Message); }

        // normalise: forward slashes, leading slash, no trailing slash (except root)
        var p = (path ?? "").Trim().Replace('\\', '/');
        if (p.Length == 0) p = "/";
        if (!p.StartsWith('/')) p = "/" + p;
        if (p.Length > 1) p = p.TrimEnd('/');

        var info = new ConnectionInfo(host, port, user, method) { Timeout = Timeout };
        using var client = new SftpClient(info) { OperationTimeout = Timeout };
        client.HostKeyReceived += (_, e) => e.CanTrust = true;

        try
        {
            client.Connect();

            // a path that is a file (or missing) falls back to the nearest folder that exists
            while (p.Length > 1 && (!client.Exists(p) || !client.GetAttributes(p).IsDirectory))
                p = p.Contains('/') && p.LastIndexOf('/') > 0 ? p[..p.LastIndexOf('/')] : "/";

            var items = client.ListDirectory(p)
                .Where(f => f.Name != "." && f.Name != "..")
                .OrderByDescending(f => f.IsDirectory)
                .ThenBy(f => f.Name, StringComparer.OrdinalIgnoreCase)
                .Take(500);

            foreach (var f in items)
                res.Entries.Add(new SftpBrowseEntry
                {
                    Name        = f.Name,
                    Path        = (p == "/" ? "" : p) + "/" + f.Name,
                    IsDirectory = f.IsDirectory,
                    Size        = f.IsDirectory ? 0 : f.Length,
                    Modified    = f.LastWriteTime
                });

            res.Path    = p;
            res.Parent  = p == "/" ? null : (p.LastIndexOf('/') <= 0 ? "/" : p[..p.LastIndexOf('/')]);
            res.Success = true;
            try { client.Disconnect(); } catch { /* ignore */ }
            return res;
        }
        catch (SshAuthenticationException) { return Fail("Login refused - check the username and password."); }
        catch (SftpPermissionDeniedException) { return Fail("Permission denied on " + p); }
        catch (Exception ex) when (ex is System.Net.Sockets.SocketException or SshConnectionException
                                      or SshOperationTimeoutException or TimeoutException or ProxyException)
        { return Fail($"Could not connect to {host}:{port}. {ex.Message}"); }
        catch (Exception ex) { return Fail("Browse failed: " + ex.Message); }
    }

    // ── the live test ────────────────────────────────────────────────────────
    public async Task<SftpTestResult> TestAsync(SftpTestRequest request)
    {
        await UseSavedPasswordAsync(request);
        return await Task.Run(() => Run(request));
    }

    private static SftpTestResult Run(SftpTestRequest r)
    {
        var res = new SftpTestResult { TestedAt = DateTime.Now };
        void Step(string name, bool ok, string detail) =>
            res.Steps.Add(new SftpTestStep { Name = name, Ok = ok, Detail = detail });
        SftpTestResult Fail(string message) { res.Success = false; res.Message = message; return res; }

        var host = (r.Host ?? "").Trim();
        var user = (r.Username ?? "").Trim();
        var port = r.Port is > 0 and <= 65535 ? r.Port : 22;
        if (host.Length == 0) return Fail("Host is required.");
        if (user.Length == 0) return Fail("Username is required.");

        // ── credentials (used for this test only) ──
        AuthenticationMethod method;
        string authLabel;
        try
        {
            if (!string.Equals(r.AuthType, "Password", StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(r.PrivateKey))
                    return Fail("Paste the private key in the test box to test key authentication.");
                using var ms = new MemoryStream(Encoding.UTF8.GetBytes(r.PrivateKey.Trim() + "\n"));
                var key = string.IsNullOrEmpty(r.Passphrase) ? new PrivateKeyFile(ms) : new PrivateKeyFile(ms, r.Passphrase);
                method = new PrivateKeyAuthenticationMethod(user, key);
                authLabel = "SSH key";
            }
            else
            {
                if (string.IsNullOrEmpty(r.Password))
                    return Fail("Enter the password in the test box to test password authentication.");
                method = new PasswordAuthenticationMethod(user, r.Password);
                authLabel = "password";
            }
        }
        catch (Exception ex)
        {
            return Fail("The private key could not be read: " + ex.Message);
        }

        var info = new ConnectionInfo(host, port, user, method) { Timeout = Timeout };
        using var client = new SftpClient(info) { OperationTimeout = Timeout };

        var fingerprint = string.Empty;
        client.HostKeyReceived += (_, e) => { fingerprint = e.FingerPrintSHA256; e.CanTrust = true; };

        // ── connect + authenticate ──
        try
        {
            client.Connect();
            Step("Connect", true, $"{host}:{port} reachable" + (fingerprint.Length > 0 ? $" · host key SHA256:{fingerprint}" : ""));
            Step("Authenticate", true, $"Logged in as {user} using {authLabel}");
        }
        catch (SshAuthenticationException)
        {
            if (fingerprint.Length > 0) Step("Connect", true, $"{host}:{port} reachable");
            Step("Authenticate", false, $"Login refused for {user} - check the username and {authLabel}");
            return Fail("Authentication failed. Check the username and " + authLabel + ".");
        }
        catch (Exception ex) when (ex is System.Net.Sockets.SocketException or SshConnectionException
                                      or SshOperationTimeoutException or TimeoutException or ProxyException)
        {
            Step("Connect", false, ex.Message);
            return Fail($"Could not connect to {host}:{port}. {ex.Message}");
        }
        catch (Exception ex)
        {
            Step("Connect", false, ex.Message);
            return Fail("Connection error: " + ex.Message);
        }

        // ── folders ──
        void Folder(string label, string? path, bool countFiles)
        {
            var p = (path ?? "").Trim();
            if (p.Length == 0) { Step(label, false, "Folder is not set"); return; }
            try
            {
                if (!client.Exists(p)) { Step(label, false, $"{p} was not found on the server"); return; }
                if (!client.GetAttributes(p).IsDirectory) { Step(label, false, $"{p} is a file, not a folder"); return; }

                if (countFiles)
                {
                    int n = client.ListDirectory(p).Count(f => f.IsRegularFile);
                    Step(label, true, $"{p} found · {n} file{(n == 1 ? "" : "s")} waiting");
                }
                else Step(label, true, $"{p} found");
            }
            catch (SftpPermissionDeniedException) { Step(label, false, $"Permission denied on {p}"); }
            catch (Exception ex)                  { Step(label, false, $"{p}: {ex.Message}"); }
        }

        Folder("Pickup folder",  r.PickupFolder,  true);
        Folder("Archive folder", r.ArchiveFolder, false);
        Folder("Output folder",  r.OutputFolder,  false);

        try { client.Disconnect(); } catch { /* ignore */ }

        int ok = res.Steps.Count(s => s.Ok);
        res.Success = res.Steps.All(s => s.Ok);
        res.Message = res.Success
            ? $"SFTP connection OK - all {res.Steps.Count} checks passed."
            : $"{ok} of {res.Steps.Count} checks passed. " + res.Steps.First(s => !s.Ok).Detail + ".";
        return res;
    }

    // ── remembering the result ───────────────────────────────────────────────
    public static string Hash(string? host, int port, string? username, string? authType,
                              string? pickup, string? archive, string? output)
    {
        static string N(string? s) => (s ?? "").Trim().TrimEnd('/').ToLowerInvariant();
        var text = string.Join("|", N(host), port, N(username), N(authType), N(pickup), N(archive), N(output));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
    }

    public async Task SaveResultAsync(int clientPackageId, SftpTestRequest r, SftpTestResult result)
    {
        if (clientPackageId <= 0) return;
        try
        {
            var message = result.Message.Length > 500 ? result.Message[..500] : result.Message;
            using var conn = await _db.CreateAsync();
            await conn.ExecuteAsync("""
                INSERT INTO PackageSftpTest (ClientPackageId, TestedAt, Success, SettingsHash, Message)
                VALUES (@id, @at, @ok, @hash, @msg)
                ON DUPLICATE KEY UPDATE TestedAt = VALUES(TestedAt), Success = VALUES(Success),
                                        SettingsHash = VALUES(SettingsHash), Message = VALUES(Message)
                """,
                new
                {
                    id   = clientPackageId,
                    at   = result.TestedAt,
                    ok   = result.Success,
                    hash = Hash(r.Host, r.Port, r.Username, r.AuthType, r.PickupFolder, r.ArchiveFolder, r.OutputFolder),
                    msg  = message
                });
        }
        catch { /* the test itself still worked - only the remembered status is lost (script 013 not run) */ }
    }

    public async Task<DateTime?> GetValidTestedAtAsync(int clientPackageId, string? host, int port, string? username,
                                                       string? authType, string? pickup, string? archive, string? output)
    {
        try
        {
            using var conn = await _db.CreateAsync();
            var row = await conn.QueryFirstOrDefaultAsync<TestRow>(
                "SELECT TestedAt, Success, SettingsHash FROM PackageSftpTest WHERE ClientPackageId = @clientPackageId",
                new { clientPackageId });
            if (row is null || !row.Success) return null;
            return row.SettingsHash == Hash(host, port, username, authType, pickup, archive, output)
                ? row.TestedAt : null;
        }
        catch { return null; }
    }
}
