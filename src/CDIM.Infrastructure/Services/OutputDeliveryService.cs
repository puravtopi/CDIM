using System.Globalization;
using CDIM.Core.Interfaces.Services;
using Microsoft.Extensions.Logging;
using Renci.SshNet;
using Renci.SshNet.Common;

namespace CDIM.Infrastructure.Services;

/// <summary>
/// After an approver approves a run, uploads the scrubbed file to the package's SFTP Output Folder
/// (Package Settings), marks the run Delivered and reports the result to the notification tray.
/// </summary>
public class OutputDeliveryService : IOutputDeliveryService
{
    private static readonly TimeSpan SftpTimeout = TimeSpan.FromSeconds(30);

    private readonly IFileRunService       _runs;
    private readonly IClientPackageService _pkgSvc;
    private readonly ISftpTestService      _sftp;
    private readonly INotificationService  _notes;
    private readonly IPackageHistoryService _history;
    private readonly ILogger<OutputDeliveryService> _logger;

    public OutputDeliveryService(IFileRunService runs, IClientPackageService pkgSvc, ISftpTestService sftp,
                                 INotificationService notes, IPackageHistoryService history, ILogger<OutputDeliveryService> logger)
    {
        _history = history; _runs = runs; _pkgSvc = pkgSvc; _sftp = sftp; _notes = notes; _logger = logger;
    }

    private static string Norm(string? folder)
    {
        var f = (folder ?? string.Empty).Trim().Replace('\\', '/');
        if (f.Length > 1) f = f.TrimEnd('/');
        return f.Length == 0 ? "/" : (f.StartsWith('/') ? f : "/" + f);
    }

    public async Task<DeliveryResult> DeliverAsync(int fileRunId)
    {
        var result = new DeliveryResult();
        string source = $"Run #{fileRunId}";
        int? pkgId = null;
        try
        {
            var run = await _runs.GetRunAsync(fileRunId);
            if (run == null) { result.Message = "The run was not found."; return result; }
            pkgId = run.ClientPackageId;
            source = $"{run.ClientName}" + (string.IsNullOrEmpty(run.PackageName) ? "" : " — " + run.PackageName);

            async Task<DeliveryResult> Fail(string message)
            {
                result.Success = false;
                result.Message = message;
                await _notes.AddAsync("error", $"Approved file #{fileRunId} was not delivered", message, pkgId, fileRunId, source,
                                      $"/Approval/Index?review={fileRunId}");
                await _history.LogAsync(pkgId ?? 0, "System (delivery)", $"Output file NOT delivered (run #{fileRunId})", message);
                return result;
            }

            if (!run.ClientPackageId.HasValue)  return await Fail("This run is not linked to a package, so its Output Folder is unknown.");
            if (string.IsNullOrEmpty(run.OutputFilePath) || !File.Exists(run.OutputFilePath))
                return await Fail("The scrubbed file is no longer available on the server. Process the source file again.");

            var pkg = await _pkgSvc.GetPackageAsync(run.ClientPackageId.Value);
            if (pkg == null) return await Fail("The package was not found.");
            if (string.IsNullOrWhiteSpace(pkg.SftpHost) || string.IsNullOrWhiteSpace(pkg.SftpOutputFolder))
                return await Fail("The SFTP host or Output Folder is not set in Package Settings.");
            if (!string.IsNullOrEmpty(pkg.SftpAuthType) && !string.Equals(pkg.SftpAuthType, "Password", StringComparison.OrdinalIgnoreCase))
                return await Fail("Automatic delivery supports password login only (SSH keys are not stored yet).");

            var password = await _sftp.GetPasswordAsync(pkg.ClientPackageId);
            if (string.IsNullOrEmpty(password))
                return await Fail("No SFTP password is saved for this package. Type it in Package Settings and press Save Changes.");

            var host = pkg.SftpHost.Trim();
            var port = pkg.SftpPort is > 0 and <= 65535 ? pkg.SftpPort : 22;
            var user = pkg.SftpUsername.Trim();
            var output = Norm(pkg.SftpOutputFolder);
            var name = Path.GetFileName(run.OutputFilePath);
            var bytes = await File.ReadAllBytesAsync(run.OutputFilePath);

            var info = new ConnectionInfo(host, port, user, new PasswordAuthenticationMethod(user, password)) { Timeout = SftpTimeout };
            using var client = new SftpClient(info) { OperationTimeout = SftpTimeout };
            client.HostKeyReceived += (_, e) => e.CanTrust = true;

            try { client.Connect(); }
            catch (SshAuthenticationException) { return await Fail($"Login refused by {host} for {user}. Check the saved password."); }
            catch (Exception ex) { return await Fail($"Could not connect to {host}:{port}. {ex.Message}"); }

            try
            {
                if (!client.Exists(output) || !client.GetAttributes(output).IsDirectory)
                    return await Fail($"Output folder {output} was not found on the server.");

                var finalName = name;
                var finalPath = (output == "/" ? "" : output) + "/" + finalName;
                if (client.Exists(finalPath))   // never overwrite a file the client has not collected yet
                {
                    finalName = Path.GetFileNameWithoutExtension(name) + "_" + DateTime.Now.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture) + Path.GetExtension(name);
                    finalPath = (output == "/" ? "" : output) + "/" + finalName;
                }

                // upload under a temporary name, then rename, so the client never picks up a half-written file
                var tempPath = finalPath + ".part";
                using (var ms = new MemoryStream(bytes)) client.UploadFile(ms, tempPath, true);
                if (client.GetAttributes(tempPath).Size != bytes.Length)
                {
                    try { client.DeleteFile(tempPath); } catch { /* ignore */ }
                    return await Fail("The uploaded file does not match the original (size differs). Nothing was delivered.");
                }
                client.RenameFile(tempPath, finalPath);

                result.Success = true;
                result.RemotePath = finalPath;
                result.Message = $"Delivered to {finalPath}";
            }
            finally { try { client.Disconnect(); } catch { /* ignore */ } }

            await _runs.MarkDeliveredAsync(fileRunId);
            await _notes.AddAsync("success", $"{name} delivered", $"Approved file #{fileRunId} was saved to {result.RemotePath} on {host}.",
                                  pkgId, fileRunId, source, $"/Approval/Index?review={fileRunId}");
            await _history.LogAsync(pkgId ?? 0, "System (delivery)", $"Output file delivered: {name}", $"Run #{fileRunId} saved to {result.RemotePath} on {host}.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Delivery of FileRun {Id} failed", fileRunId);
            result.Success = false;
            result.Message = "Delivery failed: " + ex.Message;
            await _notes.AddAsync("error", $"Approved file #{fileRunId} was not delivered", ex.Message, pkgId, fileRunId, source, $"/Approval/Index?review={fileRunId}");
            await _history.LogAsync(pkgId ?? 0, "System (delivery)", $"Output file NOT delivered (run #{fileRunId})", ex.Message);
        }
        return result;
    }
}
