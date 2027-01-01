// ตรวจทุกฟังก์ชันฝั่ง Linux กับเครื่องจริงผ่าน SSH แล้วเทียบกับคำสั่งของระบบเอง: check.exe host user (รหัสผ่านอยู่ในตัวแปร PW)
using System;
using System.Data;
using System.IO;
using System.Linq;
using ITToolbox;

static class Check
{
    static int _bad; static string _want = "", _part = "read"; // อาร์กิวเมนต์ที่ 3: read, updates หรือ manage ถ้าต้องการรันแยกส่วน
    static void T(string name, Func<object> f)
    {
        if (_want != "" && _want != _part) return; var sw = System.Diagnostics.Stopwatch.StartNew();
        try { var r = f(); Console.WriteLine($"ok    {name}  {r}  [{sw.Elapsed.TotalSeconds:N1}s]"); }
        catch (Exception e) { _bad++; while (e.InnerException != null) e = e.InnerException; Console.WriteLine($"FAIL  {name}  {e.Message.Replace("\n", " / ")}" + (e is UserError ? "" : "\n" + e.StackTrace)); }
    }
    static void Eq(object a, object b, string what) { if (!Equals(a?.ToString(), b?.ToString())) throw new Exception($"{what}: got {a}, system says {b}"); }
    static void Near(double a, double b, double tol, string what) { if (Math.Abs(a - b) > tol) throw new Exception($"{what}: got {a:N2}, system says {b:N2}"); }
    static void Fails(Action a, string part) { try { a(); } catch (UserError e) { if (!e.Message.Contains(part)) throw new Exception("wrong message: " + e.Message); return; } throw new Exception("should fail: " + part); }
    static string Show(DataTable t, int n = 3) => $"{t.Rows.Count} rows" + string.Concat(t.DefaultView.Cast<DataRowView>().Take(n).Select(r => "\n        " + string.Join(" | ", t.Columns.Cast<DataColumn>().Where(c => !c.ColumnName.StartsWith("_") && c.DataType != typeof(bool)).Select(c => { var s = r[c.ColumnName].ToString().Replace("\n", " "); return s.Length > 60 ? s.Substring(0, 60) + "…" : s; }))));

