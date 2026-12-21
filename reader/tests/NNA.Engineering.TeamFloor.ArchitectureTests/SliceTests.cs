using System.Reflection;
using NetArchTest.Rules;

namespace NNA.Engineering.TeamFloor.ArchitectureTests;

/// <summary>Vertical slices: each use case lives in its own Features folder and none reaches into another.</summary>
public class SliceTests
{
    private static readonly Assembly Application = typeof(Application.ReaderOptions).Assembly;
    private static readonly Assembly Host = typeof(Reader.ReaderHost).Assembly;

    private static string[] Slices(Assembly assembly, string featuresNamespace) => assembly.GetTypes()
        .Select(t => t.Namespace)
        .OfType<string>()
        .Where(ns => ns.StartsWith(featuresNamespace + ".", StringComparison.Ordinal))
        .Select(ns => featuresNamespace + "." + ns[(featuresNamespace.Length + 1)..].Split('.')[0])
        .Distinct()
        .ToArray();

    public static TheoryData<string, string> SlicePairs()
    {
        var data = new TheoryData<string, string>();
        foreach (var (assembly, features) in new[] { (Application, "NNA.Engineering.TeamFloor.Application.Features"), (Host, "NNA.Engineering.TeamFloor.Reader.Features") })
        {
            var slices = Slices(assembly, features);
            foreach (var a in slices)
            {
                foreach (var b in slices.Where(b => b != a))
                {
                    data.Add(a, b);
                }
            }
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(SlicePairs))]
    public void A_slice_never_reaches_into_another(string slice, string other)
    {
        var assembly = slice.Contains(".Reader.", StringComparison.Ordinal) ? Host : Application;
        LayerTests.Check(Types.InAssembly(assembly).That().ResideInNamespace(slice).ShouldNot().HaveDependencyOn(other));
    }

    [Fact]
    public void There_are_the_slices_the_spec_names()
    {
        Slices(Application, "NNA.Engineering.TeamFloor.Application.Features")
            .ShouldBe(["NNA.Engineering.TeamFloor.Application.Features.RebuildSnapshot", "NNA.Engineering.TeamFloor.Application.Features.ReaderStatus"], ignoreOrder: true);
        Slices(Host, "NNA.Engineering.TeamFloor.Reader.Features")
            .ShouldBe(["NNA.Engineering.TeamFloor.Reader.Features.Doorbell", "NNA.Engineering.TeamFloor.Reader.Features.ReaderStatus", "NNA.Engineering.TeamFloor.Reader.Features.Health"], ignoreOrder: true);
    }

    [Fact]
    public void Every_handler_lives_in_a_slice() =>
        LayerTests.Check(Types.InAssembly(Application).That().HaveNameEndingWith("Handler").Should().ResideInNamespaceStartingWith("NNA.Engineering.TeamFloor.Application.Features."));

    [Fact]
    public void Every_endpoint_lives_in_a_slice() =>
        LayerTests.Check(Types.InAssembly(Host).That().HaveNameEndingWith("Endpoint").Should().ResideInNamespaceStartingWith("NNA.Engineering.TeamFloor.Reader.Features."));

    [Fact]
    public void Queries_change_nothing_they_only_read_the_ledger() =>
        LayerTests.Check(Types.InAssembly(Application).That().ResideInNamespace("NNA.Engineering.TeamFloor.Application.Features.ReaderStatus")
            .ShouldNot().HaveDependencyOnAny("NNA.Engineering.TeamFloor.Application.Abstractions.ISnapshotStore", "NNA.Engineering.TeamFloor.Application.Abstractions.ITicketSource"));
}
