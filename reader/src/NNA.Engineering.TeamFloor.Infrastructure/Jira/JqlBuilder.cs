namespace NNA.Engineering.TeamFloor.Infrastructure.Jira;

/// <summary>The one JQL search the reader runs. Its inputs are validated settings, never ticket text.</summary>
internal static class JqlBuilder
{
    public static string Build(JiraOptions options, int doneHideDays)
    {
        var field = options.StageField.StartsWith("cf[", StringComparison.Ordinal)
            ? options.StageField
            : "\"" + options.StageField.Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";
        var projects = string.Join(", ", options.ProjectKeys);
        return $"project in ({projects}) AND {field} is not EMPTY "
            + $"AND (statusCategory != Done OR updated >= -{doneHideDays}d) ORDER BY key ASC";
    }
}
