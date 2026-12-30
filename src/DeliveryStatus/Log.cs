namespace DeliveryStatus;

// Console plus a log file. Log row numbers and order IDs only, never customer names or keys.
public class Log(string? file = null)
{
    private readonly Lock _lock = new();
    public List<string> Lines { get; } = [];

    public void Info(string message) => Write("INFO ", message);
    public void Warn(string message) => Write("WARN ", message);

    private void Write(string level, string message)
    {
        lock (_lock)
        {
            Lines.Add(message);
            Console.WriteLine($"{level} {message}");
            if (file is null) return;
            try { File.AppendAllText(file, $"{DateTime.UtcNow:yyyy-MM-ddTHH:mm:ssZ} {level} {message}{Environment.NewLine}"); }
            catch (IOException) { /* the console line is still there */ }
        }
    }
}
