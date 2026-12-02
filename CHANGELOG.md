# Changelog

---

## [2.10.0] - 2026-12-02

### New checks

| Code | Severity | Meaning |
|---|---|---|
| `WG0044` | Warning | VM or container stopped while start on boot is enabled (HA-managed guests and hibernated VMs left out) |
| `WG0045`/`CG0045` | Warning/Critical | A file system inside a VM is almost full, as reported by the QEMU guest agent |
| `IG0018` | Info | Container with a mount point on a host directory or device: it cannot be snapshotted, also by AutoSnap |
| `IG0019` | Info | Two or more guests have the same name |
| `IN0005` | Info | ZFS pool with raidz vdevs holds VM or container disks: mirrors give much better random I/O |
| `IN0006` | Info | Node booted without UEFI Secure Boot (Proxmox VE 8.1 and later) |
| `WN0051` | Warning | Enterprise repository enabled on a node without an active subscription: updates fail |
| `WN0052` | Warning | Test repository enabled |
| `WN0053` | Warning | ZFS pool never scrubbed, or last scrub older than 35 days |
| `IC0022` | Info | Ceph network traffic not encrypted (messenger not in `secure` mode) |

- `WG0045`/`CG0045`: new setting `Qemu.GuestFileSystem`, `90` / `95` by default. One more API call for each running VM whose guest agent answers; read-only images (snap packages, mounted ISO) are left out, and an agent that cannot answer the request is not reported
- `IN0005` and `WN0053` read the detail of each ZFS pool, so they run only with `Node.NodeStorage.ZfsDetail` (on in the `--full` profile). New setting `Node.NodeStorage.ScrubMaxAgeDays`, `35` by default, `0` turns `WN0053` off. A pool that is being scrubbed or resilvered is not judged
- `IC0022` runs only when the Proxmox VE Ceph packages are installed on a node, and needs `Sys.Audit` on `/`. A setting left out counts as the Ceph default, `crc secure`
- `WN0051` and `WN0052` read the repository list of Proxmox VE, for both the classic `.list` and the new `.sources` files

## [2.9.0] - 2026-11-30

### CVE of the Debian packages: `CN0049`, `WN0049`, `WN0050`, `IN0050`

