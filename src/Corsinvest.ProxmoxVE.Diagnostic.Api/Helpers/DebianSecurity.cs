/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: GPL-3.0-only
 */

using System.Text;
using System.Text.Json;
using Corsinvest.ProxmoxVE.Api.Shared.Models.Node;

namespace Corsinvest.ProxmoxVE.Diagnostic.Api.Helpers;

/// <summary>One CVE of a source package in one Debian release, as the Debian Security Tracker states it.</summary>
internal sealed record DebianCve(string Id, bool IsOpen, string? FixedVersion, string? Urgency);

/// <summary>CVE of one source package touched by the pending updates of a node.</summary>
internal sealed record DebianSourceCves(string Source,
                                        string OldVersion,
                                        string NewVersion,
                                        IReadOnlyList<string> Fixed,
                                        IReadOnlyList<string> Open);

/// <summary>
/// Debian Security Tracker data for one release, the binary to source package index and the
/// matching of the pending updates of a node.
/// </summary>
internal static class DebianSecurity
{
    /// <summary>Debian release of a Proxmox VE major version, or null when unknown.</summary>
    public static string? Codename(int pveMajorVersion)
        => pveMajorVersion switch
        {
            7 => "bullseye",
            8 => "bookworm",
            9 => "trixie",
            _ => null,
        };

    // Urgencies of open CVE that Debian itself does not plan to fix: left out, they would only add noise.
    private static readonly HashSet<string> _ignoredOpenUrgencies = new(StringComparer.OrdinalIgnoreCase) { "unimportant", "end-of-life" };

