using System.Text.Json;
using NNA.Engineering.TeamFloor.Domain.Snapshots;
using NNA.Engineering.TeamFloor.Domain.Snapshots.Allowlist;

namespace NNA.Engineering.TeamFloor.Domain.Tests;

public class FactoryJobReaderTests
{
    private const string Sentinel = "SENTINEL-TICKET-TEXT";

    private static FactoryJob Accepted(params (string, string)[] overrides)
    {
        var (verdict, job) = FactoryJobReader.Read(Json.Property(overrides));
        verdict.ShouldBe(PropertyVerdict.Accepted);
        return job!;
    }

    [Theory]
    [InlineData("null")]
    [InlineData("\"just text\"")]
    [InlineData("[1]")]
    [InlineData("3")]
    public void Anything_but_an_object_is_no_property(string raw) =>
        FactoryJobReader.Read(Json.Parse(raw)).Verdict.ShouldBe(PropertyVerdict.NoProperty);

    [Fact]
    public void A_missing_property_is_no_property() => FactoryJobReader.Read(null).Verdict.ShouldBe(PropertyVerdict.NoProperty);

    [Theory]
    [InlineData("2")]
    [InlineData("true")]
    [InlineData("\"1\"")]
    [InlineData("null")]
    [InlineData("<absent>")]
    [InlineData("0.5")]
    public void Only_format_1_is_known(string raw) =>
        FactoryJobReader.Read(Json.Property(("format", raw))).Verdict.ShouldBe(PropertyVerdict.UnknownFormat);

    [Fact]
    public void Format_1_may_be_written_as_1_point_0() => Accepted(("format", "1.0")).Format.ShouldBe(1);

    [Fact]
    public void A_good_property_reads_whole()
    {
        var job = Accepted(("gate", "\"PASS\""), ("reviews", "{\"code\":\"PASS\",\"ux\":\"CHANGES\"}"), ("surfaces", "[\"ui\",\"db\"]"),
            ("cause", "\"rounds-exhausted\""), ("tokens", "174800"), ("pr_url", "\"https://github.com/o/r/pull/1\""), ("repo", "\"web\""));
        job.ShouldBe(job with { });
        (job.Factory, job.Job, job.Stage, job.Kind, job.Risk, job.Gate, job.Cause, job.Repo).ShouldBe(("sam", "001-add-a-thing", "build", "code", "low", "PASS", "rounds-exhausted", "web"));
        (job.Round, job.RoundLimit, job.CostUsd, job.Tokens).ShouldBe((1, 3, 0.5, 174800d));
        job.Surfaces.ShouldBe(["ui", "db"]);
        job.Reviews.ShouldBe(new Dictionary<string, string> { ["code"] = "PASS", ["ux"] = "CHANGES" });
        job.PrUrl.ShouldBe("https://github.com/o/r/pull/1");
    }

    [Theory]
    [InlineData("factory", "\"sam\"", true)]
    [InlineData("factory", "\"Team Sam_2.0-x\"", true)]
    [InlineData("factory", "\"<b>sam</b>\"", false)]
    [InlineData("factory", "\"-sam\"", false)]
    [InlineData("factory", "\"sam\\n\"", false)]
    [InlineData("factory", "\"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\"", true)]
    [InlineData("factory", "\"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\"", false)]
    [InlineData("factory", "7", false)]
    [InlineData("job", "\"001-add.a_thing\"", true)]
    [InlineData("job", "\"001 add\"", false)]
    [InlineData("repo", "\"web\"", true)]
    [InlineData("repo", "\"web/../x\"", false)]
    [InlineData("stage", "\"needs-human\"", true)]
    [InlineData("stage", "\"Build\"", false)]
    [InlineData("stage", "\"build2\"", false)]
    [InlineData("kind", "\"files\"", true)]
    [InlineData("kind", "\"Files\"", false)]
    [InlineData("risk", "\"high\"", true)]
    [InlineData("risk", "\"severe\"", false)]
    [InlineData("gate", "\"FAIL\"", true)]
    [InlineData("gate", "\"pass\"", false)]
    [InlineData("cause", "\"builder-blocked\"", true)]
    [InlineData("cause", "\"builder blocked: needs prod\"", false)]
    [InlineData("updated", "\"2026-12-20T17:30:00.123456+02:00\"", true)]
    [InlineData("updated", "\"2026-12-20T17:30:00.1234567Z\"", false)]
    [InlineData("updated", "\"2026-12-20 17:30:00Z\"", false)]
    [InlineData("updated", "\"٢٠٢٦-12-20T17:30:00Z\"", false)]
    [InlineData("started", "\"<2026-12-20T17:30:00Z>\"", false)]
    [InlineData("ended", "\"2026-12-20T17:30:00Z\"", true)]
    [InlineData("pr_url", "\"https://github.com/o/r/pull/1\"", true)]
    [InlineData("pr_url", "\"http://github.com/o/r/pull/1\"", false)]
    [InlineData("pr_url", "\"https://x/\\\"onmouseover=\"", false)]
    [InlineData("pr_url", "\"data:text/html,x\"", false)]
    [InlineData("pr_url", "\"javascript:alert(1)\"", false)]
    [InlineData("pr_url", "\"https://a b\"", false)]
    public void Each_text_field_keeps_only_its_shape(string field, string raw, bool kept)
    {
        var job = Accepted((field, raw));
        var value = typeof(FactoryJob).GetProperties().Single(p => Snake(p.Name) == field).GetValue(job);
        if (kept)
        {
            value.ShouldBe(Json.Parse(raw).GetString());
        }
        else
        {
            value.ShouldBeNull();
        }
    }

