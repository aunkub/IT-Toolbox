using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace ITToolbox
{
    /// <summary>อ่านเครื่อง Linux ผ่าน SSH ด้วยคำสั่งของระบบเอง ไม่ติดตั้งหรือแก้ไขอะไรที่ปลายทาง</summary>
    public static class Lin
    {
        const char Tab = '\t';
        static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        public static double N(string s) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : 0;
        public static DateTime? Time(string unix) => N(unix) > 0 ? Epoch.AddSeconds(N(unix)).ToLocalTime() : (DateTime?)null;
        static string Unix(DateTime d) => ((long)(d.ToUniversalTime() - Epoch).TotalSeconds).ToString();
        static string[] Words(string s) => s.Split(new[] { ' ', Tab }, StringSplitOptions.RemoveEmptyEntries);
        static string At(string[] a, int i) => i < a.Length ? a[i].Trim() : "";

        /// <summary>script แบ่งผลเป็นส่วนด้วยบรรทัด @@ชื่อ</summary>
        public class Parts
        {
            readonly Dictionary<string, List<string>> _d = new Dictionary<string, List<string>>();
            public Parts(string text)
            {
                List<string> cur = null;
                foreach (var l in text.Split('\n')) if (l.StartsWith("@@")) _d[l.Substring(2).Trim()] = cur = new List<string>(); else cur?.Add(l.TrimEnd('\r'));
            }
            public List<string> this[string k] => _d.TryGetValue(k, out var v) ? v.Where(l => l.Trim() != "").ToList() : new List<string>();
            public string One(string k, int line = 0) => this[k].Skip(line).FirstOrDefault()?.Trim() ?? "";
        }
        static Parts Read(Target t, string script, Ctx x = null, int seconds = 60) => new Parts(Ssh.Run(t, script, x, seconds));

        // ---------- ภาพรวม ----------
        const string Basic = @"echo @@os; . /etc/os-release; echo ""$PRETTY_NAME""; echo @@name; uname -n; echo @@up; cat /proc/uptime; echo @@cores; nproc; echo @@mem; cat /proc/meminfo
echo @@ssh; echo ""$ITTB_SSH""; echo @@df; " + Df + @"; echo @@cpu; head -n1 /proc/stat; sleep 1; head -n1 /proc/stat
";
        // ตัดจุด mount แบบอ่านอย่างเดียวที่ไม่ได้ตั้งไว้ใน fstab: เป็นไฟล์ image ที่เต็ม 100% เสมอ เช่น ISO หรือ kernel headers ของ WSL
        const string Df = "df -PTk 2>/dev/null | awk 'BEGIN{while((getline l<\"/proc/mounts\")>0){split(l,a,\" \");if(a[2]!=\"/\"&&a[4]~/^ro(,|$)/)ro[a[2]]=1};while((getline l<\"/etc/fstab\")>0){split(l,a,\" \");delete ro[a[2]]}}{m=$0;sub(/^.*% +/,\"\",m);if(!(m in ro))print}'";
        /// <summary>เวลา CPU ที่ใช้งาน และเวลารวม จากบรรทัด cpu ของ /proc/stat (guest นับรวมใน user แล้ว)</summary>
        static (double busy, double all) Ticks(string line) { var v = Words(line).Skip(1).Take(8).Select(N).ToArray(); return v.Length < 5 ? (0, 0) : (v.Sum() - v[3] - v[4], v.Sum()); }
        static double Cpu(Parts p) { var a = Ticks(p.One("cpu")); var b = Ticks(p.One("cpu", 1)); return b.all > a.all ? (b.busy - a.busy) * 100 / (b.all - a.all) : 0; }
        static double Mem(Parts p, string key) => N(Words(p["mem"].FirstOrDefault(l => l.StartsWith(key + ":")) ?? "").Skip(1).FirstOrDefault()) * 1024;

        /// <summary>เฉพาะที่เก็บข้อมูลจริง: ตัดระบบไฟล์ในหน่วยความจำ และจุด mount ซ้ำของอุปกรณ์เดียวกัน</summary>
        public static List<(string dev, string type, double total, double free, string mount)> Mounts(IEnumerable<string> df) => df.Select(l => Regex.Match(l, @"^(\S.*?)\s+(\S+)\s+(\d+)\s+(\d+)\s+(-?\d+)\s+\S+%\s+(/.*)$")).Where(m => m.Success)
            .Select(m => (dev: m.Groups[1].Value, type: m.Groups[2].Value, total: N(m.Groups[3].Value) * 1024, used: N(m.Groups[4].Value) * 1024, free: N(m.Groups[5].Value) * 1024, mount: m.Groups[6].Value))
            .Where(m => m.total > 0 && (m.mount == "/" || !m.type.StartsWith("fuse.") && m.type != "squashfs" && !m.dev.StartsWith("/dev/loop") && (m.dev.StartsWith("/dev/") || m.dev.StartsWith("//") || m.dev.Contains(":/") || m.type == "zfs")))
            .GroupBy(m => m.dev).Select(g => g.OrderBy(m => m.mount.Length).First()).OrderBy(m => m.mount, StringComparer.Ordinal).Select(m => (m.dev, m.type, m.used + m.free, m.free, m.mount)).ToList(); // เหมือน df: ไม่นับส่วนที่กันไว้ให้ root

        public static Health GetHealth(Target t)
        {
            var p = Read(t, Basic); double total = Mem(p, "MemTotal");
            return new Health
            {
                Os = p.One("os"), Name = p.One("name"), Up = TimeSpan.FromSeconds(N(Words(p.One("up")).FirstOrDefault())), MemTotal = total, MemUsed = total - Mem(p, "MemAvailable"), Cpu = Cpu(p), Threads = (int)N(p.One("cores")), Ip = At(Words(p.One("ssh")), 2),
                Disks = Mounts(p["df"]).Select(d => (d.mount, d.total - d.free, d.total)).ToList()
            };
        }

        static DataTable Overview(Target t)
        {
            var p = Read(t, Basic + @"cd /sys/class/dmi/id 2>/dev/null && for f in sys_vendor product_name product_serial bios_version; do echo ""@@$f""; cat $f 2>/dev/null; done; cd /
echo @@uname; uname -rm; echo @@lscpu; lscpu; echo @@virt; systemd-detect-virt; echo @@who; who | awk '{print $1}' | sort -u; echo @@tz; z=$(readlink -f /etc/localtime); case $z in */zoneinfo/*) z=${z#*zoneinfo/};; *) z=$(date +%Z);; esac; echo ""$z (UTC$(date +%:z))""; echo @@load; cat /proc/loadavg; echo @@born; stat -c %W /; stat -c %Y /etc/machine-id
echo @@boot; [ -e /run/reboot-required ] && echo yes; needs-restarting -r >/dev/null 2>&1; [ $? = 1 ] && command -v needs-restarting >/dev/null && echo yes; echo @@root; id -u; true");
            string Cpu1(string k) => p["lscpu"].Where(l => l.TrimStart().StartsWith(k + ":")).Select(l => l.Substring(l.IndexOf(':') + 1).Trim()).FirstOrDefault() ?? "";
            double mt = Mem(p, "MemTotal"), mu = mt - Mem(p, "MemAvailable"), st = Mem(p, "SwapTotal"), su = st - Mem(p, "SwapFree"); var up = TimeSpan.FromSeconds(N(Words(p.One("up")).FirstOrDefault())); var r = Util.Tab("รายการ", "ค่า");
            void A(string k, string v) { if (v.Trim(' ', '/') != "") r.Rows.Add(k, v.Trim()); }
            A("ชื่อเครื่อง", p.One("name")); A("ระบบปฏิบัติการ", p.One("os")); A("Kernel", p.One("uname")); A("ผู้ผลิต / รุ่น", p.One("sys_vendor") + " " + p.One("product_name")); A("Serial / BIOS", p.One("product_serial") + " / " + p.One("bios_version"));
            A("เครื่องเสมือน", p.One("virt") == "none" ? "ไม่ใช่" : p.One("virt")); A("CPU", $"{Cpu1("Model name")} × {Math.Max(1, N(Cpu1("Socket(s)")))} ({Math.Max(1, N(Cpu1("Socket(s)"))) * Math.Max(1, N(Cpu1("Core(s) per socket")))} cores / {p.One("cores")} threads)"); A("ใช้ CPU", $"{Cpu(p):N0}%");
            A("Load เฉลี่ย 1 / 5 / 15 นาที", string.Join(" / ", Words(p.One("load")).Take(3))); A("ใช้หน่วยความจำ", $"{mu / Util.GB:N1} / {mt / Util.GB:N1} GB ({mu * 100 / Math.Max(1, mt):N0}%)"); A("ใช้ Swap", st > 0 ? $"{su / Util.GB:N1} / {st / Util.GB:N1} GB" : "ไม่มี Swap");
            A("ผู้ใช้ที่ล็อกอิน", string.Join(", ", p["who"])); A("เขตเวลา", p.One("tz")); A("ติดตั้งเมื่อ", (Time(p.One("born")) ?? Time(p.One("born", 1)))?.ToString("yyyy-MM-dd HH:mm") ?? ""); A("เปิดเครื่องเมื่อ", $"{DateTime.Now - up:yyyy-MM-dd HH:mm} ({(int)up.TotalDays} วัน {up.Hours} ชม.)");
            A("ต้องรีสตาร์ต", p.One("boot") != "" ? "ใช่ มีอัปเดตที่รอรีสตาร์ต" : "ไม่"); if (p.One("root") != "0") A("สิทธิ์", $"ผู้ใช้ {t.User} ใช้ sudo ไม่ได้ บางหมวดจะเห็นไม่ครบ"); return r;
        }

        // ---------- Inventory ----------
        /// <summary>ชื่อหมวดตรงกับฝั่ง Windows หน้าจอจึงใช้ร่วมกันได้</summary>
        public static readonly Dictionary<string, Func<Target, DataTable>> Inventory = new Dictionary<string, Func<Target, DataTable>> {
            ["ภาพรวม"] = Overview, ["หน่วยความจำ"] = Memory, ["ไดรฟ์"] = Drives, ["ดิสก์จริง"] = Disks, ["เครือข่าย"] = Networks, ["โปรแกรมที่ทำงาน"] = Processes, ["โปรแกรมที่ติดตั้ง"] = t => Apps.Table(Packages(t)), ["Services"] = Services, ["Hotfix"] = History, ["ผู้ใช้ในเครื่อง"] = Users, ["แชร์"] = Shares };

        static DataTable Memory(Target t)
        {
            var r = Util.Tab("ช่อง", "ความจุ (GB):n", "ความเร็ว (MHz):i", "ผู้ผลิต", "Part number", "Serial"); var o = Ssh.Run(t, "command -v dmidecode >/dev/null || { echo @@none; exit 0; }; dmidecode -t 17 2>&1; true");
            if (o.StartsWith("@@none")) throw new UserError($"{t.Host} ไม่มีคำสั่ง dmidecode จึงอ่านรายละเอียด RAM แต่ละแถวไม่ได้ (ขนาดรวมดูได้ที่ ภาพรวม)"); if (Regex.IsMatch(o, "Permission denied")) throw new UserError("ต้องใช้สิทธิ์ root หรือ sudo เพื่ออ่านรายละเอียด RAM");
            foreach (var b in Regex.Split(o, @"\n\s*\n").Where(b => b.Contains("Memory Device")))
            {
                string G(string k) { var m = Regex.Match(b, @"^\s+" + Regex.Escape(k) + @":\s*(.*)$", RegexOptions.Multiline); return m.Success && !Regex.IsMatch(m.Groups[1].Value, "^(Not Specified|Unknown|None)") ? m.Groups[1].Value.Trim() : ""; }
                var size = Regex.Match(G("Size"), @"^(\d+) (MB|GB|TB)"); if (size.Success) r.Rows.Add(G("Locator"), N(size.Groups[1].Value) * (size.Groups[2].Value == "MB" ? 1 / 1024.0 : size.Groups[2].Value == "TB" ? 1024 : 1), (long)N(Regex.Match(G("Speed"), @"^\d+").Value), G("Manufacturer"), G("Part Number"), G("Serial Number"));
            }
            return r;
        }
        static DataTable Drives(Target t)
        {
            var r = Util.Tab("ไดรฟ์", "ชื่อ", "ระบบไฟล์", "ทั้งหมด (GB):n", "ว่าง (GB):n", "ว่าง (%):n", "สัดส่วน:n"); double G(double b) => Math.Round(b / Util.GB, 2);
            foreach (var d in Mounts(Read(t, "echo @@df; " + Df + "; true")["df"])) r.Rows.Add(d.mount, d.dev, d.type, G(d.total), G(d.free), Math.Round(d.free * 100 / Math.Max(1, d.total), 1), (d.total - d.free) * 100 / Math.Max(1, d.total)); return r;
        }
        static DataTable Disks(Target t)
        {
            var r = Util.Tab("รุ่น", "เชื่อมต่อ", "ความจุ (GB):n", "สถานะ", "Serial", "อุปกรณ์", "ชนิด");
            foreach (var l in Ssh.Run(t, @"lsblk -dbnP -o NAME,TYPE,SIZE,ROTA,TRAN,MODEL,SERIAL 2>/dev/null | while read -r l; do n=$(echo ""$l"" | sed 's/^NAME=""\([^""]*\)"".*/\1/'); h=$(command -v smartctl >/dev/null && smartctl -H ""/dev/$n"" 2>/dev/null | grep -E 'overall-health|Health Status' | sed 's/.*: *//'); echo ""$l HEALTH=\""$h\""""; done; true").Split('\n'))
            {
                string G(string k) => Regex.Match(l, @"\b" + k + "=\"([^\"]*)\"").Groups[1].Value.Trim(); if (G("TYPE") != "disk" || N(G("SIZE")) == 0 || Regex.IsMatch(G("NAME"), "^(zram|ram|nbd)")) continue; var h = G("HEALTH");
                r.Rows.Add(G("MODEL") == "" ? G("NAME") : G("MODEL"), G("TRAN"), Math.Round(N(G("SIZE")) / Util.GB, 2), h == "" ? "ไม่มีข้อมูล SMART" : h == "PASSED" || h == "OK" ? "OK" : h, G("SERIAL"), "/dev/" + G("NAME"), G("ROTA") == "1" ? "HDD" : "SSD / เสมือน");
            }
            return r;
        }
        static DataTable Networks(Target t)
        {
            var p = Read(t, "echo @@addr; ip -o addr show; echo @@link; ip -o link show; echo @@route; ip route show default; ip -6 route show default; echo @@dns; { resolvectl dns 2>/dev/null | sed 's/^[^:]*://'; grep '^nameserver' /etc/resolv.conf | cut -d' ' -f2; } | tr ' ' '\\n' | sort -u; true");
            var r = Util.Tab("การ์ด", "IP", "Gateway", "DNS", "DHCP", "MAC", "สถานะการ์ด"); var dns = string.Join(", ", p["dns"].Select(d => d.Trim()).Where(d => d != "" && !d.StartsWith("127.")).DefaultIfEmpty(string.Join(", ", p["dns"])));
            foreach (var g in p["link"].Select(l => (name: Regex.Match(l, @"^\d+: ([^:@]+)").Groups[1].Value, l)).Where(g => g.name != "" && g.name != "lo"))
            {
                var a = p["addr"].Where(l => Words(l).Skip(1).FirstOrDefault() == g.name).ToList(); if (a.Count == 0) continue;
                r.Rows.Add(g.name, string.Join(", ", a.Select(l => At(Words(l), 3))), string.Join(", ", p["route"].Where(l => Regex.IsMatch(l, @"\bdev " + Regex.Escape(g.name) + @"\b")).Select(l => Regex.Match(l, @"via (\S+)").Groups[1].Value).Where(s => s != "").Distinct()), dns, a.Any(l => l.Contains(" dynamic ")) ? "ใช่" : "ไม่", Regex.Match(g.l, @"link/\S+ (\S+)").Groups[1].Value, Regex.Match(g.l, @"state (\S+)").Groups[1].Value);
            }
            return r;
        }
        /// <summary>อ่าน /proc สองครั้งห่างกัน 1 วินาที: % CPU เทียบกับทั้งเครื่อง เหมือน Task Manager; โปรแกรมที่เพิ่งเปิดระหว่างวัดเริ่มนับจาก 0</summary>
        static DataTable Processes(Target t)
        {
            const string stat = "cat /proc/[0-9]*/stat 2>/dev/null"; var p = Read(t, $"echo @@n; nproc; getconf PAGESIZE; getconf CLK_TCK; echo @@a; {stat}; cut -d' ' -f1 /proc/uptime | sed 's/^/up /'; sleep 1; echo @@b; {stat}; cut -d' ' -f1 /proc/uptime | sed 's/^/up /'; echo @@args; ps -eo pid=,user:32=,args= -ww");
            Dictionary<string, (string name, double cpu, double rss, long threads)> Get(string k) => p[k].Select(l => (l, i: l.IndexOf('('), j: l.LastIndexOf(')'))).Where(s => s.i > 0 && s.j > s.i).GroupBy(s => s.l.Substring(0, s.i).Trim()).ToDictionary(g => g.Key, g => { var s = g.First(); var f = Words(s.l.Substring(s.j + 1)); return (s.l.Substring(s.i + 1, s.j - s.i - 1), N(At(f, 11)) + N(At(f, 12)), N(At(f, 21)), (long)N(At(f, 17))); });
            double Up(string k) => N(p[k].Where(l => l.StartsWith("up ")).Select(l => l.Substring(3)).LastOrDefault()); var a = Get("a"); var b = Get("b"); double span = Math.Max(.2, Up("b") - Up("a")) * Math.Max(1, N(p.One("n", 2))) * Math.Max(1, N(p.One("n"))), page = Math.Max(1, N(p.One("n", 1)));
            var args = p["args"].Select(l => Regex.Match(l, @"^\s*(\d+)\s+(\S+)\s+(.*)$")).Where(m => m.Success).GroupBy(m => m.Groups[1].Value).ToDictionary(g => g.Key, g => (user: g.First().Groups[2].Value, cmd: g.First().Groups[3].Value));
            var r = Util.Tab("โปรแกรม", "PID:i", "CPU (%):n", "หน่วยความจำ (MB):n", "Threads:i", "ผู้ใช้", "ไฟล์");
            foreach (var i in b) if (args.TryGetValue(i.Key, out var c) && !c.cmd.Contains("ITTB_SSH=") && !c.cmd.Contains("@@args")) r.Rows.Add(i.Value.name, (long)N(i.Key), Math.Round(Math.Max(0, i.Value.cpu - (a.TryGetValue(i.Key, out var o) ? o.cpu : 0)) * 100 / span, 1), Util.Mb(i.Value.rss * page), i.Value.threads, c.user, c.cmd.Length > 500 ? c.cmd.Substring(0, 500) : c.cmd);
            r.DefaultView.Sort = "[หน่วยความจำ (MB)] DESC"; return r;
        }
        public static List<App> Packages(Target t) => Ssh.Run(t, @"if command -v dpkg-query >/dev/null; then dpkg-query -W -f '${db:Status-Abbrev}\t${binary:Package}\t${Version}\t${Installed-Size}\t${Maintainer}\t${binary:Summary}\n' | grep '^.i' | while IFS='	' read -r s p v z m d; do f=/var/lib/dpkg/info/$p.list; [ -e ""$f"" ] || f=/var/lib/dpkg/info/${p%%:*}.list; printf '%s\t%s\t%s\t%s\t%s\n' ""$p"" ""$v"" ""$z"" ""$m"" ""$d""; done; echo @@when; cd /var/lib/dpkg/info && stat -c '%Y %n' *.list
elif command -v rpm >/dev/null; then rpm -qa --qf '%{NAME}\t%{VERSION}-%{RELEASE}\t%{SIZE}\t%{VENDOR}\t%{SUMMARY}\t%{INSTALLTIME}\n'; else echo @@none; fi").Split(new[] { "@@when\n" }, 2, StringSplitOptions.None) is var s && s[0].StartsWith("@@none") ? throw new UserError("รองรับเฉพาะ Linux ที่ใช้ dpkg หรือ rpm")
            : When(s.Length > 1 ? s[1] : "") is var when ? s[0].Split('\n').Select(l => l.Split(Tab)).Where(f => f.Length >= 5 && f[0] != "gpg-pubkey").Select(f => new App { Name = f[0], Version = f[1], SizeMb = Math.Round(N(f[2]) / (f.Length > 5 ? Util.MB : 1024), 4), Publisher = f[3] == "(none)" ? "" : f[3], Location = f[4], Date = (Time(f.Length > 5 ? f[5] : when.TryGetValue(f[0], out var w) || when.TryGetValue(f[0].Split(':')[0], out w) ? w : ""))?.ToString("yyyyMMdd") ?? "", Key = f[0], Uninstall = "" }).OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ToList() : null;
        static Dictionary<string, string> When(string s) => s.Split('\n').Select(l => l.Split(new[] { ' ' }, 2)).Where(f => f.Length == 2).GroupBy(f => f[1].Replace(".list", "")).ToDictionary(g => g.Key, g => g.First()[0]);

        static DataTable Services(Target t)
        {
            var o = Ssh.Run(t, @"u=$( { systemctl list-unit-files --type=service --no-legend --no-pager --plain; systemctl list-units --all --type=service --no-legend --no-pager --plain; } | awk '{print $1}' | grep '\.service$' | grep -v '@\.service$' | sort -u); systemctl show --no-pager -p Id,Names,Description,LoadState,ActiveState,SubState,UnitFileState,User,ExecStart,FragmentPath -- $u");
            var r = Util.Tab("ชื่อ", "ชื่อที่แสดง", "สถานะ", "เริ่มแบบ", "บัญชี", "ไฟล์"); var seen = new HashSet<string>();
            foreach (var b in Regex.Split(o, @"\n\s*\n"))
            {
                var d = b.Split('\n').Select(l => l.Split(new[] { '=' }, 2)).Where(f => f.Length == 2).GroupBy(f => f[0]).ToDictionary(g => g.Key, g => g.First()[1]); string G(string k) => d.TryGetValue(k, out var v) ? v : ""; if (G("Id") == "" || G("LoadState") == "not-found" || !seen.Add(G("Id"))) continue; string a = G("ActiveState"), f = G("UnitFileState"), sub = G("SubState");
                r.Rows.Add(Regex.Replace(G("Id"), @"\.service$", ""), G("Description"), a == "failed" ? "Failed" : a == "active" ? sub == "exited" ? "ทำงานจบแล้ว" : "Running" : a == "activating" ? "กำลังเริ่ม" : "Stopped", f.StartsWith("enabled") || f == "generated" ? "Auto" : f.StartsWith("masked") ? "Disabled" : "Manual", G("User") == "" ? "root" : G("User"), Regex.Match(G("ExecStart"), @"argv\[\]=(.*?) ;").Groups[1].Value is var e && e != "" ? e : G("FragmentPath"));
            }
            r.DefaultView.Sort = "[ชื่อ] ASC"; return r;
        }
        static DataTable History(Target t)
        {
            var r = Util.Tab("แพ็กเกจ", "ทำอะไร", "เวอร์ชันเดิม", "เวอร์ชันใหม่", "เมื่อ");
            var o = Ssh.Run(t, @"if command -v dpkg-query >/dev/null; then { for f in $(ls -1tr /var/log/dpkg.log* 2>/dev/null); do case $f in *.gz) zcat $f;; *) cat $f;; esac; done; } | grep -E '^[^ ]+ [^ ]+ (upgrade|install|remove) ' | tail -n 5000 | sort -r; else rpm -qa --qf '%{INSTALLTIME}\t%{NAME}\t%{VERSION}-%{RELEASE}\n' | sort -rn; fi; true");
            foreach (var l in o.Split('\n'))
                if (l.Split(Tab) is var f && f.Length == 3) r.Rows.Add(f[1], "ติดตั้งหรืออัปเดต", "", f[2], Time(f[0])?.ToString("yyyy-MM-dd HH:mm"));
                else if (l.Split(' ') is var w && w.Length >= 6) r.Rows.Add(w[3], w[2] == "upgrade" ? "อัปเดต" : w[2] == "install" ? "ติดตั้ง" : "ถอน", w[4] == "<none>" ? "" : w[4], w[5] == "<none>" ? "" : w[5], w[0] + " " + w[1].Substring(0, 5));
            return r;
        }
        static DataTable Users(Target t)
        {
            var p = Read(t, @"echo @@min; awk '$1==""UID_MIN""{print $2}' /etc/login.defs; echo @@groups; getent group sudo wheel; echo @@pw; getent passwd | while IFS=: read -r u x i g n h s; do printf '%s\t%s\t%s\t%s\t%s\t%s\n' ""$u"" ""$i"" ""$n"" ""$h"" ""$s"" ""$(passwd -S ""$u"" 2>/dev/null)""; done; true");
            var admin = new HashSet<string>(p["groups"].SelectMany(l => l.Split(':').Last().Split(','))); double min = Math.Max(500, N(p.One("min"))); var r = Util.Tab("ชื่อ", "ชื่อเต็ม", "สถานะ", "ล็อก", "รหัสผ่านหมดอายุ", "สิทธิ์ sudo", "Shell");
            foreach (var f in p["pw"].Select(l => l.Split(Tab)).Where(f => f.Length >= 6 && (f[1] == "0" || N(f[1]) >= min && N(f[1]) < 65534)))
            {
                var s = Words(f[5]); bool locked = At(s, 1).StartsWith("L"), shell = !Regex.IsMatch(f[4], "(nologin|false)$"); var max = N(At(s, 4));
                r.Rows.Add(f[0], f[2].Split(',')[0], shell ? "ใช้งาน" : "ปิดใช้งาน", s.Length == 0 ? "ไม่ทราบ" : locked ? "ล็อกรหัสผ่าน" : At(s, 1) == "NP" ? "ไม่มีรหัสผ่าน" : "", s.Length == 0 ? "ไม่ทราบ" : max > 0 && max < 99999 ? $"ทุก {max} วัน" : "ไม่", f[1] == "0" || admin.Contains(f[0]) ? "ใช่" : "", f[4]);
            }
            return r;
        }
        static DataTable Shares(Target t)
        {
            var r = Util.Tab("ชื่อ", "Path", "คำอธิบาย"); var p = Read(t, "echo @@smb; command -v testparm >/dev/null && testparm -s 2>/dev/null; echo @@nfs; command -v exportfs >/dev/null && exportfs -s 2>/dev/null || grep -v '^#' /etc/exports 2>/dev/null; true"); string name = "", path = "", note = "";
            void Flush() { if (path != "") r.Rows.Add(name, path, "Samba" + (note == "" ? "" : " · " + note)); path = note = ""; }
            foreach (var l in p["smb"].Select(l => l.Trim())) if (l.StartsWith("[")) { Flush(); name = l.Trim('[', ']'); } else if (l.StartsWith("path =")) path = l.Substring(6).Trim(); else if (l.StartsWith("comment =")) note = l.Substring(9).Trim(); Flush();
            foreach (var l in p["nfs"]) { var w = Words(l); r.Rows.Add(Path.GetFileName(w[0].TrimEnd('/')), w[0], "NFS · " + string.Join(" ", w.Skip(1))); } return r;
        }

        // ---------- พอร์ตและการเชื่อมต่อ ----------
        static readonly Dictionary<string, int> States = new Dictionary<string, int> { ["LISTEN"] = 2, ["SYN-SENT"] = 3, ["SYN-RECV"] = 4, ["ESTAB"] = 5, ["FIN-WAIT-1"] = 6, ["FIN-WAIT-2"] = 7, ["CLOSE-WAIT"] = 8, ["CLOSING"] = 9, ["LAST-ACK"] = 10, ["TIME-WAIT"] = 11, ["UNCONN"] = 2 };
        static (string ip, int port) Addr(string s) { int i = s.LastIndexOf(':'); var ip = s.Substring(0, Math.Max(0, i)).Trim('[', ']'); int z = ip.IndexOf('%'); if (z > 0) ip = ip.Substring(0, z).Trim('[', ']'); return (ip == "*" ? "::" : Net.NormIp(ip), int.TryParse(s.Substring(i + 1), out var n) ? n : 0); }

        /// <summary>แปลงผล ss -Htunap; own = SSH_CONNECTION ของโปรแกรมนี้เอง ไม่นำมาแสดง</summary>
        public static List<(bool udp, TcpRow row, long pid)> Sockets(IEnumerable<string> lines, string own)
        {
            var me = Words(own); var r = new List<(bool, TcpRow, long)>();
            foreach (var l in lines)
            {
                var w = Words(l); if (w.Length < 6 || !States.TryGetValue(w[1], out var st)) continue; var (li, lp) = Addr(w[4]); var (ri, rp) = Addr(w[5]); if (me.Length == 4 && lp.ToString() == me[3] && rp.ToString() == me[1] && ri == Net.NormIp(me[0])) continue;
                var m = Regex.Matches(l, @"\(""([^""]*)"",pid=(\d+)").Cast<Match>().ToList(); r.Add((w[0] == "udp", new TcpRow { LocalIP = li, LocalPort = lp, RemoteIP = ri, RemotePort = rp, State = w[0] == "udp" && w[1] == "ESTAB" ? 5 : st, Proc = string.Join(", ", m.Select(i => i.Groups[1].Value).Distinct()) }, m.Count > 0 ? (long)N(m[0].Groups[2].Value) : 0));
            }
            return r;
        }
        public static List<(bool udp, TcpRow row, long pid)> Sockets(Target t) { var p = Read(t, "echo @@own; echo \"$ITTB_SSH\"; echo @@ss; ss -Htunap"); return Sockets(p["ss"], p.One("own")); }

        // ---------- Firewall ----------
        const string FwScript = @"echo @@state; firewall-cmd --state 2>&1; echo @@def; firewall-cmd --get-default-zone 2>/dev/null; echo @@zones; firewall-cmd --list-all-zones 2>/dev/null; echo @@svc; grep -oH '<port [^>]*>' /usr/lib/firewalld/services/*.xml /etc/firewalld/services/*.xml 2>/dev/null
echo @@ufw; ufw status verbose 2>/dev/null; echo @@ipt; iptables-save 2>/dev/null; echo @@ip6; ip6tables-save 2>/dev/null; echo @@nft; nft list ruleset 2>/dev/null; echo @@id; id -u; true";
        static DataTable FwTab() => Util.Tab("ชื่อกฎ", "ทิศทาง", "การทำงาน", "มีผลตอนนี้", "โปรโตคอล", "พอร์ต", "IP อีกฝั่ง", "โปรไฟล์", "โปรแกรม / Service", "ที่มา");
        public static (List<Sys.Profile> profiles, string service, DataTable rules) Firewall(Target t)
        {
            var p = Read(t, FwScript); if (p.One("id") != "0") throw new UserError($"ต้องใช้สิทธิ์ root หรือ sudo เพื่ออ่าน Firewall ของ {t.Host}"); return Firewall(p);
        }
        public static (List<Sys.Profile> profiles, string service, DataTable rules) Firewall(Parts p)
        {
            var r = FwTab(); var list = new List<Sys.Profile>(); string All(string s) => s == "" ? "ทั้งหมด" : s;
            void Add(string name, string dir, string act, string proto, string port, string ip, string prof, string svc, string from) => r.Rows.Add(name, dir, act, "ใช่", All(proto), All(port), All(ip), prof, svc, from);
            void Prof(string name, bool block, string from) => list.Add(new Sys.Profile { Name = name, State = "เปิด", Inbound = block ? "บล็อก" : "อนุญาตทั้งหมด", From = from, Active = true });
            string Act(string s) => Regex.IsMatch(s, "ACCEPT|ALLOW|accept|LIMIT") ? "อนุญาต" : Regex.IsMatch(s, "DROP|DENY|REJECT|drop|reject") ? "บล็อก" : "อื่น ๆ";
            if (p.One("state") == "running")
            {
                var svc = p["svc"].Select(l => Regex.Match(l, @"/([^/]+)\.xml:<port (.*)>")).Where(m => m.Success).ToLookup(m => m.Groups[1].Value, m => (proto: Regex.Match(m.Groups[2].Value, "protocol=\"([^\"]*)").Groups[1].Value.ToUpper(), port: Regex.Match(m.Groups[2].Value, "\\bport=\"([^\"]*)").Groups[1].Value)); string zone = "";
                foreach (var l in p["zones"])
                {
                    if (!char.IsWhiteSpace(l[0])) { var h = Regex.Match(l, @"^(\S+)(.*)$"); zone = h.Groups[2].Value.Contains("active") || h.Groups[1].Value == p.One("def") ? h.Groups[1].Value : ""; continue; }
                    if (zone == "") continue; var kv = l.Trim().Split(new[] { ':' }, 2); var v = Words(At(kv, 1));
                    if (l.Trim().StartsWith("rule ")) Add(l.Trim(), "ขาเข้า", Act(l), Regex.Match(l, "protocol=\"([^\"]*)").Groups[1].Value.ToUpper(), Regex.Match(l, "\\bport=\"([^\"]*)").Groups[1].Value, Regex.Match(l, "source.*?address=\"([^\"]*)").Groups[1].Value, zone, Regex.Match(l, "service name=\"([^\"]*)").Groups[1].Value, "firewalld (rich rule)");
                    else if (kv[0] == "target") Prof("firewalld: " + zone, At(kv, 1) != "ACCEPT", "โซนที่ใช้งาน");
                    else if (kv[0] == "services") foreach (var s in v) foreach (var g in (svc[s].Any() ? svc[s] : new[] { (proto: "", port: "") }).GroupBy(i => i.proto)) Add(s, "ขาเข้า", "อนุญาต", g.Key, string.Join(", ", g.Select(i => i.port)), "", zone, s, "firewalld (service)");
                    else if (kv[0] == "ports") foreach (var s in v) Add("พอร์ต " + s, "ขาเข้า", "อนุญาต", s.Split('/').Last().ToUpper(), s.Split('/')[0], "", zone, "", "firewalld (port)");
                }
                return (list, "firewalld", r);
            }
            if (p["ufw"].Any(l => l.Trim() == "Status: active"))
            {
                Prof("ufw", !(p["ufw"].FirstOrDefault(l => l.StartsWith("Default:")) ?? "").Contains("allow (incoming)"), "ค่าเริ่มต้นขาเข้า");
                foreach (var m in p["ufw"].Select(l => Regex.Match(l, @"^(.+?)\s{2,}(ALLOW|DENY|REJECT|LIMIT)(?: (IN|OUT|FWD))?\s{2,}(.+?)(?:\s+#\s*(.*))?$")).Where(m => m.Success))
                {
                    string to = m.Groups[1].Value.Trim(), from = m.Groups[4].Value.Trim(); var port = Regex.Match(to, @"(?:^|\s)([\d,:]+)(?:/(\w+))?(?:\s|$)"); bool isIp = Regex.IsMatch(port.Groups[1].Value, @"::"); var note = m.Groups[5].Value.Trim();
                    Add(note != "" ? note : to, m.Groups[3].Value == "OUT" ? "ขาออก" : m.Groups[3].Value == "FWD" ? "ส่งต่อ" : "ขาเข้า", Act(m.Groups[2].Value), port.Groups[2].Value.ToUpper(), isIp ? "" : port.Groups[1].Value, from.StartsWith("Anywhere") ? "" : from, "ufw", port.Success ? Regex.Match(to, @"\((?!v6)([^)]*)\)").Groups[1].Value : to, to.Contains("(v6)") ? "ufw (IPv6)" : "ufw");
                }
                return (list, "ufw", r);
            }
            foreach (var (part, v) in new[] { ("ipt", "IPv4"), ("ip6", "IPv6") })
            {
                var table = ""; var live = new HashSet<string> { "INPUT" }; var jumps = p[part].SkipWhile(l => l != "*filter").TakeWhile(l => l != "COMMIT").Select(l => Regex.Match(l, @"^-A (\S+).*? -[jg] (\S+)")).Where(m => m.Success).Select(m => (chain: m.Groups[1].Value, to: m.Groups[2].Value)).ToList();
                while (jumps.Count(j => live.Contains(j.chain) && live.Add(j.to)) > 0) { } // chain ที่ INPUT ไปถึง: ufw ที่ปิดแล้วทิ้ง chain ว่างไว้ ไม่นับว่ามี Firewall
                foreach (var l in p[part])
                {
                    if (l.StartsWith("*")) { table = l.Substring(1); continue; } if (table != "filter") continue; var w = Words(l); if (l.StartsWith(":INPUT")) { if (live.Overlaps(new[] { "ACCEPT", "DROP", "REJECT" }) || At(w, 1) != "ACCEPT") Prof("iptables " + v, At(w, 1) == "DROP" || p[part].Any(i => Regex.IsMatch(i, "^-A INPUT -j (DROP|REJECT)")), "ค่าเริ่มต้นของ INPUT"); continue; }
                    if (!l.StartsWith("-A ")) continue; string G(string rx) => Regex.Match(l, rx).Groups[1].Value; var chain = At(w, 1); var ip = G(chain == "OUTPUT" ? @"-d (\S+)" : @"-s (\S+)");
                    Add(G("--comment \"([^\"]*)\"") is var c && c != "" ? c : l.Substring(3), chain == "INPUT" ? "ขาเข้า" : chain == "OUTPUT" ? "ขาออก" : "chain " + chain, Act(G(@"-j (ACCEPT|DROP|REJECT)(?:\s|$)")), G(@"-p (\S+)").ToUpper(), G(@"--dports? (\S+)"), ip, "iptables", G(@"-j (\S+)"), "iptables " + v);
                }
            }
            if (list.Count == 0)
            {
                string chain = "", dir = ""; bool ipt = false; foreach (var l in p["nft"].Select(l => l.Trim()))
                {
                    if (l.StartsWith("table ")) { chain = ""; ipt = Regex.IsMatch(l, "^table ip6? filter ") && p["ipt"].Contains("*filter"); continue; } if (ipt) continue; // ตารางเดียวกับที่ iptables แสดงแล้ว
                    if (l.StartsWith("chain ")) { chain = l.Substring(6).TrimEnd(' ', '{'); dir = "chain " + chain; continue; } if (l == "}" || chain == "") continue; var h = Regex.Match(l, @"type (\S+) hook (\w+).*?(?:policy (\w+))?;?$");
                    if (h.Success) { dir = h.Groups[1].Value != "filter" ? "" : h.Groups[2].Value == "input" ? "ขาเข้า" : h.Groups[2].Value == "output" ? "ขาออก" : "ส่งต่อ"; if (dir == "ขาเข้า") Prof("nftables: " + chain, Regex.IsMatch(l, "policy drop"), "ค่าเริ่มต้นของ chain"); continue; }
                    if (dir != "") Add(Regex.Replace(l, @"counter packets \d+ bytes \d+ ?", ""), dir, Act(l), Regex.Match(l, @"\b(tcp|udp|icmp|icmpv6)\b").Value.ToUpper(), Regex.Match(l, @"dport (\{[^}]*\}|\S+)").Groups[1].Value, Regex.Match(l, @"saddr (\{[^}]*\}|\S+)").Groups[1].Value, "nftables", "", "nftables");
                }
            }
            if (list.Count == 0) list.Add(new Sys.Profile { Name = "ไม่มี Firewall", State = "ปิด", Inbound = "อนุญาตทั้งหมด", From = "ไม่พบ firewalld, ufw, iptables หรือ nftables ที่ทำงาน" });
            return (list, list[0].State == "ปิด" ? "ไม่มี" : list[0].Name.Split(' ', ':')[0], r);
        }

        // ---------- Log ----------
        static readonly List<(Regex rx, string meaning, string fix, string url)> Kb = LoadKb();
        static List<(Regex, string, string, string)> LoadKb()
        {
            using (var r = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("LinuxKb.txt"))) // regex มี | ได้ จึงนับ 3 ช่องจากท้าย
                return r.ReadToEnd().Split('\n').Select(l => l.Trim()).Where(l => l != "" && l[0] != '#').Select(l => Regex.Match(l, @"^(.*)\|([^|]*)\|([^|]*)\|([^|]*)$")).Select(m => (new Regex(m.Groups[1].Value, RegexOptions.IgnoreCase), m.Groups[2].Value, m.Groups[3].Value, m.Groups[4].Value)).ToList();
        }
        /// <summary>ตัดส่วนที่เปลี่ยนทุกครั้ง (เลข IP รหัส path ชั่วคราว) เพื่อรวมข้อความชนิดเดียวกัน</summary>
        public static string Shape(string s) => Regex.Replace(Regex.Replace(s, @"(for (?:invalid user )?|user[= ])\S+(?= )", "$1#"), @"0x[0-9a-fA-F]+|\b[0-9a-fA-F]{8,}\b|\b[0-9a-fA-F:]{2,}:[0-9a-fA-F:.]+\b|\d+(?:[.:]\d+)*", "#");
        public static (DataTable table, bool capped) Logs(Target t, int hours, bool warnings, Ctx x)
        {
            string J(string p, string more = "") => $"journalctl --no-pager -q -o short-unix -p {p} --since=-{hours}h -n {ITToolbox.Logs.MaxEvents} {more}";
            var p2 = Read(t, "command -v journalctl >/dev/null || { echo @@none; echo 1; exit 0; }\n" + string.Join("\n", Enumerable.Range(0, warnings ? 5 : 4).Select(i => $"echo @@{i}; {J(i + ".." + i)}")) + $"\necho @@auth; {{ {J("5..6", "_COMM=sshd + _COMM=sshd-session + _COMM=sudo + _COMM=su")}; }} | grep -E '^[^;]*(Failed password|Invalid user|maximum authentication|incorrect password|NOT in sudoers)' | grep -v '(command continued)'; echo @@any; journalctl -q -n1 --no-pager _PID=1 + _TRANSPORT=kernel; true", x, 180);
            if (p2.One("none") != "") throw new UserError($"{t.Host} ไม่มี journalctl (systemd) จึงอ่าน log ไม่ได้"); if (p2["any"].Count == 0) throw new UserError($"ผู้ใช้ {t.User} ไม่มีสิทธิ์อ่าน log ของ {t.Host} ต้องใช้ sudo หรืออยู่ในกลุ่ม systemd-journal / adm");
            bool capped = false; var ev = new List<Ev>(); foreach (var (k, lv) in new[] { ("0", 1), ("1", 1), ("2", 1), ("3", 2), ("4", 3), ("auth", 0) }) { var l = p2[k]; capped |= l.Count >= ITToolbox.Logs.MaxEvents; ev.AddRange(Journal(l, ITToolbox.Logs.Levels[lv])); } return (Analyze(ev), capped);
        }
        public static List<Ev> Journal(IEnumerable<string> lines, string level)
        {
            var r = new List<Ev>(); foreach (var l in lines)
            {
                var m = Regex.Match(l, @"^(\d+\.\d+) \S+ (.+?)(?:\[\d+\])?: (.*)$"); if (m.Success) { var s = m.Groups[3].Value; r.Add(new Ev { Log = "journal", Source = m.Groups[2].Value, Level = level, Time = Time(m.Groups[1].Value).Value, Message = () => s }); }
                else if (r.Count > 0 && char.IsWhiteSpace(l[0])) { var last = r[r.Count - 1]; var s = last.Message() + "\n" + l.Trim(); if (s.Length < 4000) last.Message = () => s; }
            }
            return r;
        }
        public static DataTable Analyze(List<Ev> ev)
        {
            var t = Util.Tab("ระดับ", "จำนวน:i", "Source", "ความหมาย", "แนวทางแก้ไข", "ครั้งล่าสุด:d", "ครั้งแรก:d", "ข้อความล่าสุด", "เอกสารอ้างอิง", "_rank:i");
            foreach (var g in ev.Where(e => e.Message().Trim() != "").GroupBy(e => (e.Level, e.Source, Shape(e.Message().Trim().Split('\n')[0]))))
            {
                var last = g.OrderByDescending(e => e.Time).First(); var msg = last.Message().Trim(); var line = msg.Split('\n')[0]; var k = Kb.FirstOrDefault(i => i.rx.IsMatch(msg));
                t.Rows.Add(g.Key.Level, g.Count(), g.Key.Source, k.rx != null ? k.meaning : line.Length > 200 ? line.Substring(0, 200) + "…" : line, k.rx != null ? k.fix : "ยังไม่มีในฐานความรู้ ดูเหตุการณ์รอบข้างด้วย " + (g.Key.Source == "unknown" ? "journalctl -p warning" : "journalctl -t " + g.Key.Source), last.Time, g.Min(e => e.Time), msg, k.url ?? "", g.Key.Level == ITToolbox.Logs.Levels[0] ? 2 : Array.IndexOf(ITToolbox.Logs.Levels, g.Key.Level));
            }
            t.DefaultView.Sort = "_rank ASC, [จำนวน] DESC"; return t;
        }

        // ---------- ดิสก์ ----------
        static string Kind(string name) { var e = Regex.Match(name, @"[^.](\.[A-Za-z0-9_~-]{1,12})$").Groups[1].Value; return Disk.TypeName(e); }
        public static string Dir(string p) { int i = p.LastIndexOf('/'); return i <= 0 ? "/" : p.Substring(0, i); }
        /// <summary>ตรวจว่าเป็นโฟลเดอร์จริง และอ่านได้ ก่อนใช้เวลานาน</summary>
        static string Folder(Target t, string p, Ctx x) { if (!p.StartsWith("/")) throw new UserError("ใส่ path แบบ Linux เช่น /var"); p = p.Length > 1 ? p.TrimEnd('/') : p; if (Ssh.Run(t, $"[ -d {Ssh.Arg(p)} ] && echo ok || echo no", x).Trim() != "ok") throw new UserError($"ไม่พบโฟลเดอร์ {p} บน {t.Host} หรือไม่มีสิทธิ์"); return p; }

        public static DiskScan Scan(Target t, string root, Ctx x)
        {
            root = Folder(t, root, x); var r = new DiskScan { Root = root, Linux = t, Dirs = new Dictionary<string, long>(StringComparer.Ordinal) }; var q = Ssh.Arg(root); x.Say("รวมขนาดโฟลเดอร์บน " + t.Host);
            // -x อยู่ในระบบไฟล์เดียว: ไม่เดินเข้า /proc หรือ network drive
            foreach (var l in Ssh.Run(t, $"du -x -0 -B1 {q} 2>/dev/null; true", x, 1800).Split('\0')) { int i = l.IndexOf(Tab); if (i > 0 && long.TryParse(l.Substring(0, i), out var n)) r.Dirs[l.Substring(i + 1)] = n; }
            if (!r.Dirs.ContainsKey(root)) throw new UserError("อ่านขนาดของ " + root + " ไม่ได้"); x.Say("หาไฟล์ใหญ่ที่สุด");
            var o = Ssh.Run(t, $"find {q} -xdev -type f -size +100k -printf '%b\\t%T@\\t%p\\0' 2>/dev/null | sort -z -rn | head -z -n 1000; echo; echo @@n; find {q} -xdev -type f -printf . 2>/dev/null | wc -c; find {q} -xdev 2>&1 >/dev/null | wc -l", x, 1800); var cut = o.LastIndexOf("\n@@n"); var tail = o.Substring(cut + 1).Split('\n'); r.Files = (long)N(At(tail, 1)); r.Skipped = (int)N(At(tail, 2));
            r.LinuxTop = o.Substring(0, cut).Split('\0').Select(l => l.Trim('\n').Split(new[] { Tab }, 3)).Where(f => f.Length == 3).Select(f => (f[2], (long)N(f[0]) * 512, Time(f[1]))).ToList(); return r;
        }
        public static DataTable TopFiles(DiskScan r)
        {
            var t = Util.Tab("เลือก:b", "ชื่อ", "ชนิด", "ขนาด (MB):n", "แก้ไขล่าสุด:d", "โฟลเดอร์", "_path"); foreach (var (p, size, time) in r.LinuxTop) t.Rows.Add(false, p.Substring(p.LastIndexOf('/') + 1), Kind(p), Util.Mb(size), Util.Db(time), Dir(p), p); return t;
        }
        // shortcut: ถามเครื่องปลายทางทุกครั้งที่กางโฟลเดอร์ (หน้าจอรอสั้น ๆ), ย้ายไปทำเบื้องหลังถ้าใช้ผ่านเครือข่ายช้า
        public static DataTable Children(DiskScan r, string dir, int depth, int max)
        {
            var t = Util.Tab("เลือก:b", "ชื่อ", "ชนิด", "ขนาด (MB):n", "สัดส่วน:n", "แก้ไขล่าสุด:d", "ตำแหน่ง", "_path", "_depth:i", "_arrow"); double total = Math.Max(1, r.Dirs[r.Root]);
            var all = Ssh.Run(r.Linux, $"find {Ssh.Arg(dir)} -mindepth 1 -maxdepth 1 -printf '%y\\t%b\\t%T@\\t%p\\0' 2>/dev/null; true").Split('\0').Select(l => l.Split(new[] { Tab }, 4)).Where(f => f.Length == 4).Select(f => (type: f[0], size: f[0] == "d" ? r.Dirs.TryGetValue(f[3], out var s) ? s : 0 : (long)N(f[1]) * 512, time: Time(f[2]), path: f[3])).OrderByDescending(i => i.size).ToList();
            foreach (var i in all.Take(max)) { var n = i.path.Substring(i.path.LastIndexOf('/') + 1); bool scanned = i.type == "d" && r.Dirs.ContainsKey(i.path); t.Rows.Add(false, n, scanned ? "โฟลเดอร์" : i.type == "d" ? "คนละระบบไฟล์" : i.type == "l" ? "ลิงก์" : i.type == "f" ? Kind(n) : "ไฟล์พิเศษ", Util.Mb(i.size), i.size * 100 / total, Util.Db(i.time), i.path, i.path, depth, scanned ? "▶" : ""); }
            if (all.Count > max) { var rest = all.Skip(max).Sum(i => i.size); t.Rows.Add(false, $"… อีก {all.Count - max:N0} รายการที่เล็กกว่า", "", Util.Mb(rest), rest * 100 / total, DBNull.Value, "", "", depth, ""); }
            return t;
        }
        public static (DataTable files, DataTable summary, int skipped, bool capped) Changes(Target t, string root, DateTime from, DateTime to, string exts, Ctx x)
        {
            root = Folder(t, root, x); var ext = (exts ?? "").Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(e => "-iname " + Ssh.Arg("*." + e.TrimStart('*', '.'))).ToList();
            // ไฟล์ที่แตกหรือคัดลอกมาคงวันที่แก้ไขเดิมไว้: find ของ Linux ถามวันที่สร้างไม่ได้ จึงค้นจากเวลาที่ข้อมูลไฟล์เปลี่ยน (ctime) แล้วเทียบวันที่สร้างด้านล่าง
            string find = $"find {Ssh.Arg(root)} -xdev -type f {(ext.Count > 0 ? "\\( " + string.Join(" -o ", ext) + " \\)" : "")}", edited = $"-newermt @{Unix(from)} ! -newermt @{Unix(to)}";
            var o = Ssh.Run(t, $"e=$(mktemp); {{ {find} {edited} -print0 2>\"$e\"; {find} -newerct @{Unix(from)} ! \\( {edited} \\) -print0 2>/dev/null; }} | head -z -n {Disk.MaxChanges} | xargs -0 -r stat --printf '%s\\t%Y\\t%W\\t%U\\t%n\\0' 2>/dev/null; wc -l <\"$e\"; rm -f \"$e\"", x, 900); var all = o.Split('\0');
            var r = Util.Tab("ชื่อไฟล์", "ชนิดไฟล์", "การเปลี่ยนแปลง", "ขนาด (MB):n", "แก้ไขล่าสุด:d", "สร้างเมื่อ:d", "เจ้าของ", "โฟลเดอร์", "_path"); var sum = new Dictionary<string, (long n, long c, double size)>();
            foreach (var f in all.Select(l => l.Split(new[] { Tab }, 5)).Where(f => f.Length == 5))
            {
                var born = Time(f[2]); bool isNew = born >= from && born <= to; if (!isNew && (N(f[1]) < N(Unix(from)) || N(f[1]) > N(Unix(to)))) continue; var kind = Kind(f[4]); r.Rows.Add(f[4].Substring(f[4].LastIndexOf('/') + 1), kind, isNew ? "สร้างใหม่" : "แก้ไข", Util.Mb(N(f[0])), Util.Db(Time(f[1])), Util.Db(born), f[3], Dir(f[4]), f[4]);
                sum.TryGetValue(kind, out var s); sum[kind] = (s.n + 1, s.c + (isNew ? 1 : 0), s.size + N(f[0]));
            }
            r.DefaultView.Sort = "[แก้ไขล่าสุด] DESC"; return (r, Disk.Summary(sum), (int)N(all.Last().Trim()), all.Length > Disk.MaxChanges);
        }
    }
}