    /// <summary>
    /// Reads the tracker JSON (source package, CVE, releases) and keeps, for <paramref name="codename"/>,
    /// the open CVE and the resolved ones with a fixed version. Descriptions are skipped: the file is about 100 MB.
    /// </summary>
    public static Dictionary<string, List<DebianCve>> ParseTracker(byte[] json, string codename)
    {
        var result = new Dictionary<string, List<DebianCve>>(StringComparer.Ordinal);
        var reader = new Utf8JsonReader(json, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip });
        if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject) { return result; }

        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            var source = reader.GetString()!;
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject) { reader.Skip(); continue; }

            while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
            {
                var cveId = reader.GetString()!;
                if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject) { reader.Skip(); continue; }

                while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
                {
                    if (!reader.ValueTextEquals("releases"u8)) { reader.Skip(); continue; }
                    if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject) { reader.Skip(); continue; }

                    while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
                    {
                        if (!reader.ValueTextEquals(codename)) { reader.Skip(); continue; }

                        var entry = ReadRelease(ref reader, cveId);
                        if (entry != null)
                        {
                            if (!result.TryGetValue(source, out var list)) { result[source] = list = []; }
                            list.Add(entry);
                        }
                    }
                }
            }
        }

        return result;
    }

    // Reads {"status": ..., "fixed_version": ..., "urgency": ..., "repositories": {...}} of one release.
    private static DebianCve? ReadRelease(ref Utf8JsonReader reader, string cveId)
    {
        if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject) { reader.Skip(); return null; }

        string? status = null, fixedVersion = null, urgency = null;
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            if (reader.ValueTextEquals("status"u8)) { reader.Read(); status = reader.GetString(); }
            else if (reader.ValueTextEquals("fixed_version"u8)) { reader.Read(); fixedVersion = reader.GetString(); }
            else if (reader.ValueTextEquals("urgency"u8)) { reader.Read(); urgency = reader.GetString(); }
            else { reader.Skip(); }
        }

        return status switch
        {
            "open" => new DebianCve(cveId, true, null, urgency),
            // "0" means the release was never affected.
            "resolved" when !string.IsNullOrEmpty(fixedVersion) && fixedVersion != "0" => new DebianCve(cveId, false, fixedVersion, urgency),
            _ => null,
        };
    }

    /// <summary>
    /// Binary to source package names from a Debian "Packages" index. A binary without a "Source:" field
    /// has the same name as its source.
    /// </summary>
    public static Dictionary<string, string> ParsePackagesIndex(TextReader reader)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        string? package = null;
        while (reader.ReadLine() is { } line)
        {
            if (line.StartsWith("Package: ", StringComparison.Ordinal))
            {
                package = line[9..].Trim();
                result.TryAdd(package, package);
            }
            else if (package != null && line.StartsWith("Source: ", StringComparison.Ordinal))
            {
                // "Source: openssl (3.0.11-1)": the version in brackets is only present on binNMU.
                var source = line[8..].Trim();
                var space = source.IndexOf(' ');
                result[package] = space > 0 ? source[..space] : source;
            }
            else if (line.Length == 0) { package = null; }
        }

        return result;
    }

    /// <summary>CVE identifiers of the CISA Known Exploited Vulnerabilities catalog.</summary>
    public static HashSet<string> ParseKev(byte[] json)
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("vulnerabilities", out var vulns)) { return result; }

        foreach (var vuln in vulns.EnumerateArray())
        {
            if (vuln.TryGetProperty("cveID", out var id) && id.GetString() is { Length: > 0 } cve) { result.Add(cve); }
        }

        return result;
    }

    /// <summary>
    /// True for a pending update the tracker can judge: from the Debian archive, and not a package
    /// rebuilt by Proxmox ("pmx") or a backport ("~bpo"), whose versions do not follow the Debian ones.
    /// </summary>
    public static bool IsDebianUpdate(NodeAptUpdate update)
        => string.Equals(update.Origin, "Debian", StringComparison.Ordinal)
           && !string.IsNullOrWhiteSpace(update.OldVersion)
           && !string.IsNullOrWhiteSpace(update.Version)
           && !update.OldVersion.Contains("pmx", StringComparison.OrdinalIgnoreCase)
           && !update.OldVersion.Contains("~bpo", StringComparison.Ordinal);

    /// <summary>
    /// For each source package with a pending update: the CVE the update fixes (installed version older
    /// than the fixed one, new version at least the fixed one) and the CVE Debian has not fixed yet.
    /// </summary>
    public static List<DebianSourceCves> Match(IEnumerable<NodeAptUpdate> updates,
                                               IReadOnlyDictionary<string, List<DebianCve>> tracker,
                                               IReadOnlyDictionary<string, string> sourceOf)
    {
        var result = new List<DebianSourceCves>();
        var bySource = updates.Where(IsDebianUpdate)
                              .GroupBy(a => sourceOf.TryGetValue(a.Package, out var s) ? s : a.Package, StringComparer.Ordinal)
                              .OrderBy(a => a.Key, StringComparer.Ordinal);

        foreach (var group in bySource)
        {
            if (!tracker.TryGetValue(group.Key, out var cves)) { continue; }

            // The binary named like the source gives the versions shown; any binary otherwise.
            var shown = group.FirstOrDefault(a => a.Package == group.Key)
                        ?? group.OrderBy(a => a.Package, StringComparer.Ordinal).First();

            var fixedCves = cves.Where(c => !c.IsOpen
                                            && group.Any(u => DebianVersion.Compare(u.OldVersion, c.FixedVersion) < 0
                                                              && DebianVersion.Compare(u.Version, c.FixedVersion) >= 0))
                                .Select(c => c.Id)
                                .Distinct(StringComparer.Ordinal)
                                .OrderBy(a => a, StringComparer.Ordinal)
                                .ToList();

            var openCves = cves.Where(c => c.IsOpen && (c.Urgency == null || !_ignoredOpenUrgencies.Contains(c.Urgency)))
                               .Select(c => c.Id)
                               .Distinct(StringComparer.Ordinal)
                               .OrderBy(a => a, StringComparer.Ordinal)
                               .ToList();

            if (fixedCves.Count > 0 || openCves.Count > 0)
            {
                result.Add(new DebianSourceCves(group.Key, shown.OldVersion, shown.Version, fixedCves, openCves));
            }
        }

        return result;
    }

    /// <summary>
    /// "CVE-1, CVE-2 and 3 more": at most <paramref name="max"/> identifiers, the known exploited ones first.
    /// </summary>
    public static string FormatList(IReadOnlyList<string> cves, ISet<string> kev, int max = 20)
    {
        var ordered = cves.OrderBy(a => kev.Contains(a) ? 0 : 1).ThenBy(a => a, StringComparer.Ordinal).ToList();
        var sb = new StringBuilder(string.Join(", ", ordered.Take(max)));
        if (ordered.Count > max) { sb.Append($" and {ordered.Count - max} more"); }
        return sb.ToString();
    }
}
