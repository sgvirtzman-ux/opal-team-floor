using System.Reflection;

namespace NNA.Engineering.TeamFloor.Api.Common;

/// <summary>What <c>GET /app-info</c> answers: which build is running.</summary>
internal sealed record AppInfo(string Name, string Version)
{
    public static AppInfo Current { get; } = new(
        "NNA.Engineering.TeamFloor",
        typeof(AppInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown");
}
