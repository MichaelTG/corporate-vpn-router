using System.Text.Json.Nodes;
using Router.Core.Sites;

namespace Router.Core.Tests;

public sealed class WorkSitesTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory().FullName;

    private string File(string name = "work-sites.json") => Path.Combine(folder, name);

    public void Dispose() => Directory.Delete(folder, recursive: true);

    [Theory]
    [InlineData("corp.example", true)]
    [InlineData("a-b.corp.example", true)]
    [InlineData("corp", false)]
    [InlineData("10.0.0.1", false)]
    [InlineData("host.local", false)]
    [InlineData("-bad.example", false)]
    [InlineData("UPPER.example", false)]
    [InlineData("", false)]
    public void Host_names_follow_the_engine_rules(string value, bool valid) =>
        Assert.Equal(valid, WorkSites.IsHostname(value));

    [Fact]
    public void Editor_text_becomes_version_1_rules()
    {
        var sites = WorkSites.Empty.With("Corp.Example\n=jira.other.example\n*.wiki.example\n# comment\n\n", "443, 80 443");

        Assert.Equal(
            [new WorkSite("corp.example", SiteScope.Tree), new WorkSite("jira.other.example", SiteScope.Exact), new WorkSite("wiki.example", SiteScope.Tree)],
            sites.Sites);
        Assert.Equal([443, 80], sites.Ports);

        sites.Save(File());
        var root = JsonNode.Parse(System.IO.File.ReadAllText(File()))!;
        Assert.Equal(1, root["version"]!.GetValue<int>());
        Assert.Equal("exact", root["sites"]![1]!["scope"]!.GetValue<string>());
        Assert.Empty(root["beforeLogin"]!.AsArray());
    }

    [Theory]
    [InlineData("", "443")]
    [InlineData("corp", "443")]
    [InlineData("a.example\na.example", "443")]
    [InlineData("a.example", "")]
    [InlineData("a.example", "0")]
    [InlineData("a.example", "http")]
    public void Wrong_input_is_refused_with_a_message(string sites, string ports) =>
        Assert.Throws<FormatException>(() => WorkSites.Empty.With(sites, ports));

    [Fact]
    public void Saving_keeps_other_keys_of_an_existing_profile()
    {
        System.IO.File.WriteAllText(File(), """{"version":1,"sites":[{"domain":"a.example","scope":"tree"}],"beforeLogin":["sso.example"],"ports":[443],"searchDomains":["corp.example"]}""");
        var loaded = WorkSites.Load(File());
        loaded.With("b.example", "443").Save(File());

        var root = JsonNode.Parse(System.IO.File.ReadAllText(File()))!;
        Assert.Equal("sso.example", root["beforeLogin"]![0]!.GetValue<string>());
        Assert.Equal("corp.example", root["searchDomains"]![0]!.GetValue<string>());
        Assert.Throws<FormatException>(() => loaded.With("sso.example", "443"));
    }

    [Fact]
    public void Version_2_profile_is_read_only()
    {
        System.IO.File.WriteAllText(File(), """{"version":2,"sites":[{"domain":"a.example","scope":"tree","tcp":"*"}],"beforeLogin":[],"ports":[443]}""");
        var loaded = WorkSites.Load(File());

        Assert.False(loaded.Editable);
        Assert.Single(loaded.Sites);
        Assert.Throws<InvalidOperationException>(() => loaded.With("b.example", "443"));
    }

    [Fact]
    public void Missing_file_is_empty_and_damaged_file_is_an_error()
    {
        Assert.Empty(WorkSites.Load(File()).Sites);
        System.IO.File.WriteAllText(File(), "{not json");
        Assert.Throws<FormatException>(() => WorkSites.Load(File()));
        System.IO.File.WriteAllText(File(), """{"version":1}""");
        Assert.Throws<FormatException>(() => WorkSites.Load(File()));
    }

    [Fact]
    public void Pac_sends_only_work_sites_to_socks5()
    {
        var script = PacScript.For(WorkSites.Empty.With("corp.example\n=jira.other.example", "443"), 1090);

        Assert.Contains("'SOCKS5 127.0.0.1:1090'", script, StringComparison.Ordinal);
        Assert.DoesNotContain("SOCKS 127", script, StringComparison.Ordinal);
        Assert.Contains("var exact = ['jira.other.example'];", script, StringComparison.Ordinal);
        Assert.Contains("var tree = ['corp.example'];", script, StringComparison.Ordinal);
    }
}
