namespace DeliveryStatus;

public class UserError(string message) : Exception(message);

public record Settings(bool Live, string ApiKey, TimeSpan Timeout, int MaxAttempts)
{
    // Real environment variables win over the .env file.
    public static Settings Load(string envFile, Func<string, string?> environment)
    {
        var file = new Dictionary<string, string>();
        if (File.Exists(envFile))
        {
            foreach (var line in File.ReadAllLines(envFile))
            {
                var parts = line.Split('=', 2);
                if (parts.Length == 2 && !line.TrimStart().StartsWith('#')) file[parts[0].Trim()] = parts[1].Trim().Trim('"');
            }
        }
        string Get(string name, string fallback)
        {
            var value = environment(name) ?? file.GetValueOrDefault(name);
            return string.IsNullOrWhiteSpace(value) ? fallback : value;
        }
        int Number(string name, int fallback) =>
            int.TryParse(Get(name, fallback.ToString()), out var value) && value is >= 1 and <= 300
                ? value : throw new UserError($"{name} must be a whole number from 1 to 300.");

        var mode = Get("CARRIER_MODE", "mock");
        if (mode is not ("mock" or "live")) throw new UserError("CARRIER_MODE must be \"mock\" or \"live\".");
        var key = Get("EASYPOST_API_KEY", "");
        if (mode == "live")
        {
            if (key == "") throw new UserError("EASYPOST_API_KEY is required when CARRIER_MODE=live.");
            // Production lookups cost money, so this demo never makes them.
            if (!key.StartsWith("EZTK")) throw new UserError("Only EasyPost test keys are accepted. They start with EZTK.");
        }
        return new Settings(mode == "live", key, TimeSpan.FromSeconds(Number("REQUEST_TIMEOUT_SECONDS", 15)), Number("MAX_ATTEMPTS", 3));
    }
}
