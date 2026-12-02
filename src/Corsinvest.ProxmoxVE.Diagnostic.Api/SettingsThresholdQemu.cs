/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: GPL-3.0-only
 */

namespace Corsinvest.ProxmoxVE.Diagnostic.Api;

/// <summary>
/// Settings Threshold Qemu
/// </summary>
public class SettingsThresholdQemu : SettingsThresholdHost
{
    /// <summary>
    /// Usage % of each file system inside the VM, read through the QEMU guest agent
    /// (one API call per running VM with a responding agent). 0 / 0 turns the check off.
    /// </summary>
    public SettingsThreshold<double> GuestFileSystem { get; set; } = new() { Warning = 90, Critical = 95 };
}
