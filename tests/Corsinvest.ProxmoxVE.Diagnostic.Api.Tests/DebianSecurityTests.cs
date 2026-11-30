/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: GPL-3.0-only
 */

using System.Text;
using Corsinvest.ProxmoxVE.Api.Shared.Models.Node;
using Corsinvest.ProxmoxVE.Diagnostic.Api.Helpers;
using Xunit;

namespace Corsinvest.ProxmoxVE.Diagnostic.Api.Tests;

/// <summary>
/// Debian Security Tracker matching behind CN0049 / WN0049 / WN0050 / IN0050.
/// </summary>
public class DebianSecurityTests
{
    // Shaped like https://security-tracker.debian.org/tracker/data/json: source, CVE, releases.
    private static readonly byte[] _tracker = Encoding.UTF8.GetBytes("""
        {
          "openssl": {
            "CVE-2026-0001": { "description": "fixed by the update", "scope": "local",
              "releases": {
                "bookworm": { "status": "resolved", "repositories": { "bookworm": "3.0.22-1~deb12u2" }, "fixed_version": "3.0.22-1~deb12u2", "urgency": "not yet assigned" },
                "trixie": { "status": "resolved", "repositories": { "trixie": "3.5.1-1" }, "fixed_version": "3.5.1-1", "urgency": "not yet assigned" } } },
            "CVE-2026-0002": { "description": "already fixed", "releases": {
                "bookworm": { "status": "resolved", "repositories": {}, "fixed_version": "3.0.11-1~deb12u1", "urgency": "medium" } } },
            "CVE-2026-0003": { "description": "fixed only later", "releases": {
                "bookworm": { "status": "resolved", "repositories": {}, "fixed_version": "3.0.23-1~deb12u1", "urgency": "high" } } },
            "CVE-2026-0004": { "description": "never affected", "releases": {
                "bookworm": { "status": "resolved", "repositories": {}, "fixed_version": "0", "urgency": "unimportant" } } },
            "CVE-2026-0005": { "description": "open", "debianbug": 12345, "releases": {
                "bookworm": { "status": "open", "repositories": {}, "urgency": "not yet assigned", "nodsa": "Minor issue" } } },
            "CVE-2026-0006": { "description": "open but unimportant", "releases": {
                "bookworm": { "status": "open", "repositories": {}, "urgency": "unimportant" } } }
          },
          "rsync": {
            "CVE-2026-0010": { "description": "only in trixie", "releases": {
                "trixie": { "status": "resolved", "repositories": {}, "fixed_version": "3.5.0-1", "urgency": "low" } } }
          }
        }
        """);

    private static NodeAptUpdate Update(string package, string oldVersion, string version, string origin = "Debian")
        => new() { Package = package, OldVersion = oldVersion, Version = version, Origin = origin };

    [Fact]
    public void Tracker_keeps_only_the_release_asked_and_skips_never_affected()
    {
        var bookworm = DebianSecurity.ParseTracker(_tracker, "bookworm");

        Assert.Equal(["CVE-2026-0001", "CVE-2026-0002", "CVE-2026-0003", "CVE-2026-0005", "CVE-2026-0006"],
                     bookworm["openssl"].Select(a => a.Id));
        Assert.False(bookworm.ContainsKey("rsync"));
        Assert.Equal("3.0.22-1~deb12u2", bookworm["openssl"][0].FixedVersion);
        Assert.True(bookworm["openssl"].Single(a => a.Id == "CVE-2026-0005").IsOpen);
    }

    [Fact]
    public void Packages_index_maps_binaries_to_their_source()
    {
        var index = DebianSecurity.ParsePackagesIndex(new StringReader("""
            Package: libssl3
            Source: openssl (3.0.11-1~deb12u2+b1)
            Version: 3.0.11-1~deb12u2+b1

            Package: openssl
            Version: 3.0.11-1~deb12u2

            Package: libc6
            Source: glibc
            """));

        Assert.Equal("openssl", index["libssl3"]);
        Assert.Equal("openssl", index["openssl"]);
        Assert.Equal("glibc", index["libc6"]);
    }

    [Fact]
    public void Update_fixes_only_the_cve_between_the_old_and_the_new_version()
    {
        var tracker = DebianSecurity.ParseTracker(_tracker, "bookworm");
        var sourceOf = new Dictionary<string, string> { ["libssl3"] = "openssl", ["openssl"] = "openssl" };

        var result = DebianSecurity.Match([Update("libssl3", "3.0.20-1~deb12u2", "3.0.22-1~deb12u2"),
                                           Update("openssl", "3.0.20-1~deb12u2", "3.0.22-1~deb12u2")],
                                          tracker,
                                          sourceOf);

        var openssl = Assert.Single(result);
        Assert.Equal("openssl", openssl.Source);
        Assert.Equal(["CVE-2026-0001"], openssl.Fixed);
        Assert.Equal(["CVE-2026-0005"], openssl.Open);
    }

    [Fact]
    public void Binary_not_in_the_index_is_looked_up_by_its_own_name()
    {
        var tracker = DebianSecurity.ParseTracker(_tracker, "bookworm");

        var result = DebianSecurity.Match([Update("openssl", "3.0.20-1~deb12u2", "3.0.22-1~deb12u2")],
                                          tracker,
                                          new Dictionary<string, string>());

        Assert.Equal(["CVE-2026-0001"], Assert.Single(result).Fixed);
    }

    [Theory]
    [InlineData("3.0.20-1+1-pmx1", "Debian")]
    [InlineData("3.0.20-1~bpo12+1", "Debian")]
    [InlineData("3.0.20-1~deb12u2", "Proxmox")]
    [InlineData("", "Debian")]
    public void Proxmox_rebuilds_backports_and_other_origins_are_not_judged(string oldVersion, string origin)
    {
        var tracker = DebianSecurity.ParseTracker(_tracker, "bookworm");

        var result = DebianSecurity.Match([Update("openssl", oldVersion, "3.0.22-1~deb12u2", origin)],
                                          tracker,
                                          new Dictionary<string, string>());

        Assert.Empty(result);
    }

    [Fact]
    public void Kev_catalog_is_read_by_cve_id()
    {
        var kev = DebianSecurity.ParseKev(Encoding.UTF8.GetBytes("""
            { "title": "CISA Catalog", "count": 2, "vulnerabilities": [ { "cveID": "CVE-2026-0005" }, { "cveID": "CVE-2021-44228" } ] }
            """));

        Assert.Contains("CVE-2026-0005", kev);
        Assert.Equal(2, kev.Count);
    }

    [Fact]
    public void List_puts_known_exploited_first_and_counts_the_rest()
    {
        var text = DebianSecurity.FormatList(["CVE-1", "CVE-2", "CVE-3", "CVE-4"], new HashSet<string> { "CVE-3" }, max: 2);

        Assert.Equal("CVE-3, CVE-1 and 2 more", text);
    }

    [Theory]
    [InlineData(7, "bullseye")]
    [InlineData(8, "bookworm")]
    [InlineData(9, "trixie")]
    [InlineData(6, null)]
    public void Proxmox_version_gives_the_debian_release(int major, string? codename)
        => Assert.Equal(codename, DebianSecurity.Codename(major));
}
