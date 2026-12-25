using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using NNA.Engineering.TeamFloor.Application.Common.Options;
using NNA.Engineering.TeamFloor.Application.Factories;
using NNA.Engineering.TeamFloor.Infrastructure.Factories;

namespace NNA.Engineering.TeamFloor.Infrastructure.Options;

// Each failure names the setting, never its value: a value might be the token.

internal static class KeyVaultReference
{
    /// <summary>
    /// Whether a secret is still the reference to it. When App Service can't resolve one, it hands the app the
    /// reference's own text, which would pass for a token, or for a doorbell key that anyone could guess.
    /// </summary>
    public static bool IsUnresolved(string value)
        => value.TrimStart().StartsWith("@Microsoft.KeyVault(", StringComparison.OrdinalIgnoreCase);

    public static string Failure(string setting)
        => $"{setting} is a Key Vault reference that App Service couldn't resolve (check that the secret exists and the app may read it)";
}

internal sealed partial class JiraOptionsValidator : IValidateOptions<JiraOptions>
{
    [GeneratedRegex(@"^(https://[A-Za-z0-9.-]+(:[0-9]+)?|http://(127\.0\.0\.1|localhost)(:[0-9]+)?)\z", RegexOptions.CultureInvariant)]
    private static partial Regex SitePattern();

    [GeneratedRegex(@"^[A-Z][A-Z0-9_]{1,19}\z", RegexOptions.CultureInvariant)]
    internal static partial Regex ProjectKeyPattern();

    [GeneratedRegex(@"^(cf\[[0-9]+\]|[A-Za-z0-9 _.-]{1,80})\z", RegexOptions.CultureInvariant)]
    private static partial Regex StageFieldPattern();

    [GeneratedRegex(@"^[A-Za-z0-9._-]{1,255}\z", RegexOptions.CultureInvariant)]
    private static partial Regex PropertyKeyPattern();

    public ValidateOptionsResult Validate(string? name, JiraOptions options)
    {
        var failures = new List<string>();
        if (string.IsNullOrWhiteSpace(options.Site))
        {
            failures.Add("Jira:Site is not set");
        }
        else if (!SitePattern().IsMatch(options.Site))
        {
            failures.Add("Jira:Site must be an https:// address with no path");
        }

        if (string.IsNullOrWhiteSpace(options.Email))
        {
            failures.Add("Jira:Email is not set");
        }

        if (string.IsNullOrWhiteSpace(options.Token))
        {
            failures.Add("Jira:Token is not set");
        }
        else if (KeyVaultReference.IsUnresolved(options.Token))
        {
            failures.Add(KeyVaultReference.Failure("Jira:Token"));
        }

        if (options.Projects.Count == 0 || options.Projects.Any(p => !ProjectKeyPattern().IsMatch(p)))
        {
            failures.Add("Jira:Projects must be Jira project keys (like PROJ and OPS)");
        }

        if (string.IsNullOrWhiteSpace(options.StageField))
        {
            failures.Add("Jira:StageField is not set");
        }
        else if (!StageFieldPattern().IsMatch(options.StageField))
        {
            failures.Add("Jira:StageField must be the field's name or cf[<id>]");
        }

        if (!PropertyKeyPattern().IsMatch(options.PropertyKey))
        {
            failures.Add("Jira:PropertyKey has characters a property key can't have");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}

internal sealed class SnapshotOptionsValidator : IValidateOptions<SnapshotOptions>
{
    public ValidateOptionsResult Validate(string? name, SnapshotOptions options)
    {
        var failures = new List<string>();
        Range(failures, "Snapshot:DoneHideDays", options.DoneHideDays, 0, 365);
        Range(failures, "Snapshot:HeartbeatSeconds", options.HeartbeatSeconds, 10, 3600);
        Range(failures, "Snapshot:TickSeconds", options.TickSeconds, 1, 3600);
        Range(failures, "Snapshot:OfflineAfterSeconds", options.OfflineAfterSeconds, 30, 86400);
        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    internal static void Range(List<string> failures, string setting, double value, double low, double high)
    {
        if (double.IsNaN(value) || value < low || value > high)
        {
            failures.Add($"{setting} must be between {low} and {high}");
        }
    }
}

internal sealed class DoorbellOptionsValidator : IValidateOptions<DoorbellOptions>
{
    public const int MinimumKeyLength = 16;

    public ValidateOptionsResult Validate(string? name, DoorbellOptions options)
    {
        var failures = new List<string>();
        SnapshotOptionsValidator.Range(failures, "Doorbell:DelaySeconds", options.DelaySeconds, 0, 20);
        if (string.IsNullOrWhiteSpace(options.Key))
        {
            failures.Add("Doorbell:Key is not set");
        }
        else if (KeyVaultReference.IsUnresolved(options.Key))
        {
            failures.Add(KeyVaultReference.Failure("Doorbell:Key"));
        }
        else if (options.Key.Length < MinimumKeyLength)
        {
            failures.Add($"Doorbell:Key must be at least {MinimumKeyLength} characters");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}

internal sealed class FactoryOptionsValidator : IValidateOptions<FactoryOptions>
{
    public ValidateOptionsResult Validate(string? name, FactoryOptions options)
    {
        var failures = new List<string>();
        SnapshotOptionsValidator.Range(failures, "Factories:KeyRefreshSeconds", options.KeyRefreshSeconds, 10, 3600);
        if (!string.IsNullOrWhiteSpace(options.KeyVaultUrl)
            && (!Uri.TryCreate(options.KeyVaultUrl, UriKind.Absolute, out var url) || url.Scheme != Uri.UriSchemeHttps))
        {
            failures.Add("Factories:KeyVaultUrl must be an https:// address");
        }

        // By count, not by name: a setting's name is whatever someone typed.
        if (options.Keys.Keys.Any(factory => !FactoryName.IsValid(factory)))
        {
            failures.Add("Factories:Keys has a name that isn't a factory's name");
        }

        if (options.Keys.Values.Any(key => string.IsNullOrWhiteSpace(key) || key.Length < KeyVaultFactoryKeySource.MinimumKeyLength))
        {
            failures.Add($"Factories:Keys must each be at least {KeyVaultFactoryKeySource.MinimumKeyLength} characters");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}

internal sealed class BlobOptionsValidator : IValidateOptions<BlobOptions>
{
    public ValidateOptionsResult Validate(string? name, BlobOptions options)
    {
        var failures = new List<string>();
        if (string.IsNullOrWhiteSpace(options.AccountUrl))
        {
            failures.Add("Blob:AccountUrl is not set (or set Snapshot:OutFile to write a local file)");
        }
        else if (!Uri.TryCreate(options.AccountUrl, UriKind.Absolute, out var url) || url.Scheme != Uri.UriSchemeHttps)
        {
            failures.Add("Blob:AccountUrl must be an https:// address");
        }

        if (string.IsNullOrWhiteSpace(options.Container))
        {
            failures.Add("Blob:Container is not set");
        }

        if (string.IsNullOrWhiteSpace(options.Prefix.Trim('/')))
        {
            failures.Add("Blob:Prefix is not set (the secret path the pages live under)");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
