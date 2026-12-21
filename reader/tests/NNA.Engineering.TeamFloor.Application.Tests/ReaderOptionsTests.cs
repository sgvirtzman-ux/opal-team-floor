using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace NNA.Engineering.TeamFloor.Application.Tests;

public class ReaderOptionsTests
{
    private static ReaderOptions Load(Dictionary<string, string?> settings)
    {
        var services = new ServiceCollection()
            .AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(settings).Build())
            .AddApplication()
            .BuildServiceProvider();
        return services.GetRequiredService<IOptions<ReaderOptions>>().Value;
    }

    [Fact]
    public void The_defaults()
    {
        var o = Load([]);
        (o.HeartbeatSeconds, o.TickSeconds, o.SettleSeconds, o.DoneHideDays).ShouldBe((50, 60, 5, 7));
    }

    [Theory]
    [InlineData("Reader:HeartbeatSeconds", "1")]
    [InlineData("Reader:TickSeconds", "5")]
    [InlineData("Reader:SettleSeconds", "60")]
    [InlineData("Reader:DoneHideDays", "400")]
    public void An_out_of_range_setting_is_refused_by_name(string key, string value)
    {
        var error = Should.Throw<OptionsValidationException>(() => Load(new() { [key] = value }));
        error.Message.ShouldContain(key);
    }
}
