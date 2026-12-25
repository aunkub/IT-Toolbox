using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace ITToolbox
{
    public class Health { public double Cpu, MemUsed, MemTotal; public string Os, Name; public TimeSpan Up; public List<(string drive, double used, double total)> Disks = new List<(string, double, double)>(); }

    public static class Sys
    {
        public static Health GetHealth(Target t)
        {
            var o = Wmi.Q(t, "SELECT Caption,CSName,LastBootUpTime,TotalVisibleMemorySize,FreePhysicalMemory FROM Win32_OperatingSystem")[0];
            double total = Wmi.D(o, "TotalVisibleMemorySize") * 1024;
            return new Health
            {
                Os = Wmi.S(o, "Caption"), Name = Wmi.S(o, "CSName"), MemTotal = total, MemUsed = total - Wmi.D(o, "FreePhysicalMemory") * 1024,
                Up = Wmi.T(o, "LastBootUpTime") is DateTime b ? DateTime.Now - b : TimeSpan.Zero,
                Cpu = Wmi.Q(t, "SELECT LoadPercentage FROM Win32_Processor").Select(p => Wmi.D(p, "LoadPercentage")).DefaultIfEmpty(0).Average(),
                Disks = Wmi.Q(t, "SELECT DeviceID,Size,FreeSpace FROM Win32_LogicalDisk WHERE DriveType=3").Where(d => Wmi.D(d, "Size") > 0).Select(d => (Wmi.S(d, "DeviceID"), Wmi.D(d, "Size") - Wmi.D(d, "FreeSpace"), Wmi.D(d, "Size"))).ToList()
            };
        }

        static DataTable Map(Target t, string wql, string cols, Func<System.Management.ManagementObject, object[]> row, string ns = "cimv2")
        {
            var r = Util.Tab(cols.Split('|'));
            foreach (var o in Wmi.Q(t, wql, ns)) r.Rows.Add(row(o));
            return r;
        }
        static double Gb(double b) => Math.Round(b / Util.GB, 2);

        /// <summary>ทุกหมวดในครั้งเดียว: หมวดที่อ่านไม่ได้แสดงสาเหตุแทน แต่ถ้าหมวดแรกอ่านไม่ได้แปลว่าติดต่อเครื่องไม่ได้ จึงแจ้งทันที</summary>
        public static (string, DataTable)[] Report(Target t, Ctx x) => Inventory.Select((i, n) =>
        {
            x.Check(); x.Say("อ่าน" + i.name);
            try { return (i.name, i.get(t)); } catch (UserError e) when (n > 0) { var r = Util.Tab("อ่านไม่ได้"); r.Rows.Add(e.Message); return (i.name, r); }
        }).ToArray();
        public static readonly (string name, Func<Target, DataTable> get)[] Inventory = {
            ("ภาพรวม", Overview),
            ("หน่วยความจำ", t => Map(t, "SELECT * FROM Win32_PhysicalMemory", "ช่อง|ความจุ (GB):n|ความเร็ว (MHz):i|ผู้ผลิต|Part number|Serial", o => new object[] { Wmi.S(o, "DeviceLocator"), Gb(Wmi.D(o, "Capacity")), (long)Wmi.D(o, "Speed"), Wmi.S(o, "Manufacturer"), Wmi.S(o, "PartNumber"), Wmi.S(o, "SerialNumber") })),
            ("ไดรฟ์", t => Map(t, "SELECT * FROM Win32_LogicalDisk WHERE DriveType=3", "ไดรฟ์|ชื่อ|ระบบไฟล์|ทั้งหมด (GB):n|ว่าง (GB):n|สัดส่วน:n", o => { double s = Wmi.D(o, "Size"), f = Wmi.D(o, "FreeSpace"); return new object[] { Wmi.S(o, "DeviceID"), Wmi.S(o, "VolumeName"), Wmi.S(o, "FileSystem"), Gb(s), Gb(f), s > 0 ? (s - f) * 100 / s : 0 }; })),
            ("ดิสก์จริง", t => Map(t, "SELECT * FROM Win32_DiskDrive", "รุ่น|เชื่อมต่อ|ความจุ (GB):n|สถานะ|Serial", o => new object[] { Wmi.S(o, "Model"), Wmi.S(o, "InterfaceType"), Gb(Wmi.D(o, "Size")), Wmi.S(o, "Status"), Wmi.S(o, "SerialNumber") })),
            ("เครือข่าย", t => Map(t, "SELECT * FROM Win32_NetworkAdapterConfiguration WHERE IPEnabled=TRUE", "การ์ด|IP|Subnet|Gateway|DNS|DHCP|MAC", o => new object[] { Wmi.S(o, "Description"), Wmi.S(o, "IPAddress"), Wmi.S(o, "IPSubnet"), Wmi.S(o, "DefaultIPGateway"), Wmi.S(o, "DNSServerSearchOrder"), Wmi.S(o, "DHCPEnabled") == "True" ? "ใช่ " + Wmi.S(o, "DHCPServer") : "ไม่", Wmi.S(o, "MACAddress") })),
            ("โปรแกรมที่ทำงาน", Processes),
            ("โปรแกรมที่ติดตั้ง", t => Apps.Table(Apps.List(t))),
            ("บริการ", t => Map(t, "SELECT * FROM Win32_Service", "ชื่อ|ชื่อที่แสดง|สถานะ|เริ่มแบบ|บัญชี|ไฟล์", o => new object[] { Wmi.S(o, "Name"), Wmi.S(o, "DisplayName"), Wmi.S(o, "State"), Wmi.S(o, "StartMode"), Wmi.S(o, "StartName"), Wmi.S(o, "PathName") })),
            ("Hotfix", t => Map(t, "SELECT * FROM Win32_QuickFixEngineering", "KB|ชนิด|ติดตั้งเมื่อ|ติดตั้งโดย", o => new object[] { Wmi.S(o, "HotFixID"), Wmi.S(o, "Description"), Wmi.S(o, "InstalledOn"), Wmi.S(o, "InstalledBy") })),
            ("ผู้ใช้ในเครื่อง", t => Map(t, "SELECT * FROM Win32_UserAccount WHERE LocalAccount=TRUE", "ชื่อ|ชื่อเต็ม|สถานะ|ล็อก|รหัสผ่านหมดอายุ", o => new object[] { Wmi.S(o, "Name"), Wmi.S(o, "FullName"), Wmi.S(o, "Disabled") == "True" ? "ปิดใช้งาน" : "ใช้งาน", Wmi.S(o, "Lockout") == "True" ? "ล็อก" : "", Wmi.S(o, "PasswordExpires") == "True" ? "ใช่" : "ไม่" })),
            ("แชร์", t => Map(t, "SELECT * FROM Win32_Share", "ชื่อ|Path|คำอธิบาย", o => new object[] { Wmi.S(o, "Name"), Wmi.S(o, "Path"), Wmi.S(o, "Description") })),
        };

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
            r.Rows.Add("เวอร์ชัน", Wmi.S(os, "Version"));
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

        // ---------- Firewall ----------
        public class Profile { public string Name, State, Inbound, From; public bool Active; }

        /// <summary>เครื่องนี้ใช้ ActiveStore (ผลจริงหลังรวม GPO/MDM); เครื่องอื่นอ่านจาก registry (Policy ชนะค่าในเครื่อง)</summary>
        public static (List<Profile> profiles, string service) Firewall(Target t)
        {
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
