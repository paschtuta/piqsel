namespace Piqsel.Core.Cloud;

/// <summary>
/// Where the Piqsel community lives. The publishable key is public by design (the website ships
/// it too); the database's row level security policies are what protect the data.
/// </summary>
public static class CloudConfig
{
    public const string Url = "https://kokpazwnakqjgndkfywn.supabase.co";
    public const string PublishableKey = "sb_publishable__WctLZ6RKJtAZXv2yEjGGQ_C0xsuvhr";
    public const string WebsiteUrl = "https://piqsel.pages.dev";
}