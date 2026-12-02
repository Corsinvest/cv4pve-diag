/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: GPL-3.0-only
 */

using Corsinvest.ProxmoxVE.Api.Shared.Models.Node;
using Corsinvest.ProxmoxVE.Api.Shared.Models.Vm;
using Newtonsoft.Json;
using Xunit;

namespace Corsinvest.ProxmoxVE.Diagnostic.Api.Tests;

/// <summary>
/// Guest and node config parsing behind CG0006/WG0041, WN0013, CN0002, WN0005, IG0002/IG0004/WG0037
/// and WG0012. The data comes from a real two-node PVE 8.4 cluster where each of these was wrong.
/// Also IG0018, IG0019, WG0045, IN0005, WN0051/WN0052, WN0053 and IC0022, with data shaped as the
/// API returns it.
/// </summary>
public class DiagnosticEngineConfigTests
{
    // ----- CG0006 / WG0041: raw lxc.* entries -----
    [Fact]
    public void Raw_lxc_entries_are_read_from_the_lxc_pair_list()
    {
        // As the API returns them: "lxc": [[key, value], ...]
        var config = JsonConvert.DeserializeObject<VmConfigLxc>(
            """{"unprivileged":0,"lxc":[["lxc.apparmor.profile","unconfined"],["lxc.cgroup2.devices.allow","a"],["lxc.cap.drop",""]]}""")!;

        var entries = DiagnosticEngine.RawLxcEntries(config);

        Assert.Equal(["lxc.apparmor.profile", "lxc.cgroup2.devices.allow", "lxc.cap.drop"], entries.Select(e => e.Key));
        Assert.Contains(("lxc.apparmor.profile", "unconfined"), entries);
    }

    [Fact]
    public void Container_without_raw_entries_has_none()
        => Assert.Empty(DiagnosticEngine.RawLxcEntries(JsonConvert.DeserializeObject<VmConfigLxc>("""{"hostname":"ct"}""")!));

    // ----- WN0013: reboot for a newer kernel -----
    private static readonly string[] _installedKernels =
    [
        "proxmox-kernel-6.8",
        "proxmox-kernel-6.8.12-43-pve-signed",
        "proxmox-kernel-6.8.12-20-pve-signed",
        "proxmox-kernel-6.8.12-9-pve-signed",
        "proxmox-kernel-6.2.16-19-pve",
        "pve-manager",
    ];

    [Fact]
    public void Newer_installed_kernel_means_reboot()
        => Assert.Equal("6.8.12-43-pve", DiagnosticEngine.NewerInstalledKernel("6.8.12-20-pve", _installedKernels));

    [Fact]
    public void Running_the_newest_kernel_needs_no_reboot()
        => Assert.Null(DiagnosticEngine.NewerInstalledKernel("6.8.12-43-pve", _installedKernels));

    [Fact]
    public void Kernel_versions_compare_numerically_not_as_text()
        // 6.8.12-9 is older than 6.8.12-20 even though "9" > "2" as text.
        => Assert.Null(DiagnosticEngine.NewerInstalledKernel("6.8.12-20-pve", ["proxmox-kernel-6.8.12-9-pve-signed"]));

    // ----- CN0002: package versions -----
    private static NodeAptVersion Pkg(string package, string version) => new() { Package = package, Version = version };

    [Fact]
    public void Old_kernels_kept_on_one_node_are_not_a_version_difference()
    {
        NodeAptVersion[] cc01 = [Pkg("pve-manager", "8.4.21"), Pkg("proxmox-kernel-6.8.12-20-pve-signed", "6.8.12-20")];
        NodeAptVersion[] cc02 = [.. cc01, Pkg("proxmox-kernel-6.5.13-3-pve-signed", "6.5.13-3"), Pkg("proxmox-kernel-6.2.16-19-pve", "6.2.16-19")];

        Assert.Empty(DiagnosticEngine.PackageVersionDifferences(cc01, cc02));
        Assert.Empty(DiagnosticEngine.PackageVersionDifferences(cc02, cc01));
    }

    [Fact]
    public void Same_package_with_different_version_is_reported()
        => Assert.Equal(["qemu-server 8.3.14 vs 8.3.13"],
                        DiagnosticEngine.PackageVersionDifferences([Pkg("qemu-server", "8.3.14")], [Pkg("qemu-server", "8.3.13")]));

    // The Proxmox VE version is reported once for the cluster by WC0011, not per node by CN0002.
    [Fact]
    public void Pve_manager_is_not_a_package_difference()
        => Assert.Empty(DiagnosticEngine.PackageVersionDifferences([Pkg("pve-manager", "8.4.21")], [Pkg("pve-manager", "8.4.20")]));

