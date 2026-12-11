using System.Text;

namespace Router.Core.Sites;

/// <summary>
/// The proxy auto-config script: work sites go to the tunnel's SOCKS, everything else
/// stays direct. ocproxy still enforces the list and the ports on its side.
/// </summary>
public static class PacScript
{
    public static string For(WorkSites sites, int socksPort)
    {
        ArgumentNullException.ThrowIfNull(sites);
        var exact = sites.Sites.Where(site => site.Scope == SiteScope.Exact).Select(site => site.Domain);
        var tree = sites.Sites.Where(site => site.Scope == SiteScope.Tree).Select(site => site.Domain);
        var script = new StringBuilder();
        script.AppendLine("var exact = " + List(exact) + ";");
        script.AppendLine("var tree = " + List(tree) + ";");
        script.AppendLine("function FindProxyForURL(url, host) {");
        script.AppendLine("  host = host.toLowerCase();");
        script.AppendLine("  if (host.charAt(host.length - 1) == '.') host = host.substring(0, host.length - 1);");
        script.AppendLine("  for (var i = 0; i < exact.length; i++) if (host == exact[i]) return PROXY;");
        script.AppendLine("  for (var j = 0; j < tree.length; j++) {");
        script.AppendLine("    var d = tree[j];");
        script.AppendLine("    if (host == d || (host.length > d.length && host.substring(host.length - d.length - 1) == '.' + d)) return PROXY;");
        script.AppendLine("  }");
        script.AppendLine("  return 'DIRECT';");
        script.AppendLine("}");
        // SOCKS5 only: the name goes to the tunnel's DNS. No DIRECT fallback for work sites.
        script.Insert(0, $"var PROXY = 'SOCKS5 127.0.0.1:{socksPort}';\n");
        return script.ToString();
    }

    // Domains are validated host names: only a-z, 0-9, '-' and '.', so no escaping is needed.
    private static string List(IEnumerable<string> domains) => "[" + string.Join(", ", domains.Select(domain => "'" + domain + "'")) + "]";
}
