/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: GPL-3.0-only
 */

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Corsinvest.ProxmoxVE.Diagnostic.Api;

/// <summary>
/// Settings
/// </summary>
public class Settings
{
    /// <summary>
    /// Max parallel requests when fetching (1 = sequential)
    /// </summary>
    public int MaxParallelRequests { get; set; } = 5;

    /// <summary>
    /// API timeout in seconds (0 = use default)
    /// </summary>
    public int ApiTimeout { get; set; } = 0;

    /// <summary>
    /// Store
    /// </summary>
    /// <returns></returns>
    public SettingsThresholdTimeSeries Storage { get; set; } = new SettingsThresholdTimeSeries();

    /// <summary>
    /// Node
    /// </summary>
    /// <returns></returns>
    public SettingsThresholdNode Node { get; set; } = new();

    /// <summary>
    /// Qemu
    /// </summary>
    /// <returns></returns>
    public SettingsThresholdQemu Qemu { get; set; } = new()
    {
        HealthScore = new() { Warning = 60, Critical = 40 },
        Rrd = new()
        {
            Pressure = new()
            {
                Cpu = new() { Warning = 50, Critical = 80 },
                IoFull = new() { Warning = 20, Critical = 50 },
                MemoryFull = new() { Warning = 10, Critical = 30 },
            }
        },
    };

    /// <summary>
    /// Lxc
    /// </summary>
    /// <returns></returns>
    public SettingsThresholdHost Lxc { get; set; } = new()
    {
        HealthScore = new() { Warning = 60, Critical = 40 },
        Rrd = new()
        {
            Pressure = new()
            {
                Cpu = new() { Warning = 50, Critical = 80 },
                IoFull = new() { Warning = 20, Critical = 50 },
                MemoryFull = new() { Warning = 10, Critical = 30 },
            }
        },
    };

    /// <summary>
    /// Snapshot checks configuration
    /// </summary>
    public SettingsSnapshot Snapshot { get; set; } = new();

    /// <summary>
    /// Backup checks configuration
    /// </summary>
    public SettingsBackup Backup { get; set; } = new();

    /// <summary>
    /// CVE checks configuration
    /// </summary>
    public SettingsCve Cve { get; set; } = new();

    /// <summary>
    /// When true, every diagnostic check that uses CreateResult / CreateResultPerItem
    /// also emits an Ok result on success (Gravity = Ok). Useful for full audit-style
    /// reports where you need to prove that controls were verified, not only violated.
    /// When false (default), output is identical to the legacy mode: only failures appear.
    /// </summary>
    public bool IncludeOkResult { get; set; }

    /// <summary>
    /// JSON options for the settings file. A field left out keeps its default, also inside nested
    /// sections (Populate: without it a partial "Qemu" section reset Qemu.HealthScore to 70/50).
    /// Enums are written as names and read as names or numbers; comments and trailing commas are allowed.
    /// </summary>
    public static JsonSerializerOptions JsonOptions { get; } = new()
    {
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        PreferredObjectCreationHandling = JsonObjectCreationHandling.Populate,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>
    /// Fast profile. Skips the per-guest and per-storage heavy reads: backup content,
    /// snapshots and LVM-thin metadata. For a quick scan of large clusters.
    /// </summary>
    public static Settings Fast()
    {
        var settings = new Settings();
        settings.Backup.Enabled = false;
        settings.Snapshot.Enabled = false;
        settings.Node.NodeStorage.LvmThinMetadata = false;
        return settings;
    }

    /// <summary>Standard profile: the defaults. Used when no profile or settings file is given.</summary>
    public static Settings Standard() => new();

    /// <summary>
    /// Full profile. Every optional check turned on: S.M.A.R.T. details, ZFS pool details,
    /// NVD CVE lookup and Debian Security Tracker checks (need internet access) and Ok results, for audits. Thresholds keep their
    /// defaults; network thresholds stay disabled (they depend on the link speed).
    /// </summary>
    public static Settings Full()
    {
        var settings = new Settings { IncludeOkResult = true };
        settings.Node.Smart.Enabled = true;
        settings.Node.NodeStorage.ZfsDetail = true;
        settings.Cve.NvdEnabled = true;
        settings.Cve.DebianTrackerEnabled = true;
        return settings;
    }
}