    // ----- WN0005: /etc/hosts -----
    [Fact]
    public void Hosts_differing_only_in_comments_and_spaces_are_equal()
    {
        // The real files: a different commented line, and a trailing space on one entry.
        string[] cc01 = ["127.0.0.1 localhost.localdomain localhost", "#185.31.65.36 ", "192.168.0.2 cc02.corsinvest.it cc02 "];
        string[] cc02 = ["127.0.0.1\tlocalhost.localdomain localhost", "#185.31.65.37", "192.168.0.2 cc02.corsinvest.it cc02", ""];

        Assert.True(DiagnosticEngine.HostsEntries(cc01).SetEquals(DiagnosticEngine.HostsEntries(cc02)));
    }

    [Fact]
    public void Hosts_with_a_different_entry_differ()
        => Assert.False(DiagnosticEngine.HostsEntries(["192.168.0.2 cc02"]).SetEquals(DiagnosticEngine.HostsEntries(["192.168.0.3 cc02"])));

    // ----- IG0004 / WG0037: CPU type -----
    [Theory]
    [InlineData(null, "kvm64")]
    [InlineData("", "kvm64")]
    [InlineData("host", "host")]
    [InlineData("x86-64-v2-AES,flags=+aes", "x86-64-v2-aes")]
    [InlineData("cputype=kvm64,flags=+pcid", "kvm64")]
    public void Cpu_type_defaults_to_kvm64_when_unset(string? cpu, string expected)
        => Assert.Equal(expected, DiagnosticEngine.CpuTypeOf(cpu));

    // ----- WG0012: passthrough -----
    [Theory]
    [InlineData("usb0", "spice", false)]
    [InlineData("usb0", "host=spice,usb3=1", false)]
    [InlineData("usb3", "1", true)]
    [InlineData("usb0", "host=1-2,usb3=1", true)]
    [InlineData("usb1", "host=046d:c52b", true)]
    [InlineData("hostpci0", "0000:01:00.0,pcie=1", true)]
    [InlineData("usbX", "spice", false)]
    public void Only_host_devices_count_as_passthrough(string key, string value, bool expected)
        => Assert.Equal(expected, DiagnosticEngine.IsHostPassthrough(key, value));

    // ----- IG0002: disk bus -----
    [Theory]
    [InlineData("ide0", true)]
    [InlineData("sata1", true)]
    [InlineData("scsi0", true)]
    [InlineData("virtio2", true)]
    [InlineData("efidisk0", false)]
    [InlineData("tpmstate0", false)]
    [InlineData("unused0", false)]
    public void Only_data_disk_buses_are_checked(string id, bool expected)
        => Assert.Equal(expected, DiagnosticEngine.IsDiskBus(id));

    // ----- WG0006 / CG0004 / WG0037: host CPU -----
    [Theory]
    [InlineData("host", true)]
    [InlineData("max", true)]
    [InlineData("x86-64-v2-aes", false)]
    [InlineData("kvm64", false)]
    public void Host_and_max_expose_the_physical_cpu(string cpuType, bool expected)
        => Assert.Equal(expected, DiagnosticEngine.IsHostCpuType(cpuType));

    // ----- WG0037: Spectre/Meltdown flags by node CPU vendor -----
    [Theory]
    [InlineData("kvm64", "Intel(R) Xeon(R) Silver 4210 CPU @ 2.20GHz", "+spec-ctrl,+ssbd,+pcid,+md-clear")]
    [InlineData("skylake-server-ibrs", "Intel(R) Xeon(R) Gold 6230", "+ssbd,+pcid,+md-clear")]
    [InlineData("x86-64-v2-aes", "AMD EPYC 7302 16-Core Processor", "+ibpb,+virt-ssbd")]
    [InlineData("epyc-ibpb", "AMD EPYC 7302 16-Core Processor", "+virt-ssbd")]
    [InlineData("kvm64", "", "")]
    [InlineData("kvm64", null, "")]
    public void Security_flags_follow_the_node_cpu_vendor(string cpuType, string? hostModel, string expected)
        => Assert.Equal(expected, string.Join(",", DiagnosticEngine.CpuSecurityFlags(cpuType, hostModel)));

    // ----- IG0012 / IG0016: machine type -----
    [Theory]
    [InlineData(null, "")]
    [InlineData("q35", "q35")]
    [InlineData("pc-q35-8.1,viommu=intel", "pc-q35-8.1")]
    [InlineData("type=pc-i440fx-9.0+pve0,viommu=virtio", "pc-i440fx-9.0+pve0")]
    [InlineData("viommu=virtio", "")]
    public void Machine_type_is_read_without_its_options(string? machine, string expected)
        => Assert.Equal(expected, DiagnosticEngine.MachineTypeOf(machine));