    [Theory]
    [InlineData("0", 0)]
    [InlineData("1000", 1000)]
    [InlineData("1001", null)]
    [InlineData("-1", null)]
    [InlineData("2.0", null)]
    [InlineData("1e2", null)]
    [InlineData("true", null)]
    [InlineData("\"2\"", null)]
    public void Rounds_are_whole_numbers_from_0_to_1000(string raw, int? expected)
    {
        Accepted(("round", raw)).Round.ShouldBe(expected);
        Accepted(("round_limit", raw)).RoundLimit.ShouldBe(expected);
    }

    [Theory]
    [InlineData("cost_usd", "3", 3d)]
    [InlineData("cost_usd", "0.42", 0.42)]
    [InlineData("cost_usd", "1000000", 1_000_000d)]
    [InlineData("cost_usd", "2000000", null)]
    [InlineData("cost_usd", "-0.01", null)]
    [InlineData("cost_usd", "\"3\"", null)]
    [InlineData("cost_usd", "true", null)]
    [InlineData("tokens", "174800", 174800d)]
    [InlineData("tokens", "1e13", 1e13)]
    [InlineData("tokens", "1e14", null)]
    [InlineData("tokens", "<absent>", null)]
    public void Money_and_tokens_are_numbers_in_range(string field, string raw, double? expected)
    {
        var job = Accepted((field, raw));
        (field == "tokens" ? job.Tokens : job.CostUsd).ShouldBe(expected);
    }

    [Fact]
    public void Surfaces_keep_the_words_among_their_first_20()
    {
        var items = Enumerable.Range(0, 25).Select(i => i == 3 ? $"\"{Sentinel} surface\"" : i == 4 ? "7" : $"\"s{(char)('a' + i)}\"");
        var job = Accepted(("surfaces", "[" + string.Join(",", items) + "]"));
        job.Surfaces.Count.ShouldBe(18);
        job.Surfaces.ShouldNotContain(s => s.Contains("SENTINEL", StringComparison.Ordinal));
        Accepted(("surfaces", "\"ui\"")).Surfaces.ShouldBeEmpty();
    }

    [Fact]
    public void Reviews_keep_word_to_word_among_their_first_20()
    {
        var job = Accepted(("reviews", $"{{\"code\":\"{Sentinel} body\",\"{Sentinel} key\":\"PASS\",\"ux\":\"PASS\",\"ui\":3,\"db\":\"CHANGES\"}}"));
        job.Reviews.ShouldBe(new Dictionary<string, string> { ["ux"] = "PASS", ["db"] = "CHANGES" });
        var many = "{" + string.Join(",", Enumerable.Range(0, 25).Select(i => $"\"r{(char)('a' + i)}\":\"PASS\"")) + "}";
        Accepted(("reviews", many)).Reviews.Count.ShouldBe(20);
        Accepted(("reviews", "[\"PASS\"]")).Reviews.ShouldBeEmpty();
    }

    [Fact]
    public void Unlisted_fields_and_misshapen_values_never_come_through()
    {
        var job = Accepted(
            ("spec", $"\"{Sentinel} spec\""), ("decision_text", $"\"{Sentinel} decision\""), ("worktree", $"\"/home/{Sentinel}/repo\""),
            ("cause", $"\"{Sentinel} free text\""), ("repo", $"\"{Sentinel} repo\""), ("kind", $"\"{Sentinel}\""), ("risk", $"\"{Sentinel}\""),
            ("gate", $"\"{Sentinel}\""), ("updated", $"\"{Sentinel}\""), ("started", $"\"<{Sentinel}>\""),
            ("reviews", $"{{\"code\":\"{Sentinel} body\",\"{Sentinel} key\":\"PASS\"}}"), ("surfaces", $"[\"{Sentinel} surface\"]"),
            ("pr_url", $"\"javascript:alert('{Sentinel}')\""));
        Everything(job).ShouldNotContain(s => s.Contains(Sentinel, StringComparison.Ordinal));
    }

    [Fact]
    public void A_bare_word_is_a_word_whatever_it_says()
    {
        // Words are letters and hyphens, so text that happens to be shaped like one does pass: the allowlist
        // limits shape, not meaning. That is why ticket text is never read at all, only the property's fields.
        Accepted(("surfaces", $"[\"{Sentinel}\"]")).Surfaces.ShouldBe([Sentinel]);
    }

    [Fact]
    public void A_job_needs_a_factory_a_job_and_a_stage_to_be_placed()
    {
        FactoryJobReader.HasWhatTheFloorNeeds(Accepted()).ShouldBeTrue();
        foreach (var field in new[] { "factory", "job", "stage" })
        {
            FactoryJobReader.HasWhatTheFloorNeeds(Accepted((field, "null"))).ShouldBeFalse(field);
        }
    }

    internal static IEnumerable<string> Everything(FactoryJob job) =>
        typeof(FactoryJob).GetProperties().Select(p => p.GetValue(job)).SelectMany(v => v switch
        {
            string s => [s],
            IEnumerable<string> list => list,
            IEnumerable<KeyValuePair<string, string>> map => map.SelectMany(e => new[] { e.Key, e.Value }),
            _ => Array.Empty<string>(),
        });

    private static string Snake(string pascal) => JsonNamingPolicy.SnakeCaseLower.ConvertName(pascal);
}
