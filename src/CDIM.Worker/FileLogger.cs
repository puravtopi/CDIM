using System.Text;

namespace CDIM.Worker;

/// <summary>
/// Writes everything the service does (and everything CDIM's pickup / processing / delivery code logs)
/// to a plain text file, one file per day: Logs\CDIM-Service-yyyy-MM-dd.log. Open it with Notepad.
/// Each line: time | level | source | message (errors include the exception details).
/// Passwords and keys are never logged by the CDIM code.
/// </summary>
public sealed class FileLoggerProvider : ILoggerProvider
{
    private readonly string _folder;
    private readonly int _keepDays;
    private readonly object _lock = new();
    private DateTime _lastCleanup = DateTime.MinValue;

    public FileLoggerProvider(string? folder, int keepDays)
    {
        _folder = string.IsNullOrWhiteSpace(folder) ? Path.Combine(AppContext.BaseDirectory, "Logs") : folder!;
        _keepDays = keepDays <= 0 ? 30 : keepDays;
        try { Directory.CreateDirectory(_folder); } catch { /* logging must never stop the service */ }
    }

    public ILogger CreateLogger(string categoryName) => new FileLogger(this, categoryName);
    public void Dispose() { }

    internal void Write(string category, LogLevel level, string message, Exception? ex)
    {
        try
        {
            var now = DateTime.Now;
            var sb = new StringBuilder();
            sb.Append(now.ToString("yyyy-MM-dd HH:mm:ss.fff")).Append(" | ")
              .Append(level switch { LogLevel.Trace => "TRACE", LogLevel.Debug => "DEBUG", LogLevel.Information => "INFO ",
                                     LogLevel.Warning => "WARN ", LogLevel.Error => "ERROR", LogLevel.Critical => "FATAL", _ => "     " })
              .Append(" | ").Append(category.Substring(category.LastIndexOf('.') + 1)).Append(" | ").Append(message);
            if (ex != null) sb.AppendLine().Append("    ").Append(ex.ToString().Replace("\n", "\n    "));
            sb.AppendLine();

            lock (_lock)
            {
                Directory.CreateDirectory(_folder);
                File.AppendAllText(Path.Combine(_folder, $"CDIM-Service-{now:yyyy-MM-dd}.log"), sb.ToString(), Encoding.UTF8);
                if (_lastCleanup.Date != now.Date) { _lastCleanup = now; Cleanup(now); }
            }
        }
        catch { /* never throw from the logger */ }
    }

    private void Cleanup(DateTime now)
    {
        foreach (var f in Directory.GetFiles(_folder, "CDIM-Service-*.log"))
            if (File.GetLastWriteTime(f) < now.AddDays(-_keepDays)) { try { File.Delete(f); } catch { } }
    }

    private sealed class FileLogger : ILogger
    {
        private readonly FileLoggerProvider _p; private readonly string _cat;
        public FileLogger(FileLoggerProvider p, string cat) { _p = p; _cat = cat; }
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        // same filter as the rest of the app: levels come from the "Logging" section of appsettings.json
        public bool IsEnabled(LogLevel level) => level != LogLevel.None;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? ex, Func<TState, Exception?, string> fmt)
        {
            if (!IsEnabled(level)) return;
            _p.Write(_cat, level, fmt(state, ex), ex);
        }
    }
}