    [Theory]
    [InlineData("pc-q35-8.1", true)]
    [InlineData("pc-i440fx-9.2+pve1", true)]
    [InlineData("q35", false)]
    [InlineData("pc", false)]
    [InlineData("pc-q35-latest", false)]
    [InlineData("", false)]
    public void Only_a_versioned_machine_type_is_pinned(string machine, bool expected)
        => Assert.Equal(expected, DiagnosticEngine.TryParseMachineVersion(machine, out _, out _));

    // ----- IG0018: bind and device mount points -----
    [Fact]
    public void Bind_and_device_mount_points_are_found()
    {
        var config = JsonConvert.DeserializeObject<VmConfigLxc>(
            """{"rootfs":"local-zfs:subvol-101-disk-0,size=8G","mp0":"local-zfs:subvol-101-disk-1,mp=/data,size=10G","mp1":"/mnt/share,mp=/share","mp2":"/dev/sdb1,mp=/disk","unused0":"local-zfs:subvol-101-disk-2"}""")!;

        Assert.Equal(["mp1", "mp2"], DiagnosticEngine.HostMountPoints(config));
    }

    [Fact]
    public void Container_with_storage_volumes_only_has_no_host_mount_points()
        => Assert.Empty(DiagnosticEngine.HostMountPoints(JsonConvert.DeserializeObject<VmConfigLxc>(
            """{"rootfs":"local-lvm:vm-102-disk-0,size=8G","mp0":"local-lvm:vm-102-disk-1,mp=/data,size=4G"}""")!));

    // ----- IG0019: duplicate guest names -----
    [Fact]
    public void Duplicate_names_list_the_other_guests()
    {
        var duplicates = DiagnosticEngine.DuplicateGuestNames([(100, "web"), (101, "WEB"), (102, "db"), (103, "web"), (104, ""), (105, "")]);

        Assert.Equal([100, 101, 103], duplicates.Keys.Order());
        Assert.Equal([101, 103], duplicates[100]);
        Assert.Equal([100, 101], duplicates[103]);
    }

    [Fact]
    public void Unique_names_are_not_duplicates()
        => Assert.Empty(DiagnosticEngine.DuplicateGuestNames([(100, "web"), (101, "db")]));

    // ----- WG0045: guest file systems -----
    [Fact]
    public void Guest_file_systems_skip_pseudo_and_image_file_systems()
    {
        var fsInfo = JsonConvert.DeserializeObject<VmQemuAgentGetFsInfo>(
            """
            {"result":[
              {"name":"sda1","mountpoint":"/","type":"ext4","total-bytes":10737418240,"used-bytes":9663676416},
              {"name":"sda1","mountpoint":"/","type":"ext4","total-bytes":10737418240,"used-bytes":9663676416},
              {"name":"loop0","mountpoint":"/snap/core/1","type":"squashfs","total-bytes":67108864,"used-bytes":67108864},
              {"name":"sr0","mountpoint":"/media/cdrom","type":"iso9660","total-bytes":1048576,"used-bytes":1048576},
              {"name":"sdb1","mountpoint":"/data","type":"xfs"},
              {"name":"Volume","mountpoint":"C:\\","type":"NTFS","total-bytes":64424509440,"used-bytes":32212254720}
            ]}
            """)!;

        Assert.Equal(["/", "C:\\"], DiagnosticEngine.GuestFileSystems(fsInfo).Select(a => a.MountPoint));
    }

    [Fact]
    public void No_agent_answer_means_no_file_systems()
        => Assert.Empty(DiagnosticEngine.GuestFileSystems(null));

    // ----- IN0005: raidz vdevs -----
    [Fact]
    public void Raidz_and_draid_vdevs_are_found_at_any_depth()
    {
        var detail = JsonConvert.DeserializeObject<NodeDiskZfsDetail>(
            """
            {"name":"tank","state":"ONLINE","children":[
              {"name":"tank","state":"ONLINE","children":[
                {"name":"raidz1-0","state":"ONLINE","children":[{"name":"sda","state":"ONLINE"},{"name":"sdb","state":"ONLINE"},{"name":"sdc","state":"ONLINE"}]},
                {"name":"draid2:4d:1s:8c-1","state":"ONLINE","children":[{"name":"sdd","state":"ONLINE"}]}
              ]},
              {"name":"logs","children":[{"name":"mirror-2","children":[{"name":"nvme0n1"},{"name":"nvme1n1"}]}]}
            ]}
            """)!;

        Assert.Equal(["raidz1-0", "draid2:4d:1s:8c-1"], DiagnosticEngine.ParityVdevs(detail.Children));
    }

    [Fact]
    public void Mirror_pool_has_no_raidz_vdev()
    {
        var detail = JsonConvert.DeserializeObject<NodeDiskZfsDetail>(
            """{"name":"rpool","children":[{"name":"rpool","children":[{"name":"mirror-0","children":[{"name":"sda3"},{"name":"sdb3"}]}]}]}""")!;

        Assert.Empty(DiagnosticEngine.ParityVdevs(detail.Children));
    }

