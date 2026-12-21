using Microsoft.Extensions.Options;

namespace NNA.Engineering.TeamFloor.Reader.Tests;

public class StartUpTests
{
    [Theory]
    [InlineData("Jira:ApiToken", "")]
    [InlineData("Jira:Projects", "PROJ) OR 1=1")]
    [InlineData("Doorbell:Key", "")]
    [InlineData("Doorbell:Key", "too-short")]
    [InlineData("Reader:TickSeconds", "1")]
    [InlineData("SnapshotStore:Prefix", "")]
    [InlineData("SnapshotStore:Kind", "File")]
    public async Task Bad_settings_stop_start_up_naming_the_setting_and_no_secret(string key, string value)
    {
        var settings = Host.Settings();
        settings[key] = value;
        var error = await Should.ThrowAsync<OptionsValidationException>(() => Host.Start(new CountingTicketSource(), new MemoryStore(), settings));
        error.Message.ShouldContain(key.Split(':')[0]);
        error.Message.ShouldNotContain(Host.JiraToken);
        error.Message.ShouldNotContain(Host.Key);
    }
}
