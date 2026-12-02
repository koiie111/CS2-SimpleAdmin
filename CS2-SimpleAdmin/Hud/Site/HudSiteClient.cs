using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CS2_SimpleAdmin.Hud.Site;

public sealed class HudSiteOptions
{
    public bool Enabled { get; set; }
    public string Endpoint { get; set; } = "https://4ill.ru/api/admin-hud/v1";

    // Configure the secret in the server environment, never in distributed plugin JSON.
    public string ApiKeyEnvironment { get; set; } = "FOURILL_ADMIN_HUD_API_KEY";
    public bool UseApiKeyFile { get; set; }
    public int ServerId { get; set; }
    public int TimeoutSeconds { get; set; } = 12;
}

internal sealed class HudSiteClient : IDisposable
{
    private static long _httpStarted;
    internal static long HttpStarted => Interlocked.Read(ref _httpStarted);
    private readonly HttpClient _http;
    private readonly HudSiteOptions _options;
    private readonly SemaphoreSlim _slots = new(4, 4);

    public HudSiteClient(HudSiteOptions options)
        : this(
            options,
            ReadApiKey(options, CS2_SimpleAdmin.ConfigDirectory),
            new HttpClientHandler(),
            Path.Combine(CS2_SimpleAdmin.ConfigDirectory, "hud-pending-operations.json")
        ) { }

    internal static string? ReadApiKey(HudSiteOptions options, string configDirectory)
    {
        var environmentKey = Environment.GetEnvironmentVariable(options.ApiKeyEnvironment);
        if (!string.IsNullOrWhiteSpace(environmentKey) || !options.UseApiKeyFile)
            return environmentKey;

        var path = Path.Combine(configDirectory, "hud-site.key");
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists || file.LinkTarget != null || file.Length is < 1 or > 256)
                return null;
            if (OperatingSystem.IsLinux() &&
                (File.GetUnixFileMode(path) & ~(UnixFileMode.UserRead | UnixFileMode.UserWrite)) != 0)
                return null;

            var key = File.ReadAllText(path).Trim();
            return key.Length is > 0 and <= 256 && !key.Any(char.IsWhiteSpace) ? key : null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    internal HudSiteClient(
        HudSiteOptions options,
        string? key,
        HttpMessageHandler handler,
        string? pendingPath = null
    )
    {
        _options = options;
        if (
            !Uri.TryCreate(options.Endpoint, UriKind.Absolute, out var uri)
            || uri.Scheme != "https"
        )
            throw new ArgumentException("HUD API requires HTTPS");

        if (string.IsNullOrWhiteSpace(key))
            throw new ArgumentException("HUD API credentials are unavailable");
        _http = new HttpClient(handler)
        {
            BaseAddress = uri,
            Timeout = TimeSpan.FromSeconds(Math.Clamp(options.TimeoutSeconds, 2, 30)),
        };
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", key);
        _pendingPath = pendingPath;
        _scope = Convert.ToHexString(
            SHA256.HashData(
                Encoding.UTF8.GetBytes(options.Endpoint + "|" + options.ServerId + "|" + key)
            )
        );
        if (_pendingPath != null && File.Exists(_pendingPath))
        {
            try
            {
                using var saved = JsonDocument.Parse(File.ReadAllText(_pendingPath));
                if (
                    saved.RootElement.GetProperty("scope").GetString() != _scope
                    && saved.RootElement.GetProperty("pending").EnumerateObject().Any()
                )
                    throw new ArgumentException(
                        "Pending HUD operations belong to other credentials"
                    );
                foreach (var actor in saved.RootElement.GetProperty("pending").EnumerateObject())
                {
                    var payload = actor.Value.GetString()!;
                    using var body = JsonDocument.Parse(payload);
                    _pending[actor.Name] = new(
                        body.RootElement.GetProperty("action").GetString()!,
                        payload
                    );
                }
            }
            catch (Exception e)
            {
                throw new ArgumentException("Cannot safely restore pending HUD operations", e);
            }
        }
    }

    private readonly string? _pendingPath;
    private readonly string _scope;
    private readonly object _intentLock = new();

