namespace NNA.Engineering.TeamFloor.Application.Common.Exceptions;

/// <summary>
/// Jira could not be read. <see cref="Kind"/> is safe to show on a screen: it holds no secret,
/// no request and no ticket text, and neither does the message.
/// </summary>
public sealed class JiraReadException : Exception
{
    public JiraReadException(string kind, int? status = null)
        : base("jira: " + kind + (status is null ? string.Empty : $" (HTTP {status})"))
    {
        Kind = kind;
        Status = status;
    }

    public JiraReadException()
        : this("Jira could not be read")
    {
    }

    public JiraReadException(string message, Exception innerException)
        : base(message, innerException)
    {
        Kind = message;
    }

    public string Kind { get; } = string.Empty;

    public int? Status { get; }
}