    static int Main(string[] a)
    {
        Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new System.Text.UTF8Encoding(false)) { AutoFlush = true }); var x = new Ctx(); if (a.Length > 2) _want = a[2];
        var t = new Target { Host = a[0], User = a[1], Pass = Environment.GetEnvironmentVariable("PW"), Linux = true }; string Sh(string c) => Ssh.Run(t, c, x).Trim(); double Num(string c) => Lin.N(Sh(c)); DataTable Inv(string n) => Sys.Inventory.First(i => i.name == n).get(t);

        T("refuse unknown host key", () => { Ssh.Confirm = null; try { Ssh.Run(t, "true"); } catch (OperationCanceledException)
            {
                var r = typeof(Pages).GetMethod("Collect", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).Invoke(null, new object[] { new System.Collections.Generic.List<string> { t.Host }, t, false, false, 0, x }); var e = (System.Collections.Generic.Dictionary<string, string>)r.GetType().GetField("Item3").GetValue(r);
                if (e.Count != 1 || !e.Values.First().Contains("ลายนิ้วมือ")) throw new Exception("map: " + string.Join(", ", e.Values)); return "stopped, and the map goes on without it";
            }
            throw new Exception("connected without asking"); });
        string print = ""; Ssh.Confirm = (h, f) => { print = f; return true; };
        T("connect with sudo", () => { Eq(Sh("id -u"), "0", "uid"); Eq(print, Sh("ssh-keygen -lf /etc/ssh/ssh_host_ed25519_key.pub | cut -d' ' -f2; true").Split('\n')[0] is var ed && ed == print ? ed : Sh("for f in /etc/ssh/ssh_host_*_key.pub; do ssh-keygen -lf $f | cut -d' ' -f2; done").Split('\n').FirstOrDefault(k => k == print), "fingerprint"); return print; });
        T("password never reaches a command", () => { Eq(Sh("timeout 1 cat; echo end"), "end", "stdin"); return "stdin is empty"; });
        T("wrong password", () => { Fails(() => Ssh.Run(new Target { Host = t.Host, User = t.User, Pass = "wrong", Linux = true }, "true"), "ไม่รับ"); return "refused"; });
        T("script text is not interpreted", () => { var s = "a'b\"c $HOME `id` \\ ไทย"; Eq(Sh("printf %s " + Ssh.Arg(s)), s, "text"); return s; });
        T("changed host key stops", () => { var f = Path.Combine(Util.DataDir("Ssh"), "known_hosts.txt"); var old = File.ReadAllText(f); try { File.WriteAllText(f, old.Replace("SHA256:", "SHA256:X")); Fails(() => Ssh.Run(new Target { Host = t.Host, User = t.User, Pass = t.Pass + " ", Linux = true }, "true"), "เปลี่ยนไปจากเดิม"); } finally { File.WriteAllText(f, old); } return "stopped"; });

        T("dashboard", () => { var h = Sys.GetHealth(t); Eq(h.Name, Sh("hostname"), "name"); Near(h.MemTotal / 1024, Num("awk '/^MemTotal/{print $2}' /proc/meminfo"), 1, "memory"); Eq(h.Threads, Sh("nproc"), "threads"); if (h.Disks.Count == 0 || h.Cpu < 0 || h.Cpu > 100) throw new Exception("disks/cpu"); return $"{h.Os} cpu={h.Cpu:N1}% ip={h.Ip} up={h.Up} disks={string.Join(",", h.Disks.Select(d => $"{d.drive} {Util.Size(d.used)}/{Util.Size(d.total)}"))}"; });
        foreach (var i in Sys.Inventory) T("inventory " + i.name, () => { try { return Show(i.get(t), i.name == "ภาพรวม" ? 20 : 4); } catch (UserError e) when (i.name == "หน่วยความจำ") { return "told the user: " + e.Message; } });
        T("programs match", () => { Eq(Inv("โปรแกรมที่ติดตั้ง").Rows.Count, Sh("command -v dpkg >/dev/null && dpkg -l | grep -c '^.i' || rpm -qa | grep -vc gpg-pubkey"), "packages"); return ""; });
        T("root disk matches", () => { var all = Inv("ไดรฟ์").Rows.Cast<DataRow>().ToList(); var ro = Sh("awk '$2!=\"/\"&&$4~/^ro(,|$)/{print $2}' /proc/mounts").Split('\n'); var img = all.FirstOrDefault(i => ro.Contains((string)i["ไดรฟ์"])); if (img != null) throw new Exception("read-only image listed: " + img["ไดรฟ์"]); var r = all.First(i => (string)i["ไดรฟ์"] == "/"); Near((double)r["ว่าง (GB)"], Num("df -B1 --output=avail / | tail -1") / Util.GB, .2, "free"); return r["ว่าง (%)"] + "% free"; });
        T("services match", () => { var s = Inv("Services"); Eq(s.Select("[สถานะ]='Running'").Length, Sh("systemctl list-units --type=service --state=running --no-legend --plain | wc -l"), "running"); Eq(s.Select("[ชื่อ]='ittb-fail'")[0]["สถานะ"], "Failed", "ittb-fail"); return ""; });
        T("compare services", () => Sys.CompareServices(Inv("Services"), Inv("Services"), "a", "b").summary);
        T("processes", () => { Sh("nohup timeout 8 sh -c 'while :; do :; done' >/dev/null 2>&1 & sleep .5"); var p = Inv("โปรแกรมที่ทำงาน"); var top = p.Rows.Cast<DataRow>().OrderByDescending(r => (double)r["CPU (%)"]).First(); if ((string)top["โปรแกรม"] != "sh" || (double)top["CPU (%)"] < 60.0 / Num("nproc")) throw new Exception($"busy loop not on top: {top["โปรแกรม"]} {top["CPU (%)"]}"); Near(p.Rows.Count, Num("ps -e --no-headers | wc -l"), 12, "count"); return $"{top["โปรแกรม"]} {top["CPU (%)"]}%"; });
        T("process born while measuring", () => { Sh("pkill -x timeout; systemd-run -q sh -c \"sleep .6; timeout 3 bash -c 'while :; do :; done'; :\""); var top = Inv("โปรแกรมที่ทำงาน").Rows.Cast<DataRow>().OrderByDescending(r => (double)r["CPU (%)"]).First(); if ((string)top["โปรแกรม"] != "bash") throw new Exception($"new process not on top: {top["โปรแกรม"]} {top["CPU (%)"]}"); return $"{top["CPU (%)"]}%"; });
        T("users", () => { var u = Inv("ผู้ใช้ในเครื่อง"); Eq(u.Select("[ชื่อ]='tester'")[0]["สิทธิ์ sudo"], "ใช่", "tester"); Eq(u.Select("[ชื่อ]='plain'")[0]["สิทธิ์ sudo"], "", "plain"); return ""; });

        T("used ports", () => { var r = Net.UsedPorts(t, x); if (r.Select("[พอร์ต]=22 AND [สถานะ]='Listen' AND [โปรแกรม] LIKE '%sshd%'").Length == 0) throw new Exception("sshd missing"); if (r.Select("[สถานะ]='Established' AND [พอร์ต]=22").Length > 0) throw new Exception("shows our own connection"); return Show(r); });
        T("port test", () => { var r = Net.TestPorts(t.Name, new System.Collections.Generic.List<int> { 1 }, 2000, false, x); return r.Rows[0]["สถานะ"]; });
        T("firewall none", () => { var (p, s) = Sys.Firewall(t); return s + " " + string.Join(", ", p.Select(i => i.Name + " " + i.State + " " + i.Inbound)); });
        T("firewall with rules", () =>
        {
            if (Sh("command -v ufw; true") != "")
            {
                try { Sh("ufw allow 22/tcp; ufw allow from 10.9.8.0/24 to any port 3306 proto tcp comment 'db ภายใน'; ufw deny 23; ufw --force enable; true"); if (!Sh("ufw status; true").Contains("active")) return "ufw cannot start here: " + Sh("ufw --force enable 2>&1; true"); var (p, s, r) = Lin.Firewall(t); Eq(s, "ufw", "service"); Eq(r.Select("[ชื่อกฎ]='db ภายใน' AND [พอร์ต]='3306' AND [โปรโตคอล]='TCP' AND [IP อีกฝั่ง]='10.9.8.0/24' AND [การทำงาน]='อนุญาต'").Length, 1, "db rule"); if (r.Select("[พอร์ต]='23' AND [การทำงาน]='บล็อก'").Length == 0) throw new Exception("deny rule"); Eq(p[0].Inbound, "บล็อก", "default"); return Show(r, 9); }
                finally { Sh("ufw --force disable; ufw --force reset; true"); }
            }
            else
            {
                if (Sh("firewall-cmd --state 2>&1; true") != "running") return "firewalld cannot start here: " + Sh("systemctl status firewalld --no-pager 2>&1 | tail -5; true");
                Sh("firewall-cmd --add-port=8443/tcp; firewall-cmd --add-rich-rule='rule family=ipv4 source address=10.9.8.0/24 port port=3306 protocol=tcp accept'"); var (p, s, r) = Lin.Firewall(t); Eq(s, "firewalld", "service"); Eq(r.Select("[พอร์ต]='8443' AND [โปรโตคอล]='TCP'").Length, 1, "8443"); Eq(r.Select("[พอร์ต]='3306' AND [IP อีกฝั่ง]='10.9.8.0/24'").Length, 1, "rich rule"); if (r.Select("[ชื่อกฎ]='ssh' AND [พอร์ต]='22'").Length != 1) throw new Exception("ssh service"); return Show(r, 9);
            }
        });
        T("firewall after ufw is disabled", () => { if (Sh("command -v ufw; true") == "") return "no ufw here"; var s = Sys.Firewall(t).Item2; Eq(s, "ไม่มี", "service"); return s; });
        T("logs", () =>
        {
            Sh("for i in 1 2 3; do logger -p daemon.err -t ittb-test \"disk /dev/sd$i: No space left on device\"; done; logger -p kern.crit -t ittb-crit 'Out of memory: Killed process 1234 (java)'; logger -p daemon.warning -t ittb-odd 'something odd 77'; sleep 1; : Failed password"); var (r, _) = Lin.Logs(t, 24, true, x); if (r.Rows.Cast<DataRow>().Any(i => System.Text.RegularExpressions.Regex.IsMatch((string)i["ข้อความล่าสุด"], @"^\S+ : (TTY|PWD)=|command continued"))) throw new Exception("our own sudo command shown as a failed login");
            var d = r.Select("[Source]='ittb-test'"); Eq(d.Length, 1, "groups"); if ((long)d[0]["จำนวน"] % 3 != 0 || (string)d[0]["ระดับ"] != "ข้อผิดพลาด" || !((string)d[0]["ความหมาย"]).Contains("ดิสก์เต็ม")) throw new Exception("disk full group"); Eq(r.Select("[Source]='ittb-crit'")[0]["ระดับ"], "วิกฤต", "critical"); Eq(r.Select("[Source]='ittb-odd'")[0]["ระดับ"], "คำเตือน", "warning");
            if (r.Rows.Cast<DataRow>().All(i => !((string)i["ความหมาย"]).Contains("เข้าระบบด้วยรหัสผ่าน"))) throw new Exception("failed login (made by the wrong password test) missing"); return Show(r, 6);
        });

        T("disk usage", () =>
        {
            Sh("rm -f /srv/lab/*.TXT /srv/lab/old.txt"); var d = Lin.Scan(t, "/srv/lab", x); Near(d.Dirs["/srv/lab"], Num("du -xs -B1 /srv/lab | cut -f1"), 0, "total"); var c = Disk.Children(d, d.Root); Eq(c.Rows[0]["ชื่อ"], "big.bin", "largest"); var sub = c.Select("[ชื่อ]='sub dir'")[0]; Disk.Toggle(d, c, sub); Eq(c.Rows[2]["ชื่อ"], "ลึก", "child"); Disk.Toggle(d, c, c.Rows[2]); Eq(c.Rows[3]["ชื่อ"], "ไฟล์ ไทย.bin", "grandchild");
            int n = c.Rows.Count; c.Rows[0]["เลือก"] = true; Sh("head -c 3000000 /dev/urandom > '/srv/lab/sub dir/ลึก/new.bin'"); d = Lin.Scan(t, "/srv/lab", x); Disk.Rebuild(d, c); Eq(c.Rows.Count, n + 1, "rescan keeps the tree open"); Eq(c.Rows[0]["เลือก"], true, "rescan keeps ticks");
            Sh("rm '/srv/lab/sub dir/ลึก/new.bin'"); d = Lin.Scan(t, "/srv/lab", x); Disk.Rebuild(d, c); Eq(c.Rows.Count, n, "deleted file gone"); Near(d.Dirs["/srv/lab"], Num("du -xs -B1 /srv/lab | cut -f1"), 0, "total after rescan"); Disk.Toggle(d, c, c.Select("[ชื่อ]='sub dir'")[0]); Eq(c.Rows.Count, 2, "folded"); Eq(Disk.TopFiles(d).Rows[0]["_path"], "/srv/lab/big.bin", "top file"); Eq(d.Files, Sh("find /srv/lab -type f | wc -l"), "files"); return Show(c);
        });
        T("disk usage of /", () => { var d = Lin.Scan(t, "/", x); Near(d.Dirs["/"] / Util.MB, Num("du -xsm / 2>/dev/null | cut -f1; true"), 30, "MB"); return $"{Util.Size(d.Dirs["/"])} {d.Files:N0} files {Show(Disk.Children(d, "/"))}"; });
        T("changed files", () => { Sh("echo hi > '/srv/lab/new it'\\''s.TXT'; touch -d '2 days ago' /srv/lab/old.txt; chmod 644 /etc/shells"); var r = Lin.Changes(t, "/srv/lab", DateTime.Now.AddMinutes(-10), DateTime.Now.AddMinutes(1), "txt", x);
            Eq(r.files.Rows.Count, 2, "files"); foreach (DataRow f in r.files.Rows) Eq(f["การเปลี่ยนแปลง"], "สร้างใหม่", "kind"); Eq(r.files.Select("[ชื่อไฟล์]='new it''s.TXT'").Length, 1, "name"); Eq(r.files.Select("[ชื่อไฟล์]='old.txt'").Length, 1, "made now but dated 2 days ago"); Eq(r.skipped, 0, "skipped");
            Eq(Lin.Changes(t, "/etc", DateTime.Now.AddSeconds(-10), DateTime.Now.AddMinutes(1), "", x).files.Select("[ชื่อไฟล์]='shells'").Length, 0, "only the permissions changed");
            var p = new Target { Host = t.Host, User = "plain", Pass = t.Pass, Linux = true }; Sh("mkdir -p /srv/lab/shut; chmod 700 /srv/lab/shut"); Eq(Lin.Changes(p, "/srv/lab", DateTime.Now.AddMinutes(-10), DateTime.Now.AddMinutes(1), "txt", x).skipped, 1, "folder the account cannot read"); Sh("rmdir /srv/lab/shut"); return Show(r.files) + Show(r.summary); });
        T("bad folder", () => { Fails(() => Lin.Scan(t, "/nope", x), "ไม่พบโฟลเดอร์"); Fails(() => Lin.Scan(t, @"C:\", x), "Linux"); return ""; });

        T("user without sudo", () => { var p = new Target { Host = t.Host, User = "plain", Pass = t.Pass, Linux = true }; Eq(Ssh.IsRoot(p), false, "root"); var o = Sys.Inventory[0].get(p); Eq(o.Select("[รายการ]='สิทธิ์'").Length, 1, "notice"); Fails(() => Sys.Firewall(p), "sudo"); Fails(() => Lin.Logs(p, 24, true, x), "ไม่มีสิทธิ์อ่าน log"); return Show(Net.UsedPorts(p, x), 2); });
        T("sudo without password", () => { try { Sh("echo 'plain ALL=(ALL) NOPASSWD: ALL' > /etc/sudoers.d/ittb; chmod 440 /etc/sudoers.d/ittb"); var p = new Target { Host = t.Host, User = "plain", Pass = t.Pass + "", Linux = true }; Ssh.Forget(p); Eq(Ssh.Run(p, "id -u; timeout 1 cat").Trim(), "0", "uid and empty stdin"); return ""; } finally { Sh("rm -f /etc/sudoers.d/ittb"); Ssh.Forget(new Target { Host = t.Host, User = "plain", Pass = t.Pass, Linux = true }); } });
        _part = "updates"; if (_want == "updates") Ssh.Confirm = (h, f) => true;
        T("find updates", () =>
        {
            Sh("rm -rf /var/lib/ittoolbox"); var tmp = Sh("ls /tmp | wc -l"); var (l, note) = Updates.Find(t, x); Eq(Sh("ls /tmp | wc -l"), tmp, "no temporary file left"); var u = l.Single(i => i.Name == "ittb-demo"); Eq(u.To.Replace("-1", ""), "2.0", "new"); Eq(u.From.Replace("-1", ""), "1.0", "old"); Eq(u.Url, "https://example.com/ittb", "homepage"); Eq(u.About.Contains("Second line"), true, "description"); Eq(u.SizeMb > 0, true, "size");
            var sys = Sh("if command -v apt-get >/dev/null; then apt list --upgradable 2>/dev/null | grep -c upgradable; else dnf -q repoquery --upgrades --latest-limit 1 --qf '%{name}' | sort -u | wc -l; fi; true"); Eq(l.Select(i => i.Name).Distinct().Count(), sys, "count");
            int sec = int.Parse(Sh("if command -v apt-get >/dev/null; then apt list --upgradable 2>/dev/null | grep -c -- -security; else dnf -q repoquery --upgrades --security --latest-limit 1 --qf '%{name}' | sort -u | wc -l; fi; true")); if (l.Count(i => i.Need == Upd.Must) < sec) throw new Exception($"security: got {l.Count(i => i.Need == Upd.Must)}, system says {sec}; not marked: {string.Join(", ", l.Where(i => i.Need != Upd.Must).Select(i => i.Name + " " + i.To))}\n" + Sh("dnf -q updateinfo list --security 2>&1 | sort -k3 | head -60; dnf -q repoquery --upgrades --security --latest-limit 1 --qf '%{name} %{evr}' | sort | tr '\\n' ' '")); var big = l.FirstOrDefault(i => i.Need == Upd.Must) ?? u; return note + Show(Updates.Table(l), 8) + "\n" + Show(Updates.Detail(t, big, x));
        });
        string Demo() => Sh("cat /usr/share/ittb-demo/version"); void Cycle(string pkg)
        {
            string Ver() => Sh($"if command -v dpkg-query >/dev/null; then dpkg-query -W -f '${{Version}}' {pkg}; else rpm -q {pkg}; fi"); var old = Ver(); var files = Sh($"{{ dpkg -L {pkg} || rpm -ql {pkg}; }} 2>/dev/null | while read -r f; do [ -f \"$f\" ] && stat -c '%n %a %U %G' \"$f\" && sha256sum < \"$f\"; done; true");
            var plan = LinUpdates.Prepare(t, new[] { pkg }, x); if (plan.Missing.Count > 0 && pkg != "ittb-demo") { Eq(Ver(), old, "version after prepare"); Console.WriteLine("        told the user it cannot be undone: " + string.Join(", ", plan.Missing)); return; } Eq(plan.Missing.Count, 0, "old packages missing"); Eq(plan.Changes.Any(c => c.name == pkg), true, "plan"); Eq(Ver(), old, "version after prepare"); Console.WriteLine("        " + LinUpdates.Apply(t, plan, x)); if (Ver() == old) throw new Exception("not upgraded");
            var h = Updates.History(t, x); var undo = (string)h.DefaultView[0]["_undo"]; if (undo != plan.Stamp) throw new Exception("history: " + Show(h) + Sh("cd /var/lib/ittoolbox/" + plan.Stamp + "; cat info; echo ---; ls -l old new; true")); Console.WriteLine("        " + Updates.Undo(t, undo, x).Replace("\n", " / ")); Eq(Ver(), old, "version after rollback"); Eq(Sh($"{{ dpkg -L {pkg} || rpm -ql {pkg}; }} 2>/dev/null | while read -r f; do [ -f \"$f\" ] && stat -c '%n %a %U %G' \"$f\" && sha256sum < \"$f\"; done; true"), files, "files after rollback");
            Eq(Updates.History(t, x).DefaultView[0]["ผล"], "ย้อนกลับแล้ว", "history after rollback");
        }
        T("upgrade and roll back", () => { Cycle("ittb-demo"); return Demo(); });
        T("roll back a package the repository no longer has", () =>
        {
            if (Sh("command -v apt-get; true") == "") return "dnf: covered by the next check"; Sh("cd /srv/repo; mkdir -p /srv/old; mv *_1.0_*.deb /srv/old/; cp Packages /srv/old/; sed -i '1,/^$/d' Packages; apt-get update -q >/dev/null 2>&1; rm -f /var/cache/apt/archives/*.deb");
            try { Cycle("ittb-demo"); return Demo(); } finally { Sh("mv /srv/old/*.deb /srv/old/Packages /srv/repo/; apt-get update -q >/dev/null 2>&1; true"); }
        });
        T("real package from the distribution", () => { var p = Sh("for p in login passwd perl-base openssl tzdata nano sudo; do { apt list --upgradable 2>/dev/null | grep -q \"^$p/\" || dnf -q repoquery --upgrades $p 2>/dev/null | grep -q .; } && echo $p && break; done; true"); if (p == "") return "nothing to update in this image"; Cycle(p); return p; });
        T("bad update requests", () => { Fails(() => LinUpdates.Prepare(t, new[] { "x; reboot" }, x), "ชื่อแพ็กเกจ"); Fails(() => LinUpdates.Prepare(t, new[] { "ittb-none" }, x), "อัปเดตชุดนี้ไม่ได้"); Fails(() => Updates.Undo(t, "../../etc", x), "รหัส"); return ""; });
        T("drivers", () => { try { return Show(Updates.DriverTable(t), 6); } catch (UserError e) { return e.Message; } });
        _part = "install"; if (_want == "install") Ssh.Confirm = (h, f) => true;
        Package Bring(string find) // ไฟล์ติดตั้งจริงจากเครื่องนั้น มาเป็นไฟล์ที่ผู้ใช้เลือก
        {
            var at = Sh($"ls {find} | grep -E '\\.(deb|rpm)$' | head -n 1"); var f = Path.Combine(Path.GetTempPath(), "ตัวติดตั้ง $(x) 1" + Path.GetExtension(at)); File.WriteAllBytes(f, Convert.FromBase64String(Sh("base64 -w0 " + at))); return new Package { Files = Parcel.Read(f, x), File = Path.GetFileName(f), Kind = Package.KindOf(f) };
        }
        string Has(string p) => Sh($"{{ dpkg-query -W -f '${{db:Status-Status}} ${{Version}}' {p} || rpm -q --qf 'installed %{{VERSION}}' {p}; }} 2>/dev/null; true").Replace("-1", "") is var o && o.StartsWith("installed ") ? o.Substring(10) : "";
        System.Collections.Generic.List<Done> Mine() => Installer.History().Where(d => d.Host == t.Host).ToList(); int Stages() => int.Parse(Sh("ls -d /var/lib/ittoolbox/2* 2>/dev/null | wc -l"));
        T("install a file that brings nothing new with it", () =>
        {
            Sh("rm -rf /var/lib/ittoolbox"); Eq(Has("ittb-child"), "", "not there yet"); Eq(Has("ittb-demo"), "1.0", "demo"); var p = Bring("/srv/child/*"); var k = Installer.Look(t, p, Mine(), x); Eq(k.Now, "", "now"); Eq(k.Back, "ได้", "back"); Eq(Has("ittb-child"), "", "the check installs nothing"); var r = Installer.Put(t, p, k, x);
            Eq(Has("ittb-child"), "1.0", "installed"); var d = Mine()[0]; Eq(d.Name, "ittb-child", "name"); if (!d.To.StartsWith("1.0")) throw new Exception(d.To); var again = Installer.Look(t, p, Mine(), x); Eq(again.Skip, true, "same version is skipped"); Eq(Stages(), 1, "nothing kept for a skipped machine"); return r.Replace("\n", " / ");
        });
        T("roll back removes what was added", () => { var d = Mine()[0]; var r = Installer.Undo(t, d, Mine(), false, x); Eq(Has("ittb-child"), "", "gone"); Eq(Has("ittb-demo"), "1.0", "what it needed stays"); Fails(() => Installer.Undo(t, Mine()[0], Mine(), false, x), "ย้อนกลับแล้ว"); return r.Replace("\n", " / "); });
        T("install a newer version from the repository, then go back", () =>
        {
            var p = new Package { Kind = "repo", Names = { "ittb-demo" } }; var k = Installer.Look(t, p, Mine(), x); Eq(k.Now.Replace("-1", ""), "1.0", "now"); var r = Installer.Put(t, p, k, x); Eq(Has("ittb-demo"), "2.0", "installed"); var d = Mine()[0]; Eq(Installer.Plan(d, Mine(), false).how.Replace("-1", ""), "กลับไป 1.0", "plan"); d.To = "3"; Fails(() => Installer.Undo(t, d, Mine(), false, x), "ไม่ใช่ 3"); d = Mine()[0]; Installer.Undo(t, d, Mine(), false, x); Eq(Has("ittb-demo"), "1.0", "back"); return r.Replace("\n", " / ");
        });
        T("install an older file is refused", () => { var p = new Package { Kind = "repo", Names = { "ittb-demo" } }; Installer.Put(t, p, Installer.Look(t, p, Mine(), x), x); var old = Bring("/srv/repo/*1.0*"); try { Installer.Put(t, old, Installer.Look(t, old, Mine(), x), x); throw new Exception("went ahead"); } catch (UserError e) { Eq(Has("ittb-demo"), "2.0", "still the new one"); var s = e.Message.Split('\n')[0]; Installer.Undo(t, Mine()[0], Mine(), false, x); Eq(Has("ittb-demo"), "1.0", "back"); return s; } });
        T("roll back is refused when something else needs it", () =>
        {
            Sh("apt-get -y purge ittb-demo 2>/dev/null || dnf -y remove ittb-demo; true"); var p = Bring("/srv/repo/*1.0*"); Installer.Put(t, p, Installer.Look(t, p, Mine(), x), x); Eq(Has("ittb-demo"), "1.0", "installed"); var d = Mine()[0]; Sh("dpkg -i /srv/child/child.deb || rpm -i /srv/child/child.rpm");
            Fails(() => Installer.Undo(t, d, Mine(), false, x), "ittb-child"); Eq(Has("ittb-demo") + Has("ittb-child"), "1.01.0", "both stay"); Sh("dpkg -P ittb-child || rpm -e ittb-child"); return "";
        });
        T("wrong files are refused", () =>
        {
            var p = Bring("/srv/child/*"); bool deb = p.Kind == "deb"; var f = Path.Combine(Path.GetTempPath(), "x" + (deb ? ".rpm" : ".deb")); File.Copy(p.Files.Source, f, true); Package Of(string n) => new Package { Files = Parcel.Read(n, x), File = Path.GetFileName(n), Kind = Package.KindOf(n) }; int was = Stages(); Fails(() => Installer.Look(t, Of(f), Mine(), x), "ไม่ใช้ไฟล์");
            var bad = Path.Combine(Path.GetTempPath(), "bad." + p.Kind); File.WriteAllText(bad, "no"); Fails(() => Installer.Look(t, Of(bad), Mine(), x), "ไม่ใช่ไฟล์ติดตั้ง"); Fails(() => Installer.Look(t, new Package { Kind = "repo", Names = { "no-such-package" } }, Mine(), x), "ไม่ได้"); Fails(() => Installer.Look(t, new Package { Kind = "repo", Names = { "$(id)" } }, Mine(), x), "ชื่อแพ็กเกจไม่ถูกต้อง"); Eq(Stages(), was, "nothing left"); return "";
        });
        _part = "later"; if (_want == "later") Ssh.Confirm = (h, f) => true;
        When In(double from, double hours, bool boot = false) => new When { From = DateTime.UtcNow.AddMinutes(from), Until = DateTime.UtcNow.AddMinutes(from).AddHours(hours), Reboot = boot }; string Units() => Sh("ls /etc/systemd/system | grep -c ittb-later; true");
        Later Plan(When w) { var p = new Package { Kind = "repo", Names = { "ittb-demo" } }; Later.Install(t, p, Installer.Look(t, p, Mine(), x), w, x); return Later.All().First(l => l.Host == t.Host && !l.Over); }
        T("schedule: never starts outside the window, and can be cancelled", () =>
        {
            Sh("rm -rf /var/lib/ittoolbox; dpkg -s ittb-demo >/dev/null 2>&1 || rpm -q ittb-demo >/dev/null 2>&1 || dpkg -i /srv/repo/*1.0*.deb || rpm -i $(find /srv/repo -name '*1.0*.rpm' | head -n 1); true"); Eq(Has("ittb-demo"), "1.0", "start"); var l = Plan(In(120, 1)); Eq(Units(), "2", "units"); Eq(Sh($"systemctl is-active ittb-later-{l.Stamp}.timer"), "active", "timer"); Eq(Sh($"grep -o '\\*:[0-9]/5' /etc/systemd/system/ittb-later-{l.Stamp}.timer"), $"*:{l.When.From.Minute % 5}/5", "wakes on the minute of this machine");
            Sh($"systemctl start ittb-later-{l.Stamp}.service"); Eq(Has("ittb-demo"), "1.0", "too early"); l.Fetch(t, x); Eq(l.State, Later.Wait, "state"); l.Cancel(t, x); Eq(Units() + Stages(), "00", "nothing left"); Eq(Later.All().Count(i => i.Id == l.Id), 0, "list"); return "";
        });
        T("schedule: after the window of the day it waits for tomorrow", () => { var l = Plan(new When { From = DateTime.UtcNow.AddHours(-3), Until = DateTime.UtcNow.AddHours(-1) }); Sh($"systemctl start ittb-later-{l.Stamp}.service"); Eq(Has("ittb-demo"), "1.0", "too late"); l.Fetch(t, x); Eq(l.State, Later.Wait, "state"); l.Cancel(t, x); return ""; });
        T("schedule: the timer installs by itself, then the result and rollback", () =>
        {
            var l = Plan(In(-1, 1)); Sh("for i in 1 2 3 4 5 6; do mkdir -p /var/lib/ittoolbox/2099010$i-000000; done"); for (int i = 0; i < 65 && Has("ittb-demo") != "2.0"; i++) System.Threading.Thread.Sleep(5000); Eq(Has("ittb-demo"), "2.0", "installed"); for (int i = 0; i < 20 && !l.Over; i++) { System.Threading.Thread.Sleep(1000); l.Fetch(t, x); }
            Eq(l.State, Audit.Ok, l.Text); Eq(Units(), "0", "units"); var d = Mine()[0]; Eq(d.From.Replace("-1", "") + d.To.Replace("-1", ""), "1.02.0", "history"); Installer.Undo(t, d, Mine(), false, x); Eq(Has("ittb-demo"), "1.0", "back"); Sh("rm -rf /var/lib/ittoolbox/2099*"); return l.Text.Replace("\n", " / ") + " " + l.Ended;
        });
        T("schedule: a run that was cut off is not repeated", () => { var l = Plan(In(-1, 1)); Sh($"touch /var/lib/ittoolbox/{l.Stamp}/begun"); Fails(() => l.Cancel(t, x), "เริ่มทำไปแล้ว"); Sh($"systemctl start ittb-later-{l.Stamp}.service"); l.Fetch(t, x); Eq(l.State, Audit.Fail, "state"); Eq(Has("ittb-demo"), "1.0", "untouched"); Eq(Units(), "0", "units"); return l.Text; });
        T("schedule: update of a package, and one that fails", () =>
        {
            var plan = LinUpdates.Prepare(t, new[] { "ittb-demo" }, x); Later.Update(t, null, plan, In(-1, 1, true), x); Sh("touch /run/reboot-required"); var l = Later.All().First(i => i.Host == t.Host && !i.Over); Sh($"systemctl start ittb-later-{l.Stamp}.service"); l.Fetch(t, x); Eq(Sh("ls /run/systemd/shutdown/scheduled; shutdown -c; rm /run/reboot-required; true"), "/run/systemd/shutdown/scheduled", "restart is waiting"); Eq(l.State, Audit.Ok, l.Text); if (!l.Text.Contains("รีสตาร์ตเครื่องให้แล้ว")) throw new Exception(l.Text); Eq(Has("ittb-demo"), "2.0", "updated"); LinUpdates.Rollback(t, l.Stamp, x); Eq(Has("ittb-demo"), "1.0", "back");
            plan = LinUpdates.Prepare(t, new[] { "ittb-demo" }, x); Later.Update(t, null, plan, In(-1, 1), x); l = Later.All().First(i => i.Host == t.Host && !i.Over); Sh($"sed -i 's/^sh prep.sh.*/&; echo false > cmd/' /var/lib/ittoolbox/{l.Stamp}/later.sh; systemctl start ittb-later-{l.Stamp}.service; for i in 1 2 3 4 5 6; do mkdir -p /var/lib/ittoolbox/2099010$i-000000; done"); LinUpdates.Prepare(t, new[] { "ittb-demo" }, x); l.Fetch(t, x); Eq(Sh($"ls /var/lib/ittoolbox/{l.Stamp}/wait 2>/dev/null; rm -rf /var/lib/ittoolbox/2099*"), "", "read once, may be pruned"); Eq(l.State, Audit.Fail, "state"); return l.Text.Replace("\n", " / ");
        });
        _part = "manage"; if (_want == "manage") Ssh.Confirm = (h, f) => true;
        void No(string p, string why) => Fails(() => LinManage.Delete(t, p, x), why); bool There(string p) => Sh($"[ -e {Ssh.Arg(p)} ] || [ -L {Ssh.Arg(p)} ] && echo y || echo n") == "y";
        T("system folders cannot be deleted", () =>
        {
            var own = Sh("if command -v dpkg >/dev/null; then dpkg -L base-files; else rpm -ql filesystem; fi; ls -d /[a-km-z]*/ | sed 's,/$,,' | grep -v '^/mnt.'; ls -d /var/*").Split('\n').Where(p => p != "/." && p != "/setup.sh" && p != "/wslg").Distinct().ToList(); var ask = own.Where(p => !LinManage.IsProtected(p) && There(p)).ToList(); // ที่ชื่อไม่บอก เครื่องปลายทางต้องปฏิเสธเอง
            foreach (var p in own.Except(ask).Where(LinManage.IsProtected)) No(p, "ป้องกันไว้"); foreach (var p in ask) No(p, "เป็น"); // ของแพ็กเกจ หรือโฟลเดอร์หลักของผู้ใช้
            foreach (var p in own.Take(400)) if (p != "/." && !There(p) && ask.Contains(p)) throw new Exception("gone: " + p); return $"{own.Count} paths refused, {ask.Count} by the machine: {string.Join(" ", ask.Take(5))}";
        });
        T("delete is refused when the name hides something", () =>
        {
            Sh("mkdir -p /srv/lab/d/in /srv/lab/src; echo k > /srv/lab/src/keep; ln -sfn /etc /srv/lab/link; mount --bind /srv/lab/src /srv/lab/d/in; useradd -M -d '/srv/lab/homes/bob b' ittbbob; mkdir -p '/srv/lab/homes/bob b'; echo x > /srv/lab/used.txt; systemd-run -q --unit=ittb-tail tail -f /srv/lab/used.txt; sleep .5; dpkg -i /srv/child/child.deb >/dev/null 2>&1 || rpm -i /srv/child/child.rpm; true");
            try { No("/srv/lab/link/hostname", "/etc/hostname"); No("/srv/lab/d", "ต่ออยู่"); No("/srv/lab/d/in", "ต่ออยู่"); No("/srv/lab/homes", "ittbbob"); No("/srv/lab/used.txt", "tail"); No("/srv/lab", "/srv/lab"); No("/opt/ittb", "ittb-child"); No("/opt/ittb/child", "ittb-child"); No("/srv/lab/none", "ไม่พบแล้ว"); Eq(There("/etc/hostname") && There("/srv/lab/src/keep") && There("/srv/lab/big.bin") && There("/opt/ittb/child"), true, "everything kept"); }
            finally { Sh("umount /srv/lab/d/in; systemctl stop ittb-tail; userdel ittbbob; dpkg -P ittb-child >/dev/null 2>&1 || rpm -e ittb-child; true"); }
            LinManage.Delete(t, "/srv/lab/link", x); Eq(There("/srv/lab/link"), false, "link"); Eq(There("/etc/hostname"), true, "target of the link"); foreach (var p in new[] { "d", "src", "homes", "used.txt" }) LinManage.Delete(t, "/srv/lab/" + p, x); return "";
        });
        T("delete files", () =>
        {
            Sh("cd /srv/lab; mkdir -p 'del/ลบ it'\\''s $HOME *' del/keep; head -c 5000000 /dev/zero > 'del/ลบ it'\\''s $HOME */a'; echo x > del/keep/a; echo x > 'del/*'; echo x > del/-rf; echo x > 'del/a\nb'; ln -s keep del/ln; chmod 000 del/-rf"); var d = Lin.Scan(t, "/srv/lab", x); var tab = Disk.Children(d, d.Root); Disk.Toggle(d, tab, tab.Select("[ชื่อ]='del'")[0]);
            var gone = new System.Collections.Generic.List<(string, long)>(); foreach (var n in new[] { "ลบ it's $HOME *", "*", "-rf", "a\nb", "ln" }) { var p = "/srv/lab/del/" + n; var row = tab.Rows.Cast<DataRow>().Single(r => (string)r["_path"] == p); LinManage.Delete(t, p, x); gone.Add((p, d.Dirs.TryGetValue(p, out var s) ? s : (long)((double)row["ขนาด (MB)"] * Util.MB))); }
            Eq(Sh("ls -A /srv/lab/del; cat /srv/lab/del/keep/a"), "keep\nx", "left"); Disk.Removed(d, tab, gone); var now = Lin.Scan(t, "/srv/lab", x); Near(d.Dirs["/srv/lab"], now.Dirs["/srv/lab"], 20000, "size of the parent"); Near(d.Dirs["/srv/lab/del"], now.Dirs["/srv/lab/del"], 20000, "size of the folder"); Eq(tab.Rows.Cast<DataRow>().Count(r => ((string)r["_path"]).StartsWith("/srv/lab/del/")), 1, "rows"); LinManage.Delete(t, "/srv/lab/del", x); return "";
        });
        T("delete without sudo", () =>
        {
            var p = new Target { Host = t.Host, User = "plain", Pass = t.Pass, Linux = true }; Sh("mkdir -p /srv/lab/own; echo a > /srv/lab/own/a; chown -R plain /srv/lab/own; echo r > /srv/lab/root.txt"); Fails(() => LinManage.Delete(p, "/srv/lab/root.txt", x), "ลบไม่หมด"); Eq(There("/srv/lab/root.txt"), true, "kept"); LinManage.Delete(p, "/srv/lab/own/a", x); Eq(There("/srv/lab/own/a"), false, "own file"); Sh("rm -rf /srv/lab/own /srv/lab/root.txt"); return "";
        });
        T("clean junk", () =>
        {
            (long bytes, int files, int locked) C(string n, int days, bool del) => LinManage.Clean(t, LinManage.Junk.Single(j => j.Name.StartsWith(n)), days, del, x);
            Sh("mkdir -p '/tmp/ittb d' /var/log/audit /var/cache/apt/archives /var/cache/dnf/r; head -c 3000000 /dev/zero > '/tmp/ittb d/a b'; touch -d '40 days ago' '/tmp/ittb d/a b'; echo x > /tmp/.X9-lock; ln -sfn /etc /tmp/ittb-etc; ln -sf /etc/hostname /tmp/ittb-host; echo x > /tmp/ittb-used; systemd-run -q --unit=ittb-tail tail -f /tmp/ittb-used; for f in ittb.log ittb.log.1 ittb.log.2.gz ittb-20260101 audit/audit.log.1; do echo x > /var/log/$f; done; echo x > /var/cache/apt/archives/x.deb; echo x > /var/cache/dnf/r/x.rpm; echo x > /var/cache/apt/archives/keep; journalctl --rotate >/dev/null 2>&1; sleep 1");
            try
            {
                Eq(C("ไฟล์ชั่วคราว", 1, true).files, 0, "new files are kept"); Eq(There("/tmp/ittb d/a b"), true, "a file dated 40 days ago but written today");
                foreach (var j in LinManage.Junk) { var see = LinManage.Clean(t, j, 0, false, x); var did = LinManage.Clean(t, j, 0, true, x); var left = LinManage.Clean(t, j, 0, false, x); Console.WriteLine($"        {j.Name}: {did.files} files {Util.Size(did.bytes)}, skipped {did.locked}, left {left.files}"); if (did.files == 0 && !(j.Name.StartsWith("Journal") && Sh("ls /var/log/journal/*/*@* 2>/dev/null; true") == "")) throw new Exception("nothing deleted: " + j.Name); Near(see.files, did.files, 2, "measured before"); if (left.files > 2) throw new Exception("left " + left.files); }
                foreach (var p in new[] { "/tmp/ittb d/a b", "/var/log/ittb.log.1", "/var/log/ittb.log.2.gz", "/var/log/ittb-20260101", "/var/cache/apt/archives/x.deb", "/var/cache/dnf/r/x.rpm" }) Eq(There(p), false, p); foreach (var p in new[] { "/etc/hostname", "/tmp/ittb-host", "/tmp/.X9-lock", "/tmp/ittb-used", "/var/log/ittb.log", "/var/log/audit/audit.log.1", "/var/cache/apt/archives/keep" }) Eq(There(p), true, p);
                Eq(C("ไฟล์ชั่วคราว", 0, false).locked >= 1, true, "file in use is counted"); Eq(Sh("logger -t ittb-after ok; sleep 1; journalctl -t ittb-after -o cat | tail -1"), "ok", "journal still works"); return "";
            }
            finally { Sh("systemctl stop ittb-tail; rm -rf '/tmp/ittb d' /tmp/ittb-* /tmp/.X9-lock /var/log/ittb* /var/log/audit/audit.log.1 /var/cache/apt/archives/keep"); }
        });
        var box = Path.Combine(Path.GetTempPath(), "ittb-send " + Guid.NewGuid().ToString("N")); string src = Path.Combine(box, "งาน a'b $x"), to = "/srv/ittb send/ใหม่", got = to + "/" + Path.GetFileName(src); Parcel pack = null; var when = new DateTime(2024, 2, 3, 4, 5, 6, DateTimeKind.Utc);
        string Left() => Sh("ls -d /var/tmp/ittb-* 2>/dev/null; find /srv -name '.ittb-*'; true"); void Clean() => Eq(Left(), "", "temporary files left");
        T("send a folder", () =>
        {
            Directory.CreateDirectory(Path.Combine(src, "ย่อย ลึก", "ว่าง")); var big = new byte[20 << 20]; new Random(7).NextBytes(big); File.WriteAllBytes(Path.Combine(src, "big.bin"), big); File.WriteAllText(Path.Combine(src, "ย่อย ลึก", "-n a'b \"$(id)\".txt".Replace("\"", "")), "x\n"); File.WriteAllText(Path.Combine(src, "0"), ""); File.SetLastWriteTimeUtc(Path.Combine(src, "big.bin"), when);
            Sh("rm -rf '/srv/ittb send'"); pack = Parcel.Read(src, x); Eq(pack.Files.Count + " " + pack.Dirs.Count, "3 3", "files and folders"); long sent = 0; var r = pack.Deliver(t, to + "/", false, x, n => sent += n); Eq(sent, pack.Bytes, "progress");
            Eq(Sh($"cd {Ssh.Arg(to)} && find . | wc -l"), 7, "everything arrived"); foreach (var f in pack.Files) Eq(Sh($"sha256sum < {Ssh.Arg(to + "/" + f.rel.Replace('\\', '/'))} | cut -c1-64"), f.sha, f.rel); Eq(Sh($"stat -c '%U %a %Y' {Ssh.Arg(got + "/big.bin")}"), "root 644 " + new DateTimeOffset(when).ToUnixTimeSeconds(), "owner, mode, time"); Clean(); return r;
        });
        T("send asks before it overwrites", () =>
        {
            Sh($"cd {Ssh.Arg(got)}; echo mine > big.bin; chown tester big.bin; chmod 640 big.bin; rm 0"); try { pack.Send(t, to, false, x); throw new Exception("overwrote without asking"); } catch (TakenError e) { if (!e.Message.Contains("big.bin")) throw new Exception(e.Message); }
            Eq(Sh($"cd {Ssh.Arg(got)}; cat big.bin; ls 0 2>/dev/null; true"), "mine", "nothing is written before it is agreed"); Clean(); pack.Send(t, to, true, x); Eq(Sh($"stat -c '%U %a %s' {Ssh.Arg(got + "/big.bin")}"), "tester 640 " + (20 << 20), "owner and mode are kept"); Clean(); return "";
        });
        T("send refuses", () =>
        {
            try
            {
                Sh("ln -sfn /etc /srv/ittb-l; mkdir -p /srv/ittb-s /srv/ittb-d/0; mount -t tmpfs -o size=1m tmpfs /srv/ittb-s"); var one = Parcel.Read(Path.Combine(src, "0"), x); Eq(one.Files.Count, 1, "one file");
                foreach (var d in new[] { "/etc", "/etc/x", "/usr/bin", "/boot" }) Fails(() => pack.Send(t, d, true, x), "ของระบบ"); foreach (var d in new[] { "", "opt", "/srv/../etc", "C:\\x", "/srv/a\nb" }) Fails(() => pack.Send(t, d, true, x), "path เต็ม");
                Fails(() => one.Send(t, "/srv/ittb-l", true, x), "ลิงก์"); Fails(() => one.Send(t, "/srv/ittb-l/x", true, x), "ลิงก์"); Eq(There("/etc/0") || There("/etc/x"), false, "nothing went through the link"); Fails(() => one.Send(t, "/srv/ittb-d", true, x), "ชื่อซ้ำ"); Fails(() => pack.Send(t, "/srv/ittb-s", true, x), "พื้นที่ไม่พอ"); Clean();
                using (var c = new System.Threading.CancellationTokenSource()) { try { pack.Send(t, "/srv/ittb-d", true, new Ctx { Ct = c.Token }, n => c.Cancel()); throw new Exception("not stopped"); } catch (OperationCanceledException) { } } Eq(Sh("ls -A /srv/ittb-d"), "0", "cancelled"); Clean(); return "";
            }
            finally { Sh("umount /srv/ittb-s; rm -rf /srv/ittb-s /srv/ittb-d /srv/ittb-l '/srv/ittb send'; true"); try { Directory.Delete(box, true); } catch (DirectoryNotFoundException) { } }
        });
        T("group with a machine that is off", () =>
        {
            var off = new Target { Host = t.Name + ":1", User = t.User, Pass = t.Pass, Linux = true }; var bad = new Target { Host = t.Host, User = t.User, Pass = "wrong", Linux = true }; var r = Groups.Each(new[] { off, t, bad }, 16, m => { Groups.Reach(m, 135); return Sys.GetHealth(m).Name; }, x);
            Eq(r[1].value, Sh("hostname"), "machine that is on"); if (!r[0].error.Message.StartsWith("ติดต่อไม่ได้") || !r[2].error.Message.Contains("ไม่รับ")) throw new Exception(r[0].error.Message + " / " + r[2].error.Message); return r[0].error.Message;
        });
        T("log of what was done", () => { var (d, bad) = Audit.Read(x); Eq(bad, "", "chain"); var r = d.Select("[ทำอะไร]='ส่งไฟล์'").Last(); Eq(r["ผล"], "สำเร็จ", "result"); Eq(r["ไปเครื่อง"], t.Label, "machine"); if (d.Rows.Cast<DataRow>().Any(i => string.Join(" ", i.ItemArray).Contains(t.Pass))) throw new Exception("password in the log"); return Show(d, 1); });
        T("purge refuses what the system needs", () =>
        {
            var lib = Sh("f=$(ldd $(command -v sshd) | awk '/libcrypto/{print $3}'); f=$(readlink -f $f); if command -v dpkg >/dev/null; then dpkg -S $f | cut -d: -f1; else rpm -qf --qf '%{NAME}' $f; fi"); int n = Lin.Packages(t).Count;
            foreach (var p in new[] { "openssh-server", "sudo", "systemd", "bash", Sh("command -v dpkg >/dev/null && echo dpkg || echo rpm") }) Fails(() => LinManage.PurgePlan(t, p, x), "จำเป็นต่อระบบ"); Fails(() => LinManage.PurgePlan(t, lib, x), lib); Fails(() => LinManage.PurgePlan(t, "ittb-none", x), "ไม่ได้"); Fails(() => LinManage.PurgePlan(t, "x; reboot", x), "ชื่อแพ็กเกจ"); Fails(() => LinManage.PurgePlan(new Target { Host = t.Host, User = "plain", Pass = t.Pass, Linux = true }, "ittb-demo", x), "sudo"); Eq(Lin.Packages(t).Count, n, "nothing removed"); return "through a dependency: " + lib;
        });
        T("purge", () =>
        {
            string install = "ls /srv/repo/*1.0*.deb >/dev/null 2>&1 && dpkg -i /srv/repo/*1.0*.deb >/dev/null || rpm -i --replacepkgs /srv/repo/*1.0*.rpm; true"; Sh(install); Sh("dpkg -i /srv/child/child.deb >/dev/null 2>&1 || rpm -i /srv/child/child.rpm; echo mine >> /etc/ittb-child.conf"); int n = Lin.Packages(t).Count, h = Updates.History(t, x).Rows.Count;
            var gone = LinManage.PurgePlan(t, "ittb-demo", x); Eq(string.Join(",", gone.OrderBy(i => i)), "ittb-child,ittb-demo", "plan"); Eq(Lin.Packages(t).Count, n, "plan changes nothing"); Fails(() => LinManage.Purge(t, "ittb-demo", new System.Collections.Generic.List<string> { "ittb-demo" }, x), "เปลี่ยนจาก"); Eq(Lin.Packages(t).Count, n, "nothing removed before it is agreed");
            var r = LinManage.Purge(t, "ittb-demo", gone, x); Eq(Lin.Packages(t).Count, n - 2, "packages"); Eq(There("/etc/ittb-child.conf") || There("/usr/share/ittb-demo") || There("/opt/ittb"), false, "files"); Eq(r.Contains("rpmsave"), There("/etc/ittb-child.conf.rpmsave"), "changed settings are reported"); Eq(Updates.History(t, x).Rows.Count, h, "update history"); Sh("rm -f /etc/ittb-child.conf.rpmsave"); Sh(install); return r.Replace("\n", " / ");
        });
        if (_want == "all") _part = "all"; // นานหลายนาทีและเปลี่ยนทั้งเครื่อง จึงรันเมื่อสั่งเท่านั้น
        if (_want == "all") T("update everything at once and roll back", () =>
        {
            string Ver() => Sh("{ dpkg-query -W -f '${Package}:${Architecture} ${Version} ${Status}\\n' 2>/dev/null || rpm -qa; } | sort"); var w = System.Diagnostics.Stopwatch.StartNew(); void Took(string s) { Console.WriteLine($"        {s} [{w.Elapsed.TotalSeconds:N0}s]"); w.Restart(); }
            Ssh.Confirm = (h, f) => true; var old = Ver(); var l = Updates.Find(t, x).list; Took($"found {l.Count}"); var plan = LinUpdates.Prepare(t, l.Select(i => i.Id), x); Took($"plan {plan.Changes.Count} added {string.Join(",", plan.Added)} removed {string.Join(",", plan.Removed)} missing {string.Join(",", plan.Missing)}");
            Took(LinUpdates.Apply(t, plan, x).Replace("\n", " / ")); Took("left " + string.Join(",", Updates.Find(t, x).list.Select(i => i.Name))); Took(Updates.Undo(t, (string)Updates.History(t, x).DefaultView[0]["_undo"], x).Replace("\n", " / "));
            var now = Ver().Split('\n'); var diff = now.Except(old.Split('\n')).Where(i => !plan.Added.Contains(i.Split(':')[0])).ToList(); if (diff.Count > 0) throw new Exception("not back: " + string.Join("; ", diff.Take(20))); Eq(Sh("dpkg --audit 2>&1; apt-get check 2>&1 | grep ^E; true"), "", "dpkg state"); return $"{now.Length} packages as before";
        });
        _part = "read";
        T("full report", () => { var r = Sys.Report(t, x); return string.Join(" · ", r.Select(i => $"{i.Item1} {i.Item2.Rows.Count}")); });
        return _bad;
    }
}
