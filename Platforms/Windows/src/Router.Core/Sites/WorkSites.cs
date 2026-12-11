using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Router.Core.Sites;

public enum SiteScope
{
    /// <summary>Only this name.</summary>
    Exact,

    /// <summary>This name and every name under it.</summary>
    Tree,
}

public sealed record WorkSite(string Domain, SiteScope Scope)
{
    public bool Matches(string host) =>
        host == Domain || (Scope == SiteScope.Tree && host.EndsWith("." + Domain, StringComparison.Ordinal));
}

/// <summary>
/// Work sites in work-sites.json, the file the engine and ocproxy already read.
/// Only the version 1 format is written here: version 2 rules need the macOS route
/// helper's approval, so such a file is shown but never rewritten on Windows.
/// The rules are the same as Backend/sites.py.
/// </summary>
public sealed partial class WorkSites
{
    public const int MaxSites = 256;
    public const int MaxPorts = 32;
    private static readonly string[] ReservedSuffixes = [".onion", ".localhost", ".local"];

    private WorkSites(IReadOnlyList<WorkSite> sites, IReadOnlyList<int> ports, bool editable, JsonObject document)
    {
        Sites = sites;
        Ports = ports;
        Editable = editable;
        this.document = document;
    }

    private readonly JsonObject document;

    public IReadOnlyList<WorkSite> Sites { get; }

    public IReadOnlyList<int> Ports { get; }

    /// <summary>False for a version 2 file: Windows cannot approve its TCP rules.</summary>
    public bool Editable { get; }

    public static WorkSites Empty { get; } = new([], [443], editable: true, new JsonObject());

    public static bool IsHostname(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.Length is < 1 or > 253 || !value.Contains('.', StringComparison.Ordinal)
            || ReservedSuffixes.Any(suffix => value.EndsWith(suffix, StringComparison.Ordinal)))
        {
            return false;
        }

        var labels = value.Split('.');
        return !labels[^1].All(char.IsAsciiDigit) && labels.All(label => Label().IsMatch(label));
    }

    /// <summary>Reads the file. A missing file is empty; a damaged one throws <see cref="FormatException"/>.</summary>
    public static WorkSites Load(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (!File.Exists(path))
        {
            return Empty;
        }

        JsonObject root;
        try
        {
            root = JsonNode.Parse(File.ReadAllBytes(path)) as JsonObject ?? throw new FormatException("profile format");
        }
        catch (JsonException error)
        {
            throw new FormatException("profile format", error);
        }

        try
        {
            var version = root["version"]!.GetValue<int>();
            var sites = root["sites"]!.AsArray().Select(row => new WorkSite(
                row!["domain"]!.GetValue<string>(),
                row["scope"]!.GetValue<string>() switch
                {
                    "exact" => SiteScope.Exact,
                    "tree" => SiteScope.Tree,
                    _ => throw new FormatException("sites"),
                })).ToList();
            var ports = root["ports"]!.AsArray().Select(port => port!.GetValue<int>()).ToList();
            return new WorkSites(sites, ports, version == 1, root);
        }
        catch (Exception error) when (error is InvalidOperationException or NullReferenceException or FormatException or JsonException)
        {
            throw new FormatException("profile format", error);
        }
    }

    /// <summary>
    /// Parses the editor text: one name per line. "*.corp.example" or "corp.example" covers
    /// the name and everything under it; "=host.corp.example" is only that host.
    /// </summary>
    public WorkSites With(string sitesText, string portsText)
    {
        ArgumentNullException.ThrowIfNull(sitesText);
        ArgumentNullException.ThrowIfNull(portsText);
        if (!Editable)
        {
            throw new InvalidOperationException("WORK_SITES_READ_ONLY");
        }

        var sites = new List<WorkSite>();
        foreach (var raw in sitesText.Split('\n'))
        {
            var line = raw.Trim().ToLowerInvariant();
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            var scope = line.StartsWith('=') ? SiteScope.Exact : SiteScope.Tree;
            var domain = line.TrimStart('=');
            domain = domain.StartsWith("*.", StringComparison.Ordinal) ? domain[2..] : domain;
            if (!IsHostname(domain))
            {
                throw new FormatException($"Не похоже на имя узла: {raw.Trim()}");
            }

            if (sites.Any(site => site.Domain == domain))
            {
                throw new FormatException($"Сайт указан дважды: {domain}");
            }

            sites.Add(new WorkSite(domain, scope));
        }

        if (sites.Count is < 1 or > MaxSites)
        {
            throw new FormatException($"Укажите от 1 до {MaxSites} рабочих сайтов.");
        }

        var ports = new List<int>();
        foreach (var part in portsText.Split([',', ' ', ';', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (!int.TryParse(part, out var port) || port is < 1 or > 65535)
            {
                throw new FormatException($"Порт должен быть числом от 1 до 65535: {part}");
            }

            if (!ports.Contains(port))
            {
                ports.Add(port);
            }
        }

        if (ports.Count is < 1 or > MaxPorts)
        {
            throw new FormatException($"Укажите от 1 до {MaxPorts} TCP-портов.");
        }

        var before = document["beforeLogin"]?.AsArray().Select(item => item!.GetValue<string>()).ToHashSet() ?? [];
        if (sites.FirstOrDefault(site => before.Contains(site.Domain)) is { } clash)
        {
            throw new FormatException($"Сайт уже открыт до входа: {clash.Domain}");
        }

        return new WorkSites(sites, ports, editable: true, document);
    }

    /// <summary>Writes the file atomically, keeping every other key of an existing profile.</summary>
    public void Save(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (!Editable)
        {
            throw new InvalidOperationException("WORK_SITES_READ_ONLY");
        }

        var root = (JsonObject)document.DeepClone();
        root["version"] = 1;
        root["sites"] = new JsonArray([.. Sites.Select(site => (JsonNode)new JsonObject
        {
            ["domain"] = site.Domain,
            ["scope"] = site.Scope == SiteScope.Exact ? "exact" : "tree",
        })]);
        root["beforeLogin"] ??= new JsonArray();
        root["ports"] = new JsonArray([.. Ports.Select(port => (JsonNode)port)]);

        var folder = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(folder);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temporary, path, overwrite: true);
    }

    /// <summary>The editor text for these sites.</summary>
    public string SitesText() =>
        string.Join(Environment.NewLine, Sites.Select(site => site.Scope == SiteScope.Exact ? "=" + site.Domain : site.Domain));

    public string PortsText() => string.Join(", ", Ports);

    [GeneratedRegex("^[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?$", RegexOptions.CultureInvariant)]
    private static partial Regex Label();
}