    [Theory]
    [InlineData("rpool/data", "rpool")]
    [InlineData("tank", "tank")]
    [InlineData(null, "")]
    public void Zfs_storage_pool_is_the_first_dataset_segment(string? pool, string expected)
        => Assert.Equal(expected, DiagnosticEngine.ZfsPoolName(pool));

    [Theory]
    [InlineData(null, "pve1", true)]
    [InlineData("", "pve1", true)]
    [InlineData("pve1,pve2", "pve2", true)]
    [InlineData("pve1,pve2", "pve3", false)]
    public void Storage_restricted_to_nodes_is_used_only_there(string? nodes, string node, bool expected)
        => Assert.Equal(expected, DiagnosticEngine.StorageOnNode(nodes, node));

    // ----- WN0053: last ZFS scrub -----
    [Fact]
    public void Completed_scrub_gives_its_date()
    {
        Assert.True(DiagnosticEngine.TryParseZfsLastScrub("scrub repaired 0B in 00:01:23 with 0 errors on Sun Nov  9 00:25:24 2025", out var last));
        Assert.Equal(new DateTime(2025, 11, 9, 0, 25, 24), last);
    }

    [Fact]
    public void Old_zfs_scrub_format_is_read_too()
    {
        Assert.True(DiagnosticEngine.TryParseZfsLastScrub("scrub repaired 0 in 0h1m with 0 errors on Sun Mar 12 00:24:01 2017", out var last));
        Assert.Equal(new DateTime(2017, 3, 12, 0, 24, 1), last);
    }

    [Fact]
    public void Pool_never_scrubbed_has_no_date()
    {
        Assert.True(DiagnosticEngine.TryParseZfsLastScrub("none requested", out var last));
        Assert.Null(last);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("resilvered 1.20G in 00:10:11 with 0 errors on Tue Mar  3 10:00:00 2025")]
    [InlineData("scrub in progress since Sun Nov  9 00:24:01 2025\n 1.2T scanned at 1G/s")]
    [InlineData("scrub canceled on Mon Nov 10 08:00:00 2025")]
    [InlineData("scrub repaired 0B in 00:01:23 with 0 errors on someday")]
    public void Scan_without_a_completed_scrub_is_not_judged(string? scan)
        => Assert.False(DiagnosticEngine.TryParseZfsLastScrub(scan, out _));

    // ----- WN0051 / WN0052: standard repositories -----
    private static NodeAptRepositories Repositories(string standardRepos)
        => JsonConvert.DeserializeObject<NodeAptRepositories>($$"""{"files":[],"standard-repos":{{standardRepos}}}""")!;

    [Fact]
    public void Enabled_enterprise_repositories_are_found()
    {
        var repos = Repositories("""
            [{"handle":"enterprise","name":"Enterprise","status":1},
             {"handle":"no-subscription","name":"No-Subscription","status":1},
             {"handle":"test","name":"Test"},
             {"handle":"ceph-squid-enterprise","name":"Ceph Squid Enterprise","status":1},
             {"handle":"ceph-squid-test","name":"Ceph Squid Test","status":0}]
            """);

        Assert.Equal(["Ceph Squid Enterprise", "Enterprise"], DiagnosticEngine.EnabledStandardRepositories(repos, "enterprise"));
        Assert.Empty(DiagnosticEngine.EnabledStandardRepositories(repos, "test"));
    }

    [Fact]
    public void Enabled_test_repository_is_found()
        => Assert.Equal(["Test"], DiagnosticEngine.EnabledStandardRepositories(
            Repositories("""[{"handle":"enterprise","name":"Enterprise","status":0},{"handle":"test","name":"Test","status":1}]"""), "test"));

    [Fact]
    public void Unreadable_repositories_have_none_enabled()
        => Assert.Empty(DiagnosticEngine.EnabledStandardRepositories(null, "enterprise"));

    // ----- IC0022: Ceph messenger mode -----
    [Fact]
    public void Ceph_messenger_unset_is_the_crc_default()
        => Assert.Equal(["global:ms-cluster-mode=crc secure", "global:ms-service-mode=crc secure", "global:ms-client-mode=crc secure"],
                        DiagnosticEngine.CephMessengerModesNotSecure(new Dictionary<string, Dictionary<string, string>>()));

    [Fact]
    public void Ceph_messenger_secure_first_is_secure()
    {
        var values = new Dictionary<string, Dictionary<string, string>>
        {
            ["global"] = new() { ["ms-cluster-mode"] = "secure", ["ms_service_mode"] = "secure crc", ["ms-client-mode"] = "secure" },
            ["client"] = new() { ["ms-client-mode"] = "crc" },
        };

        Assert.Equal(["client:ms-client-mode=crc"], DiagnosticEngine.CephMessengerModesNotSecure(values));
    }
}
