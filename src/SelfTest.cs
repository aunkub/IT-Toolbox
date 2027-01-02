using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace ITToolbox
{
    /// <summary>ทดสอบทุกฟังก์ชันบนเครื่องจริง: สร้าง/ลบเฉพาะข้อมูลทดสอบของตัวเอง ไม่แตะข้อมูลผู้ใช้</summary>
    public static class SelfTest
    {
        static void Is(bool ok, string what) { if (!ok) throw new Exception("ผลไม่ตรง: " + what); }
        static void Eq<T>(T a, T b, string what) { if (!Equals(a, b)) throw new Exception($"{what}: ได้ {a} ควรเป็น {b}"); }
        static void Bad(Action a, string what) { try { a(); } catch (UserError) { return; } throw new Exception("ควรปฏิเสธ " + what); }

        public static DataTable Run(Ctx x)
        {
            var t = Util.Tab("หมวด", "รายการทดสอบ", "ผล", "รายละเอียด"); var me = new Target();
            void T(string g, string n, Func<string> f) { x.Check(); x.Say("ทดสอบ " + n); try { t.Rows.Add(g, n, "สำเร็จ", f()); } catch (OperationCanceledException) { throw; } catch (Exception e) { t.Rows.Add(g, n, "ไม่สำเร็จ", e.Message); } }

            T("สแกนเครือข่าย", "แปลงช่วง IP", () => { Eq(Net.ParseRange("192.168.1.0/24").Count, 254, "/24"); Eq(Net.ParseRange("10.0.0.5-7, 10.0.0.7").Count, 3, "ช่วง+ซ้ำ"); Eq(Net.ParseRange("255.255.255.255").Count, 1, "IP สุดท้าย"); foreach (var b in new[] { "", "1.2.3", "10.0.0.9-2", "10.0.0.0/8", "1.2.3.4-x" }) Bad(() => Net.ParseRange(b), b); return "ถูกต้อง 3 แบบ ปฏิเสธค่าผิด 5 แบบ"; });
            T("สแกนเครือข่าย", "อ่านรุ่น Windows จาก NTLM", () => { var n = Ntlm.Parse(FakeChallenge("PC01", 20348)); Eq(n.Name, "PC01", "ชื่อ"); Is(Ntlm.OsName(n).Contains("Server 2022"), Ntlm.OsName(n)); Is(Ntlm.OsName(Ntlm.Parse(FakeChallenge("PC01", 26100))).Contains("24H2 ขึ้นไป"), "26H2 แจ้ง 26100"); Is(Ntlm.Parse(new byte[80]) == null, "ข้อมูลเสีย"); return Ntlm.OsName(n); });
            T("สแกนเครือข่าย", "เลือกช่องทางอ่านเครื่องที่พบ", () => { const string guess = "Linux / macOS / Android / อุปกรณ์"; Eq(Net.Way(false, "", guess), "", "มือถือ"); Eq(Net.Way(false, "80 HTTP, 443 HTTPS", guess), "", "เราเตอร์"); Eq(Net.Way(false, "445 SMB, 135 RPC, 80 HTTP", "Windows 11"), "windows", "Windows"); Eq(Net.Way(false, "135 RPC, 22 SSH", "Windows 11"), "windows", "Windows ที่มี SSH"); Eq(Net.Way(false, "22 SSH", "Ubuntu"), "linux", "Linux"); Eq(Net.Way(true, "", ""), "windows", "เครื่องนี้"); return "6 แบบ"; });
            T("สแกนเครือข่าย", "สแกนเครื่องนี้", () => { var r = Net.Scan(new List<IPAddress> { IPAddress.Parse(Net.PrimaryIP()) }, false, me, x); Eq(r.Rows.Count, 1, "จำนวนเครื่อง"); Is(((string)r.Rows[0]["ระบบปฏิบัติการ"]).Contains(Sys.Release(me)) && (string)r.Rows[0]["ที่มาของ OS"] == "WMI (แม่นยำ)", "รุ่นของเครื่องนี้ต้องตรงกับ winver"); return $"{r.Rows[0]["IP"]} · {r.Rows[0]["ชื่อเครื่อง"]} · {r.Rows[0]["ระบบปฏิบัติการ"]}"; });
            T("แผนภาพเชื่อมต่อ", "รวมเส้นที่เห็นจากสองฝั่ง", () => { var m = Net.BuildMap(SampleHosts(), false, true); Eq(m.Count, 3, "จำนวนเส้น"); var sql = m.Single(c => c.Port == 1433); Eq(sql.Src + ">" + sql.Dst, "10.0.0.10>10.0.0.20", "ทิศทาง"); Eq(sql.Count, 2, "จำนวน"); Eq(sql.SrcProc + ">" + sql.DstProc, "app.exe>sqlservr.exe", "โปรแกรม"); Is(m.Any(c => c.Dst == "Internet"), "รวม Internet"); Eq(Net.BuildMap(SampleHosts(), true, false).Count, 1, "เฉพาะที่เลือก"); return "ทิศทาง จำนวน และโปรแกรมถูกต้อง"; });
            T("แผนภาพเชื่อมต่อ", "อ่านการเชื่อมต่อจริง", () => $"{Net.TcpRows(me).Count} แถว");
            T("ทดสอบเครือข่าย", "Ping", () => { var l = new List<string>(); int c = Net.Command("ping.exe", "-n 1 127.0.0.1", s => { lock (l) l.Add(s); }, CancellationToken.None); Eq(c, 0, "exit code"); return l.FirstOrDefault(s => s.Contains("127.0.0.1")) ?? ""; });
            T("ทดสอบเครือข่าย", "Telnet / พอร์ตเปิด-ปิด", () => { var s = new TcpListener(IPAddress.Loopback, 0); s.Start(); int p = ((IPEndPoint)s.LocalEndpoint).Port; Eq(Net.TcpTest("127.0.0.1", p, 2000).state, "Open", "พอร์ตเปิด"); s.Stop(); var c = Net.TcpTest("127.0.0.1", p, 4000).state; Eq(c, "Closed", "พอร์ตปิด"); return "Open และ Closed ถูกต้อง"; });
            T("ทดสอบเครือข่าย", "กันคำสั่งแฝงในช่อง IP", () => { foreach (var b in new[] { "8.8.8.8 & del x", "-t", "/all", "a|b", "a\"b" }) Bad(() => Target.CleanHost(b), b); return Target.CleanHost(" srv-01.corp.local "); });
            T("พอร์ต", "แปลงรายการพอร์ต", () => { Eq(string.Join(",", Net.ParsePorts("443, 80,20-22")), "20,21,22,80,443", "พอร์ต"); foreach (var b in new[] { "0", "70000", "5-1", "x", "" }) Bad(() => Net.ParsePorts(b), b); return "ถูกต้อง"; });
            T("พอร์ต", "พอร์ตที่ใช้งานในเครื่อง", () => { var r = Net.UsedPorts(me, x); Is(r.Rows.Count > 0, "ต้องมีอย่างน้อย 1 พอร์ต"); return $"{r.Rows.Count} พอร์ต"; });
            foreach (var i in Sys.Inventory) T("Inventory", i.name, () => $"{i.get(me).Rows.Count} รายการ");
            T("Inventory", "วันที่ของ Hotfix", () => { Eq(Sys.Day("12/9/2026"), "2026-12-09", "เดือนมาก่อนวัน"); Eq(Sys.Day(""), "", "ไม่มีวันที่"); return Sys.Day("12/9/2026"); });
            T("Firewall", "สถานะ 3 โปรไฟล์", () => { var (p, s) = Sys.Firewall(me); Eq(p.Count, 3, "โปรไฟล์"); return string.Join(" · ", p.Select(i => $"{i.Name}={i.State}")) + $" · service {s}"; });
            T("Firewall", "อ่านกฎที่เปิดใช้", () =>
            {
                var f = Sys.FwParse(@"v2.31|Action=Allow|Active=TRUE|Dir=In|Protocol=6|Profile=Domain|Profile=Private|LPort=80|LPort2_10=5000-5010|RA4=LocalSubnet|RA42=10.0.0.0/255.0.0.0|App=C:\a b\x.exe|Name=ทดสอบ|");
                Eq(string.Join(",", f["LPort"]), "80,5000-5010", "พอร์ต"); Eq(string.Join(",", f["RA4"]), "LocalSubnet,10.0.0.0/255.0.0.0", "IP"); Eq(f["Profile"].Count(), 2, "โปรไฟล์"); Eq(f["App"].Single(), @"C:\a b\x.exe", "โปรแกรม");
                var r = Sys.FirewallRules(me, Sys.Firewall(me).profiles, x); return $"{r.Rows.Count} กฎ";
            });
            T("Services", "เปรียบเทียบสองเครื่อง", () =>
            {
                DataTable S(params string[] rows) { var d = Util.Tab("ชื่อ", "ชื่อที่แสดง", "สถานะ", "เริ่มแบบ"); foreach (var i in rows) { var c = i.Split('|'); d.Rows.Add(c[0], c[0], c[1], c[2]); } return d; }
                var (r, note) = Sys.CompareServices(S("Spooler|Running|Auto", "DHCP|Running|Auto", "BITS|Stopped|Manual", "OnlyA|Running|Auto", "CDPUserSvc_5f3a2|Running|Auto"), S("spooler|Stopped|Auto", "DHCP|Running|Auto", "BITS|Stopped|Auto", "CDPUserSvc_77b1c|Running|Auto"), "C01", "C02");
                Eq(string.Join(",", r.Rows.Cast<DataRow>().Select(i => i["ผลเทียบ"])), "สถานะต่างกัน,เริ่มแบบต่างกัน,มีเฉพาะ C01,เหมือนกัน,เหมือนกัน", "ผลเทียบ"); Eq((string)r.Rows[0]["สถานะ C02"], "Stopped", "ค่าเครื่องที่สอง"); return note;
            });
            T("Log", "ฐานความรู้และการจัดกลุ่ม", () => { var a = Logs.Analyze(SampleEvents()); Eq(a.DefaultView.Count, 3, "กลุ่ม"); Eq((string)a.DefaultView[0]["ระดับ"], "วิกฤต", "เรียงตามความรุนแรง"); Is(!Logs.Lookup("OtherSource", 41).Known, "ID ตรงแต่คนละ Source ต้องไม่จับคู่"); return $"{Logs.KbCount} กฎ"; });
            T("Log", "อ่าน System log จริง", () => { var e = EventReader.Read(me, "System", null, 720, true, x, out _); var a = Logs.Analyze(e); return $"{e.Count} เหตุการณ์ {a.Rows.Count} กลุ่ม"; });
            T("Log", "อ่าน Security log จริง", () => $"{EventReader.Read(me, "Security", null, 24, true, x, out _).Count} เหตุการณ์");
            T("ความปลอดภัย", "ห้ามลบโฟลเดอร์ระบบ", () =>
            {
                foreach (var p in new[] { @"C:\", @"C:\Windows", @"C:\Windows\System32\x.dll", @"\\srv\C$\Windows\System32", @"C:\Program Files", @"C:\PROGRA~1", @"C:\Users", @"C:\Users\bob", @"C:\Users\bob\AppData", @"C:\Users\bob\AppData\Local\Temp", @"C:\ProgramData\Microsoft\x", @"C:\ProgramData\Microsoft\Windows\Start Menu\Programs", @"C:\ProgramData\Microsoft\Windows\Start Menu\Programs\Startup", @"C:\x\..\Windows", @"D:\", "", @"C:\pagefile.sys", @"\\srv\C$", @"c:\windows ", @"C:/Windows" }) Is(Disk.IsProtected(p), "ต้องป้องกัน " + p);
                foreach (var p in new[] { @"C:\Program Files\Foo", @"C:\Users\bob\Downloads\a.iso", @"D:\Backup\old", @"\\srv\C$\Temp\a", @"C:\WindowsOld2", @"C:\ProgramData\Microsoft\Windows\Start Menu\Programs\Foo\Foo.lnk", @"C:\Users\bob\AppData\Local\Foo" }) Is(!Disk.IsProtected(p), "ต้องลบได้ " + p); return "27 กรณี";
            });
            T("กลุ่ม", "เปลี่ยนชื่อ", () => { var g = new List<Member>(); Groups.Add(g, "a", false, "PC1 PC2"); Groups.Add(g, "b", false, "PC3"); Bad(() => Groups.Rename(g, "a", "B"), "ชื่อซ้ำ"); Bad(() => Groups.Rename(g, "a", "  "), "ชื่อว่าง"); Eq(Groups.Rename(g, "a", " A  1 "), "A 1", "ชื่อใหม่"); Eq(string.Join(",", g.Select(m => m.Group)), "A 1,A 1,b", "ทุกเครื่องในกลุ่ม"); Eq(Groups.Rename(g, "b", "B"), "B", "เปลี่ยนตัวพิมพ์"); return "ไม่รวมกับกลุ่มอื่น"; });
            T("กลุ่ม", "เพิ่มเครื่องหลายแบบ", () => { var g = new List<Member>(); Eq(Groups.Add(g, " บัญชี  1 ", false, "PC1, pc1;PC2\n10.0.0.5"), 3, "ตัดชื่อซ้ำ"); Eq(g[0].Group, "บัญชี 1", "ชื่อกลุ่ม"); Eq(Groups.Add(g, "บัญชี 1", true, "PC1 web1"), 1, "เพิ่มเฉพาะเครื่องใหม่"); Is(g[0].Linux && !g[1].Linux, "เปลี่ยนระบบของเครื่องเดิม"); return "4 เครื่อง"; });
            var dir = Path.Combine(Path.GetTempPath(), "ITTB_" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(Path.Combine(dir, "root", "a", "b")); string R(string s) => Path.Combine(dir, "root", s); var old = DateTime.Now.AddDays(-10);
                File.WriteAllBytes(R("big.bin"), new byte[3 << 20]); File.WriteAllBytes(R(@"a\mid.log"), new byte[1 << 20]); File.WriteAllBytes(R(@"a\b\old.tmp"), new byte[1000]); File.SetCreationTime(R(@"a\b\old.tmp"), old); File.SetLastWriteTime(R(@"a\b\old.tmp"), old);
                T("ติดตั้ง", "เทียบโปรแกรมก่อนและหลัง", () =>
                {
                    App A(string key, string name, string ver) => new App { Key = key, Name = name, Version = ver, Uninstall = "" }; Eq(Installer.Bare("7-Zip 23.01 (x64)"), Installer.Bare("7-Zip 24.08 (x64)"), "ชื่อที่ต่างกันแค่เวอร์ชัน"); Is(Installer.Bare("SQL Server 2019") != Installer.Bare("SQL Server 2022"), "ปีเป็นส่วนของชื่อ");
                    var b = new List<App> { A(@"HKLM\{1}", "App 1.0", "1.0"), A(@"HKLM\same", "Same", "5"), A(@"HKLM\ed", "Editor", "1") }; var d = Installer.Diff(b, new List<App> { A(@"HKLM\{2}", "App 2.0", "2.0"), A(@"hklm\SAME", "Same", "5"), A(@"HKLM\ed", "Editor", "2"), A(@"HKLM\vc", "Visual C++ Redistributable", "14") });
                    Eq(string.Join(",", d.Select(c => $"{c.Name}:{c.From}>{c.To}")), "App 2.0:1.0>2.0,Editor:1>2,Visual C++ Redistributable:>14", "รายการที่เปลี่ยน"); d.Reverse(); Eq(Installer.Main(d, new Package { Product = "App 2.0" }).Name, "App 2.0", "ตรงชื่อ"); Eq(Installer.Main(d, new Package { Code = "{2}" }).Name, "App 2.0", "ตรงรหัส .msi"); Eq(Installer.Main(d, new Package()).Name, "Editor", "ข้ามตัวประกอบ"); return "จับคู่เวอร์ชันเดิมกับใหม่ถูกต้อง";
                });
                T("ติดตั้ง", "ประวัติและแผนย้อนกลับ", () =>
                {
                    Installer.TestDir = Path.Combine(dir, "pack"); try
                    {
                        Done D(string from, string to, string pack) { var i = new Done { Host = "pc1", Name = "App " + to, From = from, To = to, Pack = pack, Quiet = true, When = DateTime.Now.AddMinutes(to == "1.0" ? -1 : 0) }; Installer.Save(i); return i; }
                        Directory.CreateDirectory(Path.Combine(Installer.TestDir, "files", "p1")); D("", "1.0", "p1"); var n = D("1.0", "2.0", "p2"); var h = Installer.History(); Eq(h.Count, 2, "จำนวน"); Eq(h[0].Id, n.Id, "ใหม่สุดก่อน"); Eq(Installer.Plan(n, h, false), (true, "ถอนแล้วลง 1.0 คืน"), "มีไฟล์เดิม"); Eq(Installer.Plan(n, h, true).how, "ถอนออก", "เลือกถอนออก"); Eq(Installer.Plan(h[1], h, false).how, "ถอนออก", "ติดตั้งครั้งแรก"); string Can() => string.Join(",", Installer.Latest(h).Select(i => i.To)); Eq(Can(), "2.0", "แสดงเฉพาะครั้งล่าสุด"); n = h[0]; n.Undone = "x"; Eq(Can(), "1.0", "ย้อนแล้วเห็นครั้งก่อนหน้า"); n.Undone = "x (ถอนออก)"; Eq(Can(), "", "ถอนออกแล้วไม่เหลือให้ย้อน"); n.Undone = "";
                        var one = Path.Combine(dir, "one.msi"); File.WriteAllText(one, "x"); using (var c = new System.Threading.CancellationTokenSource()) { c.Cancel(); var half = new Package { Files = Parcel.Read(one, x) }; try { Installer.Keep(half, new Ctx { Ct = c.Token }); Is(false, "ยกเลิกแล้วต้องหยุด"); } catch (OperationCanceledException) { } } Eq(Directory.GetDirectories(Path.Combine(Installer.TestDir, "files")).Length, 1, "ไม่ทิ้งสำเนาครึ่งเดียว");
                        Directory.Delete(Path.Combine(Installer.TestDir, "files", "p1")); Is(!Installer.Plan(n, h, false).ok, "ไม่มีไฟล์เดิมต้องลงคืนไม่ได้"); n.Undone = "x"; Installer.Save(n); Is(!Installer.Plan(Installer.History()[0], h, true).ok, "ย้อนซ้ำไม่ได้"); File.WriteAllText(Path.Combine(Installer.TestDir, "log", "cut.xml"), "<Done"); Eq(Installer.History().Count, 2, "ไฟล์ที่เขียนไม่จบ"); return "บอกก่อนย้อนได้ถูกต้อง";
                    }
                    finally { Installer.TestDir = null; }
                });
                T("ติดตั้ง", "คำสั่งเงียบของ .exe", () => { var f = Path.Combine(dir, "s.exe"); string G(string t) { File.WriteAllText(f, "MZ....." + t); return Package.Guess(f); } Eq(G("Nullsoft.NSIS.exehead"), "/S", "NSIS"); Is(G("JR.Inno.Setup").StartsWith("/VERYSILENT"), "Inno"); Eq(G("other"), "", "ไม่รู้จัก"); try { Package.Read(f, false, "", x); } catch (UserError) { return "ตัวที่ไม่รู้จักต้องระบุเอง"; } throw new Exception("ต้องไม่รับ .exe ที่ไม่มีคำสั่งเงียบ"); });
                T("พื้นที่ดิสก์", "รวมขนาดและเรียงใหญ่ไปเล็ก", () => { var d = Disk.Scan(R(""), x); Eq(d.Dirs[d.Root], (4L << 20) + 1000, "ขนาดรวม"); var c = Disk.Children(d, d.Root); Eq((string)c.DefaultView[0]["ชื่อ"], "big.bin", "อันดับ 1"); Eq(d.Top[0].Name, "big.bin", "ไฟล์ใหญ่สุด"); return "4 MB 3 ไฟล์ ถูกต้อง"; });
                T("พื้นที่ดิสก์", "กางโฟลเดอร์แบบ Tree และปรับขนาดหลังลบ", () =>
                {
                    var d = Disk.Scan(R(""), x); var c = Disk.Children(d, d.Root); string Names() => string.Join(",", c.Rows.Cast<DataRow>().Select(r => (string)r["ชื่อ"])); DataRow Row(string n) => c.Rows.Cast<DataRow>().Single(r => (string)r["ชื่อ"] == n);
                    Row("big.bin")["เลือก"] = true; Disk.Toggle(d, c, Row("a")); Disk.Toggle(d, c, Row("b")); Eq(Names(), "big.bin,a,mid.log,b,old.tmp", "กาง 2 ชั้น"); Is((bool)Row("big.bin")["เลือก"], "ที่ติ๊กไว้ต้องอยู่");
                    Disk.Removed(d, c, new List<(string, long)> { (R(@"a\b"), 1000) }); Eq(Names(), "big.bin,a,mid.log", "ลบโฟลเดอร์ย่อย"); Eq(d.Dirs[R("a")], 1L << 20, "ขนาดของแม่"); Disk.Toggle(d, c, Row("a")); Eq(Names(), "big.bin,a", "พับ");
                    d = Disk.Scan(R(""), x); Disk.Rebuild(d, c); Disk.Toggle(d, c, Row("a")); Disk.Toggle(d, c, Row("b")); File.WriteAllBytes(R(@"a\new.bin"), new byte[5 << 20]); File.Delete(R(@"a\mid.log")); // แก้จากโปรแกรมอื่น แล้วสแกนซ้ำเฉพาะ a
                    Disk.Merge(d, R("a"), Disk.Scan(R("a"), x)); Disk.Rebuild(d, c); Eq(Names(), "a,new.bin,b,old.tmp,big.bin", "สแกนซ้ำ"); Is((bool)Row("big.bin")["เลือก"], "ที่ติ๊กไว้ต้องอยู่"); Eq(d.Dirs[d.Root], (8L << 20) + 1000, "ขนาดรวมหลังสแกนซ้ำ"); Eq(d.Top[0].Name, "new.bin", "ไฟล์ใหญ่สุดหลังสแกนซ้ำ");
                    Disk.Merge(d, R("a"), null); Eq(d.Dirs[d.Root], 3L << 20, "โฟลเดอร์ที่ถูกลบไปแล้ว"); File.Delete(R(@"a\new.bin")); File.WriteAllBytes(R(@"a\mid.log"), new byte[1 << 20]);
                    var od = new List<string> { @"C:\U\OneDrive" }; Is(Disk.Synced(@"C:\U\OneDrive\a", od) && Disk.Synced(@"C:\U", od) && !Disk.Synced(@"C:\U\OneDrive2", od), "OneDrive"); return "กาง พับ และลบโฟลเดอร์ย่อยถูกต้อง";
                });
                T("ส่งไฟล์", "ตรวจต้นฉบับ ถามก่อนเขียนทับ และไม่ส่งเข้าโฟลเดอร์ระบบ", () =>
                {
                    string src = Path.Combine(dir, "ส่ง 1"), to = Path.Combine(dir, "รับ"), got = Path.Combine(to, "ส่ง 1"); Directory.CreateDirectory(Path.Combine(src, "ว่าง")); File.WriteAllText(Path.Combine(src, "ก.txt"), "ใหม่"); File.WriteAllBytes(Path.Combine(src, "b.bin"), new byte[3 << 20]);
                    void Junction(string link, string real) { using (var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{real}\"") { UseShellExecute = false, CreateNoWindow = true })) { p.WaitForExit(); Eq(p.ExitCode, 0, "mklink"); } }
                    void No<E>(Action a, string why) where E : Exception { try { a(); } catch (E) { return; } throw new Exception("ต้องไม่ส่ง: " + why); }
                    Junction(Path.Combine(src, "ลิงก์"), R("a")); var p1 = Parcel.Read(src, x); Eq($"{p1.Files.Count} {p1.Dirs.Count} {p1.Links}", "2 2 1", "ไฟล์ โฟลเดอร์ ลิงก์"); p1.Send(me, to, false, x); Eq(File.ReadAllText(Path.Combine(got, "ก.txt")), "ใหม่", "เนื้อหา"); Is(Directory.Exists(Path.Combine(got, "ว่าง")) && !Directory.Exists(Path.Combine(got, "ลิงก์")), "โฟลเดอร์ว่างต้องมี ลิงก์ต้องไม่มี");
                    File.WriteAllText(Path.Combine(got, "ก.txt"), "เดิม"); File.Delete(Path.Combine(got, "b.bin")); No<TakenError>(() => p1.Send(me, to, false, x), "มีไฟล์เดิม"); Is(File.ReadAllText(Path.Combine(got, "ก.txt")) == "เดิม" && !File.Exists(Path.Combine(got, "b.bin")), "ยังไม่ตกลงต้องไม่เขียนอะไรเลย"); p1.Send(me, to, true, x); Eq(File.ReadAllText(Path.Combine(got, "ก.txt")), "ใหม่", "เขียนทับ");
                    File.WriteAllText(Path.Combine(src, "ก.txt"), "แก้หลังอ่าน"); No<UserError>(() => p1.Send(me, to, true, x), "ไม่ตรงกับต้นฉบับ"); Eq(File.ReadAllText(Path.Combine(got, "ก.txt")), "ใหม่", "ของเดิมต้องอยู่ครบ");
                    using (var c = new System.Threading.CancellationTokenSource()) No<OperationCanceledException>(() => p1.Send(me, to, true, new Ctx { Ct = c.Token }, n => c.Cancel()), "ยกเลิก"); Eq(Directory.GetFiles(to, ".ittb-*", SearchOption.AllDirectories).Length, 0, "ไฟล์ชั่วคราวค้าง");
                    var j = Path.Combine(dir, "ทางลัด"); Junction(j, R("a")); No<UserError>(() => p1.Send(me, j, true, x), "ปลายทางเป็นลิงก์"); foreach (var d in new[] { @"C:\Windows", @"C:\Windows\Temp", @"C:\x\..\Windows", "Deploy", @"C:Deploy", @"\\srv\c$\x", @"C:\a:b", @"C:\a.\b" }) No<UserError>(() => p1.Send(me, d, true, x), d); foreach (var d in new[] { j, Path.Combine(src, "ลิงก์") }) Directory.Delete(d); Eq(Directory.GetFileSystemEntries(R("a")).Length, 2, "ของหลังลิงก์ต้องไม่ถูกแตะ"); return p1.Label;
                });
                T("ตั้งเวลา", "ช่วงเวลาที่เครื่องอื่น", () =>
                {
                    var now = new DateTime(2026, 12, 28, 15, 0, 0); var w = When.Parse("2026-12-28 22:00", "05:00", true, now); DateTime U(int day, int h, int m) => new DateTime(2026, 12, day, h, m, 0).ToUniversalTime(); bool O(DateTime d) => When.Open(w.From, w.Until, d);
                    Is(!O(U(28, 21, 59)), "ก่อนเวลา"); Is(O(U(28, 22, 0)), "ตรงเวลา"); Is(O(U(29, 4, 59)), "ข้ามเที่ยงคืน"); Is(!O(U(29, 5, 0)), "เลยเวลา"); Is(!O(U(29, 12, 0)), "กลางวัน"); Is(O(U(29, 23, 0)), "คืนถัดไป"); Is(!O(U(28, 23, 0).AddDays(When.Days)), "ครบกำหนดวัน"); Is(!O(U(29, 5, 0).AddDays(When.Days - 1)) && O(U(29, 4, 59).AddDays(When.Days - 1)), "คืนสุดท้าย");
                    foreach (var (a, b) in new[] { ("28/12/2026", "05:00"), ("2026-12-28 22:00", "5"), ("2026-12-28 22:00", "22:05"), ("2026-12-27 22:00", "05:00"), ("2027-06-01 22:00", "05:00") }) Bad(() => When.Parse(a, b, false, now), a + " " + b); return "ไม่เริ่มนอกช่วงเวลา ปฏิเสธค่าผิด 5 แบบ";
                });
                T("ตั้งเวลา", "ทยอยเริ่มหลายเครื่อง", () =>
                {
                    var w = When.Parse("2026-12-28 22:00", "05:00", true, new DateTime(2026, 12, 28, 15, 0, 0)); w.Gap = 1; var last = w.For(99); Eq(last.From.ToLocalTime().ToString("HH:mm"), "23:39", "เครื่องที่ 100"); Is(last.Until == w.Until && last.Reboot && last.Gap == 0, "ค่าอื่นเหมือนเดิม"); Eq(w.For(0).From, w.From, "เครื่องแรก");
                    w.Gap = 5; Bad(() => w.For(99), "ไม่พอในช่วงเวลา"); w.Gap = 0; Eq(w.For(99).From, w.From, "พร้อมกัน"); return "100 เครื่อง เว้น 1 นาที เริ่ม 22:00 ถึง 23:39";
                });
                T("ตั้งเวลา", "รายการงานที่เครื่องอื่น", () =>
                {
                    Later.TestDir = Directory.CreateDirectory(Path.Combine(dir, "later")).FullName;
                    try
                    {
                        Later L(string host, int h, string state, int ended) { var l = new Later { Host = host, What = "อัปเดต", State = state, When = new When { From = DateTime.UtcNow.AddHours(h), Until = DateTime.UtcNow.AddHours(h + 1) }, Ended = state == Later.Wait ? (DateTime?)null : DateTime.UtcNow.AddDays(ended), App = new Done { Name = "x" } }; l.Save(); l.Save(); return l; }
                        L("b", 9, Later.Wait, 0); L("a", -1, Later.Wait, 0); L("c", -50, Audit.Ok, -2); L("d", -900, Audit.Ok, -31); var all = Later.All(); Eq(string.Join(",", all.Select(l => l.Host)), "a,b,c", "ลำดับ และเอางานเก่าเกิน 30 วันออก"); Is(all[0].Due && !all[1].Due && !all[2].Due, "ถึงเวลา"); Eq(all[0].App.Name, "x", "ข้อมูลย้อนกลับ"); Eq(Later.Table(all).Rows.Count, 3, "ตาราง"); all[2].Cancel(new Target(), new Ctx()); Eq(Later.All().Count, 2, "เอาออก"); return "จดและอ่านกลับได้ครบ";
                    }
                    finally { Later.TestDir = null; }
                });
                T("บันทึกการทำงาน", "แยกหัวข้อ", () => { foreach (var (i, w) in new[] { (1, "ติดตั้งโปรแกรม|ย้อนกลับโปรแกรม|ถอน 7-Zip|ลบสิ่งตกค้าง"), (2, "อัปเดต|อัปเดต 10.0.0.5|ย้อนกลับ|ย้อนไดรเวอร์"), (3, "ส่งไฟล์"), (4, "ลบไฟล์|ล้างไฟล์ขยะ|ล้างไฟล์ขยะ (ตั้งเวลา)|ย้อนไฟล์"), (5, "สร้างงานตั้งเวลา|ลบงานตั้งเวลา") }) foreach (var k in w.Split('|')) Eq(Audit.Topic(k), Audit.Topics[i], k); Eq(Audit.Topic("เปลี่ยนระยะเก็บบันทึก"), "", "งานอื่น"); return "งานทุกชนิดอยู่ถูกหัวข้อ"; });
                T("บันทึกการทำงาน", "เลือกช่วงวัน", () => { var t = Util.Tab("เมื่อ:d"); foreach (var d in new[] { "2026-11-30 23:59:59", "2026-12-01 00:00:00", "2026-12-02 23:59:59", "2026-12-03 00:00:00" }) t.Rows.Add(DateTime.Parse(d, System.Globalization.CultureInfo.InvariantCulture)); Eq(t.Select(Audit.Between(new DateTime(2026, 12, 1), new DateTime(2026, 12, 2))).Length, 2, "รวมวันแรกและวันสุดท้ายทั้งวัน"); return "ตัดที่ต้นวันและสิ้นวัน"; });
                T("บันทึกการทำงาน", "รู้เมื่อถูกแก้ไข และลบเดือนเก่าตามกำหนด", () =>
                {
                    Audit.TestDir = Directory.CreateDirectory(Path.Combine(dir, "log")).FullName;
                    try
                    {
                        for (int i = 0; i < 3; i++) Audit.Add("ทดสอบ", me, "ค่า\tที่\n" + i, Audit.Ok, "ผล"); var (t, bad) = Audit.Read(x); Eq(t.Rows.Count + bad, "3", "ครบ 3 รายการ"); Eq((string)t.Rows[1]["รายละเอียด"], "ค่า / ที่ / 1", "ขึ้นบรรทัดใหม่"); Eq((string)t.Rows[0]["ผล"], Audit.Ok, "ผล");
                        var f = Directory.GetFiles(Audit.Dir, "audit-*").Single(); var ok = File.ReadAllLines(f); foreach (var edit in new[] { ok.Select(l => l.Replace("/ 1", "/ 9")), ok.Where((l, i) => i != 2) }) { File.WriteAllLines(f, edit); Is(Audit.Read(x).bad != "", "ต้องรู้ว่าถูกแก้หรือลบ"); }
                        File.WriteAllLines(f, ok); string old = Path.Combine(Audit.Dir, $"audit-{DateTime.Now.AddMonths(-14):yyyyMM}.log"), near = Path.Combine(Audit.Dir, $"audit-{DateTime.Now.AddMonths(-11):yyyyMM}.log"); foreach (var o in new[] { old, near }) File.WriteAllText(o, "#\t\n"); Audit.Keep = 0; Is(File.Exists(old), "ไม่ลบ"); Audit.Keep = 366; Is(!File.Exists(old) && File.Exists(near), "ลบเฉพาะที่เกิน 1 ปี"); return "แก้ 1 บรรทัดหรือลบ 1 บรรทัดก็รู้";
                    }
                    finally { Audit.TestDir = null; }
                });
                T("ไฟล์ที่เปลี่ยน", "กรองช่วงเวลาและนามสกุล", () => { var c = Disk.Changes(R(""), DateTime.Now.AddHours(-1), DateTime.Now.AddMinutes(1), "", x); Eq(c.files.Rows.Count, 2, "ไฟล์ใหม่"); Eq(Disk.Changes(R(""), DateTime.Now.AddHours(-1), DateTime.Now.AddMinutes(1), "log", x).files.Rows.Count, 1, "เฉพาะ .log"); Eq(Disk.Changes(R(""), old.AddDays(-1), old.AddDays(1), "", x).files.Rows.Count, 1, "ช่วงย้อนหลัง"); return "ถูกต้อง 3 ช่วง"; });
                T("ล้างไฟล์ขยะ", "ลบเฉพาะไฟล์เก่า", () => { var item = new CleanItem("t", true, "", "root"); var m = Disk.Clean(dir, item, 1, false, x); Eq(m.files, 1, "ตรวจพบ"); Is(File.Exists(R(@"a\b\old.tmp")), "ตรวจอย่างเดียวต้องไม่ลบ"); Disk.Clean(dir, item, 1, true, x); Is(!File.Exists(R(@"a\b\old.tmp")), "ลบไฟล์เก่า"); Is(File.Exists(R("big.bin")), "เก็บไฟล์ใหม่"); return "ลบ 1 เก็บ 2"; });
                T("ล้างไฟล์ขยะ", "ไม่เดินตาม junction", () => { var keep = Path.Combine(dir, "keep"); Directory.CreateDirectory(keep); File.WriteAllText(Path.Combine(keep, "important.txt"), "x"); int e; using (var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{R("link")}\" \"{keep}\"") { UseShellExecute = false, CreateNoWindow = true })) { p.WaitForExit(); e = p.ExitCode; } if (e != 0 || !Directory.Exists(R("link"))) throw new Exception("สร้าง junction ทดสอบไม่ได้"); Disk.Clean(dir, new CleanItem("t", true, "", "root"), 0, true, x); Is(File.Exists(Path.Combine(keep, "important.txt")), "ไฟล์หลัง junction ต้องอยู่"); Directory.Delete(R("link")); return "ไฟล์ปลายทางปลอดภัย"; });
                T("ล้างไฟล์ขยะ", "วัดขนาดของเครื่องนี้ (ไม่ลบ)", () => Util.Size(Disk.Junk.Where(j => j.Default).Sum(j => Disk.Clean(me.Root, j, 1, false, x).bytes)));
                T("รายงาน", "ส่งออก CSV และ HTML", () => { var r = Util.Tab("ชื่อ", "ค่า:n"); r.Rows.Add("=cmd|'x'", 1.5); r.Rows.Add("ภาษาไทย <b>\"q\"", 2); var c = Path.Combine(dir, "a.csv"); Util.SaveCsv(c, r); var s = File.ReadAllText(c); Is(s.Contains("\"'=cmd"), "กันสูตร Excel"); r.DefaultView.RowFilter = "[ค่า] = 1.5"; Eq(Util.Tsv(r), "ชื่อ\tค่า\r\n'=cmd|'x'\t1.5", "คัดลอกเฉพาะที่กรอง"); r.DefaultView.RowFilter = ""; Is(s.Contains("ภาษาไทย"), "ภาษาไทย"); var h = Path.Combine(dir, "a.html"); Util.SaveHtml(h, "t", ("t", r)); Is(File.ReadAllText(h).Contains("&lt;b&gt;"), "escape HTML"); return "ถูกต้อง"; });
            }
            finally { try { Directory.Delete(dir, true); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { } }
            T("ถอนโปรแกรม", "แยกคำสั่งถอนการติดตั้ง", () => { Eq(Apps.Split("\"C:\\A B\\u.exe\" /S", _ => false).ToString(), @"(C:\A B\u.exe, /S)", "มี quote"); Eq(Apps.Split(@"C:\A B\u.exe /x", p => p == @"C:\A B\u.exe").ToString(), @"(C:\A B\u.exe, /x)", "ไม่มี quote"); Eq(Apps.Split("msiexec.exe /X{1}", _ => false).ToString(), "(msiexec.exe, /X{1})", "msi"); return "3 รูปแบบ"; });
            T("ถอนโปรแกรม", "ค้นหาและลบสิ่งตกค้าง (โปรแกรมจำลอง)", FakeUninstall(x));
            T("ตั้งเวลา", "สร้าง อ่าน และลบงาน", () => { const string n = "ITToolbox-selftest"; Sched.Create(new Plan { Name = n, Exe = "cmd.exe", Args = "/c exit", Kind = 1, Start = DateTime.Now.AddDays(1) }); try { Is(Sched.List().Rows.Cast<DataRow>().Any(r => (string)r["ชื่องาน"] == n), "ต้องพบงาน"); } finally { Sched.Delete(n); } Is(!Sched.List().Rows.Cast<DataRow>().Any(r => (string)r["ชื่องาน"] == n), "ต้องลบแล้ว"); return "ครบทุกขั้นตอน"; });
            T("อัปเดต", "อ่านตารางของ winget และ DISM", () =>
            {
                var w = Winget.Parse(new[] { "   - ", "Name                       Id                      Version     Available   Source", "-----", "7-Zip 23.01 (x64)          7zip.7zip               23.01       26.06       winget", "Microsoft Visual C++ 2015… Microsoft.VCRedist.2015… < 14.0.1    14.50.3     winget", "2 upgrades available." });
                Eq(string.Join(";", w.Select(i => $"{i.name}|{i.id}|{i.from}|{i.to}")), "7-Zip 23.01 (x64)|7zip.7zip|23.01|26.06;Microsoft Visual C++ 2015…|Microsoft.VCRedist.2015…|< 14.0.1|14.50.3", "winget");
                string f = ""; try { Winget.Fail(unchecked((int)0x80190194), new List<string> { "0x80190194 : Not found (404)." }); } catch (UserError e) { f = e.Message; } Is(f.Contains("หน้าดาวน์โหลด"), "ลิงก์ของ winget เสีย"); Winget.Fail(3010, new List<string>());
                foreach (var n in new[] { "Windows 11, version 26H2", "Feature update to Windows 11, version 25H2" }) Is(Updates.IsFeature(n), n); foreach (var n in new[] { "2026-12 Cumulative Update for Windows 11, version 26H2 for x64-based Systems (KB5135566)", "Windows Malicious Software Removal Tool x64" }) Is(!Updates.IsFeature(n), n);
                var now = new DateTime(2027, 1, 2, 0, 0, 0, DateTimeKind.Utc); Is(Updates.Paused(new[] { "", "2035-12-29T12:00:00Z" }, now).Contains("2035-12-"), "หยุดอัปเดตอยู่ต้องบอก"); Eq(Updates.Paused(new[] { "", "2026-12-29T12:00:00Z", "x" }, now), "", "หมดเวลาหยุดแล้ว"); Is(Updates.WuError(0x80240016, "x").Contains("กำลังติดตั้งอัปเดตอื่น"), "0x80240016");
                var out1 = new[] { "Found Claude [Anthropic.Claude] Version 19", "  ██████  100%", "Successfully installed. Restart the application to complete the upgrade.", "" }; Is(Winget.Deferred(out1), "แอปเปิดอยู่"); Eq(Winget.Reason(new[] { "Installer failed with exit code: 1603", "Installer log is available at: C:\\x.log", "  ▒▒▒ 1 MB / 2 MB", "" }), "Installer failed with exit code: 1603", "สาเหตุจาก winget"); Is(!Winget.Deferred(new[] { "Successfully installed" }), "ติดตั้งปกติ");
                string[] P(string id, string st) => new[] { "Package Identity : " + id, "State : " + st, "Release Type : Security Update", "Install Time : 12/9/2025 1:02 PM", "" }; var d = Updates.DismList(P("Package_for_RollupFix~31bf3856ad364e35~amd64~~20348.4529.1.9", "Installed").Concat(P("Package_for_ServicingStack_4520~31bf~amd64~~20348.4520.1.1", "Installed")).Concat(P("OpenSSH-Client-Package~31bf~amd64~~10.0.1", "Installed")).Concat(P("Package_for_KB5012170~31bf~amd64~~1.0", "Superseded")));
                Eq(d.Count, 1, "ถอนได้เฉพาะอัปเดตที่ใช้อยู่"); return "";
            });
            T("คลังอัปเดต", "อ่านชื่ออัปเดตของ Microsoft", () =>
            {
                string P(string t) { var s = Store.Parse(t); return s == null ? "-" : $"{s.Win}|{s.Arch}|{s.Kind}|{s.Kb}|{s.Rev}|{s.Month}"; }
                Eq(P("2026-12 Cumulative Update for Microsoft server operating system version 24H2 for x64-based Systems (KB5143580) (26100.34034)"), $"Windows Server 2025|x64|{Store.Os}|KB5143580|34034|2026-12", "Server 2025"); Eq(P("2026-12 Cumulative Update for .NET Framework 3.5, 4.8 and 4.8.1 for Microsoft server operating system version 21H2 for x64 (KB5139776)"), $"Windows Server 2022|x64|{Store.Net}|KB5139776|0|2026-12", ".NET");
                Eq(P("2026-12 Cumulative Update for Windows 11, version 25H2 for arm64-based Systems (KB5143579) (26200.10253)"), $"Windows 11 25H2|arm64|{Store.Os}|KB5143579|10253|2026-12", "Windows 11"); Eq(P("2026-07 Servicing Stack Update for Windows Server 2016 for x64-based Systems (KB5062799)"), $"Windows Server 2016|x64|{Store.Stack}|KB5062799|0|2026-07", "Servicing Stack");
                foreach (var no in new[] { "2026-12 Safe OS Dynamic Update for Microsoft server operating system version 24H2 for x64-based Systems (KB5134644)", "2026-11 Cumulative Update Preview for Windows 11, version 25H2 for x64-based Systems (KB5131080)", "2026-12 Cumulative Update for Windows Server 2012 R2 for x64-based Systems (KB5143585)", "2026-12 Cumulative Update for Windows 10 Version 22H2 for x86-based Systems (KB5143583)" }) Eq(P(no), "-", no);
                const string id = "8fce51a7-9235-41f3-a654-026f7829d30c"; var r = Store.Read($"<tr id=\"headerRow\"></tr><tr id=\"{id}_R0\" style=\"\"><td id=\"{id}_C1_R0\"><a id='{id}_link' href= \"#\" class=\"x\">\n 2026-12 Cumulative Update for .NET Framework 4.8 for Windows Server 2016 for x64 (KB5137295)\n</a></td><td class=\"a \" id=\"{id}_C4_R0\">\n 12/23/2026\n</td><td><span id=\"{id}_originalSize\">64105962</span></td></tr>"); Eq(r.Count, 1, "จำนวน"); Eq($"{r[0].Id} {r[0].Date:yyyyMMdd} {r[0].Bytes}", id + " 20261223 64105962", "รหัส วันที่ และขนาด");
                Stock N(string net) => Store.Parse($"2026-12 Cumulative Update for .NET Framework {net} for Windows Server 2019 for x64 (KB5137290)"); Eq(Store.Newest(new List<Stock> { N("3.5 and 4.8"), N("3.5, 4.7.2 and 4.8"), N("3.5 and 4.7.2") }).Single().Title.Contains("4.7.2 and 4.8"), true, ".NET ชุดที่รวมหลายเวอร์ชัน"); return "";
            });
            T("คลังอัปเดต", "เลือกตัวที่เครื่องขาด", () =>
            {
                Stock S(string kind, string kb, int rev, params Msu[] f) => new Stock { Win = "Windows Server 2022", Arch = "x64", Kind = kind, Kb = kb, Rev = rev, Month = "2026-" + kb.Substring(2, 2), Files = f.ToList() };
                var all = new List<Stock> { S(Store.Os, "KB12", 5500), S(Store.Os, "KB11", 5400), S(Store.Net, "KB12", 0, new Msu { Name = "windows10.0-kb1-x64-ndp48_a.msu", Pack = "Package_for_DotNetRollup", Version = "10.0.4900.2" }, new Msu { Name = "windows10.0-kb2-x64-ndp481_a.msu", Pack = "Package_for_DotNetRollup_481", Version = "10.0.9400.2" }) };
                string Need(int rev, int net, params string[] packs) => string.Join(",", Store.Need(new Store.Machine { Win = "Windows Server 2022", Arch = "x64", Rev = rev, Net = net, Packs = packs.ToList() }, all).Select(i => i.Kind == Store.Net ? "net" : i.Kb)); const string old = "Package_for_DotNetRollup~31bf3856ad364e35~amd64~~10.0.4800.1", now = "Package_for_DotNetRollup~31bf3856ad364e35~amd64~~10.0.4900.2";
                Eq(Need(5000, 528449, old), "net,KB12", "ขาดทั้งสอง .NET ลงก่อน"); Eq(Need(5500, 528449, now), "", "ครบแล้ว"); Eq(Need(5600, 528449, now), "", "เครื่องใหม่กว่าคลัง"); Eq(string.Join(",", Store.Need(new Store.Machine { Win = "Windows Server 2022", Arch = "x64", Build = 14393, Rev = 5000, Net = 528449 }, all).Select(i => i.Kb)), "KB12", "Server 2016 ไม่ลง .NET จากคลัง"); Is(Updates.Warn(14393, "2026-12 Cumulative Update for .NET Framework 4.8 for Windows Server 2016 for x64 (KB5137295)") != "" && Updates.Warn(14393, "2026-12 Cumulative Update for Windows Server 2016 for x64-based Systems (KB5143581)") == "" && Updates.Warn(17763, "2026-12 Cumulative Update for .NET Framework 4.8 for Windows Server 2019 for x64 (KB5139772)") == "", "เตือนเฉพาะ .NET ของ Server 2016"); Eq(Need(5500, 533325, now), "net", ".NET 4.8.1 ใช้คนละไฟล์"); Eq(Need(5500, 461814), "", ".NET รุ่นที่ไม่มีไฟล์ให้"); all[0].Rev = 0; Eq(string.Join(",", Store.Need(new Store.Machine { Win = "Windows Server 2022", Arch = "x64", Rev = 5000, Net = 461814, Kbs = { "KB12" } }, all).Select(i => i.Kb)), "", "ไม่รู้ build ใช้เลข KB"); all[0].Rev = 5500;
                all.Add(S(Store.Stack, "KB13", 0, new Msu { Name = "windows10.0-kb13-x64_a.msu" })); Eq(Need(5000, 461814), "KB13,KB12", "Servicing Stack ลงก่อนรายเดือน"); Eq(Need(5500, 461814), "", "รายเดือนครบแล้วไม่ต้องลง Servicing Stack"); all.RemoveAt(3);
                var hurt = new Store.Machine { Win = "Windows Server 2022", Arch = "x64", Build = 20348, Rev = 5000, Net = 528449, Undone = { ["Package_for_RollupFix~31bf3856ad364e35~amd64~~20348.5500.1.1"] = unchecked((int)0x800f0922) } }; Is(Store.Failed(hurt, Store.Need(hurt, all)).Contains("0x800F0922"), "เตือนเมื่อ Windows เคยย้อนกลับ"); hurt.Undone.Clear(); hurt.Undone["Package_for_RollupFix~31bf3856ad364e35~amd64~~20348.4000.1.1"] = -1; Eq(Store.Failed(hurt, Store.Need(hurt, all)), "", "ตัวเก่าที่เคยพลาดไม่เกี่ยว");
                var own = new Stock { Win = "W", Arch = "x64", Kind = Store.Os, Kb = "KB20" }; var cat = new Stock { Win = "W", Arch = "x64", Kind = Store.Os, Kb = "KB19", Month = "2026-11", Rev = 7 }; var two = new List<Stock> { own, cat }; Is(Store.Latest(own, two) && !Store.Latest(cat, two), "ไฟล์นำเข้าที่ใหม่กว่าต้องไม่ถูกนับเป็นตัวเก่า"); Is(Store.Mixed(new List<Msu> { new Msu { Name = "a-x64.msu", Pack = "Package_for_RollupFix" }, new Msu { Name = "b-x64-ndp48.msu", Pack = "Package_for_DotNetRollup" } }) && Store.Mixed(new List<Msu> { new Msu { Name = "a-x64.msu" }, new Msu { Name = "b-arm64.msu" } }) && !Store.Mixed(new List<Msu> { new Msu { Name = "a-x64.msu", Pack = "Package_for_DotNetRollup" }, new Msu { Name = "b-x64-ndp48.msu" } }) && !Store.Mixed(new List<Msu> { new Msu { Name = "kb1-x64.msu" }, new Msu { Name = "kb2-x64.msu" } }), "ไม่รับหลาย KB ปนกัน แต่รับไฟล์ประกอบของ KB เดียวกัน");
                all.Add(S(Store.Jump, "KB98", 0)); Eq(Need(5000, 528449, now), "KB12", "ไฟล์เปลี่ยนรุ่นต้องไม่ลงปนและไม่บังรายเดือน"); all.RemoveAt(3);
                Eq(Store.Need(new Store.Machine { Win = "Windows Server 2022", Arch = "arm64" }, all).Count, 0, "คนละสถาปัตยกรรม"); Eq(Store.Judge(new List<int> { 0x240006, 3010 }).say, "ติดตั้งแล้ว ต้องรีสตาร์ตเครื่องจึงจะมีผล", "รหัส 3010"); Is(Store.Judge(new List<int> { 0, unchecked((int)0x80070070) }).say.Contains("พื้นที่ดิสก์ไม่พอ"), "ไฟล์เดียวพลาดต้องนับว่าไม่สำเร็จ"); Eq(Store.Judge(new List<int> { unchecked((int)0x80240017) }).state, Audit.Fail, "ใช้กับเครื่องนี้ไม่ได้"); return "";
            });
            T("คลังอัปเดต", "ที่เก็บไฟล์", () => { foreach (var p in new[] { "", "updates", @"D:updates", @"\\srv", @"C:\Windows\Temp", @"C:\a\..\Windows", @"C:\a:b", @"C:\a*" }) Bad(() => Store.Check(p), p); var d = Path.Combine(Path.GetTempPath(), "ITTB_" + Guid.NewGuid().ToString("N")); try { Eq(Store.Check(d + "\\"), d, "ตัด \\ ท้าย"); Eq(Directory.GetFileSystemEntries(d).Length, 0, "ไม่ทิ้งไฟล์ทดสอบไว้"); } finally { if (Directory.Exists(d)) Directory.Delete(d, true); } return ""; });
            T("อัปเดต", "ไดรเวอร์ในเครื่อง", () => $"{Updates.DriverTable(me).Rows.Count} อุปกรณ์");
            T("Linux", "อ่านผลคำสั่งของ Linux", () =>
            {
                var a = LinUpdates.AptList(new Lin.Parts("@@hold\nnano\n@@sec\nlogin\n@@list\nlogin/noble-updates 1:4.13-4 amd64 [upgradable from: 1:4.13-2]\nnano/noble 7.2-2 amd64 [upgradable from: 7.2-1]\n@@show\nPackage: login\nVersion: 1:4.13-4\nPriority: required\nSize: 1048576\nHomepage: https://example.com\nDescription-en: system login\n more text\n@\n"));
                Eq(string.Join(";", a.Select(u => $"{u.Name}|{u.From}|{u.To}|{u.Need}|{u.Kind}|{u.SizeMb}|{u.About}")), "login|1:4.13-2|1:4.13-4|จำเป็น|ระบบ|1|more text;nano|7.2-1|7.2-2|แนะนำ|แอป|0|", "apt");
                Eq(string.Join(",", new[] { "libglib2.0-0t64", "libgl1-mesa-dri", "linux-image-generic", "linux-libc-dev", "libjava-perl", "vim-tiny", "gnome-bluetooth" }.Select(n => Updates.Lookup(n, true).kind)), "ระบบ,ไดรเวอร์,ไดรเวอร์,,,แอป,", "คำอธิบายแพ็กเกจ"); Eq(Updates.Lookup("Git.Git").kind, "แอป", "winget");
                foreach (var n in new[] { "7-Zip 26.03 (x64)|7zip.7zip", "Antigravity 2.13.0", "Claude", "Microsoft ASP.NET Core 8.0.31 - Shared Framework (x64)", "Microsoft Visual Studio 2010 Tools for Office Runtime (x64)", "Microsoft Windows Desktop Runtime - 8.0.31 (x64)", "Outlook for Windows" }) Is(Updates.App(n.Split('|').Reverse().ToArray()) != "", "ไม่มีคำอธิบาย: " + n);
                Eq(Updates.App("x.y", "Network Audio Player"), "", "ชื่อแอปต้องไม่ถูกมองเป็นไดรเวอร์"); foreach (var n in new[] { "Microsoft.VCRedist.2013.x64", "Microsoft Visual C++ 2013 Redistributable (x64)" }) Is(Updates.App(n).Contains("ไลบรารี"), "Redistributable ไม่ใช่ Redis: " + n);
                Is(Updates.App("dotPDN.PaintDotNet").Contains("รูปภาพ"), "Paint.NET"); Is(Updates.App("Microsoft.VSTOR", "Microsoft Visual Studio 2010 Tools for Office Runtime (x64)").Contains("Office"), "VSTO");
                var g = Lin.Analyze(Lin.Journal(new[] { "1700000000.1 pc unknown: ", "1700000001.1 pc unknown: odd", "1700000002.1 pc kernel: misc dxg: dxgk: dxgkio_query_adapter_info: Ioctl failed: -2" }, "ข้อผิดพลาด")); Eq(g.Rows.Count, 2, "ข้ามข้อความว่าง"); Is(g.Rows.Cast<DataRow>().Any(r => ((string)r["ความหมาย"]).Contains("GPU")), "ข้อความของ WSL");
                var s = Lin.Sockets(new[] { "tcp LISTEN 0 128 0.0.0.0:22 0.0.0.0:* users:((\"sshd\",pid=84,fd=3))", "tcp ESTAB 0 0 10.0.0.5:22 10.0.0.9:50000 users:((\"sshd\",pid=90,fd=4))", "tcp ESTAB 0 0 10.0.0.5:22 10.0.0.9:50001 users:((\"sshd\",pid=91,fd=4))" }, "10.0.0.9 50001 10.0.0.5 22"); Eq(s.Count, 2, "ไม่นับ SSH ของโปรแกรมเอง"); Eq(s[1].row.RemotePort, 50000, "พอร์ต");
                string Fw(string rules) { var (p, s, _) = Lin.Firewall(new Lin.Parts("@@ipt\n*filter\n:INPUT ACCEPT [0:0]\n" + rules + "\nCOMMIT\n@@nft\ntable ip filter {\nchain INPUT {\ntype filter hook input priority filter; policy accept;\n}\n}\n")); return s + " " + p[0].Inbound; }
                Eq(Fw("-A INPUT -j ufw-reject-input\n-A FORWARD -j DROP"), "ไม่มี อนุญาตทั้งหมด", "ufw ที่ปิดแล้ว"); Eq(Fw("-A INPUT -p tcp --dport 22 -j ACCEPT\n-A INPUT -j REJECT --reject-with icmp-host-prohibited"), "iptables บล็อก", "ปิดท้ายด้วย REJECT"); Eq(Fw("-A INPUT -j my\n-A my -s 10.0.0.9 -j DROP"), "iptables อนุญาตทั้งหมด", "บล็อกใน chain ย่อย");
                Eq(Net.SshOs("SSH-2.0-OpenSSH_9.6p1 Ubuntu-3ubuntu13"), "Ubuntu Linux", "ชื่อระบบ"); Eq(Ssh.Arg("a'b; rm $x"), "'a'\\''b; rm $x'", "กันคำสั่งแฝง"); 
                foreach (var p in "/ /boot /boot/grub /efi /etc /etc/fstab /usr /usr/bin/ls /usr/local /usr/local/bin /bin /sbin /lib /lib64 /lib32 /bin.usr-is-merged /proc /sys /dev /dev/sda /run /snap /home /home/a /home/a/.ssh /home/a/.ssh/authorized_keys /root /root/.ssh /opt /srv /mnt /media /tmp /var /var/log /var/log/journal/x /var/lib /var/lib/dpkg/info /var/lib/rpm /var/run/x /var/cache /var/spool/cron/root /vmlinuz.old /swapfile /srv/../etc /srv/./x /srv//x /srv/x/ srv/x C:\\x".Split(' ')) Is(LinManage.IsProtected(p), "ลบได้: " + p);
                foreach (var p in "/srv/x /home/a/Downloads /home/a/.ssh/old.pub /root/x /opt/app /tmp/x /var/log/app.log.1 /var/www/html /var/lib/docker /usr/local/bin/tool /data /etcetera /etc.bak /srv/etc".Split(' ')) Is(!LinManage.IsProtected(p), "ลบไม่ได้: " + p);
                foreach (var p in "openssh-server ssh sudo systemd systemd-sysv linux-image-6.8.0-45-generic linux-generic kernel kernel-core grub-pc libc6:amd64 glibc bash apt dnf".Split(' ')) Is(LinManage.IsVital(p), "ถอนได้: " + p);
                foreach (var p in "nginx linux-libc-dev bash-completion sshfs initscripts".Split(' ')) Is(!LinManage.IsVital(p), "ถอนไม่ได้: " + p); return "";
            });
            T("ตั้งเวลา", "โฟลเดอร์รายงาน", () => Jobs.ReportDir);
            return t;
        }

        static Func<string> FakeUninstall(Ctx x) => () =>
        {
            var name = "ITTB Demo " + Guid.NewGuid().ToString("N").Substring(0, 8); var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData); var inst = Path.Combine(local, "Programs", name); var data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), name); var key = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\" + name; var run = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run"; var bak = Path.Combine(Path.GetTempPath(), "ITTB_bak_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(inst); Directory.CreateDirectory(data); Directory.CreateDirectory(bak); File.WriteAllText(Path.Combine(inst, "app.exe"), "x"); Registry.CurrentUser.CreateSubKey(@"SOFTWARE\" + name).Dispose();
            using (var k = Registry.CurrentUser.CreateSubKey(key)) { k.SetValue("DisplayName", name + " 1.2.3"); k.SetValue("DisplayIcon", inst + "\\app.exe,0"); k.SetValue("UninstallString", "cmd /c exit"); }
            using (var k = Registry.CurrentUser.CreateSubKey(run)) k.SetValue(name, $"\"{inst}\\app.exe\"");
            var paths = @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\" + name + ".exe"; var com = @"SOFTWARE\Classes\CLSID\" + Guid.NewGuid().ToString("B"); foreach (var p in new[] { paths, com + @"\InprocServer32" }) using (var k = Registry.CurrentUser.CreateSubKey(p)) k.SetValue("", inst + "\\app.exe");
            try
            {
                var all = Apps.List(new Target()); var a = all.Single(i => i.Name.StartsWith(name)); var left = Apps.Leftovers(a, all.Where(i => i != a).ToList(), x);
                Is(left.Any(l => l.Path == inst && !l.Sure), "โฟลเดอร์ติดตั้งจากไอคอน"); Is(left.Any(l => l.Path == @"HKCU\" + paths && l.Sure), "App Paths"); Is(left.Any(l => l.Path == @"HKCU\" + com && l.Sure), "COM"); Is(left.Any(l => l.Path == data && !l.Sure), "โฟลเดอร์ข้อมูล"); Is(left.Any(l => l.Path == @"HKCU\SOFTWARE\" + name), "registry"); Is(left.Any(l => l.Kind == "เริ่มอัตโนมัติ"), "เริ่มอัตโนมัติ"); Is(left.All(l => l.Path.Contains(name) || l.Path.EndsWith(com)), "ต้องไม่จับของโปรแกรมอื่น");
                foreach (var l in left) Apps.Remove(l, bak);
                Is(!Directory.Exists(inst) && !Directory.Exists(data) && !Apps.StillInstalled(a), "ต้องลบครบ"); using (var k = Registry.CurrentUser.OpenSubKey(run)) Is(k.GetValue(name) == null, "ลบค่า Run"); Is(Directory.GetFiles(bak, "*.reg").Length >= 3, "สำรอง registry"); return $"พบและลบ {left.Count} รายการ พร้อมสำรอง";
            }
            finally
            {
                foreach (var d in new[] { inst, data, bak }) if (Directory.Exists(d)) Directory.Delete(d, true); foreach (var p in new[] { paths, com }) Registry.CurrentUser.DeleteSubKeyTree(p, false); Registry.CurrentUser.DeleteSubKeyTree(key, false); Registry.CurrentUser.DeleteSubKeyTree(@"SOFTWARE\" + name, false); using (var k = Registry.CurrentUser.OpenSubKey(run, true)) k?.DeleteValue(name, false);
            }
        };

        static byte[] FakeChallenge(string name, ushort build)
        {
            var n = Encoding.Unicode.GetBytes(name); var m = new MemoryStream(); var w = new BinaryWriter(m); w.Write(Encoding.ASCII.GetBytes("junkNTLMSSP\0")); w.Write(2); w.Write(0ul); w.Write(0x02800205u); w.Write(0ul); w.Write(0ul); w.Write((ushort)(n.Length + 8)); w.Write((ushort)(n.Length + 8)); w.Write(56); w.Write((byte)10); w.Write((byte)0); w.Write(build); w.Write(0x0F000000); w.Write((ushort)1); w.Write((ushort)n.Length); w.Write(n); w.Write(0); return m.ToArray();
        }
        public static Dictionary<string, List<TcpRow>> SampleHosts() => new Dictionary<string, List<TcpRow>> {
            ["10.0.0.10"] = new List<TcpRow> { new TcpRow { LocalIP = "0.0.0.0", LocalPort = 443, State = 2, RemoteIP = "0.0.0.0" }, new TcpRow { LocalIP = "10.0.0.10", LocalPort = 50001, RemoteIP = "10.0.0.20", RemotePort = 1433, State = 5, Proc = "app.exe" }, new TcpRow { LocalIP = "10.0.0.10", LocalPort = 50002, RemoteIP = "10.0.0.20", RemotePort = 1433, State = 5, Proc = "app.exe" }, new TcpRow { LocalIP = "10.0.0.10", LocalPort = 443, RemoteIP = "10.0.0.99", RemotePort = 60000, State = 5, Proc = "w3wp.exe" }, new TcpRow { LocalIP = "10.0.0.10", LocalPort = 50003, RemoteIP = "52.1.1.1", RemotePort = 443, State = 5, Proc = "app.exe" }, new TcpRow { LocalIP = "10.0.0.10", LocalPort = 50009, RemoteIP = "10.0.0.88", RemotePort = 135, State = 3 }, new TcpRow { LocalIP = "127.0.0.1", LocalPort = 1, RemoteIP = "127.0.0.1", RemotePort = 2, State = 5 } },
            ["10.0.0.20"] = new List<TcpRow> { new TcpRow { LocalIP = "0.0.0.0", LocalPort = 1433, State = 2, RemoteIP = "0.0.0.0" }, new TcpRow { LocalIP = "10.0.0.20", LocalPort = 1433, RemoteIP = "10.0.0.10", RemotePort = 50001, State = 5, Proc = "sqlservr.exe" }, new TcpRow { LocalIP = "10.0.0.20", LocalPort = 1433, RemoteIP = "10.0.0.10", RemotePort = 50002, State = 5, Proc = "sqlservr.exe" } } };
        public static List<Ev> SampleEvents()
        {
            Ev E(string s, int id, string lv, int h) => new Ev { Log = "System", Source = s, Id = id, Level = lv, Time = DateTime.Now.AddHours(-h), Message = () => "ตัวอย่างข้อความ" };
            return new List<Ev> { E("Service Control Manager", 7034, "ข้อผิดพลาด", 1), E("Service Control Manager", 7034, "ข้อผิดพลาด", 5), E("Microsoft-Windows-Kernel-Power", 41, "วิกฤต", 9), E("Microsoft-Windows-DistributedCOM", 10016, "คำเตือน", 2) };
        }
    }
}
