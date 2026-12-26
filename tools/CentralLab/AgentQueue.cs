using System.Globalization;
using System.Text;
using System.Text.Json;

internal enum SendOutcome
{
    Acknowledged,
    Rejected,
    Failed
}

internal sealed record DrainReport(int Acknowledged, int Remaining, SendOutcome? Stopped);

internal sealed class AgentQueue
{
    private static readonly JsonSerializerOptions QueueJson = new(JsonSerializerDefaults.Web);

    private readonly string directory;

    internal AgentQueue(string directory, string machine)
    {
        if (machine is not ("A" or "B"))
            throw new ArgumentException("Queue machine must be A or B.", nameof(machine));
        this.directory = Path.GetFullPath(directory);
        Machine = machine;
    }

    internal string Machine { get; }

    internal UsbEvent Enqueue(UsbEvent report)
    {
        if (!Machine.Equals(report.Machine, StringComparison.Ordinal) || report.EventId <= 0)
            throw new InvalidOperationException("The report does not belong to this queue.");

        string path = PathFor(report.EventId);
        byte[] payload = JsonSerializer.SerializeToUtf8Bytes(report, QueueJson);
        _ = Decode(payload, report.EventId); // the writer accepts only what the reader will recover

        Directory.CreateDirectory(directory);
        string temp = path + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(payload);
                stream.Flush(flushToDisk: true);
            }
            try
            {
                File.Move(temp, path, overwrite: false);
            }
            catch (IOException) when (File.Exists(path))
            {
                // Keep the published record untouched; only an identical report counts as queued.
                if (!File.ReadAllBytes(path).AsSpan().SequenceEqual(payload))
                    throw new InvalidOperationException("Another report is already queued for this event ID.");
            }
        }
        finally
        {
            TryDeleteFile(temp);
        }
        return report;
    }

    internal UsbEvent[] Pending()
    {
        if (!Directory.Exists(directory))
            return [];
        var pending = new List<UsbEvent>();
        foreach (string path in Directory.EnumerateFiles(directory))
        {
            string name = Path.GetFileName(path);
            if (name.EndsWith(".tmp", StringComparison.Ordinal))
                continue; // unfinished write, never a queued report
            if (!TryParseName(name, out string owner, out int id))
                throw new InvalidOperationException("Queue directory contains an unexpected file.");
            if (!Machine.Equals(owner, StringComparison.Ordinal))
                continue; // another machine's queue owns this record
            pending.Add(Decode(File.ReadAllBytes(path), id));
        }
        return pending.OrderBy(e => e.OccurredUtc).ThenBy(e => e.EventId).ToArray();
    }

    internal async Task<DrainReport> DrainAsync(Func<UsbEvent, Task<SendOutcome>> send)
    {
        UsbEvent[] pending = Pending();
        int acknowledged = 0;
        SendOutcome? stopped = null;
        foreach (UsbEvent report in pending)
        {
            SendOutcome outcome;
            try
            {
                outcome = await send(report);
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException)
            {
                outcome = SendOutcome.Failed; // lost response or transport error: keep the report
            }
            if (outcome != SendOutcome.Acknowledged)
            {
                stopped = outcome;
                break;
            }
            File.Delete(PathFor(report.EventId));
            acknowledged++;
        }
        return new DrainReport(acknowledged, pending.Length - acknowledged, stopped);
    }

    private string PathFor(int eventId) =>
        Path.Combine(directory, $"{Machine}-{eventId.ToString(CultureInfo.InvariantCulture)}.json");

    private UsbEvent Decode(byte[] bytes, int eventId)
    {
        var fields = ReadFields(bytes);
        UsbEvent? report = fields is null ? null : UsbEvent.Parse(fields, Machine, DateTime.MaxValue);
        if (report is null || report.EventId != eventId)
            throw new InvalidOperationException("Queue file is not a valid queued report.");
        if (!bytes.AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(report, QueueJson)))
            throw new InvalidOperationException("Queue file is not a canonical queued report.");
        return report;
    }

    private static bool TryParseName(string name, out string owner, out int eventId)
    {
        owner = string.Empty;
        eventId = 0;
        if (!name.EndsWith(".json", StringComparison.Ordinal))
            return false;
        string stem = name[..^".json".Length];
        int dash = stem.LastIndexOf('-');
        if (dash <= 0 || dash == stem.Length - 1)
            return false;
        string candidate = stem[..dash];
        string digits = stem[(dash + 1)..];
        if (candidate is not ("A" or "B") || digits[0] == '0' || !digits.All(char.IsAsciiDigit))
            return false;
        if (!int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out int parsed) || parsed <= 0)
            return false;
        owner = candidate;
        eventId = parsed;
        return true;
    }

    // Mirrors the API field reader: flat objects of unique names with only string or integer values.
    private static Dictionary<string, object>? ReadFields(byte[] bytes)
    {
        try
        {
            using var document = JsonDocument.Parse(bytes);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                return null;

            var fields = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (var property in document.RootElement.EnumerateObject())
            {
                // Decode names and strings explicitly; the parser can defer Unicode validation.
                string name = property.Name;
                object? value = property.Value.ValueKind switch
                {
                    JsonValueKind.String => property.Value.GetString(),
                    JsonValueKind.Number when property.Value.TryGetInt32(out int number) => number,
                    _ => null
                };
                if (value is null || !fields.TryAdd(name, value))
                    return null;
            }
            return fields;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or DecoderFallbackException)
        {
            return null;
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
