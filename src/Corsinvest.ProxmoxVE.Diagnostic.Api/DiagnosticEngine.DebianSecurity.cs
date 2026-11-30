/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: GPL-3.0-only
 */

using System.IO.Compression;
using Corsinvest.ProxmoxVE.Api.Shared.Models.Node;
using Corsinvest.ProxmoxVE.Diagnostic.Api.Helpers;

namespace Corsinvest.ProxmoxVE.Diagnostic.Api;

public partial class DiagnosticEngine
{
    private sealed record DebianSecurityData(IReadOnlyDictionary<string, List<DebianCve>> Tracker,
                                             IReadOnlyDictionary<string, string> SourceOf);

    // One load per Debian release: a cluster in the middle of an upgrade has nodes on two releases.
    private readonly Dictionary<string, DebianSecurityData?> _debianDataByCodename = new(StringComparer.Ordinal);
    private HashSet<string>? _kev;

    private async Task CheckNodeDebianSecurityAsync(string id, int pveMajorVersion, IEnumerable<NodeAptUpdate> aptUpdate)
    {
        if (!settings.Cve.DebianTrackerEnabled) { return; }

        var codename = DebianSecurity.Codename(pveMajorVersion);
        if (codename == null) { return; }

        var data = await GetDebianSecurityDataAsync(codename);
        if (data == null) { return; }

        var kev = await GetKevAsync();
        var matches = DebianSecurity.Match(aptUpdate, data.Tracker, data.SourceOf);

        bool HasKev(IEnumerable<string> cves) => cves.Any(kev.Contains);

        var fixable = matches.Where(a => a.Fixed.Count > 0).ToList();
        string FixedDescription(DebianSourceCves a)
            => $"{a.Source}: update from {a.OldVersion} to {a.NewVersion} fixes {a.Fixed.Count} CVE"
               + (HasKev(a.Fixed) ? $", {a.Fixed.Count(kev.Contains)} known exploited" : "")
               + $": {DebianSecurity.FormatList(a.Fixed, kev)}";

        CreateResultPerItem(
            items: fixable.Where(a => HasKev(a.Fixed)).ToList(),
            isItemOk: _ => false,
            itemId: _ => id,
            itemDescriptionKo: FixedDescription,
            aggregatedIdOk: id,
            aggregatedDescriptionOk: _ => "No pending update fixes a known exploited CVE (CISA KEV)",
            errorCode: "CN0049",
            subContext: "CVE",
            context: DiagnosticResultContext.Node,
            gravityKo: DiagnosticResultGravity.Critical,
            compliance: _cveControls);

        CreateResultPerItem(
            items: fixable.Where(a => !HasKev(a.Fixed)).ToList(),
            isItemOk: _ => false,
            itemId: _ => id,
            itemDescriptionKo: FixedDescription,
            aggregatedIdOk: id,
            aggregatedDescriptionOk: _ => "No pending update fixes a CVE known to the Debian Security Tracker",
            errorCode: "WN0049",
            subContext: "CVE",
            context: DiagnosticResultContext.Node,
            gravityKo: DiagnosticResultGravity.Warning,
            compliance: _cveControls);

        var open = matches.Where(a => a.Open.Count > 0).ToList();
        string OpenDescription(DebianSourceCves a)
            => $"{a.Source}: {a.Open.Count} CVE without a fix in Debian yet"
               + (HasKev(a.Open) ? $", {a.Open.Count(kev.Contains)} known exploited" : "")
               + $" (only packages with a pending update are checked): {DebianSecurity.FormatList(a.Open, kev)}";

        CreateResultPerItem(
            items: open.Where(a => HasKev(a.Open)).ToList(),
            isItemOk: _ => false,
            itemId: _ => id,
            itemDescriptionKo: OpenDescription,
            aggregatedIdOk: id,
            aggregatedDescriptionOk: _ => "No known exploited CVE without a fix in the packages with a pending update",
            errorCode: "WN0050",
            subContext: "CVE",
            context: DiagnosticResultContext.Node,
            gravityKo: DiagnosticResultGravity.Warning,
            compliance: _cveControls);

        CreateResultPerItem(
            items: open.Where(a => !HasKev(a.Open)).ToList(),
            isItemOk: _ => false,
            itemId: _ => id,
            itemDescriptionKo: OpenDescription,
            aggregatedIdOk: id,
            aggregatedDescriptionOk: _ => "No CVE without a fix in the packages with a pending update",
            errorCode: "IN0050",
            subContext: "CVE",
            context: DiagnosticResultContext.Node,
            gravityKo: DiagnosticResultGravity.Info,
            compliance: _cveControls);
    }

