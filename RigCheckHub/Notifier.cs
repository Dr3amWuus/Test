using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace RigCheckHub;

/// <summary>Push notifications (ntfy and/or Telegram) and optional Paperless-ngx upload.</summary>
public sealed class Notifier
{
    private readonly HubConfig _cfg;
    private readonly IHttpClientFactory _http;
    private readonly HubStore _store;
    private readonly ILogger<Notifier> _log;

    public Notifier(HubConfig cfg, IHttpClientFactory http, HubStore store, ILogger<Notifier> log)
    {
        _cfg = cfg; _http = http; _store = store; _log = log;
    }

    public string Describe()
    {
        var l = new List<string>();
        if (_cfg.NtfyUrl.Length > 0) l.Add("ntfy " + _cfg.NtfyUrl);
        if (_cfg.TelegramBotToken.Length > 0 && _cfg.TelegramChatId.Length > 0) l.Add("Telegram");
        return l.Count == 0 ? "aus" : string.Join(", ", l);
    }

    public void Send(HubEvent e) => _ = SendAsync(e);

    public async Task<string> SendAsync(HubEvent e)
    {
        _log.LogInformation("Ereignis: {Title} – {Msg}", e.Title, e.Message.Replace('\n', ' '));
        var results = new List<string>();
        string? click = _cfg.PublicUrl.Length > 0 ? _cfg.PublicUrl + (e.PcId != null ? "/#pc=" + Uri.EscapeDataString(e.PcId) : "/") : null;

        if (_cfg.NtfyUrl.Length > 0)
        {
            try
            {
                // ntfy JSON publishing: POST to the server root with the topic in the body (UTF-8 safe titles).
                var uri = new Uri(_cfg.NtfyUrl);
                string topic = uri.AbsolutePath.Trim('/');
                string server = uri.GetLeftPart(UriPartial.Authority);
                using var req = new HttpRequestMessage(HttpMethod.Post, server + "/");
                req.Content = JsonContent.Create(new Dictionary<string, object?>
                {
                    ["topic"] = topic,
                    ["title"] = e.Title,
                    ["message"] = e.Message,
                    ["priority"] = e.Priority switch { "low" => 2, "high" => 4, "urgent" => 5, _ => 3 },
                    ["tags"] = new[] { e.Tags },
                    ["click"] = click,
                });
                if (_cfg.NtfyToken.Length > 0) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _cfg.NtfyToken);
                using var resp = await _http.CreateClient().SendAsync(req);
                results.Add($"ntfy: {(int)resp.StatusCode}");
            }
            catch (Exception ex) { results.Add("ntfy: " + ex.Message); }
        }

        if (_cfg.TelegramBotToken.Length > 0 && _cfg.TelegramChatId.Length > 0)
        {
            try
            {
                string text = $"{e.Title}\n{e.Message}" + (click != null ? "\n" + click : "");
                using var resp = await _http.CreateClient().PostAsJsonAsync(
                    $"https://api.telegram.org/bot{_cfg.TelegramBotToken}/sendMessage",
                    new { chat_id = _cfg.TelegramChatId, text, disable_web_page_preview = true });
                results.Add($"telegram: {(int)resp.StatusCode}");
            }
            catch (Exception ex) { results.Add("telegram: " + ex.Message); }
        }

        string r = results.Count == 0 ? "keine Benachrichtigung eingerichtet" : string.Join(", ", results);
        if (results.Count > 0) _log.LogInformation("Benachrichtigung gesendet: {R}", r);
        return r;
    }

    public async Task SendToPaperlessAsync(ReportInfo info, byte[] pdf)
    {
        try
        {
            using var form = new MultipartFormDataContent();
            var file = new ByteArrayContent(pdf);
            file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            form.Add(file, "document", info.File);
            form.Add(new StringContent(Path.GetFileNameWithoutExtension(info.File)), "title");
            foreach (var tag in _cfg.PaperlessTags.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                form.Add(new StringContent(tag), "tags");
            using var req = new HttpRequestMessage(HttpMethod.Post, _cfg.PaperlessUrl + "/api/documents/post_document/") { Content = form };
            req.Headers.Authorization = new AuthenticationHeaderValue("Token", _cfg.PaperlessToken);
            using var resp = await _http.CreateClient().SendAsync(req);
            string state = resp.IsSuccessStatusCode ? "übertragen" : $"Fehler {(int)resp.StatusCode}";
            _store.SetPaperless(info, state);
            _log.LogInformation("Paperless-Upload {File}: {State}", info.File, state);
        }
        catch (Exception ex)
        {
            _store.SetPaperless(info, "Fehler: " + ex.Message);
            _log.LogWarning("Paperless-Upload fehlgeschlagen: {Msg}", ex.Message);
        }
    }
}

/// <summary>Detects PCs that stop reporting during a test and saves the state periodically.</summary>
public sealed class Watchdog : BackgroundService
{
    private readonly HubStore _store;
    private readonly Notifier _notifier;

    public Watchdog(HubStore store, Notifier notifier) { _store = store; _notifier = notifier; }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try { foreach (var e in _store.CheckOffline()) _notifier.Send(e); } catch { }
            try { await Task.Delay(5000, ct); } catch (TaskCanceledException) { }
        }
        _store.Save(force: true);
    }
}
