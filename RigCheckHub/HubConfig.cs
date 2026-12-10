using System.Security.Cryptography;
using System.Text;

namespace RigCheckHub;

/// <summary>All settings come from environment variables (see .env.example).</summary>
public sealed class HubConfig
{
    public string HubName { get; init; } = "RigCheck Hub";
    public string DataDir { get; init; } = "/data";
    public string Token { get; init; } = "";
    public bool TokenGenerated { get; init; }
    public string Password { get; init; } = "";
    public string CookieValue { get; init; } = "";
    public int OfflineSeconds { get; init; } = 45;
    public string PublicUrl { get; init; } = "";

    public string NtfyUrl { get; init; } = "";
    public string NtfyToken { get; init; } = "";
    public string TelegramBotToken { get; init; } = "";
    public string TelegramChatId { get; init; } = "";
    public bool NotifyStart { get; init; }

    public string PaperlessUrl { get; init; } = "";
    public string PaperlessToken { get; init; } = "";
    /// <summary>Comma separated Paperless tag ids.</summary>
    public string PaperlessTags { get; init; } = "";

    private static string Env(string name, string def = "") => (Environment.GetEnvironmentVariable(name) ?? def).Trim();

    public static HubConfig FromEnvironment()
    {
        string dataDir = Env("DATA_DIR", Directory.Exists("/data") ? "/data" : Path.Combine(AppContext.BaseDirectory, "data"));
        Directory.CreateDirectory(dataDir);

        string token = Env("HUB_TOKEN");
        bool generated = false;
        if (token.Length == 0)
        {
            var file = Path.Combine(dataDir, "token.txt");
            if (File.Exists(file)) token = File.ReadAllText(file).Trim();
            if (token.Length == 0)
            {
                token = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
                File.WriteAllText(file, token);
            }
            generated = true;
        }

        // Secret for the login cookie (stays the same across restarts).
        var keyFile = Path.Combine(dataDir, "cookie.key");
        if (!File.Exists(keyFile)) File.WriteAllText(keyFile, Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));
        var key = Encoding.UTF8.GetBytes(File.ReadAllText(keyFile).Trim());
        string password = Env("HUB_PASSWORD");

        return new HubConfig
        {
            HubName = Env("HUB_NAME", "RigCheck Hub"),
            DataDir = dataDir,
            Token = token,
            TokenGenerated = generated,
            Password = password,
            CookieValue = Convert.ToHexString(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes("rigcheck-web|" + password))).ToLowerInvariant(),
            OfflineSeconds = int.TryParse(Env("OFFLINE_SECONDS"), out var o) && o >= 10 ? o : 45,
            PublicUrl = Env("PUBLIC_URL").TrimEnd('/'),
            NtfyUrl = Env("NTFY_URL").TrimEnd('/'),
            NtfyToken = Env("NTFY_TOKEN"),
            TelegramBotToken = Env("TELEGRAM_BOT_TOKEN"),
            TelegramChatId = Env("TELEGRAM_CHAT_ID"),
            NotifyStart = Env("NOTIFY_START") is "1" or "true" or "yes",
            PaperlessUrl = Env("PAPERLESS_URL").TrimEnd('/'),
            PaperlessToken = Env("PAPERLESS_TOKEN"),
            PaperlessTags = Env("PAPERLESS_TAGS"),
        };
    }

    public static bool SecureEquals(string a, string b) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));
}
