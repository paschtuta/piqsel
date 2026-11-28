using System.Text.Json.Serialization;

namespace Piqsel.Core.Cloud;

public sealed record Session(
    [property: JsonPropertyName("access_token")] string AccessToken,
    [property: JsonPropertyName("refresh_token")] string RefreshToken,
    [property: JsonPropertyName("expires_at")] long ExpiresAt,
    [property: JsonPropertyName("user")] SessionUser User);

public sealed record SessionUser(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("email")] string? Email);

public sealed class Profile
{
    public string Id { get; set; } = "";
    public string Username { get; set; } = "";
    public string? DisplayName { get; set; }
    public string? Bio { get; set; }
    public string? AvatarPath { get; set; }
    public bool IsAdmin { get; set; }
    public int FollowerCount { get; set; }
    public int FollowingCount { get; set; }
    public int PostCount { get; set; }
    public DateTimeOffset UsernameChangedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public string Name => string.IsNullOrWhiteSpace(DisplayName) ? Username : DisplayName!;
    public DateTimeOffset NextUsernameChange => UsernameChangedAt.AddDays(7);
}

public sealed class HistoryEntry
{
    public string Id { get; set; } = "";
    public string? FileName { get; set; }
    public int SrcWidth { get; set; }
    public int SrcHeight { get; set; }
    public int OutWidth { get; set; }
    public int OutHeight { get; set; }
    public string? Engine { get; set; }
    public string? Model { get; set; }
    public string? Format { get; set; }
    public long Bytes { get; set; }
    public float Seconds { get; set; }
    public string? ThumbPath { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>An error from the backend, already phrased for people.</summary>
public sealed class CloudException(string message, bool isAuth = false) : Exception(message)
{
    /// <summary>The saved login is no longer valid and the user has to sign in again.</summary>
    public bool IsAuth { get; } = isAuth;
}

/// <summary>Where the app keeps its login between launches (DPAPI on Windows, Keychain-style elsewhere).</summary>
public interface ISessionStore
{
    Session? Load();
    void Save(Session? session);
}

public static class Rarity
{
    /// <summary>Discord-style rarity of a username by length, same tiers as the website.</summary>
    public static string? Of(string username) => username.Length switch
    {
        1 => "Legendary",
        2 => "Epic",
        3 => "Rare",
        4 => "Uncommon",
        _ => null,
    };

    public static string? Problem(string name)
    {
        if (name.Length == 0) return "Pick a username.";
        if (name.Length > 20) return "At most 20 characters.";
        if (!name.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '_' or '.')) return "Only lowercase letters, numbers, _ and . are allowed.";
        if (name.StartsWith('.') || name.EndsWith('.') || name.Contains("..")) return "Dots can't be at the start, end, or doubled.";
        return null;
    }
}
