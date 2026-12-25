using System.Text.RegularExpressions;

namespace NNA.Engineering.TeamFloor.Application.Factories;

/// <summary>A factory's name: what a job's property, a heartbeat and a key all know it by.</summary>
public static partial class FactoryName
{
    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9 ._-]{0,39}\z", RegexOptions.CultureInvariant)]
    public static partial Regex Pattern();

    public static bool IsValid(string? name) => name is not null && Pattern().IsMatch(name);
}
