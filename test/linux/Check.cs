// ตรวจทุกฟังก์ชันฝั่ง Linux กับเครื่องจริงผ่าน SSH แล้วเทียบกับคำสั่งของระบบเอง: check.exe host user (รหัสผ่านอยู่ในตัวแปร PW)
using System;
using System.Data;
using System.IO;
using System.Linq;
using ITToolbox;

static class Check
{
    static int _bad; static string _want = "", _part = "read"; // อาร์กิวเมนต์ที่ 3: read หรือ updates ถ้าต้องการรันแยกส่วน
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

        T("refuse unknown host key", () => { Ssh.Confirm = null; try { Ssh.Run(t, "true"); } catch (OperationCanceledException) { return "stopped"; } throw new Exception("connected without asking"); });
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
        T("changed files", () => { Sh("echo hi > '/srv/lab/new it'\\''s.TXT'; touch -d '2 days ago' /srv/lab/old.txt"); var r = Lin.Changes(t, "/srv/lab", DateTime.Now.AddMinutes(-10), DateTime.Now.AddMinutes(1), "txt", x); Eq(r.files.Rows.Count, 1, "files"); Eq(r.files.Rows[0]["ชื่อไฟล์"], "new it's.TXT", "name"); Eq(r.files.Rows[0]["การเปลี่ยนแปลง"], "สร้างใหม่", "kind"); return Show(r.files) + Show(r.summary); });
        T("bad folder", () => { Fails(() => Lin.Scan(t, "/nope", x), "ไม่พบโฟลเดอร์"); Fails(() => Lin.Scan(t, @"C:\", x), "Linux"); return ""; });

        T("user without sudo", () => { var p = new Target { Host = t.Host, User = "plain", Pass = t.Pass, Linux = true }; Eq(Ssh.IsRoot(p), false, "root"); var o = Sys.Inventory[0].get(p); Eq(o.Select("[รายการ]='สิทธิ์'").Length, 1, "notice"); Fails(() => Sys.Firewall(p), "sudo"); Fails(() => Lin.Logs(p, 24, true, x), "ไม่มีสิทธิ์อ่าน log"); return Show(Net.UsedPorts(p, x), 2); });
        T("sudo without password", () => { try { Sh("echo 'plain ALL=(ALL) NOPASSWD: ALL' > /etc/sudoers.d/ittb; chmod 440 /etc/sudoers.d/ittb"); var p = new Target { Host = t.Host, User = "plain", Pass = t.Pass + "", Linux = true }; Ssh.Forget(p); Eq(Ssh.Run(p, "id -u; timeout 1 cat").Trim(), "0", "uid and empty stdin"); return ""; } finally { Sh("rm -f /etc/sudoers.d/ittb"); Ssh.Forget(new Target { Host = t.Host, User = "plain", Pass = t.Pass, Linux = true }); } });
        _part = "updates"; if (_want == "updates") Ssh.Confirm = (h, f) => true;
        T("find updates", () =>
        {
            Sh("rm -rf /var/lib/ittoolbox"); var (l, note) = Updates.Find(t, x); var u = l.Single(i => i.Name == "ittb-demo"); Eq(u.To.Replace("-1", ""), "2.0", "new"); Eq(u.From.Replace("-1", ""), "1.0", "old"); Eq(u.Url, "https://example.com/ittb", "homepage"); Eq(u.About.Contains("Second line"), true, "description"); Eq(u.SizeMb > 0, true, "size");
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
