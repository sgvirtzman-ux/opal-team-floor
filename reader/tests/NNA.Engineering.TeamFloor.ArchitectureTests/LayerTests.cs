using System.Reflection;
using NetArchTest.Rules;

namespace NNA.Engineering.TeamFloor.ArchitectureTests;

/// <summary>The onion's rule: dependencies point inward only. The core knows nothing of Jira, Azure, HTTP or the bus.</summary>
public class LayerTests
{
    private const string Root = "NNA.Engineering.TeamFloor";
    private static readonly Assembly Domain = typeof(Domain.Snapshots.TeamSnapshot).Assembly;
    private static readonly Assembly Application = typeof(Application.ReaderOptions).Assembly;
    private static readonly Assembly Infrastructure = typeof(Infrastructure.DependencyInjection).Assembly;
    private static readonly Assembly Host = typeof(Reader.ReaderHost).Assembly;

    private static string[] References(Assembly assembly) => assembly.GetReferencedAssemblies().Select(a => a.Name!).ToArray();

    private static bool IsBcl(string name) => name is "System" or "netstandard" or "mscorlib" || name.StartsWith("System.", StringComparison.Ordinal);

    [Fact]
    public void The_domain_references_nothing_but_the_bcl() =>
        References(Domain).Where(r => !IsBcl(r)).ShouldBeEmpty();

    [Fact]
    public void The_application_references_only_the_domain_the_bcl_and_microsoft_extensions_abstractions() =>
        References(Application)
            .Where(r => !IsBcl(r) && r != $"{Root}.Domain" && !r.StartsWith("Microsoft.Extensions.", StringComparison.Ordinal))
            .ShouldBeEmpty();

    [Theory]
    [InlineData("Wolverine")]
    [InlineData("Azure")]
    [InlineData("Microsoft.AspNetCore")]
    [InlineData("System.Net.Http")]
    [InlineData("Polly")]
    public void The_application_uses_no_bus_cloud_web_or_http_types(string forbidden) =>
        Check(Types.InAssembly(Application).ShouldNot().HaveDependencyOn(forbidden));

    [Theory]
    [InlineData("Wolverine")]
    [InlineData("Microsoft.AspNetCore")]
    [InlineData($"{Root}.Reader")]
    public void Infrastructure_knows_nothing_of_the_host(string forbidden) =>
        Check(Types.InAssembly(Infrastructure).ShouldNot().HaveDependencyOn(forbidden));

    [Fact]
    public void Inner_rings_never_reference_outer_ones()
    {
        References(Domain).ShouldNotContain(r => r.StartsWith($"{Root}.", StringComparison.Ordinal));
        References(Application).ShouldNotContain(r => r == $"{Root}.Infrastructure" || r == $"{Root}.Reader");
        References(Infrastructure).ShouldNotContain($"{Root}.Reader");
    }

    [Fact]
    public void The_host_holds_no_business_rules()
    {
        // The allowlist, the builder and the write policy are the Domain's; the rebuild is the Application's.
        Check(Types.InAssembly(Host).ShouldNot().HaveDependencyOnAny(
            $"{Root}.Domain.Snapshots.Allowlist", "NNA.Engineering.TeamFloor.Domain.Snapshots.SnapshotBuilder", "NNA.Engineering.TeamFloor.Domain.Snapshots.WritePolicy"));
    }

    internal static void Check(ConditionList rule)
    {
        var result = rule.GetResult();
        result.IsSuccessful.ShouldBeTrue(string.Join(", ", result.FailingTypeNames ?? []));
    }
}
