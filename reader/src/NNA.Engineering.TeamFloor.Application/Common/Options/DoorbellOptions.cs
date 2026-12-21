namespace NNA.Engineering.TeamFloor.Application.Common.Options;

/// <summary>The <c>Doorbell</c> settings: Jira Automation's "something changed" call.</summary>
public sealed class DoorbellOptions
{
    public const string Section = "Doorbell";

    /// <summary>How long a ring waits before rebuilding, gathering a burst into one rebuild, in seconds (0–20).</summary>
    public double DelaySeconds { get; set; } = 2;

    /// <summary>The key a ring must carry in its <c>x-api-key</c> header. A secret: Key Vault in Azure.</summary>
    public string Key { get; set; } = string.Empty;
}