The NVD lookup finds only the CVEs of Proxmox VE itself, while most of the CVEs of a node are in its Debian packages. New checks compare the pending updates of each node with the [Debian Security Tracker](https://security-tracker.debian.org/tracker/) and the CISA Known Exploited Vulnerabilities catalog, one finding for each source package. See the new [CVE checks](https://corsinvest.github.io/cv4pve-diag/cve/) page.

| Code | Severity | Meaning |
|---|---|---|
| `CN0049` | Critical | A pending update fixes a CVE that is already exploited |
| `WN0049` | Warning | A pending update fixes CVEs |
| `WN0050` | Warning | A package has an exploited CVE that Debian has not fixed yet |
| `IN0050` | Info | A package has CVEs that Debian has not fixed yet (`unimportant` ones left out) |

- Off by default: `Cve.DebianTrackerEnabled`. The `--full` profile turns it on
- About 100 MB downloaded (tracker, package index, CISA catalog), kept in a cache folder for 24 hours (`Cve.CacheDirectory`, `Cve.CacheMaxAgeHours`); a failed download uses the previous copy, and with no copy the report gets a `WG0042` finding
- `Cve.DebianTrackerUrl`, `Cve.DebianMirrorUrl`, `Cve.KevUrl` point to an internal mirror; `Cve.KevEnabled` turns the CISA catalog off
- Only the packages with a pending update are checked: the Proxmox VE API does not list every installed package. Packages rebuilt by Proxmox (`pmx`), backports and other repositories are skipped
- Needs `Sys.Modify` on `/nodes`, as `IN0001` and `WN0012`

### Changed
- `WN0012`: the message says what is counted, updates of packages with APT priority `important` (core system packages), not security updates. The code and the severity do not change: a filter on the text of the message has to be updated

## [2.8.0] - 2026-10-07

### Ignore rules: Node and Info

`Context: "Node"` and `Gravity: "Info"` are now values like the others. They are the first value of their list and used to mean "any": a rule could not hide only the Info findings, and `{ "Gravity": "Info" }` hid every finding. **Breaking:** a rule that sets `"Context": "Node"` or `"Gravity": "Info"` by name now matches Node or Info only, so it may hide fewer findings than before. Remove the field to match any value. Files written by older versions, with numbers, keep their meaning (`0` is "any").

- `create-ignored-issues`: the example `Id` is anchored (`^nodes/pve01/qemu/100$`), so it matches VM 100 only. The template no longer contains `Compliance` and `IsIgnoredIssue`
- API: ignore rules are `DiagnosticIgnoreRule` objects, with nullable `Context` and `Gravity` (null is "any"), passed to `DiagnosticEngine.AnalyzeAsync(IEnumerable<DiagnosticIgnoreRule>)`. `AnalyzeAsync(List<DiagnosticResult>)` and `DiagnosticResult.CheckIgnoreIssue` still work, with the old meaning, and are marked obsolete. A call written as `AnalyzeAsync([])` no longer compiles: write `AnalyzeAsync()`

### Ignore rules that cannot be applied: `CU0002`

A rule with a pattern that is not a regular expression, or with a `Context` or `Gravity` that is not one of the accepted values, no longer stops the run. It is left out and reported as a new Critical finding, `CU0002`, that says which rule and why. The rest of the report is produced, and no rule can hide that finding. **Breaking:** a broken pattern used to end the run with exit code 1 before the analysis; the run now completes with exit code 0, so a script that only checks the exit code has to look for `CU0002` in the report.

- One `WARNING` line for each such rule is written on the error stream before the analysis starts
- `CU0002` is kept in the report filtered with `--compliance`
- A number out of the list (`"Gravity": 99`) is reported too: it was read without a warning and the rule never matched
- A rule that matches no finding is valid: nothing is reported for it
- A rule with a pattern on a field the finding does not have no longer stops the run with an error
- A file that is not valid JSON still stops the run
- API: `DiagnosticIgnoreRule.Validate()` returns the problems of a rule, to check it before it is saved. `AnalyzeAsync` does not throw on a rule that is not valid: before, a broken pattern threw at the end of the analysis and the result was lost

### Changed
- Messages of the checks: a colon in place of the long dash ("Cluster has lost quorum: VM operations may be blocked"); the parts of an API error are joined with " - ". The codes do not change: a filter on the text of a message has to be updated
- Windows executable icon
- NuGet package description
- Project metadata, symbols (Source Link, `.snupkg`) and code style aligned with the other cv4pve tools

## [2.7.0] - 2026-09-28

### Critical codes for threshold checks

The first letter of a code is now always the severity of the finding. Checks with a warning and a critical threshold used to report both levels with their `W` code; the critical level now has its own `C` code, with the same number as the `W` code (`WN0027` → `CN0027`). **Breaking:** ignore rules on the `W` codes no longer hide the critical findings: add the `C` code to them.

| Check | Warning | Critical |
|---|---|---|
| VM/CT CPU, memory, network in, network out | `WG0025` to `WG0028` | `CG0025` to `CG0028` |
| VM/CT PSI CPU, I/O, memory | `WG0029` to `WG0031` | `CG0029` to `CG0031` |
| VM/CT health score | `WG0032` | `CG0032` |
| Node CPU, memory, network in, network out | `WN0027`, `WN0038` to `WN0040` | `CN0027`, `CN0038` to `CN0040` |
| Node I/O wait, root filesystem, swap | `WN0028` to `WN0030` | `CN0028` to `CN0030` |
| Node PSI CPU, I/O, memory | `WN0031` to `WN0033` | `CN0031` to `CN0033` |
| SSD wearout, ZFS pool usage | `WN0018`, `WN0044` | `CN0018`, `CN0044` |
| Node health score | `WN0048` (was `WG0032`) | `CN0048` |
| Storage usage | `WS0009` (was `WS0001`) | `CS0009` |

Changed codes:

- The node health score gets node codes: it reported `WG0032`, a guest code.
- Storage usage moves from `WS0001` to `WS0009`, because `CS0001` already means "storage not accessible".
- The critical codes that already existed take the number of their warning code: disk temperature `CN0007` → `CN0019` (`WN0019`), LVM-thin metadata `CN0013` → `CN0026` (`WN0026`), CVE `CN0015` → `CN0042` (`WN0042`).

Retired codes, not reused: `WS0001`, `CN0007`, `CN0013`, `CN0015`.

### One finding per problem

Several problems were reported twice, under two codes, often with two different severities. Each is now reported once.

| Problem | Before | Now |
|---|---|---|
| Nodes on different Proxmox VE versions | `WC0011` Warning for the cluster + `CN0001` Critical on every node + `pve-manager` in `CN0002` | `WC0011` only, with the nodes on each version. `CN0001` is retired |
| HA guest with disks on local storage and no replication | `CG0005` Critical + `WG0043` Warning | `CG0005` only, and skipped when the replication jobs cannot be read. `WG0043` is retired |
| Disk with backup disabled and `cache=writeback` | `CG0002` + `WG0009` | `CG0002` only. `WG0009` is retired |
| Shared storage not reachable on the other nodes | `CS0001` on each node + `WS0005` | `CS0001` only. `WS0005` is retired |
| Backup job storage not reachable on a node | `CS0001` + `WS0007` | `CS0001`. `WS0007` now reports only a storage not enabled on a node the job runs on |
| SCSI disk on a non-VirtIO controller | `IG0001` + `IG0002` for each disk | `IG0001`. `IG0002` reports only IDE and SATA disks |
| CPU type `host`/`max` on an HA VM | `WG0006` + `CG0004` | `CG0004` only |
| Disabled user with Administrator on `/` | `WC0005` + `WC0014` | `WC0014` only |
| Admin without TFA, with a direct ACL and via a group | `WC0007` + `WC0013` | `WC0007` only |
| Faulted disk in a ZFS mirror or raidz | `CN0010` for the pool + `CN0012` for the group and for the disk | `CN0010` for the pool + `CN0012` for the disk only |

Retired codes, not reused: `CN0001`, `WG0009`, `WG0043`, `WS0005`. Ignore rules on them can be removed.

### Fixes

- `WN0019`/`CN0019` (disk temperature): with `Critical` set to `0` every disk was reported Critical. A level set to `0` is now off, and `0`/`0` turns the check off, as for the other thresholds.
- `WC0008` (permissive firewall rule): a rule with an empty source, which in Proxmox VE means any address, was not reported. Now every enabled inbound `ACCEPT` rule of the cluster firewall from any source is reported; the destination is no longer judged, because on an inbound rule an empty destination is the host itself.
- `WS0003` (orphaned backups): with `Backup.Enabled` off or the backup privileges missing, the backup files are not read, yet an Ok "No orphaned backup files" was reported. The check is now skipped, like the other backup checks.
- `CG0001` (leftover hibernation state) ran on containers too, which cannot hibernate: it only produced an Ok row labelled "VM State". VMs only now.
- Excel report: rows are sorted by gravity, context and subcontext, as in the other formats.

### Documentation

- New documentation site: **[Documentation](https://corsinvest.github.io/cv4pve-diag/)**.
- New product icon.

---

## [2.6.0] - 2026-09-24

### Profiles

- New `--fast` and `--full` options, as in cv4pve-report, on both `execute` and `create-settings`. `--fast` skips the slowest reads (backup content, snapshots, LVM-thin metadata) for a quick scan; `--full` turns on every optional check (disk S.M.A.R.T. details, ZFS pool details, CVE lookup, Ok results) for audits. Without options nothing changes. A settings file passed with `--settings-file` always takes precedence.
- `docs/settings.md` wrongly suggested `create-settings --output=settings.json`: the command always writes `settings.json` in the current folder.

### New checks

**Network:**
- `WN0046`: a VM or container uses a VLAN that its bridge does not let out of the node, so it cannot reach the rest of the network on that VLAN.
- `WN0047`: a VM or container uses a bridge that does not exist on another node: moving it there (migration or HA) would fail.

### Compliance

Four new standards, bringing the total to 18. Use them with `--compliance=Acn`, `--compliance=Nis2Ir`, `--compliance=Iso22301` or `--compliance=BsiGrundschutz`:
- **ACN (Italy)**: the NIS2 security measures Italian essential and important entities must apply (Determinazione ACN n. 379907 of 19 December 2025, in force from 15 January 2026).
- **NIS2 Implementing Regulation (EU) 2024/2690**: the detailed NIS2 requirements for cloud, data centre, managed service providers and the other digital providers it covers.
- **ISO 22301:2019**: business continuity (backup, HA, replication and capacity findings).
- **BSI IT-Grundschutz** (Germany, Kompendium Edition 2023): requirements for virtualization, containers, storage, backup, updates, logging, time synchronisation and access.

See [docs/compliance.md](docs/compliance.md) for the controls and where they appear.

### Fixes

- `WN0037` (VLAN tag on a bridge that is not VLAN-aware) has been removed: it was a false alarm, that configuration works. Ignore rules for `WN0037` can be deleted.
- `WN0010` (network card not active) no longer reports spare ports that are not used by any bridge or bond and have no IP address: being down is normal for them.
- The analysis no longer stops halfway when a storage, a node or a guest does not answer (for example a slow backup server): the missing part is reported as `WG0042` and the rest of the report is produced.
- When the backups on a storage cannot be read, the backup checks (`WG0019`, `WG0020`) are skipped for the guests of that node instead of reporting "No recent backups found!".
- Options Proxmox VE leaves out of a configuration when they hold their default (memory, swap, SCSI controller, hotplug, OS type, …) are now read with that default instead of as empty or zero.
- `WG0003`, `WG0004` and `WG0014` (guest agent) now recognise an agent enabled as `enabled=1`.
- A cloud-init drive on a directory, NFS or CIFS storage is no longer reported as a mounted CD-ROM (`WG0005`).
- A disabled two-factor entry no longer counts as two-factor authentication for the user.
- `WG0001` (OS type not set) also reports VMs left as "Other", which is what an unset OS type means for Proxmox VE.
- `WG0016` (start on boot not enabled) no longer reports containers that do have start on boot enabled. The same problem could affect `WG0015` (locked) and `IG0011` (protection) on containers.
- `CG0006` and `WG0041` now see the raw `lxc.*` settings of a container: a privileged container with AppArmor disabled (`lxc.apparmor.profile: unconfined`) was reported as safe.
- `WN0013` now reports when a node must be rebooted to run a newer installed kernel. Before, it never did.
- `CN0002` (package versions differ) no longer raises a Critical alarm when a node only keeps some old kernels installed; the message now lists the packages that really differ.
- `WN0005` (hosts files differ) no longer reports files that differ only in comments or spaces.
- VMs without a CPU type set use the old `kvm64` model: `IG0004` and `WG0037` now check them too.
- `WG0012` (passthrough) no longer reports SPICE USB redirection, which does not block migration.
- `IG0002` now reports IDE and SATA disks even when the SCSI controller is VirtIO.
- README: the example output is now real output of the current version (it showed wrong codes, such as `WS0001` for orphaned images and `WS0003` for storage usage, and results the tool cannot produce). The number of findings tagged with compliance controls is corrected to 100+.
- An ignore file written as in the documentation (`"Context": "Qemu"`, `"Gravity": "Warning"`) made the tool stop before starting; names and numbers are both accepted now, as are comments and trailing commas. An invalid pattern is reported at start, not after the whole analysis.
- Ignored findings are now left out of the report, as documented; `--ignored-issues-show` keeps them, marked in a column. `create-ignored-issues` writes a real example rule instead of an empty one that ignored everything.
- With `--fast` every guest got "'cv4pve-autosnap' not configured": snapshots are not read in that profile. The snapshot checks are now skipped when snapshots were not read.
- A settings file that sets only part of a section no longer resets the rest of it (for example setting only the VM CPU threshold changed the VM health score thresholds). `"TimeFrame": "Week"` and the other names are accepted, and `create-settings` writes them.
- The analysis no longer stops when the NVD CVE service is slow, or when a disk (S.M.A.R.T.) or a ZFS pool cannot be read with `--full`.
- With `--compliance`, the findings saying the analysis is incomplete (API errors, missing permissions) are kept, so an audit report cannot look clean when data was not read.
- JSON output writes Context and Gravity as names; HTML and Markdown output escape the text.
- `--fast` and `--full` together are now an error instead of silently using `--fast`.
- `CC0002` could never fire. It now reports a node whose loss leaves the cluster without quorum: for example a node holding 2 of 3 votes, or either node of a two-node cluster without a QDevice.
- The API token checks (`WC0006`, `IC0006`, `IC0021`, `WC0015`) never saw any token and always reported Ok. They now read the tokens.
- When the list of users, backup jobs, HA resources, replication jobs, metric servers or ACLs cannot be read, the checks that depend on it are skipped (the error is reported as `WG0042`) instead of reporting "nothing configured": for example "root@pam has no TFA" or "no backup job".
- `WG0017` (guest not backed up) now honours the job's excluded guests and its node restriction, and no longer reads each pool again for every guest.
- `IC0004` could never find an empty pool.
- `WN0001` (node firewall disabled) reported nodes whose firewall is on by default. `WC0004` now checks the inbound policy only, with PVE's default (DROP) when unset; REJECT counts as strict too. `WC0008` reports only rules that accept traffic from/to any address, including `::/0`, one finding per rule.
- Failed backup tasks: tasks ending with warnings no longer count as failures, and the message names the guest and the time. The cluster task failure rate (`IC0016`) is checked also when no backup job exists.
- `WG0043` (HA guest without replication) is reported only for guests with disks on local storage.
- A permission granted only on the backup storage no longer switches off every backup check.
- Disks and backups of a guest whose configuration could not be read are no longer reported as orphaned.
- Container bind mounts and device mounts are no longer reported as "disk disabled for backup": vzdump never backs them up.
- Messages about containers say "CT" instead of "VM".
- CVE checks (`CN0015`, `WN0042`) reported CVEs already fixed in the installed version, or belonging to another version branch: every vulnerable range listed by NVD is now read, with its start and whether its end is the fixed version. If the installed version cannot be read, no CVE is reported instead of all of them.
- `CN0004` (replication job with errors) could never fire; it now reports failing replication jobs.
- `WN0011` no longer reports services that are not installed on the node.
- `WN0036` (memory overcommit) no longer counts templates, which never run.
- ZFS hot spares (`AVAIL`, `INUSE`) are no longer reported as failed vdevs (`CN0012`).
- Disks whose S.M.A.R.T. status cannot be read (behind a RAID controller or USB bridge) are no longer reported as failing; the message shows the status value.
- Nodes without swap no longer get a "SWAP usage NaN%" result, and the health score no longer shows "NaN".
- VMs with CPU type `max` are treated like `host`: they cannot live-migrate between different CPUs (`WG0006`, `CG0004`) and already get the CPU's security features (`WG0037`).
- `WG0004` (guest agent not running) is reported only when Proxmox says the agent does not answer. Other errors, such as a missing permission, are shown as "Unable to read" instead.
- HA guests on local storage (`CG0005`) are no longer reported when a replication job keeps a copy on the other nodes, and containers are now checked too.
- A VM hibernated on purpose is no longer reported as "never resumed properly" (`CG0001`).
- Tasks that finished with warnings are no longer counted as failed tasks of the guest (`CG0003`).
- Pending changes that remove an option are now counted (`IG0010`).
- `IG0001` (SCSI controller) is checked only on VMs that have SCSI disks.
- `IG0012` also reports machine types without a version, such as `q35`, which change on upgrade like an unset one. Machine types with options (`viommu`) are now checked by `IG0016`, and its message shows the exact name of the latest version.
- Duplicate MAC addresses (`WG0033`) are also found between VMs and containers and between two interfaces of the same guest.
- A usage threshold with only Warning or only Critical set is now checked, instead of being skipped.
- Orphaned volumes (`WS0002`) now include container volumes, which were never checked. A copy of a disk left on another node, after a migration for example, is now reported too, while replicas and the RAM state of snapshots are not.
- Orphaned backups (`WS0003`) are reported once per deleted guest and storage, with the total size, instead of once per backup file.
- `WS0002` and `WS0003` are skipped when the account cannot see every guest. Otherwise the disks and backups of hidden guests would be reported as orphaned.
- `WC0002` (backup job without retention) now also reads the retention of the target storage, which the job uses when it has none of its own. `keep-all` and `maxfiles=0` count as no retention.
- A disabled storage (`WS0008`) was never reported, because Proxmox leaves it out of the resource list. It is now read from the storage configuration and reported when a backup job or a guest still uses it.
- A shared storage that is down on only one node is now reported (`CS0001`).
- `WS0007` no longer reports disabled backup jobs, or nodes a job does not run on.
- `WS0005` no longer reports a shared storage restricted to one node on purpose.
- Thin provisioning (`WS0004`) compares each node's pool with the disks of that node's guests, instead of adding up the guests of every node.
- `IN0004` reported the cluster CA certificate as self-signed, which it always is. It now reports what matters: the web interface still uses the certificate generated by Proxmox VE (not trusted by browsers), or a custom one that is self-signed.
- `WN0028` (node IOWait) used the CPU thresholds (70% / 85%), far above any real storage bottleneck, so it never fired. It has its own setting, `Node.IoWait`, with Warning at 10% and Critical at 25%.
- Old backups (`WG0019`) no longer include protected backups, which are kept on purpose and never pruned.
- `WG0038` (nesting without keyctl) described keyctl as a security measure, but it only lets Docker and systemd work inside unprivileged containers. It is replaced by `IG0017` (Info), checked on unprivileged containers only. Ignore rules for `WG0038` no longer match anything.
- `WG0037` (CPU security flags) asked for Intel flags on AMD nodes too. It now asks for the flags of the node's CPU vendor, as listed in the Proxmox VE documentation (AMD: `ibpb`, `virt-ssbd`), and no longer asks for flags already included in the CPU model (`-IBRS`, `-IBPB`).
- Numbers in the messages (`80.9%`, `2.61 TB`) no longer depend on the regional settings of the machine running the analysis. The same cluster gave "80,9%" on one PC and "80.9%" on another, so ignore rules written on one did not match on the other.
- Node clock checks (`WN0014`, `WN0045`) compared times read at different moments: on a slow cluster, or with `--full`, the wait for the other reads was counted as clock drift. The clocks are now compared at the moment each node answers.
- `docs/checks.md` had `WG0023` and `WG0024` swapped; `docs/settings.md` described `Storage.Rrd` as used by the storage check, which reads the current usage.
- Compliance references corrected against the official texts, so audit reports cite the right controls:
  - DORA: the titles of Art. 11 (response and recovery) and Art. 12 (backup) were swapped. High availability, replication and storage availability findings now cite Art. 11.
  - NIS2: Art. 21(d) is supply-chain security; account findings now cite Art. 21(i).
  - ENS: mp.s.1 is e-mail protection and op.mon.1 is intrusion detection. Findings now cite op.cont.4 (alternative means), op.pl.4 (capacity), op.mon.3 (surveillance) and op.acc.6 (authentication).
  - C5:2020: several identifiers pointed to other criteria. Backup is OPS-06, logging OPS-13, hardening OPS-23, authentication IDM-09, privileged access IDM-06. The English identifiers CRY and COS replace KRY and KOS.
- Findings on a shared storage (e.g. a backup server used by all nodes) are always reported on the same node, whichever node the tool connects to. Before, the node could change between runs and ignore rules for these findings stopped working. After updating, check once that your ignore rules for shared storages still match.


## [2.5.0] - 2026-09-22

### New checks

**Cluster:**
- `WC0020`: the account used for the analysis cannot see part of the cluster. Proxmox VE hides what the account is not allowed to see without raising any error, so the report could look complete when it is not. The finding says what was left out. (#52)

### Fixes

- Backup checks (`WG0019`, `WG0020`, `WS0003`) no longer report "No recent backups found!" on guests that are backed up when the account lacks the rights to see backup files (e.g. `PVEAuditor`). They are now skipped and `WC0020` explains why. (#52)
- Pressure checks (`WN0031`, `WN0032`, `WN0033`, `WG0029`, `WG0030`, `WG0031`) showed values 100 times too high (e.g. 166.9%), producing false Critical alarms. Values are now correct; thresholds are unchanged.
- `IG0016` (old machine type) was not running: every node reported an API error (`WG0042`) instead. It now works.

### Documentation

- README: corrected the permissions needed to check backups: `Datastore.Audit` alone is not enough.


## [2.4.0] - 2026-06-01

### Compliance reporting

cv4pve-diag can now produce **compliance-aware reports** alongside the usual diagnostic output. Diagnostic findings are tagged with the normative controls they satisfy: so when an admin user has no two-factor authentication, the same finding doubles as evidence of a gap against ISO 27001 A.5.17, NIS2 Art. 21(j), DORA Art. 9 and PCI DSS 8.4.2.

- **40+ diagnostic checks** are mapped to compliance controls across **14 frameworks**: ISO 27001:2022, NIS2, DORA, PCI DSS v4.0, GDPR, AgID (Italian PA), ENS (Spanish PA, RD 311/2022), BSI C5:2020 (German cloud baseline), SOC 2 (AICPA Trust Services Criteria), NIST SP 800-53 rev.5 (Moderate baseline subset), ISO/IEC 27017 (cloud), ISO/IEC 27018 (PII in cloud), CIS Controls v8 and NIST CSF 2.0. Each finding can carry several control ids: for example, the "admin user without two-factor authentication" finding now references controls across most frameworks at once.
- New `--compliance=<standard>` command-line option. When passed, the report is filtered to keep only the findings mapped to that standard, and a `ControlId` column is added so each finding shows the specific control identifier (e.g. `A.5.17`, `Art.21(j)`).
- Works with every output format: Text, Markdown, HTML, JSON, Excel. The Excel header carries the selected standard so the file is self-describing.
- New `IncludeOkResult` setting (top-level): when enabled, passing checks are also written to the report (as `Ok` results). Useful for **full audit-style reports** that need to prove a control was verified, not only that it was violated.
- Full explanation, list of standards, control catalog and disclaimer in the new [docs/compliance.md](docs/compliance.md).

> **Important:** the compliance mapping is **technical and informative only**: it covers the subset of each standard that can be verified from the Proxmox VE state. It does not replace a formal audit. See the disclaimer in `docs/compliance.md` for full scope and limits.

### New diagnostic checks

Two new observability checks fill a gap on long-term monitoring evidence:

- `IC0018`: No external metric server configured on the cluster. Without an InfluxDB / Graphite metric server, long-term monitoring relies only on the volatile per-node RRD, which is reset on reboot: auditors typically require persistent historical data for incident investigation.
- `IC0019` (Metric servers exist but every one of them is disabled) same effect as `IC0018`, but worth surfacing separately because the fix is just toggling the existing configuration on.
- `IG0016`: VM has a machine type pinned to an old version while the node already offers a newer one (e.g. `pc-i440fx-6.2` while `pc-i440fx-9.2` is available). Pinning is correct for stability, but old machine versions accumulate deprecated CPU / microcode behaviour and miss QEMU bug-fixes; tagged against the patch-management controls. Upgrade requires a VM stop/start.
- `IC0020`: Pool with members but no ACL entry at `/pool/<id>`. The pool exists as an organisational tag but is not used as a privilege boundary, which is the point of pools.
- `IC0021`: API token without a comment. Without a comment the token's purpose / owner cannot be attributed at audit time, making safe revocation impossible.
- `WC0019`: Two or more enabled backup jobs run on the same storage at the same systemd-calendar schedule, causing I/O contention and longer overall runtime.
- `WN0045`: Node clock drifts more than 5 seconds from another cluster node. Even when each node looks fine vs NTP, mutual drift is a frequent silent cause of corosync token retransmits, HA fencing instability and broken log correlation.

In addition, a wider set of **pre-existing checks now also carries compliance tags** (TFA on transitive admins, account lifecycle, firewall logging, certificate management, PVE patch level, container privileged-access checks, …): the diagnostic logic and codes are unchanged, but findings now reference the relevant ISO 27001 / NIS2 / DORA / PCI DSS controls. The full mapping per area is in [docs/compliance.md](docs/compliance.md); the full list of checks is in [docs/checks.md](docs/checks.md).

### Reporting & output

- **`--compliance=<standard>`** (see above) adds the `ControlId` column to every report format.
- **Output format inferred from `--output-file` extension**: passing `--output-file=report.xlsx` (or `.html` / `.json` / `.md`) now produces the matching format automatically, even without an explicit `--output`. Previously the file would be saved with the wrong content for the extension.
- **Excel report** header now includes the selected compliance standard, when applicable.

### Documentation

The README has been restructured around the most common reading paths. Long content has moved into dedicated docs so the README stays scannable:

- New [docs/checks.md](docs/checks.md): full catalog of every diagnostic check with code, description and severity.
- New [docs/settings.md](docs/settings.md): full `settings.json` reference with field-by-field defaults, performance tuning recipes and CVE scanning configuration.
- New [docs/compliance.md](docs/compliance.md): what the compliance mapping is, list of standards and controls, `--compliance` CLI usage, and the audit disclaimer.
- New [docs/ignored-issues.md](docs/ignored-issues.md): full guide to suppressing accepted findings.

### Fixes

- **Error code collision fixed (`WG0025`)**: the code was incorrectly used both for the per-VM/CT CPU threshold check and for "HA guest has no replication job". The HA replication check now has its own code (`WG0043`). Ignore rules referencing `WG0025` for HA replication need to be updated: `WG0025` from now on means only CPU threshold breach.
- **Error code collision fixed (`WN0023`)**: the code was used both for "TLS certificate expires within 30 days" and for "ZFS pool disk usage above threshold". The ZFS pool usage check now uses the new `WN0044` code. Ignore rules referencing `WN0023` for ZFS pool usage need to be updated: `WN0023` from now on means only certificate expiration warning.
- **Cross-node checks skipped on single-node setups** (`CN0001`, `CN0002`, `WN0005`, `WN0006`, `WN0007`, `WN0008`, `WN0009`): these checks compare a node against its peers. On a host with no peers they are now skipped entirely instead of emitting empty / vacuously-true results. Single-node compliance gaps are already surfaced by `IC0017`, `IC0002`, `IC0003`.
- All remaining cluster fetches are now resilient: a failing call (access, HA, replication, firewall options/rules, pools, status, log, tasks, RRD) no longer aborts the analysis. The affected check is skipped and a `WG0042` Warning is recorded, consistently with what was already in place for per-node and per-guest fetches.

### New checks

**Access:**
- `WC0013`: User holds Administrator role transitively via a group but has no TFA.
- `WC0014`: Disabled user still has Administrator role on `/`.
- `WC0015`: `root@pam` has API tokens with no privilege separation (token holds full root rights).
- `WC0016`: User is still enabled past its expiration date.
- `IC0010` (Administrator ACL on `/` with Propagate disabled) children resources do not inherit.
- `IC0011`: External realm (LDAP / AD / OpenID) does not enforce TFA at realm level.

**Backup:**
- `WC0017` (Enabled backup job has no schedule) it will never run automatically.
- `WC0018`: Recent backup task ended with a non-OK status.
- `IC0012`: Backup job is currently disabled.

**Firewall:**
- `IC0013` (Cluster firewall has enabled rules but none configure logging) no audit trail.
- `IC0014` (Cluster firewall has 10+ disabled rules) stale configuration.

**Cluster:**
- `IC0015`: 10+ error-level entries in the recent cluster journal.
- `IC0016` (10%+ of recent cluster tasks failed) investigate recurring errors.
- `IC0017` (Cluster has a single node) HA, quorum and replication provide no real protection.

**Per guest:**
- `IG0015`: Running guest is not covered by any HA resource.
- `WG0043`: HA guest has no enabled replication job: on non-shared storage the failover target will have no recent data. (Originally landed as `WG0025`; reassigned to fix a code collision: see *Fixes* above.)

### CVE checks

- **Removed** the Debian Security Tracker check (`CN0014` / `WN0041`) and the `Cve.DebianTrackerEnabled` setting. PVE's `/apt/versions` API only exposes a curated list of Proxmox-distributed packages (`proxmox-ve`, `pve-manager`, kernel, `qemu-server`, …), which is not what the Debian Security Tracker indexes. The two sets do not overlap, so the check was producing zero findings by design. For a Debian-wide audit run `debsecan` directly on each node.
- `CN0015` / `WN0042` (NVD): the NVD query now uses `virtualMatchString` (instead of `cpeName` with a `*` version wildcard, which NVD rejects with 404), so the check actually runs and returns Proxmox VE CVEs across all versions.
- NVD fetch failures now emit a `WG0042` warning instead of leaving the check silently empty.
- NVD CVE entries with no CVSS score or no description are skipped.

> **Migration:** if your `settings.json` contains `"DebianTrackerEnabled": true`, just remove that line. The rest of the `Cve` section keeps working as before.


## [2.3.0] - 2026-05-27

### Resilience

- A failing PVE API call no longer aborts the whole analysis. Each call now degrades gracefully: the affected check is skipped and a Warning (`WG0042`, sub-context `ApiError`) is reported so it is clear the picture is incomplete. Endpoints not implemented on the running PVE version (HTTP 501) are skipped silently.

### New checks

**Cluster:**
- `CC0005`: HA resource in error state (manual recovery required).
- `WC0009`: replication job disabled (guest data no longer replicated).
- `WC0010`: enabled replication job without a schedule (it will never run).
- `WC0011`: nodes run different Proxmox VE versions.
- `WC0012`: nodes run different kernel versions.
- `IC0007`: user without an email (will not receive notifications).
- `IC0008`: empty group.
- `IC0009`: unused custom role (not assigned in any ACL).

**Node:**
- `WN0023`: certificate expiring within 30 days.
- `WN0034`: bond with fewer than two slaves (no link redundancy).
- `IN0004`: self-signed certificate.

**Storage:**
- `WS0008`: storage disabled.

### Fixes

- `CS0001` (Storage unavailable) no longer fires for storages disabled on purpose: those are reported as `WS0008` (Warning) instead of a false Critical.


## [2.2.4] - 2026-05-14

### Fixes

- `WS0002` (Image Orphaned): cloud-init drives (`vm-{vmid}-cloudinit`) and mounted ISOs are recognised as in-use and no longer reported as orphaned. Thin provisioning calculations are unchanged: they still consider only real data disks. (#38)
- `WG0005` (Cdrom mounted): cloud-init drives are no longer flagged. Real ISO mounts are still reported, with the drive id and `storage:filename` in the description for easier triage. (#38)
- `CG0002` (Disk disabled for backup): LXC `rootfs` is no longer flagged when no `backup=` flag is set. The parser now matches Proxmox defaults: Qemu disks included unless `backup=0`, LXC `rootfs` always included, LXC `mp*` excluded unless `backup=1`. (#37)
- `IC0001` (Backup job no compression): backup jobs targeting Proxmox Backup Server are no longer flagged. PBS handles compression server-side and exposes no `compress` option on the job. (#39)

### Dependencies

- Updated Corsinvest API packages to `9.1.18`.


## [2.2.3] - 2026-05-13

### Fixes

- CVE checks are now really disabled by default (#34): no more unexpected calls to `services.nvd.nist.gov` and `security-tracker.debian.org` unless you enable them in `settings.json`.
- More reliable detection of TPM 2.0 on Windows 11 VMs.

### Dependencies

- Updated Corsinvest API packages to 9.1.17.


## [2.2.2] - 2026-04-18

### Documentation

- Documented the `Sys.Modify` permission requirement: Proxmox requires it even for read access to the APT update list (`/nodes/{node}/apt/update`).

### Fixes

- NuGet package license metadata corrected from `MIT` to `GPL-3.0-only` to match the project licence.


## [2.2.1] - 2026-04-17

### Fixes

- HA Groups correctly skipped on PVE 9 and later where the API endpoint was removed


## [2.2.0] - 2026-04-13

### New checks

**Node: CVE scanning (opt-in):**
- **Open CVEs on installed packages** (`CN0014` / `WN0041`): checks every installed package against the Debian security advisory feed for the detected PVE release. Packages with known open vulnerabilities are reported as Critical (high severity) or Warning (medium / unrated).
- **Proxmox-specific CVEs** (`CN0015` / `WN0042`): checks the NVD database for CVEs affecting Proxmox VE. Only CVEs that apply to the installed version are reported. Severity ≥ 9.0 → Critical; ≥ 7.0 → Warning.

Both checks are **disabled by default**. Enable them via the new `Cve` settings section.

### Settings

New `Cve` section:

```json
{
  "Cve": {
    "DebianTrackerEnabled": false,
    "NvdEnabled": false,
    "MinCvssScore": 7.0
  }
}
```

- `DebianTrackerEnabled`: check installed packages against Debian security advisories.
- `NvdEnabled`: check for CVEs specific to Proxmox VE.
- `MinCvssScore`: ignore CVEs below this severity score (default: 7.0).

The correct Debian release is detected automatically from the PVE version: no manual configuration needed.

### Performance

Analysis is faster on large clusters. All per-node API calls (subscription, services, certificates, replication, APT, disks, ZFS, tasks, etc.) are now fetched in parallel instead of sequentially. Cluster-level calls (HA, firewall, backup, users) are also parallelised. On a typical cluster this further reduces analysis time compared to v2.1.0.

---

## [2.1.0] - 2026-04-08

### New checks

**Node:**
- **Memory overcommit** (`WN0036`): the total RAM allocated to VMs and containers on a node exceeds the node's physical memory. This can cause system instability or unexpected VM crashes.
- **Bridge not VLAN-aware** (`WN0037`): a VM or container uses a VLAN tag on a network bridge that does not support VLANs. The tag is silently ignored and network traffic may not be isolated as expected.
- **VM consolidation candidate** (`IN0003`): a node has very low CPU and RAM usage. Consider migrating its VMs to other nodes to free up hardware.
- **Firewall rule allows all traffic** (`WC0008`): a cluster firewall rule uses `0.0.0.0/0` as source or destination, allowing traffic from or to any address. This is overly permissive and increases the attack surface.

**LXC containers (new checks):**
- **Nesting without keyctl** (`WG0038`): the container has Docker nesting enabled but is missing the `keyctl` option. Without it, nested containers may leak cryptographic keys between each other.
- **Privileged container** (`WG0039`): the container runs as privileged, meaning the root user inside has the same permissions as root on the host. Use unprivileged containers where possible.
- **Privileged without AppArmor** (`CG0006`): a privileged container also has AppArmor protection disabled. There is no kernel-level confinement: a compromised container can affect the entire host.
- **No memory limit** (`WG0040`): the container has no RAM limit configured. It can consume all available host memory and starve other VMs and containers.
- **Swap disabled** (`IG0013`): the container has no swap space. Under heavy memory pressure, the OS will kill processes instead of using swap.
- **No hostname** (`IG0014`): the container has no hostname set, making it harder to identify in logs and monitoring tools.
- **Raw LXC config entries** (`WG0041`): the container has low-level LXC configuration entries that bypass Proxmox VE management. These can cause unexpected behavior after upgrades.

### Error code unification

VM and container checks previously used separate code prefixes (`WQ*`/`IQ*`/`CQ*` for QEMU, `WL*`/`IL*`/`CL*` for LXC). All guest codes are now unified under `WG*`, `IG*`, `CG*`. Checks that apply to both VMs and containers share the same code.

> If you use ignore rules based on error codes, update any `WQ*`, `IQ*`, `CQ*`, `WL*`, `IL*`, or `CL*` codes to their `*G*` equivalents.

### Performance

Analysis is significantly faster on large clusters. Backup content, VM configs, and storage lists are now fetched once and reused across all checks: instead of being fetched repeatedly for each VM or container. On a typical cluster this reduces the number of API calls by ~18% and total analysis time by ~32%.

### Fixes

- Memory, network-in, and network-out threshold breaches on nodes now report distinct error codes (`WN0038`, `WN0039`, `WN0040`) instead of all sharing the CPU code `WN0027`.
- Minor code quality improvements with no user-visible impact.

---

## [2.0.3] - 2026-04-03

### License change

- License changed from **MIT** to **GPL-3.0-only**.

### New checks

**VM (QEMU):**
- **CPU type 'host' with HA enabled** (`CQ0004`): critical when a VM uses CPU type `host` and is managed by HA. HA requires live migration, which is impossible with `host` CPU type.
- **Disk on local storage with HA enabled** (`CQ0005`): critical when a VM disk is on non-shared storage but the VM is managed by HA. Live migration will fail.
- **vCPU overcommit** (`WQ0036`): warns when the total vCPU count on a node exceeds the configured ratio vs physical CPUs (default 4.0x, configurable via `Node.MaxVCpuRatio`).
- **Machine type not set** (`IQ0012`): info when a VM has no machine type configured. QEMU will use the default, which may change across PVE upgrades and cause unexpected guest behavior.
- **No network interface** (`WQ0034`): warns when a VM has no network interface configured (completely isolated from the network).
- **Duplicate MAC address** (`WQ0033`): warns when two or more VMs share the same MAC address, which causes network conflicts.
- **Snapshot with RAM state** (`WQ0035`): warns when a snapshot includes the full guest RAM state, wasting disk space and blocking storage migration.

**LXC:**
- **No memory limit** (`WL0022`): warns when a container has `Memory=0` (unbounded), which allows it to consume all host RAM and starve other guests.

**Storage:**
- **No backup storage configured** (`WS0006`): warns when no storage in the cluster has the `backup` content type, meaning vzdump has nowhere to save backups.
- **Backup storage unreachable from node** (`WS0007`): warns when a backup job targets a storage that is not available on a node where VMs reside. Those VMs will not be backed up.

### Improvements

- **Excel export** (`--output=Excel`): new output format that generates an `.xlsx` report with a summary header (generated date, duration, nodes, version) and a filtered table with all diagnostic results. File name defaults to `cv4pve-diagnostic-<timestamp>.xlsx` if `--output-file` is not specified.
- **`--output-file`**: new option to save any output format to a file instead of stdout.
- **`Node.MaxVCpuRatio`**: new configurable setting (default `4.0`) for the vCPU overcommit check.
- **`SettingsPressure`**: PSI pressure thresholds extracted into a dedicated class (`Pressure.Cpu`, `Pressure.IoFull`, `Pressure.MemoryFull`) for cleaner settings structure.

---

## [2.0.2] - 2026-03-25

### New checks

**Node:**
- **Disk temperature**: warns when a disk temperature exceeds the configured threshold (requires SMART data).
- **Disk SMART errors**: detects reallocated sectors, pending sectors, offline uncorrectable sectors, UDMA CRC errors and reported uncorrectable errors. Each is a separate check with its own threshold.
- **ZFS vdev state**: warns when a ZFS pool vdev is in a degraded or faulted state.
- **ZFS vdev I/O errors**: warns when a ZFS pool vdev has accumulated read, write or checksum errors.
- **ZFS pool errors**: warns when a ZFS pool reports errors.
- **LVM-thin metadata usage**: warns when LVM-thin metadata usage is high. A full metadata volume causes data corruption.
- **IOWait**: warns when node IOWait (from RRD data) exceeds the configured threshold.
- **Root filesystem usage**: warns when the root filesystem usage exceeds the configured threshold.
- **SWAP usage**: warns when SWAP usage exceeds the configured threshold.
- **PSI CPU / IO / Memory pressure**: warns when Linux Pressure Stall Information (PSI) metrics exceed thresholds (PVE 9.0+).

**VM/CT:**
- **Pending config changes**: warns when a VM or container has configuration changes that require a reboot to take effect.
- **VM state in snapshot**: warns when a snapshot includes the RAM state, which significantly increases snapshot size and restore time.

**LXC:**
- **Privileged container**: warns when a container runs as privileged (root inside = root on host).
- **Privileged container without AppArmor**: critical when a privileged container also has AppArmor disabled (no kernel confinement).
- **Nesting without keyctl**: warns when nesting is enabled but `keyctl` is not (required for Docker-in-LXC).
- **Raw LXC config**: warns when a container has raw LXC config entries that bypass PVE abstractions.
- **Swap = 0**: warns when a container has swap disabled (OOM killer risk under memory pressure).
- **No hostname**: info when a container has no hostname configured.

**Cluster:**
- **No backup job**: warns when no backup job is configured for any VM/CT.
- **Backup job without compression**: info when a backup job has no compression configured.
- **Backup job without retention**: warns when a backup job has no maxfiles/prune policy (storage will fill up).
- **No HA resources**: info when no HA resources are configured (VMs won't restart on node failure).
- **No storage replication**: info when no storage replication jobs exist.
- **Cluster firewall disabled**: warns when the cluster-level firewall is disabled.
- **Cluster firewall policy**: warns when inbound or outbound firewall policy is not DROP.
- **root@pam without TFA**: critical when the root user has no two-factor authentication configured.
- **Admin users without TFA**: warns when admin users have no TFA configured.
- **Overly broad permissions**: warns when a user has the Administrator role at root path `/` instead of pool- or node-scoped permissions.
- **Disabled user with active API token**: warns when a disabled user still has valid API tokens that should be revoked.

### Improvements

- **Unique error code per check**: every check now has a distinct code in the format `[gravity][context][0001-9999]` (e.g. `WN0014`, `CQ0001`). This makes it possible to ignore individual checks precisely via ignore rules.
- **macOS `.pkg` packages**: releases now include `.pkg` installers for `osx-x64` and `osx-arm64`.
- **Packages for Linux**: releases now include `.deb` and `.rpm` packages for `amd64`, `arm64` and `armhf`/`armv7hl`. AUR package updated automatically on release.

### Breaking changes

- **Error codes changed**: all codes have been reassigned. Existing ignore rules must be updated. Run `cv4pve-diag diag` and check the `Code` column for the new values.
- **Settings JSON structure changed**: new top-level sections `Rrd`, `SmartDisk`, `Backup`, `NodeStorage` have been added. Regenerate your `settings.json` with `cv4pve-diag create-settings`.

---

## [2.0.1] - 2026-03-21

### Improvements

- Health score thresholds are now configurable separately for nodes (`Node.HealthScore`) and virtual machines/containers (`Qemu.HealthScore`, `Lxc.HealthScore`). Default thresholds: nodes `warning=70, critical=80`; VMs and containers `warning=60, critical=40`.

### Fixed

- Removed unused `HealthScore` top-level setting from `settings.json` (replaced by per-host-type settings above).

---

## [2.0.0] - 2026-03-20

### What's new

**New diagnostic checks:**

- **Thin Provisioning Overcommit**: detects when the total disk space allocated to VMs/CTs exceeds the actual physical capacity of thin-provisioned storages (LVM-thin, ZFS, Ceph). Helps prevent unexpected out-of-space failures.
- **Disk Cache Unsafe**: warns when a VM disk is configured with `cache=unsafe`. This setting improves performance but risks data loss on power failure.
- **Snapshot Count**: warns when a VM/CT has too many snapshots. Long snapshot chains degrade I/O performance.
- **Snapshot Age**: warns when snapshots are older than a configured number of days. Old snapshots are often forgotten and waste storage space.
- **Health Score**: a composite score (0-100) based on CPU, memory and disk usage. Raises a warning or critical when the score drops below configured thresholds.
- **LXC Nesting without Keyctl**: warns when a container has `nesting=1` (required for Docker inside LXC) but is missing `keyctl=1`, which is needed for full compatibility.
- **Unused disks on containers**: detached disks (`unused0`, `unused1`, …) are now detected and reported on LXC containers too, not only on VMs.
- **VM/CT locked**: warns when a VM or container is locked (e.g. during a backup or migration that did not complete).
- **CPU x86-64 compatibility**: detects mismatched CPU feature levels across cluster nodes that could prevent safe live migration.

### Settings

Two new sections in `settings.json`:

- `Snapshot`: configure max snapshot count and max snapshot age in days
- `HealthScore`: configure warning and critical score thresholds

### Breaking change for library users

The `Application` class has been replaced by `DiagnosticEngine`. If you use the NuGet package directly, update your code:

```csharp
// Before (v1.x)
var result = await Application.AnalyzeAsync(client, settings, ignoredIssues);

// After (v2.0)
var result = await new DiagnosticEngine(client, settings).AnalyzeAsync(ignoredIssues);
```

### Other changes

- License changed from GPL-3.0 to MIT
- Unused/detached disks (`unused0`, `unused1`, …) are now reported for both VMs and containers
- Fixed: unused/detached disks were incorrectly reported as "disk excluded from backup"
- Fixed: thin overcommit calculation was inflated by LXC bind mounts

---

## [1.10.0]

- Internal refactor for better performance and maintainability
- Improved async API calls throughout

---

## [1.9.1]

- Updated dependencies

---

## [1.9.0]

- Added .NET 10 support
- Improved error handling and null checks
- Added GitHub Actions publish workflows

---

## [1.7.0]

- Fixed ZFS and memory usage calculation errors

---

## [1.6.0]

- Improved memory and storage size display

---

## [1.5.3]

- Proxmox VE 8.2 compatibility fixes

---

## [1.5.0]

- Fixed snapshot checks

---

## [1.4.0]

- Added ignore rules with regex pattern matching
- Added JSON and HTML output formats
- Added API token support
- Added Ceph and subscription checks
- Added VM locked check
- Fixed OsType detection

---

## [1.0.0]

- Initial release
