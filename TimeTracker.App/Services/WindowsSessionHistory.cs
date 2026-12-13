using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Xml.Linq;
using Microsoft.Win32;
using TimeTracker.Core.Diagnostics;
using TimeTracker.Core.Models;

namespace TimeTracker.App.Services;

public sealed class WindowsSessionHistory
{
    public static string? GetComputerId()
    {
        try
        {
            using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var key = machine.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography");
            var guid = key?.GetValue("MachineGuid") as string;
            if (!Guid.TryParse(guid, out var machineGuid))
                throw new InvalidOperationException("Windows MachineGuid is missing or invalid.");
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(machineGuid.ToString("D"))));
        }
        catch (Exception ex)
        {
            ExceptionLog.Write(ex, "Identify the Windows computer for session history");
            return null;
        }
    }

    public (IReadOnlyList<WindowsSessionEvent> Events, string Warning) ReadRecentEvents(CancellationToken cancellationToken)
    {
        // Windows filters the channels before returning records. The cutoff is a rolling 96 hours.
        var through = DateTime.UtcNow;
        var from = through.AddDays(-4);
        var warnings = new List<string>();
        var events = new List<WindowsSessionEvent>();
        using var user = WindowsIdentity.GetCurrent();
        var sid = user.User?.Value ?? throw new InvalidOperationException("The current Windows user SID is unavailable.");
        ReadChannel("System", "Provider[@Name='Microsoft-Windows-Winlogon'] and (EventID=7001 or EventID=7002)",
            "UserSid", sid, "sign-in/sign-out", from, through, events, warnings, cancellationToken);
        ReadChannel("Security", "EventID=4800 or EventID=4801", "TargetUserSid", sid,
            "lock/unlock", from, through, events, warnings, cancellationToken);

        var warning = warnings.Count == 0 ? string.Empty :
            $"Windows {string.Join(" and ", warnings)} events could not be read. Saved history is still available. See {ExceptionLog.FileName}.";
        return (events, warning);
    }

    private static void ReadChannel(string channel, string systemFilter, string sidField, string userSid, string description,
        DateTime from, DateTime through, List<WindowsSessionEvent> events,
        List<string> warnings, CancellationToken cancellationToken)
    {
        const string utcTimestamp = "yyyy-MM-ddTHH:mm:ss.fffffffZ";
        var time = $"TimeCreated[@SystemTime >= '{from.ToString(utcTimestamp, CultureInfo.InvariantCulture)}' " +
            $"and @SystemTime <= '{through.ToString(utcTimestamp, CultureInfo.InvariantCulture)}']";
        var xpath = $"*[System[({systemFilter}) and {time}] and EventData[Data[@Name='{sidField}']='{userSid}']]";
        try
        {
            using var reader = new EventLogReader(new EventLogQuery(channel, PathType.LogName, xpath));
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                using var record = (EventLogRecord?)reader.ReadEvent();
                if (record is null) break;
                if (record.RecordId is not { } id) continue;
                var xml = XElement.Parse(record.ToXml());
                var ns = xml.Name.Namespace;
                var timestamp = xml.Element(ns + "System")?.Element(ns + "TimeCreated")?.Attribute("SystemTime")?.Value;
                if (!DateTimeOffset.TryParse(timestamp, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var occurred))
                    continue;
                var type = record.Id switch { 7001 => "Sign-in", 7002 => "Sign-out", 4800 => "Lock", _ => "Unlock" };
                // A timestamp also distinguishes IDs reused after a Windows event log reset.
                events.Add(new WindowsSessionEvent(FormattableString.Invariant($"{channel}:{id}:{occurred.UtcTicks}"),
                    type, occurred.UtcDateTime));
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ExceptionLog.Write(ex, $"Read Windows {description} events from {channel}");
            warnings.Add(description);
        }
    }
}
