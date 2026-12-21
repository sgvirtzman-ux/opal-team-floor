using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;

namespace NNA.Engineering.TeamFloor.Infrastructure.Snapshots;

public enum SnapshotStoreKind
{
    Blob,
    File,
}

/// <summary>Where the snapshot goes. Bound from the <c>SnapshotStore</c> section.</summary>
public sealed class SnapshotStoreOptions
{
    public const string Section = "SnapshotStore";

    public SnapshotStoreKind Kind { get; set; } = SnapshotStoreKind.Blob;

    /// <summary><c>https://&lt;account&gt;.blob.core.windows.net</c>. Written with the app's managed identity: no key, no SAS.</summary>
    public string AccountUrl { get; set; } = "";

    public string Container { get; set; } = "$web";

    /// <summary>The secret path the floor's pages live under.</summary>
    public string Prefix { get; set; } = "";

    /// <summary>For <see cref="SnapshotStoreKind.File"/>, in Development only: where to write <c>snapshot.json</c>.</summary>
    public string FilePath { get; set; } = "";

    public string BlobName => $"{Prefix.Trim('/')}/snapshot.json";
}

internal sealed partial class SnapshotStoreOptionsValidator(bool isDevelopment) : IValidateOptions<SnapshotStoreOptions>
{
    [GeneratedRegex(@"^https://[A-Za-z0-9.-]+(:[0-9]+)?/?\z|^http://(127\.0\.0\.1|localhost)(:[0-9]+)?(/[A-Za-z0-9-]+)?/?\z", RegexOptions.CultureInvariant, 100)]
    private static partial Regex AccountUrl();

    [GeneratedRegex(@"^\$web\z|^[a-z0-9](?:[a-z0-9]|-(?=[a-z0-9])){2,62}\z", RegexOptions.CultureInvariant, 100)]
    private static partial Regex Container();

    [GeneratedRegex(@"^/?[A-Za-z0-9_-]{8,128}/?\z", RegexOptions.CultureInvariant, 100)]
    private static partial Regex Prefix();

    public ValidateOptionsResult Validate(string? name, SnapshotStoreOptions o)
    {
        var errors = new List<string>();
        switch (o.Kind)
        {
            case SnapshotStoreKind.Blob:
                if (!AccountUrl().IsMatch(o.AccountUrl))
                {
                    errors.Add("SnapshotStore:AccountUrl must be the storage account's https:// blob address");
                }
                if (!Container().IsMatch(o.Container))
                {
                    errors.Add("SnapshotStore:Container must be $web or a valid container name");
                }
                if (!Prefix().IsMatch(o.Prefix))
                {
                    errors.Add("SnapshotStore:Prefix must be the secret path: 8 to 128 letters, digits, - or _");
                }
                break;
            case SnapshotStoreKind.File:
                if (!isDevelopment)
                {
                    errors.Add("SnapshotStore:Kind=File is for local development only");
                }
                if (string.IsNullOrWhiteSpace(o.FilePath))
                {
                    errors.Add("SnapshotStore:FilePath is not set");
                }
                break;
            default:
                errors.Add("SnapshotStore:Kind must be Blob or File");
                break;
        }
        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }
}
