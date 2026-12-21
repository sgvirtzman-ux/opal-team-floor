using System.Globalization;
using NNA.Engineering.TeamFloor.Infrastructure.Options;

namespace NNA.Engineering.TeamFloor.Infrastructure.Jira;

public static class JiraQuery
{
    /// <summary>
    /// Every ticket a factory has reported on, less the ones finished long ago. The project keys
    /// and the field are validated at startup, so nothing here can be JQL from a setting.
    /// </summary>
    public static string For(JiraOptions jira, int doneHideDays)
    {
        ArgumentNullException.ThrowIfNull(jira);
        var field = jira.StageField.StartsWith("cf[", StringComparison.Ordinal)
            ? jira.StageField
            : "\"" + jira.StageField.Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";
        var projects = string.Join(", ", jira.Projects);
        return string.Create(
            CultureInfo.InvariantCulture,
            $"project in ({projects}) AND {field} is not EMPTY AND (statusCategory != Done OR updated >= -{doneHideDays}d) ORDER BY key ASC");
    }
}
