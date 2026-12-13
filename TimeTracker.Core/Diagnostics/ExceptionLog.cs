using System.Diagnostics;
using System.Globalization;

namespace TimeTracker.Core.Diagnostics;

public static class ExceptionLog
{
    private static readonly object Gate = new();
    private static readonly string FallbackDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TimeTracker");
    public const string FileName = "TimeTracker.error.log";
    public static string DirectoryPath { get; set; } = FallbackDirectory;

    public static void Write(Exception exception, string operation, Func<string, string>? redact = null)
    {
        var details = exception.ToString();
        var entry = $"[{DateTime.Now.ToString("O", CultureInfo.InvariantCulture)}] {operation}{Environment.NewLine}" +
            (redact?.Invoke(details) ?? details) + Environment.NewLine + Environment.NewLine;
        lock (Gate)
        {
            var directory = DirectoryPath;
            if (!TryAppend(directory, entry) &&
                (string.Equals(directory, FallbackDirectory, StringComparison.OrdinalIgnoreCase) || !TryAppend(FallbackDirectory, entry)))
            {
                Trace.WriteLine(entry);
            }
        }
    }

    private static bool TryAppend(string directory, string entry)
    {
        try
        {
            Directory.CreateDirectory(directory);
            File.AppendAllText(Path.Combine(directory, FileName), entry);
            return true;
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"Could not write the TimeTracker error log: {ex}");
            return false;
        }
    }
}
