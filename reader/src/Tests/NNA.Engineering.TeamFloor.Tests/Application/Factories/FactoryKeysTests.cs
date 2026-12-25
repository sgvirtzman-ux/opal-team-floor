using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NNA.Engineering.TeamFloor.Application.Common.Options;
using NNA.Engineering.TeamFloor.Application.Factories;
using NNA.Engineering.TeamFloor.Tests.Support;

namespace NNA.Engineering.TeamFloor.Tests.Application.Factories;

/// <summary>Each factory's own key: who is let in, when the keys are read, and what a failed read does.</summary>
public sealed class FactoryKeysTests : IDisposable
{
    private const string AlexKey = "SENTINEL-alex-key-0123456789";
    private const string SamKey = "SENTINEL-sam-key-9876543210";

    private readonly FakeKeySource _source = new();
    private readonly FakeTimeProvider _time = new(TestData.Now);
    private readonly FakeLogCollector _logs = new();
    private readonly FactoryKeys _keys;

    public FactoryKeysTests()
    {
        _source.Keys["alex"] = AlexKey;
        _source.Keys["sam"] = SamKey;
        _keys = new FactoryKeys(_source, Options.Create(new FactoryOptions { KeyRefreshSeconds = 120 }), _time, new FakeLogger<FactoryKeys>(_logs));
    }

    public void Dispose() => _keys.Dispose();

    [Theory]
    [InlineData("alex", AlexKey, KeyCheck.Accepted)]
    [InlineData("sam", SamKey, KeyCheck.Accepted)]
    [InlineData("alex", SamKey, KeyCheck.Refused)]          // a real key, but another factory's
    [InlineData("alex", "SENTINEL-alex-key-012345678", KeyCheck.Refused)]
    [InlineData("alex", "", KeyCheck.Refused)]
    [InlineData("alex", null, KeyCheck.Refused)]
    [InlineData("Alex", AlexKey, KeyCheck.Refused)]         // names are exact
    [InlineData("nobody", AlexKey, KeyCheck.Refused)]
    public async Task Only_a_factorys_own_key_is_accepted(string factory, string? key, KeyCheck expected)
        => Assert.Equal(expected, await CheckAsync(factory, key));

    [Fact]
    public async Task The_keys_are_read_once_per_refresh_however_many_calls_come_in()
    {
        await Task.WhenAll(Enumerable.Range(0, 50).Select(i => CheckAsync("nobody-" + i, "a-guess-a-guess-a-guess")));
        _time.Advance(TimeSpan.FromSeconds(119));
        await CheckAsync("alex", AlexKey);
        Assert.Equal(1, _source.Reads);

        _time.Advance(TimeSpan.FromSeconds(1));
        await CheckAsync("alex", AlexKey);
        Assert.Equal(2, _source.Reads);
    }

    [Fact]
    public async Task A_revoked_key_is_refused_after_the_next_read_and_the_others_keep_working()
    {
        Assert.Equal(KeyCheck.Accepted, await CheckAsync("alex", AlexKey));
        _source.Keys.Remove("alex");

        _time.Advance(TimeSpan.FromSeconds(120));

        Assert.Equal(KeyCheck.Refused, await CheckAsync("alex", AlexKey));
        Assert.Equal(KeyCheck.Accepted, await CheckAsync("sam", SamKey));
    }

    [Fact]
    public async Task A_new_key_for_a_factory_replaces_its_old_one()
    {
        await CheckAsync("alex", AlexKey);
        _source.Keys["alex"] = "a-brand-new-key-for-alex";

        _time.Advance(TimeSpan.FromSeconds(120));

        Assert.Equal(KeyCheck.Refused, await CheckAsync("alex", AlexKey));
        Assert.Equal(KeyCheck.Accepted, await CheckAsync("alex", "a-brand-new-key-for-alex"));
    }

    [Fact]
    public async Task While_the_keys_have_never_been_read_nobody_is_let_in_or_turned_away()
    {
        _source.FailWith = "Key Vault answered HTTP 403 Forbidden";

        Assert.Equal(KeyCheck.Unavailable, await CheckAsync("alex", AlexKey));
        Assert.Equal(KeyCheck.Unavailable, await CheckAsync("alex", AlexKey));
        Assert.Equal(1, _source.Reads);  // not tried again on every call

        _source.FailWith = null;
        _time.Advance(FactoryKeys.RetryAfter);
        Assert.Equal(KeyCheck.Accepted, await CheckAsync("alex", AlexKey));
    }

    [Fact]
    public async Task A_failed_read_keeps_the_keys_read_last_and_is_tried_again_soon()
    {
        await CheckAsync("alex", AlexKey);
        _source.FailWith = "Key Vault answered HTTP 503";
        _time.Advance(TimeSpan.FromSeconds(120));

        Assert.Equal(KeyCheck.Accepted, await CheckAsync("alex", AlexKey));
        Assert.Equal(KeyCheck.Refused, await CheckAsync("alex", SamKey));
        Assert.Equal(2, _source.Reads);

        _source.FailWith = null;
        _source.Keys.Remove("alex");
        _time.Advance(FactoryKeys.RetryAfter);
        Assert.Equal(KeyCheck.Refused, await CheckAsync("alex", AlexKey));
        Assert.Equal(3, _source.Reads);
    }

    [Fact]
    public async Task A_failed_read_is_logged_by_what_failed_and_no_key_is_ever_logged()
    {
        await CheckAsync("alex", AlexKey);
        await CheckAsync("alex", "SENTINEL-a-wrong-key-000000");
        _source.FailWith = "Key Vault answered HTTP 403 Forbidden";
        _time.Advance(TimeSpan.FromSeconds(120));
        await CheckAsync("alex", AlexKey);

        var warning = Assert.Single(_logs.GetSnapshot());
        Assert.Equal(LogLevel.Warning, warning.Level);
        Assert.Contains("HTTP 403 Forbidden", warning.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("SENTINEL", warning.Message + warning.Exception, StringComparison.Ordinal);
    }

    private Task<KeyCheck> CheckAsync(string factory, string? key) => _keys.CheckAsync(factory, key, CancellationToken.None);
}