    private void Persist()
    {
        if (_pendingPath == null)
            return;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_pendingPath))!);
        var temporary = _pendingPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            var bytes = Encoding.UTF8.GetBytes(
                JsonSerializer.Serialize(
                    new
                    {
                        scope = _scope,
                        pending = _pending.ToDictionary(x => x.Key, x => x.Value.Payload),
                    }
                )
            );
            using (
                var file = new FileStream(
                    temporary,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None
                )
            )
            {
                file.Write(bytes);
                file.Flush(true);
            }
            File.Move(temporary, _pendingPath, true);
        }
        finally
        {
            if (File.Exists(temporary))
                File.Delete(temporary);
        }
    }

    private void Complete(string actor, Operation operation)
    {
        lock (_intentLock)
        {
            if (!_pending.TryRemove(new KeyValuePair<string, Operation>(actor, operation)))
                return;
            try
            {
                Persist();
            }
            catch (Exception)
            {
                _pending[actor] = operation;
                throw new HudSitePendingException();
            }
        }
    }

    private sealed record Operation(string Action, string Payload);

    private readonly ConcurrentDictionary<string, Operation> _pending = new();

    internal bool HasPending(string steamId) => _pending.ContainsKey(steamId);

    private static bool IsWrite(string action) =>
        action
            is "reports.take"
                or "reports.note"
                or "reports.resolve"
                or "reports.progress"
                or "reports.recording"
                or "messages.send"
                or "messages.read"
                or "notifications.read";

    public async Task<JsonElement> Call(
        string action,
        string? steamId,
        Dictionary<string, object?>? args,
        CancellationToken token
    )
    {
        var write = IsWrite(action);
        var body = args is null ? new Dictionary<string, object?>() : new(args);
        body["schema"] = 1;
        body["server_id"] = _options.ServerId;
        body["action"] = action;
        if (steamId != null)
            body["steam_id"] = steamId;
        Operation? operation = null;
        if (action == "pending.reconcile")
        {
            if (steamId == null || !_pending.TryGetValue(steamId, out operation))
                throw new InvalidOperationException("Нет ожидающего действия");
            write = true;
        }
        else if (write)
        {
            if (steamId == null)
                throw new ArgumentException("Mutation requires actor");
            // One unresolved mutation per actor. Reconnect/navigation cannot allocate a replacement ID.
            lock (_intentLock)
            {
                if (_pending.TryGetValue(steamId, out _))
                    throw new HudSitePendingException();
                body["request_id"] = Guid.NewGuid().ToString();
                operation = new(action, JsonSerializer.Serialize(body));
                if (!_pending.TryAdd(steamId, operation))
                    throw new HudSitePendingException();
                Persist(); // Intent is durable before the first byte can reach the website.
            }
        }
        if (write)
            lock (_intentLock)
                Persist();
        var payload = operation?.Payload ?? JsonSerializer.Serialize(body);
        await _slots.WaitAsync(token).ConfigureAwait(false);
        try
        {
            // Reconciliation resends these exact bytes: the API ledger replays a completed result
            // and returns 409 for a still-pending intent without executing its domain again.
            using var content = new StringContent(payload, Encoding.UTF8, "application/json");
            token.ThrowIfCancellationRequested();
            Interlocked.Increment(ref _httpStarted);
            using var response = await _http.PostAsync("", content, token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                if (write)
                {
                    var completed = false;
                    try
                    {
                        using var failure = JsonDocument.Parse(
                            await response.Content.ReadAsStringAsync(token).ConfigureAwait(false)
                        );
                        using var original = JsonDocument.Parse(payload);
                        completed =
                            failure.RootElement.TryGetProperty("operation_state", out var state)
                            && state.GetString() == "completed"
                            && failure.RootElement.TryGetProperty("request_id", out var id)
                            && id.GetString()
                                == original.RootElement.GetProperty("request_id").GetString();
                    }
                    catch (JsonException) { }
                    if (!completed)
                        throw new HudSitePendingException();
                    Complete(steamId!, operation!);
                }
                throw new HttpRequestException(
                    $"Сайт отклонил запрос ({(int)response.StatusCode})",
                    null,
                    response.StatusCode
                );
            }
            await using var stream = await response
                .Content.ReadAsStreamAsync(token)
                .ConfigureAwait(false);
            using var doc = await JsonDocument
                .ParseAsync(stream, cancellationToken: token)
                .ConfigureAwait(false);
            if (
                !doc.RootElement.TryGetProperty("ok", out var ok)
                || ok.ValueKind != JsonValueKind.True
            )
                throw new InvalidOperationException("Сайт отклонил действие");
            var data = doc.RootElement.GetProperty("data").Clone();
            if (write && steamId != null)
                Complete(steamId, operation!);
            return data;
        }
        catch (OperationCanceledException) when (write && !token.IsCancellationRequested)
        {
            throw new HudSitePendingException();
        }
        catch (HttpRequestException e) when (write && e.StatusCode == null)
        {
            throw new HudSitePendingException();
        }
        catch (JsonException) when (write)
        {
            throw new HudSitePendingException();
        }
        finally
        {
            _slots.Release();
        }
    }

    public void Dispose() => _http.Dispose();
}

internal sealed class HudSitePendingException : Exception
{
    public HudSitePendingException()
        : base("Результат ожидается. Сверьте ту же операцию; новое действие заблокировано.") { }
}
