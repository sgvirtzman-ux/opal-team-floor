using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NNA.Engineering.TeamFloor.Application.Common.Interfaces;
using NNA.Engineering.TeamFloor.Application.Common.Options;
using NNA.Engineering.TeamFloor.Infrastructure;
using NNA.Engineering.TeamFloor.Infrastructure.Factories;
using NNA.Engineering.TeamFloor.Infrastructure.Options;
using NNA.Engineering.TeamFloor.Infrastructure.Storage;
using NNA.Engineering.TeamFloor.Tests.Support;

namespace NNA.Engineering.TeamFloor.Tests.Infrastructure.Options;

/// <summary>Settings: defaults, and each bad value named without its value. Ported from <c>Settings</c>.</summary>
public sealed class OptionsValidationTests
{
    private static readonly Dictionary<string, string?> Good = new()
    {
        ["Jira:Site"] = "https://team.atlassian.net/",
        ["Jira:Email"] = "r@example.com",
        ["Jira:Token"] = TestData.Token,
        ["Jira:Projects"] = "PROJ, OPS",
        ["Jira:StageField"] = "Factory stage",
        ["Blob:AccountUrl"] = "https://acct.blob.core.windows.net",
        ["Blob:Prefix"] = "/abc/",
        ["Doorbell:Key"] = "a-doorbell-key-long-enough",
    };

    public static TheoryData<string, string> BadSettings => new()
    {
        { "Jira:Token", "" },
        { "Jira:Site", "team.atlassian.net" },
        { "Jira:Site", "https://team.atlassian.net/some/path" },
        { "Jira:Projects", "PROJ) OR project is not EMPTY --" },
        { "Jira:StageField", "x\" OR \"y" },
        { "Jira:PropertyKey", "a b" },
        { "Snapshot:DoneHideDays", "soon" },
        { "Snapshot:DoneHideDays", "366" },
        { "Snapshot:HeartbeatSeconds", "1" },
        { "Snapshot:TickSeconds", "0" },
        { "Snapshot:OfflineAfterSeconds", "5" },
        { "Factories:KeyRefreshSeconds", "1" },
        { "Factories:KeyRefreshSeconds", "often" },
        { "Factories:KeyVaultUrl", "http://teamfloor.vault.azure.net" },
        { "Factories:KeyVaultUrl", "teamfloor" },
        { "Doorbell:DelaySeconds", "60" },
        { "Doorbell:Key", "" },
        { "Doorbell:Key", "short" },
        { "Jira:Token", "@Microsoft.KeyVault(VaultName=v;SecretName=jira-token)" },
        { "Doorbell:Key", "@Microsoft.KeyVault(VaultName=v;SecretName=doorbell-key)" },
        { "Blob:AccountUrl", "" },
        { "Blob:AccountUrl", "http://acct.blob.core.windows.net" },
        { "Blob:Prefix", "/" },
    };

    [Fact]
    public void Defaults()
    {
        using var services = Build(Good);

        var jira = services.GetRequiredService<IOptions<JiraOptions>>().Value;
        var snapshot = services.GetRequiredService<IOptions<SnapshotOptions>>().Value;
        var doorbell = services.GetRequiredService<IOptions<DoorbellOptions>>().Value;
        var blob = services.GetRequiredService<IOptions<BlobOptions>>().Value;

        Assert.Equal("https://team.atlassian.net", jira.Site);
        Assert.Equal(["PROJ", "OPS"], jira.Projects);
        Assert.Equal("opal.factory.job", jira.PropertyKey);
        Assert.Equal((7, 50, 60, 180), (snapshot.DoneHideDays, snapshot.HeartbeatSeconds, snapshot.TickSeconds, snapshot.OfflineAfterSeconds));
        var factories = services.GetRequiredService<IOptions<FactoryOptions>>().Value;
        Assert.Equal((string.Empty, 120), (factories.KeyVaultUrl, factories.KeyRefreshSeconds));
        Assert.Empty(factories.Keys);
        Assert.IsType<ConfiguredFactoryKeySource>(services.GetRequiredService<IFactoryKeySource>());
        Assert.Equal(2, doorbell.DelaySeconds);
        Assert.Equal("$web", blob.Container);
        Assert.Equal("abc/snapshot.json", BlobSnapshotStore.BlobName(blob.Prefix));
    }

