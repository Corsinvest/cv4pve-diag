/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: GPL-3.0-only
 */

namespace Corsinvest.ProxmoxVE.Diagnostic.Api;

/// <summary>
/// Settings for CVE checks
/// </summary>
public class SettingsCve
{
    /// <summary>
    /// Enable NVD checks for Proxmox VE specific CVEs.
    /// Queries the NVD API once with a Proxmox VE CPE filter.
    /// </summary>
    public bool NvdEnabled { get; set; }

    /// <summary>
    /// Minimum CVSS v3 base score to report (0.0-10.0).
    /// CVE with a score below this threshold are silently ignored.
    /// Default: 7.0 (HIGH and CRITICAL only).
    /// Set to 0 to report all CVE regardless of score.
    /// </summary>
    public double MinCvssScore { get; set; } = 7.0;

    /// <summary>
    /// Enable the Debian Security Tracker checks on the pending updates of each node:
    /// which CVE an update fixes, and which CVE of the same packages Debian has not fixed yet.
    /// Downloads about 100 MB (tracker, package index, CISA KEV), kept in <see cref="CacheDirectory"/>.
    /// </summary>
    public bool DebianTrackerEnabled { get; set; }

    /// <summary>
    /// Mark the CVE listed in the CISA Known Exploited Vulnerabilities catalog: a fix for one of them
    /// is Critical, an unfixed one is Warning.
    /// </summary>
    public bool KevEnabled { get; set; } = true;

    /// <summary>
    /// Folder for the downloaded files. Empty: a "cv4pve-diag" folder in the temporary folder of the system.
    /// </summary>
    public string CacheDirectory { get; set; } = "";

    /// <summary>
    /// Hours a downloaded file is used before it is downloaded again. If the download fails,
    /// an older file is used.
    /// </summary>
    public int CacheMaxAgeHours { get; set; } = 24;

    /// <summary>
    /// Debian Security Tracker data, JSON. Change it to use an internal mirror.
    /// </summary>
    public string DebianTrackerUrl { get; set; } = "https://security-tracker.debian.org/tracker/data/json";

    /// <summary>
    /// Debian archive used for the package index (binary to source package names). Change it to use an internal mirror.
    /// </summary>
    public string DebianMirrorUrl { get; set; } = "https://deb.debian.org/debian";

    /// <summary>
    /// CISA Known Exploited Vulnerabilities catalog, JSON. Change it to use an internal mirror.
    /// </summary>
    public string KevUrl { get; set; } = "https://www.cisa.gov/sites/default/files/feeds/known_exploited_vulnerabilities.json";
}
