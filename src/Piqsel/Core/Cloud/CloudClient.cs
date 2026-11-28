using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Piqsel.Core.Cloud;

/// <summary>
/// Minimal Supabase client for the apps: email/password auth (GoTrue), table access (PostgREST),
/// functions (RPC) and file storage, over plain HTTPS. Every call goes through the same row level
/// security as the website, so the app can do nothing a signed-in user couldn't do there.
/// </summary>
public sealed class CloudClient
{
    static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true,
    };

    readonly HttpClient _http = new() { BaseAddress = new Uri(CloudConfig.Url), Timeout = TimeSpan.FromSeconds(60) };
    readonly ISessionStore _store;
    readonly SemaphoreSlim _refreshGate = new(1, 1);

    public Session? Session { get; private set; }
    public Profile? Profile { get; private set; }
    public bool SignedIn => Session != null;
    public string? UserId => Session?.User.Id;

    /// <summary>Raised on the calling thread whenever the session or profile changes.</summary>
    public event EventHandler? Changed;

    public CloudClient(ISessionStore store)
    {
        _store = store;
        _http.DefaultRequestHeaders.Add("apikey", CloudConfig.PublishableKey);
    }

    // ───────────────────────── Auth ─────────────────────────

    /// <summary>Restores the saved login. Returns false when there was none or it expired.</summary>
    public async Task<bool> RestoreAsync()
    {
        var saved = _store.Load();
        if (saved == null) return false;
        Session = saved;
        try
        {
            await RefreshAsync(force: true);
            await LoadProfileAsync();
            return true;
        }
        catch (CloudException e) when (e.IsAuth)
        {
            SetSession(null);
            return false;
        }
        catch (HttpRequestException)
        {
            // Offline: keep the saved login and try again on the next call.
            return true;
        }
    }

    public async Task SignInAsync(string email, string password)
    {
        var session = await AuthAsync("token?grant_type=password", new { email, password });
        SetSession(session);
        await LoadProfileAsync();
    }

    /// <summary>Creates an account. Returns false when the project requires email confirmation first.</summary>
    public async Task<bool> SignUpAsync(string email, string password, string username, string? displayName)
    {
        var body = new { email, password, data = new { username, display_name = displayName ?? "" } };
        using var response = await _http.PostAsync("/auth/v1/signup", JsonContent(body));
        var text = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode) throw Friendly(text, response.StatusCode);
        var node = JsonNode.Parse(text);
        if (node?["access_token"] == null) return false;
        SetSession(node.Deserialize<Session>(Json)!);
        await LoadProfileAsync();
        return true;
    }

    public async Task SendPasswordResetAsync(string email)
    {
        using var response = await _http.PostAsync($"/auth/v1/recover?redirect_to={Uri.EscapeDataString(CloudConfig.WebsiteUrl + "/reset")}",
            JsonContent(new { email }));
        if (!response.IsSuccessStatusCode) throw Friendly(await response.Content.ReadAsStringAsync(), response.StatusCode);
    }

    public async Task SignOutAsync()
    {
        if (Session != null)
        {
            try
            {
                using var request = Authorized(HttpMethod.Post, "/auth/v1/logout");
                using var _ = await _http.SendAsync(request);
            }
            catch (HttpRequestException) { /* signing out locally is what matters */ }
        }
        SetSession(null);
    }

    async Task<Session> AuthAsync(string grant, object body)
    {
        using var response = await _http.PostAsync($"/auth/v1/{grant}", JsonContent(body));
        var text = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode) throw Friendly(text, response.StatusCode, isAuth: grant.Contains("refresh_token"));
        return JsonSerializer.Deserialize<Session>(text, Json)!;
    }

    async Task RefreshAsync(bool force = false)
    {
        if (Session == null) throw new CloudException("Please sign in first.", isAuth: true);
        if (!force && DateTimeOffset.FromUnixTimeSeconds(Session.ExpiresAt) > DateTimeOffset.UtcNow.AddMinutes(2)) return;
        await _refreshGate.WaitAsync();
        try
        {
            if (!force && DateTimeOffset.FromUnixTimeSeconds(Session.ExpiresAt) > DateTimeOffset.UtcNow.AddMinutes(2)) return;
            SetSession(await AuthAsync("token?grant_type=refresh_token", new { refresh_token = Session.RefreshToken }), notify: false);
        }
        finally
        {
            _refreshGate.Release();
        }
    }

    void SetSession(Session? session, bool notify = true)
    {
        Session = session;
        if (session == null) Profile = null;
        _store.Save(session);
        if (notify) Changed?.Invoke(this, EventArgs.Empty);
    }

    // ───────────────────────── Profile ─────────────────────────

    public async Task LoadProfileAsync()
    {
        var rows = await GetAsync<List<Profile>>($"/rest/v1/profiles?id=eq.{UserId}&select=*");
        Profile = rows.FirstOrDefault();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public async Task<bool> UsernameAvailableAsync(string name) =>
        await RpcAsync<bool>("username_available", new { name }, signedIn: false);

    public async Task UpdateProfileAsync(string? displayName, string? bio)
    {
        await SendAsync(HttpMethod.Patch, $"/rest/v1/profiles?id=eq.{UserId}", new { display_name = displayName, bio });
        await LoadProfileAsync();
    }

    public async Task ChangeUsernameAsync(string newName)
    {
        await RpcAsync<JsonNode?>("change_username", new { new_name = newName });
        await LoadProfileAsync();
    }

    /// <summary>Uploads a new square avatar (WebP) and removes the old one.</summary>
    public async Task SetAvatarAsync(byte[] webp)
    {
        var path = $"{UserId}/avatar-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}.webp";
        await UploadAsync("avatars", path, webp, "image/webp");
        var old = Profile?.AvatarPath;
        await SendAsync(HttpMethod.Patch, $"/rest/v1/profiles?id=eq.{UserId}", new { avatar_path = path });
        if (old != null) await DeleteFilesAsync("avatars", old);
        await LoadProfileAsync();
    }

    public static string PublicUrl(string bucket, string path) => $"{CloudConfig.Url}/storage/v1/object/public/{bucket}/{path}";

    // ───────────────────────── History ─────────────────────────

    public async Task<string> AddHistoryAsync(HistoryEntry entry, byte[]? thumbWebp)
    {
        var id = Guid.NewGuid().ToString();
        string? thumbPath = null;
        if (thumbWebp != null)
        {
            thumbPath = $"{UserId}/{id}.webp";
            await UploadAsync("history", thumbPath, thumbWebp, "image/webp");
        }
        await SendAsync(HttpMethod.Post, "/rest/v1/history", new
        {
            id,
            file_name = entry.FileName,
            src_width = entry.SrcWidth,
            src_height = entry.SrcHeight,
            out_width = entry.OutWidth,
            out_height = entry.OutHeight,
            engine = entry.Engine,
            model = entry.Model,
            format = entry.Format,
            bytes = entry.Bytes,
            seconds = entry.Seconds,
            thumb_path = thumbPath,
        });
        return id;
    }

    public Task<List<HistoryEntry>> ListHistoryAsync(int limit = 200) =>
        GetAsync<List<HistoryEntry>>($"/rest/v1/history?select=*&order=created_at.desc&limit={limit}");

    public async Task DeleteHistoryAsync(HistoryEntry entry)
    {
        if (entry.ThumbPath != null) await DeleteFilesAsync("history", entry.ThumbPath);
        await SendAsync(HttpMethod.Delete, $"/rest/v1/history?id=eq.{entry.Id}", null);
    }

    /// <summary>Downloads a private file (history thumbnails) with the user's login.</summary>
    public async Task<byte[]> DownloadPrivateAsync(string bucket, string path)
    {
        await RefreshAsync();
        using var request = Authorized(HttpMethod.Get, $"/storage/v1/object/authenticated/{bucket}/{path}");
        using var response = await _http.SendAsync(request);
        if (!response.IsSuccessStatusCode) throw Friendly(await response.Content.ReadAsStringAsync(), response.StatusCode);
        return await response.Content.ReadAsByteArrayAsync();
    }

    // ───────────────────────── Posts ─────────────────────────

    public sealed record NewPost(string Title, string? Description, byte[] ImageWebp, int Width, int Height,
        byte[] ThumbWebp, int OriginalWidth, int OriginalHeight, float NsfwScore);

    /// <summary>Uploads the web-sized image and thumbnail, then creates the post. Returns its id.</summary>
    public async Task<string> PublishAsync(NewPost post)
    {
        var id = Guid.NewGuid().ToString();
        var image = $"{UserId}/{id}.webp";
        var thumb = $"{UserId}/{id}_thumb.webp";
        await UploadAsync("posts", image, post.ImageWebp, "image/webp");
        await UploadAsync("posts", thumb, post.ThumbWebp, "image/webp");
        try
        {
            await SendAsync(HttpMethod.Post, "/rest/v1/posts", new
            {
                id,
                title = post.Title,
                description = string.IsNullOrWhiteSpace(post.Description) ? null : post.Description,
                image_path = image,
                thumb_path = thumb,
                width = post.Width,
                height = post.Height,
                original_width = post.OriginalWidth,
                original_height = post.OriginalHeight,
                nsfw_score = post.NsfwScore,
            });
        }
        catch
        {
            await DeleteFilesAsync("posts", image, thumb);
            throw;
        }
        return id;
    }

    // ───────────────────────── Plumbing ─────────────────────────

    async Task UploadAsync(string bucket, string path, byte[] data, string contentType)
    {
        await RefreshAsync();
        using var request = Authorized(HttpMethod.Post, $"/storage/v1/object/{bucket}/{path}");
        request.Content = new ByteArrayContent(data);
        request.Content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        request.Headers.Add("x-upsert", "true");
        using var response = await _http.SendAsync(request);
        if (!response.IsSuccessStatusCode) throw Friendly(await response.Content.ReadAsStringAsync(), response.StatusCode);
    }

    async Task DeleteFilesAsync(string bucket, params string[] paths)
    {
        try
        {
            await RefreshAsync();
            using var request = Authorized(HttpMethod.Delete, $"/storage/v1/object/{bucket}");
            request.Content = JsonContent(new { prefixes = paths });
            using var _ = await _http.SendAsync(request);
        }
        catch (HttpRequestException) { /* an orphaned file is harmless */ }
    }

    async Task<T> GetAsync<T>(string path)
    {
        await RefreshAsync();
        using var request = Authorized(HttpMethod.Get, path);
        using var response = await _http.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode) throw Friendly(text, response.StatusCode);
        return JsonSerializer.Deserialize<T>(text, Json)!;
    }

    async Task SendAsync(HttpMethod method, string path, object? body)
    {
        await RefreshAsync();
        using var request = Authorized(method, path);
        if (body != null) request.Content = JsonContent(body);
        request.Headers.Add("Prefer", "return=minimal");
        using var response = await _http.SendAsync(request);
        if (!response.IsSuccessStatusCode) throw Friendly(await response.Content.ReadAsStringAsync(), response.StatusCode);
    }

    async Task<T> RpcAsync<T>(string function, object args, bool signedIn = true)
    {
        if (signedIn) await RefreshAsync();
        using var request = signedIn ? Authorized(HttpMethod.Post, $"/rest/v1/rpc/{function}") : new HttpRequestMessage(HttpMethod.Post, $"/rest/v1/rpc/{function}");
        request.Content = JsonContent(args);
        using var response = await _http.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode) throw Friendly(text, response.StatusCode);
        return string.IsNullOrWhiteSpace(text) ? default! : JsonSerializer.Deserialize<T>(text, Json)!;
    }

    HttpRequestMessage Authorized(HttpMethod method, string path)
    {
        var request = new HttpRequestMessage(method, path);
        if (Session != null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Session.AccessToken);
        return request;
    }

    static StringContent JsonContent(object body) =>
        new(JsonSerializer.Serialize(body, Json), Encoding.UTF8, "application/json");

    /// <summary>Same messages as the website's friendlyError().</summary>
    static CloudException Friendly(string body, HttpStatusCode status, bool isAuth = false)
    {
        string raw = body;
        try
        {
            var node = JsonNode.Parse(body);
            raw = (string?)node?["msg"] ?? (string?)node?["message"] ?? (string?)node?["error_description"] ?? (string?)node?["error"] ?? body;
        }
        catch (JsonException) { }

        string message =
            raw.Contains("USERNAME_TAKEN") || raw.Contains("Database error saving new user") ? "That username is taken or not allowed." :
            raw.Contains("USERNAME_COOLDOWN") ? "You can change your username once every 7 days." :
            raw.Contains("RATE_LIMIT_POSTS") ? "You've reached today's posting limit (20 posts)." :
            raw.Contains("RATE_LIMIT_COMMENTS") ? "You're commenting a lot. Take a short break." :
            raw.Contains("Invalid login credentials") ? "Wrong email or password." :
            raw.Contains("Email not confirmed") ? "Please confirm your email first. Check your inbox." :
            raw.Contains("User already registered") ? "An account with this email already exists." :
            raw.Contains("Password should be") ? "Your password needs at least 8 characters." :
            raw.Contains("nsfw_score") ? "This image didn't pass the safety check." :
            status == HttpStatusCode.TooManyRequests ? "Too many attempts. Wait a minute and try again." :
            raw;
        return new CloudException(message, isAuth || (status is HttpStatusCode.Unauthorized && raw.Contains("JWT")));
    }
}
