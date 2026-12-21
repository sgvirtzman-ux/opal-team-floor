namespace NNA.Engineering.TeamFloor.Infrastructure.Options;

/// <summary>The <c>Blob</c> settings: where the snapshot is published.</summary>
public sealed class BlobOptions
{
    public const string Section = "Blob";

    /// <summary><c>https://&lt;account&gt;.blob.core.windows.net</c>.</summary>
    public string AccountUrl { get; set; } = string.Empty;

    /// <summary>The static website's container.</summary>
    public string Container { get; set; } = "$web";

    /// <summary>The secret path the floor's pages live under. Required.</summary>
    public string Prefix { get; set; } = string.Empty;
}
