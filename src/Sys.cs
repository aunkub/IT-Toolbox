using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace ITToolbox
{
    public class Health { public double Cpu, MemUsed, MemTotal; public int Threads; public string Os, Name, Ip; public TimeSpan Up; public List<(string drive, double used, double total)> Disks = new List<(string, double, double)>(); }

    public static class Sys
    {
        public static Health GetHealth(Target t)
        {
            if (t.Linux) return Lin.GetHealth(t);
            var cpu = Wmi.Q(t, "SELECT LoadPercentage,NumberOfLogicalProcessors FROM Win32_Processor");
            var o = Wmi.Q(t, "SELECT Caption,CSName,LastBootUpTime,TotalVisibleMemorySize,FreePhysicalMemory FROM Win32_OperatingSystem")[0];
            double total = Wmi.D(o, "TotalVisibleMemorySize") * 1024;
            return new Health
            {
                Os = Wmi.S(o, "Caption"), Name = Wmi.S(o, "CSName"), MemTotal = total, MemUsed = total - Wmi.D(o, "FreePhysicalMemory") * 1024,
                Up = Wmi.T(o, "LastBootUpTime") is DateTime b ? DateTime.Now - b : TimeSpan.Zero,
                Cpu = cpu.Select(p => Wmi.D(p, "LoadPercentage")).DefaultIfEmpty(0).Average(), Threads = (int)cpu.Sum(p => Wmi.D(p, "NumberOfLogicalProcessors")), Ip = t.IsLocal ? Net.PrimaryIP() : t.Host,
                Disks = Wmi.Q(t, "SELECT DeviceID,Size,FreeSpace FROM Win32_LogicalDisk WHERE DriveType=3").Where(d => Wmi.D(d, "Size") > 0).Select(d => (Wmi.S(d, "DeviceID"), Wmi.D(d, "Size") - Wmi.D(d, "FreeSpace"), Wmi.D(d, "Size"))).ToList()
            };
        }

        static DataTable Map(Target t, string wql, string cols, Func<System.Management.ManagementObject, object[]> row, string ns = "cimv2")
        {
            var r = Util.Tab(cols.Split('|'));
            foreach (var o in Wmi.Q(t, wql, ns)) r.Rows.Add(row(o));
            return r;
        }
        /// <summary>Windows ส่งวันที่ของ Hotfix เป็น เดือน/วัน/ปี เสมอ: 12/10/2026 จะถูกอ่านเป็น 12 ต.ค.</summary>
        internal static string Day(string s) => DateTime.TryParseExact(s, "M/d/yyyy", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d) && d.Year < 2400 ? d.ToString("yyyy-MM-dd") : s;
        static double Gb(double b) => Math.Round(b / Util.GB, 2);

        /// <summary>ทุกหมวดในครั้งเดียว: หมวดที่อ่านไม่ได้แสดงสาเหตุแทน แต่ถ้าหมวดแรกอ่านไม่ได้แปลว่าติดต่อเครื่องไม่ได้ จึงแจ้งทันที</summary>
        public static (string, DataTable)[] Report(Target t, Ctx x) => Inventory.Select((i, n) =>
        {
            x.Check(); x.Say("อ่าน" + i.name);
            try { return (i.name, i.get(t)); } catch (UserError e) when (n > 0) { var r = Util.Tab("อ่านไม่ได้"); r.Rows.Add(e.Message); return (i.name, r); }
        }).ToArray();
        /// <summary>หมวดเดียวกันทั้ง Windows และ Linux</summary>
        public static readonly (string name, Func<Target, DataTable> get)[] Inventory = new (string name, Func<Target, DataTable> get)[] {
            ("ภาพรวม", Overview),
            ("หน่วยความจำ", t => Map(t, "SELECT * FROM Win32_PhysicalMemory", "ช่อง|ความจุ (GB):n|ความเร็ว (MHz):i|ผู้ผลิต|Part number|Serial", o => new object[] { Wmi.S(o, "DeviceLocator"), Gb(Wmi.D(o, "Capacity")), (long)Wmi.D(o, "Speed"), Wmi.S(o, "Manufacturer"), Wmi.S(o, "PartNumber"), Wmi.S(o, "SerialNumber") })),
            ("ไดรฟ์", t => Map(t, "SELECT * FROM Win32_LogicalDisk WHERE DriveType=3", "ไดรฟ์|ชื่อ|ระบบไฟล์|ทั้งหมด (GB):n|ว่าง (GB):n|ว่าง (%):n|สัดส่วน:n", o => { double s = Wmi.D(o, "Size"), f = Wmi.D(o, "FreeSpace"); return new object[] { Wmi.S(o, "DeviceID"), Wmi.S(o, "VolumeName"), Wmi.S(o, "FileSystem"), Gb(s), Gb(f), s > 0 ? Math.Round(f * 100 / s, 1) : 0, s > 0 ? (s - f) * 100 / s : 0 }; })),
            ("ดิสก์จริง", t => Map(t, "SELECT * FROM Win32_DiskDrive", "รุ่น|เชื่อมต่อ|ความจุ (GB):n|สถานะ|Serial", o => new object[] { Wmi.S(o, "Model"), Wmi.S(o, "InterfaceType"), Gb(Wmi.D(o, "Size")), Wmi.S(o, "Status"), Wmi.S(o, "SerialNumber") })),
            ("เครือข่าย", Network),
            ("โปรแกรมที่ทำงาน", Processes),
            ("โปรแกรมที่ติดตั้ง", t => Apps.Table(Apps.List(t))),
            ("Services", t => Map(t, "SELECT * FROM Win32_Service", "ชื่อ|ชื่อที่แสดง|สถานะ|เริ่มแบบ|บัญชี|ไฟล์", o => new object[] { Wmi.S(o, "Name"), Wmi.S(o, "DisplayName"), Wmi.S(o, "State"), Wmi.S(o, "StartMode"), Wmi.S(o, "StartName"), Wmi.S(o, "PathName") })),
            ("Hotfix", t => Map(t, "SELECT * FROM Win32_QuickFixEngineering", "KB|ชนิด|ติดตั้งเมื่อ|ติดตั้งโดย", o => new object[] { Wmi.S(o, "HotFixID"), Wmi.S(o, "Description"), Day(Wmi.S(o, "InstalledOn")), Wmi.S(o, "InstalledBy") })),
            ("ผู้ใช้ในเครื่อง", t => Map(t, "SELECT * FROM Win32_UserAccount WHERE LocalAccount=TRUE", "ชื่อ|ชื่อเต็ม|สถานะ|ล็อก|รหัสผ่านหมดอายุ", o => new object[] { Wmi.S(o, "Name"), Wmi.S(o, "FullName"), Wmi.S(o, "Disabled") == "True" ? "ปิดใช้งาน" : "ใช้งาน", Wmi.S(o, "Lockout") == "True" ? "ล็อก" : "", Wmi.S(o, "PasswordExpires") == "True" ? "ใช่" : "ไม่" })),
            ("แชร์", t => Map(t, "SELECT * FROM Win32_Share", "ชื่อ|Path|คำอธิบาย", o => new object[] { Wmi.S(o, "Name"), Wmi.S(o, "Path"), Wmi.S(o, "Description") })),
        }.Select(i => (i.name, (Func<Target, DataTable>)(t => t.Linux ? Lin.Inventory[i.name](t) : i.get(t)))).ToArray();

        /// <summary>ชื่อรุ่นอย่าง 26H2 (WMI ไม่มีให้) ว่างถ้าอ่าน Registry ไม่ได้ เพราะเป็นข้อมูลเสริม</summary>
        internal static string Release(Target t) { try { return new Reg(t).Str(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "DisplayVersion"); } catch (Exception e) when (e is UserError || e is System.Management.ManagementException || e is System.Runtime.InteropServices.COMException || e is UnauthorizedAccessException) { return ""; } }
        static DataTable Overview(Target t)
        {
            var r = Util.Tab("รายการ", "ค่า");
            var os = Wmi.Q(t, "SELECT * FROM Win32_OperatingSystem")[0]; var cs = Wmi.Q(t, "SELECT * FROM Win32_ComputerSystem")[0];
            var cpu = Wmi.Q(t, "SELECT * FROM Win32_Processor"); var bios = Wmi.Q(t, "SELECT * FROM Win32_BIOS").FirstOrDefault();
            double mt = Wmi.D(os, "TotalVisibleMemorySize") / 1048576, mf = Wmi.D(os, "FreePhysicalMemory") / 1048576;
            var boot = Wmi.T(os, "LastBootUpTime");
            r.Rows.Add("ชื่อเครื่อง", Wmi.S(cs, "Name"));
            r.Rows.Add(Wmi.S(cs, "PartOfDomain") == "True" ? "Domain" : "Workgroup", Wmi.S(cs, Wmi.S(cs, "PartOfDomain") == "True" ? "Domain" : "Workgroup"));
            r.Rows.Add("ระบบปฏิบัติการ", $"{Wmi.S(os, "Caption")} {Wmi.S(os, "OSArchitecture")}");
            r.Rows.Add("เวอร์ชัน", Release(t) is var rel && rel != "" ? $"{rel} ({Wmi.S(os, "Version")})" : Wmi.S(os, "Version"));
            r.Rows.Add("ผู้ผลิต / รุ่น", $"{Wmi.S(cs, "Manufacturer")} {Wmi.S(cs, "Model")}");
            if (bios != null) r.Rows.Add("Serial / BIOS", $"{Wmi.S(bios, "SerialNumber")} / {Wmi.S(bios, "SMBIOSBIOSVersion")}");
            r.Rows.Add("CPU", $"{Wmi.S(cpu[0], "Name")} × {cpu.Count} ({cpu.Sum(c => Wmi.D(c, "NumberOfCores"))} cores / {cpu.Sum(c => Wmi.D(c, "NumberOfLogicalProcessors"))} threads)");
            r.Rows.Add("ใช้ CPU", $"{cpu.Average(c => Wmi.D(c, "LoadPercentage")):N0}%");
            r.Rows.Add("ใช้หน่วยความจำ", $"{mt - mf:N1} / {mt:N1} GB ({(mt > 0 ? (mt - mf) * 100 / mt : 0):N0}%)");
            r.Rows.Add("ผู้ใช้ที่ล็อกอิน", Wmi.S(cs, "UserName"));
            if (Wmi.T(os, "InstallDate") is DateTime ins) r.Rows.Add("ติดตั้งเมื่อ", ins.ToString("yyyy-MM-dd HH:mm"));
            if (boot is DateTime b) { var up = DateTime.Now - b; r.Rows.Add("เปิดเครื่องเมื่อ", $"{b:yyyy-MM-dd HH:mm} ({(int)up.TotalDays} วัน {up.Hours} ชม.)"); }
            return r;
        }

        static DataTable Network(Target t)
        {
            var r = Map(t, "SELECT * FROM Win32_NetworkAdapterConfiguration WHERE IPEnabled=TRUE", "การ์ด|IP|Subnet|Gateway|DNS|DHCP|MAC", o => new object[] { Wmi.S(o, "Description"), Wmi.S(o, "IPAddress"), Wmi.S(o, "IPSubnet"), Wmi.S(o, "DefaultIPGateway"), Wmi.S(o, "DNSServerSearchOrder"), Wmi.S(o, "DHCPEnabled") == "True" ? "ใช่ " + Wmi.S(o, "DHCPServer") : "ไม่", Wmi.S(o, "MACAddress") });
            var seen = string.Join(", ", r.Rows.Cast<DataRow>().Select(i => i["IP"])).Split(new[] { ", " }, StringSplitOptions.None); // WMI รุ่นเก่าไม่มีการ์ดเสมือนของ Hyper-V, WSL และ container
            try { foreach (var o in Wmi.Q(t, "SELECT * FROM MSFT_NetIPAddress", "StandardCimv2")) if (Wmi.D(o, "AddressFamily") == 2 && Wmi.D(o, "AddressState") == 4 && Wmi.D(o, "Store") == 1 && Wmi.S(o, "IPAddress") is var ip && !ip.StartsWith("127.") && !seen.Contains(ip)) r.Rows.Add(Wmi.S(o, "InterfaceAlias"), ip, "/" + Wmi.S(o, "PrefixLength"), "", "", "", ""); } catch (UserError) { }
            return r;
        }

        static DataTable Processes(Target t)
        {
            var r = Util.Tab("โปรแกรม", "PID:i", "CPU (%):n", "หน่วยความจำ (MB):n", "Threads:i", "ไฟล์");
            var cpu = new Dictionary<double, double>();
            double n = Math.Max(1, Wmi.Q(t, "SELECT NumberOfLogicalProcessors FROM Win32_Processor").Sum(c => Wmi.D(c, "NumberOfLogicalProcessors")));
            try { foreach (var o in Wmi.Q(t, "SELECT IDProcess,PercentProcessorTime FROM Win32_PerfFormattedData_PerfProc_Process")) cpu[Wmi.D(o, "IDProcess")] = Wmi.D(o, "PercentProcessorTime") / n; } catch (UserError) { }
            foreach (var o in Wmi.Q(t, "SELECT Name,ProcessId,WorkingSetSize,ThreadCount,ExecutablePath FROM Win32_Process"))
            {
                double id = Wmi.D(o, "ProcessId"); if (id == 0) continue; // System Idle Process
                r.Rows.Add(Wmi.S(o, "Name"), (long)id, cpu.TryGetValue(id, out var c) ? Math.Round(c, 1) : 0, Util.Mb(Wmi.D(o, "WorkingSetSize")), (long)Wmi.D(o, "ThreadCount"), Wmi.S(o, "ExecutablePath"));
            }
            r.DefaultView.Sort = "[หน่วยความจำ (MB)] DESC";
            return r;
        }

        /// <summary>เทียบ service ของสองเครื่อง: รายการที่ต่างกันอยู่บนสุด พร้อมสรุปหนึ่งบรรทัด</summary>
        public static (DataTable table, string summary) CompareServices(DataTable a, DataTable b, string an, string bn)
        {
            // service รายผู้ใช้มีรหัส session ต่อท้ายที่ไม่ตรงกันทุกเครื่อง เช่น CDPUserSvc_5f3a2
            Dictionary<string, string[]> Read(DataTable t) => t.Rows.Cast<DataRow>().GroupBy(r => Regex.Replace((string)r["ชื่อ"], "_[0-9a-f]{4,}$", "_*"), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => { var r = g.OrderBy(i => (string)i["สถานะ"] == "Running" ? 0 : 1).First(); return new[] { Regex.Replace((string)r["ชื่อที่แสดง"], "_[0-9a-f]{4,}$", ""), (string)r["สถานะ"], (string)r["เริ่มแบบ"] }; }, StringComparer.OrdinalIgnoreCase);
            var x = Read(a); var y = Read(b); var none = new[] { "", "", "" };
            var order = new[] { "สถานะต่างกัน", "เริ่มแบบต่างกัน", "มีเฉพาะ " + an, "มีเฉพาะ " + bn, "เหมือนกัน" };
            var rows = x.Keys.Union(y.Keys, StringComparer.OrdinalIgnoreCase).Select(k =>
            {
                bool ia = x.TryGetValue(k, out var p), ib = y.TryGetValue(k, out var q); p = p ?? none; q = q ?? none;
                return (k, p, q, d: !ib ? 2 : !ia ? 3 : p[1] != q[1] ? 0 : p[2] != q[2] ? 1 : 4);
            }).OrderBy(r => r.d).ThenBy(r => r.k, StringComparer.OrdinalIgnoreCase).ToList();
            var t2 = Util.Tab("ชื่อ", "ชื่อที่แสดง", "ผลเทียบ", "สถานะ " + an, "สถานะ " + bn, "เริ่มแบบ " + an, "เริ่มแบบ " + bn);
            foreach (var r in rows) t2.Rows.Add(r.k, r.p[0] != "" ? r.p[0] : r.q[0], order[r.d], r.p[1], r.q[1], r.p[2], r.q[2]);
            return (t2, $"{an} เทียบกับ {bn}: " + (rows.All(r => r.d == 4) ? "เหมือนกันทุกรายการ" : string.Join(" · ", order.Select((n, i) => (n, c: rows.Count(r => r.d == i))).Where(i => i.c > 0).Select(i => $"{i.n} {i.c:N0}"))));
        }

        // ---------- Firewall ----------
        public class Profile { public string Name, State, Inbound, From; public bool Active; }

        /// <summary>เครื่องนี้ใช้ ActiveStore (ผลจริงหลังรวม GPO/MDM); เครื่องอื่นอ่านจาก registry (Policy ชนะค่าในเครื่อง)</summary>
        public static (List<Profile> profiles, string service) Firewall(Target t)
        {
            if (t.Linux) { var l = Lin.Firewall(t); return (l.profiles, l.service); }
            var svc = Wmi.Q(t, "SELECT State FROM Win32_Service WHERE Name='MpsSvc'").Select(o => Wmi.S(o, "State")).FirstOrDefault() ?? "ไม่พบ";
            var list = t.IsLocal ? ActiveStore() : null;
            list = list ?? FromRegistry(new Reg(t));
            try
            {
                var active = Wmi.Q(t, "SELECT NetworkCategory FROM MSFT_NetConnectionProfile", "StandardCimv2").Select(o => new[] { "Public", "Private", "Domain" }[(int)Wmi.D(o, "NetworkCategory") % 3]).ToList();
                foreach (var p in list) p.Active = active.Contains(p.Name);
            }
            catch (UserError) { }
            return (list, svc);
        }
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int SHLoadIndirectString(string src, StringBuilder buf, int len, IntPtr reserved);
        static readonly Dictionary<string, string> Protocols = new Dictionary<string, string> { ["1"] = "ICMPv4", ["2"] = "IGMP", ["6"] = "TCP", ["17"] = "UDP", ["41"] = "IPv6", ["47"] = "GRE", ["58"] = "ICMPv6" };
        const string FwRoot = @"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\";
        public const string FwLocal = FwRoot + "FirewallRules";

        /// <summary>แยกกฎหนึ่งบรรทัดจาก registry (ไวยากรณ์ใน MS-GPFAS 2.2.2.19) ชื่อเดียวกันมีได้หลายค่า</summary>
        public static ILookup<string, string> FwParse(string rule) => rule.Split('|').Select(p => p.Split(new[] { '=' }, 2)).Where(p => p.Length == 2).ToLookup(p => Regex.Replace(p[0], @"^([LR](Port|A4|A6))2(_10|_20|_24|_25)?$", "$1"), p => p[1], StringComparer.OrdinalIgnoreCase);
        static string FwName(string n)
        {
            if (!n.StartsWith("@")) return n;
            var b = new StringBuilder(512); if (SHLoadIndirectString(Environment.ExpandEnvironmentVariables(n), b, b.Capacity, IntPtr.Zero) == 0 && b.Length > 0) return b.ToString();
            var m = Regex.Match(n, @"^@\{([^_?]+)"); return m.Success ? m.Groups[1].Value : n; // แอปจาก Store: ใช้ชื่อแพ็กเกจแทน
        }

        /// <summary>กฎที่เปิดใช้อยู่ทั้งหมด ทั้งที่ตั้งในเครื่องและมาจาก Group Policy/MDM</summary>
        public static DataTable FirewallRules(Target t, List<Profile> profiles, Ctx x)
        {
            if (t.Linux) return Lin.Firewall(t).rules;
            if (Wmi.Far(t)) return Wmi.Watch(t, () => FirewallRules(t, profiles, x));
            var r = Util.Tab("ชื่อกฎ", "ทิศทาง", "การทำงาน", "มีผลตอนนี้", "โปรโตคอล", "พอร์ต", "IP อีกฝั่ง", "โปรไฟล์", "โปรแกรม / Service", "ที่มา"); var reg = new Reg(t);
            var live = new HashSet<string>(profiles.Where(p => p.Active && p.State == "เปิด").Select(p => p.Name));
            var names = new Dictionary<string, string>(); // ชื่อกฎหลายกฎเก็บเป็นตำแหน่งในไฟล์ของเครื่องนั้น ซึ่งเครื่องนี้อาจไม่มี จึงถามชื่อจากเครื่องนั้น
            if (!t.IsLocal) try { foreach (var o in Wmi.Q(t, "SELECT InstanceID,DisplayName FROM MSFT_NetFirewallRule", "StandardCimv2")) names[Wmi.S(o, "InstanceID")] = Wmi.S(o, "DisplayName"); } catch (UserError e) when (!(e is Offline)) { }
            foreach (var (key, from) in new[] { (FwLocal, "ในเครื่อง"), (@"SOFTWARE\Policies\Microsoft\WindowsFirewall\FirewallRules", "Group Policy"), (FwRoot + @"Mdm\FirewallRules", "MDM") })
                foreach (var id in reg.Values(key))
                {
                    x.Check(); var f = FwParse(reg.Str(key, id)); string G(string n, string sep = ", ") => string.Join(sep, f[n]);
                    if (!G("Active").Equals("TRUE", StringComparison.OrdinalIgnoreCase)) continue;
                    if (r.Rows.Count % 50 == 0) x.Say($"อ่านกฎ Firewall ของ {t.Label} แล้ว {r.Rows.Count:N0} กฎ");
                    bool inb = G("Dir") == "In"; var pr = f["Profile"].ToList(); var proto = G("Protocol"); var port = G(inb ? "LPort" : "RPort"); var ip = string.Join(", ", f["RA4"].Concat(f["RA6"]).Distinct());
                    r.Rows.Add(FwName(names.TryGetValue(id, out var say) && say != "" ? say : G("Name")), inb ? "ขาเข้า" : "ขาออก", G("Action") == "Block" ? "บล็อก" : "อนุญาต", live.Count == 0 ? "ไม่" : pr.Count == 0 || pr.Any(live.Contains) ? "ใช่" : "ไม่",
                        proto == "" ? "ทั้งหมด" : Protocols.TryGetValue(proto, out var pn) ? pn : proto, port == "" ? "ทั้งหมด" : port, ip == "" ? "ทั้งหมด" : ip, pr.Count == 0 ? "ทั้งหมด" : string.Join(", ", pr),
                        string.Join(" · ", new[] { G("App"), G("Svc"), G("AppPkgId") != "" ? "แอปจาก Store" : "" }.Where(s => s != "")), from);
                }
            r.DefaultView.Sort = "[ทิศทาง] ASC, [มีผลตอนนี้] ASC, [ชื่อกฎ] ASC"; // ขาเข้าและที่มีผลอยู่บนสุด
            return r;
        }
        static List<Profile> ActiveStore()
        {
            var lines = new List<string>();
            var ps = "Get-NetFirewallProfile -PolicyStore ActiveStore | ForEach-Object { 'FW|{0}|{1}|{2}' -f $_.Name, $_.Enabled, $_.DefaultInboundAction }";
            try { Net.Command(@"WindowsPowerShell\v1.0\powershell.exe", "-NoProfile -NonInteractive -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(ps)), s => { lock (lines) lines.Add(s); }, new CancellationTokenSource(20000).Token); }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception || e is OperationCanceledException) { return null; }
            var r = lines.Where(l => l.StartsWith("FW|")).Select(l => l.Split('|')).Select(p => new Profile { Name = p[1], State = p[2] == "True" ? "เปิด" : p[2] == "False" ? "ปิด" : "ไม่ทราบ", Inbound = p[3] == "Allow" ? "อนุญาตทั้งหมด" : "บล็อก", From = "ค่าที่มีผลจริง" }).ToList();
            return r.Count == 3 ? r : null;
        }
        public static List<Profile> FromRegistry(Reg r) => new[] { ("Domain", "DomainProfile", "DomainProfile"), ("Private", "PrivateProfile", "StandardProfile"), ("Public", "PublicProfile", "PublicProfile") }.Select(p =>
        {
            string pol = @"SOFTWARE\Policies\Microsoft\WindowsFirewall\" + p.Item2, loc = @"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\" + p.Item3;
            int? g = r.Dword(pol, "EnableFirewall"), v = g ?? r.Dword(loc, "EnableFirewall"), inb = r.Dword(pol, "DefaultInboundAction") ?? r.Dword(loc, "DefaultInboundAction");
            return new Profile { Name = p.Item1, State = v == 1 ? "เปิด" : v == 0 ? "ปิด" : "ไม่ทราบ", Inbound = inb == 0 ? "อนุญาตทั้งหมด" : "บล็อก", From = g != null ? "Group Policy" : "ค่าในเครื่อง" };
        }).ToList();
    }
}