    private async Task<DebianSecurityData?> GetDebianSecurityDataAsync(string codename)
    {
        if (_debianDataByCodename.TryGetValue(codename, out var cached)) { return cached; }

        DebianSecurityData? data = null;
        try
        {
            var tracker = DebianSecurity.ParseTracker(await GetCachedFileAsync(settings.Cve.DebianTrackerUrl, "debian-security-tracker.json"), codename);

            var mirror = settings.Cve.DebianMirrorUrl.TrimEnd('/');
            var index = await GetCachedFileAsync($"{mirror}/dists/{codename}/main/binary-amd64/Packages.gz", $"debian-{codename}-Packages.gz");
            using var gzip = new GZipStream(new MemoryStream(index), CompressionMode.Decompress);
            using var reader = new StreamReader(gzip);
            var sourceOf = DebianSecurity.ParsePackagesIndex(reader);

            data = new DebianSecurityData(tracker, sourceOf);
        }
        catch (Exception ex)
        {
            AddCveDataError($"Unable to load Debian Security Tracker data for {codename}: {ex.Message}");
        }

        _debianDataByCodename[codename] = data;
        return data;
    }

    private async Task<HashSet<string>> GetKevAsync()
    {
        if (_kev != null) { return _kev; }

        _kev = new(StringComparer.OrdinalIgnoreCase);
        if (!settings.Cve.KevEnabled) { return _kev; }

        try
        {
            _kev = DebianSecurity.ParseKev(await GetCachedFileAsync(settings.Cve.KevUrl, "cisa-kev.json"));
        }
        catch (Exception ex)
        {
            AddCveDataError($"Unable to load CISA KEV data: {ex.Message}");
        }

        return _kev;
    }

    private void AddCveDataError(string description)
        => _result.Add(new DiagnosticResult
        {
            Id = "cluster",
            ErrorCode = DiagnosticSafeExtensions.ApiErrorCode,
            Description = description,
            Context = DiagnosticResultContext.Cluster,
            SubContext = "ApiError",
            Gravity = DiagnosticResultGravity.Warning,
        });

    /// <summary>
    /// Content of <paramref name="url"/>, from the cache folder while the copy is younger than
    /// CacheMaxAgeHours. A failed download falls back to an older copy; with no copy it throws.
    /// </summary>
    private async Task<byte[]> GetCachedFileAsync(string url, string fileName)
    {
        var directory = string.IsNullOrWhiteSpace(settings.Cve.CacheDirectory)
                            ? Path.Combine(Path.GetTempPath(), "cv4pve-diag")
                            : settings.Cve.CacheDirectory;
        var path = Path.Combine(directory, fileName);

        if (File.Exists(path) && DateTime.UtcNow - File.GetLastWriteTimeUtc(path) < TimeSpan.FromHours(settings.Cve.CacheMaxAgeHours))
        {
            return await File.ReadAllBytesAsync(path);
        }

        byte[] content;
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(5));
            using var response = await httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cts.Token);
            response.EnsureSuccessStatusCode();
            content = await response.Content.ReadAsByteArrayAsync(cts.Token);
        }
        catch when (File.Exists(path))
        {
            return await File.ReadAllBytesAsync(path);
        }

        // The cache is a convenience: a folder that cannot be written only means the next run downloads again.
        var temp = Path.Combine(directory, $"{fileName}.{Guid.NewGuid():N}.tmp");
        try
        {
            Directory.CreateDirectory(directory);
            await File.WriteAllBytesAsync(temp, content);
            File.Move(temp, path, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            try { File.Delete(temp); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }

        return content;
    }
}