    [Fact]
    public void Projects_can_also_be_a_list()
    {
        var settings = new Dictionary<string, string?>(Good) { ["Jira:Projects"] = null, ["Jira:Projects:0"] = "PROJ", ["Jira:Projects:1"] = "OPS" };
        using var services = Build(settings);

        Assert.Equal(["PROJ", "OPS"], services.GetRequiredService<IOptions<JiraOptions>>().Value.Projects);
    }

    [Fact]
    public void A_local_out_file_needs_no_blob_settings()
    {
        var settings = new Dictionary<string, string?>(Good) { ["Blob:AccountUrl"] = null, ["Blob:Prefix"] = null, ["Snapshot:OutFile"] = "snapshot.json" };
        using var services = Build(settings);

        Assert.IsType<FileSnapshotStore>(services.GetRequiredService<ISnapshotStore>());
    }

    [Fact]
    public async Task Without_a_vault_the_factory_keys_come_from_settings_with_their_names_as_typed()
    {
        var settings = new Dictionary<string, string?>(Good) { ["Factories:Keys:alex"] = "a-key-for-alex-000000", ["Factories:Keys:Team A.1"] = "a-key-for-team-a-0000" };
        using var services = Build(settings);

        var keys = await services.GetRequiredService<IFactoryKeySource>().LoadAsync(CancellationToken.None);

        Assert.Equal(new Dictionary<string, string> { ["alex"] = "a-key-for-alex-000000", ["Team A.1"] = "a-key-for-team-a-0000" }, keys);
    }

    [Fact]
    public void With_a_vault_the_factory_keys_come_from_it()
    {
        using var services = Build(new Dictionary<string, string?>(Good) { ["Factories:KeyVaultUrl"] = "https://teamfloor.vault.azure.net/" });

        Assert.IsType<KeyVaultFactoryKeySource>(services.GetRequiredService<IFactoryKeySource>());
    }

    [Theory]
    [InlineData("Factories:Keys:alex", "SENTINEL-short")]
    [InlineData("Factories:Keys:al/ex", "SENTINEL-a-key-long-enough")]
    public void A_bad_factory_key_is_refused_without_showing_it(string name, string value)
    {
        using var services = Build(new Dictionary<string, string?>(Good) { [name] = value });

        var error = Record.Exception(() => services.GetRequiredService<IOptions<FactoryOptions>>().Value);

        Assert.NotNull(error);
        Assert.Contains("Factories:Keys", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("SENTINEL", error.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(BadSettings))]
    public void A_missing_or_malformed_setting_is_named_and_its_value_never_is(string name, string value)
    {
        using var services = Build(new Dictionary<string, string?>(Good) { [name] = value });

        var error = Record.Exception(() => ResolveAll(services));

        Assert.NotNull(error);
        Assert.Contains(name, error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(TestData.Token, error.ToString(), StringComparison.Ordinal);
        if (value.Length > 3)
        {
            Assert.DoesNotContain(value, error.Message, StringComparison.Ordinal);
        }
    }

    private static ServiceProvider Build(Dictionary<string, string?> settings)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection();
        services.ConfigureInfrastructure(configuration).AddDoorbellOptions(configuration).AddFactoryKeys(configuration);
        return services.BuildServiceProvider();
    }

    private static void ResolveAll(IServiceProvider services)
    {
        _ = services.GetRequiredService<IOptions<JiraOptions>>().Value;
        _ = services.GetRequiredService<IOptions<SnapshotOptions>>().Value;
        _ = services.GetRequiredService<IOptions<DoorbellOptions>>().Value;
        _ = services.GetRequiredService<IOptions<BlobOptions>>().Value;
        _ = services.GetRequiredService<IOptions<FactoryOptions>>().Value;
    }
}
