using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Text.RegularExpressions;

namespace ITToolbox
{
    /// <summary>อัปเดต Linux ด้วย apt หรือ dnf ของเครื่องเอง; เก็บแพ็กเกจเดิมไว้ใน /var/lib/ittoolbox ก่อนทุกครั้งเพื่อย้อนกลับ</summary>
    public static class LinUpdates
    {
        public const string Root = "/var/lib/ittoolbox"; const string Keep = "5";
        const string Apt = "export DEBIAN_FRONTEND=noninteractive; G='apt-get -y -o DPkg::Lock::Timeout=300 -o Dpkg::Options::=--force-confdef -o Dpkg::Options::=--force-confold'\n"; // ไฟล์ตั้งค่าที่ผู้ดูแลแก้ไว้จะไม่ถูกเขียนทับ
        static string Stamp(string s) => Regex.IsMatch(s, @"^(rm-)?\d{8}-\d{6}$") ? s : throw new UserError("รหัสรายการไม่ถูกต้อง");
        public static string Names(IEnumerable<string> n) => string.Join(" ", n.Select(i => Regex.IsMatch(i, @"^[A-Za-z0-9][A-Za-z0-9.+_:~-]*$") ? Ssh.Arg(i) : throw new UserError("ชื่อแพ็กเกจไม่ถูกต้อง: " + i)));
        static string Tail(IEnumerable<string> l, int n = 8) => string.Join("\n", l.Reverse().Take(n).Reverse());

        // ---------- ตรวจ ----------
        public static (List<Upd> list, string note) Find(Target t, Ctx x)
        {
            x.Say($"ให้ {t.Host} ตรวจหาอัปเดต"); var p = new Lin.Parts(Ssh.Run(t, @"if command -v apt-get >/dev/null; then
echo @@apt; echo 1; e=$(mktemp); apt-get -q update >/dev/null 2>""$e""; echo @@err; grep -E '^[EW]:' ""$e""; rm -f ""$e""; echo @@hold; apt-mark showhold
echo @@sec; apt list --upgradable 2>/dev/null | sed -nE 's#^([^/]+)/.*#\1#p' | sort -u | xargs -r apt-cache policy 2>/dev/null | awk '/^[^ ]/{n=$1; s=1} /^ \*\*\*/{s=0} s && /security/{sub("":$"","""",n); print n}' | sort -u
echo @@list; apt list --upgradable 2>/dev/null | grep upgradable; echo @@show; apt list --upgradable 2>/dev/null | sed -nE 's#^([^/]+)/[^ ]+ ([^ ]+) .*#\1=\2#p' | sort -u | xargs -r apt-cache show 2>/dev/null | sed 's/^$/@/'
elif command -v dnf >/dev/null; then
echo @@dnf; echo 1; echo @@show; e=$(mktemp); dnf -q --refresh info --upgrades 2>""$e"" | sed 's/^$/@/'; echo @@err; tail -n 5 ""$e""; rm -f ""$e""; echo @@sec; { dnf -q updateinfo list --security || dnf -q advisory list --security; } 2>/dev/null; echo @@sec2; dnf -q repoquery --upgrades --security --qf '%{name}.%{arch}\n' 2>/dev/null; echo @@now; rpm -qa --qf '%{NAME}.%{ARCH}\t%{EVR}\n'
fi; echo @@reboot; [ -e /run/reboot-required ] && echo yes; true", x, 600, true));
            if (p.One("apt") == "" && p.One("dnf") == "") throw new UserError("รองรับเฉพาะ Linux ที่ใช้ apt หรือ dnf"); var note = string.Join("\n", p["err"].Take(6)); if (note != "") note = "เครื่องปลายทางแจ้งระหว่างตรวจ รายการอาจไม่ครบ:\n" + note; if (p.One("reboot") != "") note = (note + "\n\nเครื่องนี้มีอัปเดตเดิมที่รอรีสตาร์ตอยู่").Trim();
            return (p.One("apt") != "" ? AptList(p) : DnfList(p), note);
        }
        static List<Dictionary<string, string>> Stanzas(List<string> lines, string sep)
        {
            var r = new List<Dictionary<string, string>>(); var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); string last = "";
            foreach (var l in lines.Concat(new[] { "@" }))
            {
                if (l == "@") { if (d.Count > 0) r.Add(d); d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); last = ""; continue; }
                var m = Regex.Match(l, sep); if (m.Success && m.Groups[1].Value.Trim() != "") { last = m.Groups[1].Value.Trim(); if (last.StartsWith("Description")) last = last.Contains("md5") ? "md5" : "Description"; if (!d.ContainsKey(last)) d[last] = m.Groups[2].Value.Trim(); }
                else if (last != "") d[last] += "\n" + (m.Success ? m.Groups[2].Value : l).Trim();
            }
            return r;
        }
        static string Of(Dictionary<string, string> d, string k) => d.TryGetValue(k, out var v) ? v : "";
        static Upd Make(string name, string from, string to, bool sec, string summary, string about, string url, double bytes, bool system)
        {
            var (kind, what) = Updates.Lookup(name.Split(':')[0], true); if (kind == "") kind = system ? "ระบบ" : "แอป"; bool kernel = Regex.IsMatch(name, "^(linux-(image|generic|virtual|modules)|kernel)");
            return new Upd
            {
                Kind = kind, Name = name, Id = name, From = from, To = to, Via = "linux", SizeMb = bytes / Util.MB, What = what != "" ? what : summary, About = Regex.Replace(about, @"^\.$", "", RegexOptions.Multiline), Url = Updates.Page(name.StartsWith("nvidia") ? "nvidia" : "", url),
                Need = sec ? Upd.Must : kind == "ไดรเวอร์" ? Upd.IfNeeded : Upd.Should, Why = sec ? "แก้ช่องโหว่ความปลอดภัย" : kind == "ไดรเวอร์" ? "ถ้าอุปกรณ์ทำงานปกติ ไม่ต้องรีบอัปเดต" : "แก้ข้อผิดพลาดหรือเพิ่มความสามารถ",
                Reboot = kernel || Regex.IsMatch(name, "microcode|firmware|^(libc6|glibc|systemd)$") ? "ต้องรีสตาร์ตจึงจะมีผล" : "ปกติไม่ต้อง service ที่เกี่ยวข้องอาจเริ่มใหม่", Undo = kernel ? "Kernel เดิมยังอยู่ในเครื่อง: รีสตาร์ตแล้วเลือก Advanced options ในเมนู GRUB เพื่อกลับไปใช้ตัวเดิม" : "โปรแกรมเก็บแพ็กเกจเดิมไว้ก่อนอัปเดต และบอกก่อนเริ่มถ้าเก็บไม่ได้"
            };
        }
        /// <summary>บรรทัดของ apt list: ชื่อ/ที่มา เวอร์ชันใหม่ arch [upgradable from: เวอร์ชันเดิม]</summary>
        public static List<Upd> AptList(Lin.Parts p)
        {
            var show = Stanzas(p["show"], @"^([A-Za-z][\w-]*): ?(.*)$").GroupBy(d => Of(d, "Package") + "=" + Of(d, "Version")).ToDictionary(g => g.Key, g => g.First()); HashSet<string> hold = new HashSet<string>(p["hold"]), sec = new HashSet<string>(p["sec"]); // รวมเวอร์ชันคั่นกลางที่แก้ช่องโหว่ แม้เวอร์ชันล่าสุดจะไม่ใช่
            return p["list"].Select(l => Regex.Match(l, @"^([^/]+)/(\S+) (\S+) (\S+) \[upgradable from: ([^\]]+)\]")).Where(m => m.Success).Select(m =>
            {
                string n = m.Groups[1].Value; var d = show.TryGetValue(n + "=" + m.Groups[3].Value, out var v) ? v : new Dictionary<string, string>(); var text = Of(d, "Description").Split(new[] { '\n' }, 2); var sect = Of(d, "Section").Split('/').Last();
                var u = Make(n, m.Groups[5].Value, m.Groups[3].Value, sec.Contains(n), text[0], text.Length > 1 ? text[1] : "", Of(d, "Homepage"), Lin.N(Of(d, "Size")), Regex.IsMatch(Of(d, "Priority"), "required|important|standard") || Regex.IsMatch(sect, "^(libs|oldlibs|kernel|admin|base|shells|perl|python|devel|libdevel)$"));
                if (hold.Contains(n)) u.Why += " (ผู้ดูแลล็อกเวอร์ชันนี้ไว้ด้วย apt-mark hold)"; return u;
            }).ToList();
        }
        public static List<Upd> DnfList(Lin.Parts p)
        {
            var now = p["now"].Select(l => l.Split('\t')).Where(f => f.Length == 2).GroupBy(f => f[0]).ToDictionary(g => g.Key, g => g.Last()[1]); var sec = new HashSet<string>(p["sec"].Select(l => Regex.Replace(l.Trim().Split(' ').Last(), @"-[^-]+-[^-]+\.([^.]+)$", ".$1")).Concat(p["sec2"].Select(l => l.Trim())));
            double Bytes(string s) { var m = Regex.Match(s, @"([\d.]+) ?([kKMG]?)"); return Lin.N(m.Groups[1].Value) * (m.Groups[2].Value.ToUpper() == "G" ? Util.GB : m.Groups[2].Value.ToUpper() == "M" ? Util.MB : m.Groups[2].Value == "" ? 1 : 1024); }
            return Stanzas(p["show"], @"^([A-Za-z ]*?) *: ?(.*)$").Where(d => Of(d, "Version") != "").Select(d =>
            {
                string n = Of(d, "Name"), a = Of(d, "Architecture"), vr = Of(d, "Version") + "-" + Of(d, "Release"), key = n + "." + a, e = Of(d, "Epoch"); if (!now.TryGetValue(key, out var old)) old = "";
                return Make(n, Regex.Replace(old, @"^(\(none\)|0):", ""), (e == "" || e == "0" ? "" : e + ":") + vr, sec.Contains(key), Of(d, "Summary"), Of(d, "Description"), Of(d, "URL"), Bytes(Of(d, "Download size") is var s && s != "" ? s : Of(d, "Size")), n.StartsWith("lib") || n.EndsWith("-libs"));
            }).GroupBy(u => u.Name).Select(g => g.Last()).ToList();
        }
        /// <summary>เฉพาะรายการแก้ไขที่ใหม่กว่าเวอร์ชันในเครื่อง</summary>
        public static string Changelog(Target t, Upd u, Ctx x)
        {
            var n = Names(new[] { u.Name }); var o = Ssh.Run(t, $"if command -v apt-get >/dev/null; then timeout 40 apt-get changelog {n} 2>/dev/null | head -c 60000; else {{ dnf -q updateinfo info --updates {n} || dnf -q advisory info --updates {n}; }} 2>/dev/null | head -c 20000; fi; true", x, 90).Replace("\r", "");
            int cut = o.IndexOf("(" + u.From + ")"); if (cut > 0) o = o.Substring(0, o.LastIndexOf('\n', cut) + 1); o = Regex.Replace(o, @"\n{3,}", "\n\n").Trim(); var cve = Regex.Matches(o, @"CVE-\d{4}-\d+").Cast<Match>().Select(m => m.Value).Distinct().ToList(); if (cve.Count > 0) u.Why = "แก้ช่องโหว่ " + string.Join(", ", cve.Take(12)) + (cve.Count > 12 ? $" และอีก {cve.Count - 12}" : "");
            return o == "" ? "ผู้ดูแล repository ไม่ได้ให้รายการแก้ไข" : o.Length > 6000 ? o.Substring(0, 6000) + "…" : o;
        }

        // ---------- อัปเดต ----------
        public class Plan { public string Stamp, Main = "", MainTo = "", Script = ""; public List<(string name, string from, string to)> Changes = new List<(string, string, string)>(); public List<string> Missing = new List<string>(), Added = new List<string>(), Removed = new List<string>(); }
        /// <summary>คำนวณสิ่งที่จะเปลี่ยนจริง (รวมแพ็กเกจที่พ่วงมา) และเก็บแพ็กเกจเวอร์ชันเดิมไว้ ยังไม่อัปเดตอะไร</summary>
        public static Plan Prepare(Target t, IEnumerable<string> packages, Ctx x) => Prepare(t, new Plan { Stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss") }, Names(packages), packages.Count(), "--only-upgrade install", "upgrade", x);

        /// <summary>เตรียมติดตั้งจากไฟล์ .deb/.rpm หรือชื่อแพ็กเกจใน repository; ย้อนได้ทั้งตัวที่เปลี่ยนเวอร์ชันและตัวที่เพิ่มเข้ามา</summary>
        public static Plan PrepareNew(Target t, IEnumerable<string> packages, Parcel file, Ctx x)
        {
            Groups.Reach(t, 22); var plan = new Plan { Stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss") }; var d = $"{Root}/{plan.Stamp}"; bool deb = file?.Name.EndsWith(".deb", StringComparison.OrdinalIgnoreCase) ?? false; string one = deb ? "p.deb" : "p.rpm", n = file == null ? Names(packages) : d + "/new/" + one;
            try
            {
                Ssh.Run(t, $"umask 077; mkdir -p {d}/new; touch {d}/fresh; command -v apt-get >/dev/null && timeout 120 apt-get -q -o Acquire::Retries=0 -o Acquire::http::Timeout=15 -o Acquire::https::Timeout=15 update >/dev/null 2>&1; true", x, 300, true); // รายการเก่าทำให้หาแพ็กเกจไม่พบ; เครื่องที่ออกอินเทอร์เน็ตไม่ได้ให้ไปต่อด้วยรายการเดิม
                if (file != null)
                {
                    if (Ssh.Run(t, $"command -v {(deb ? "dpkg-deb" : "dnf")} >/dev/null && echo yes || echo no", x).Trim() != "yes") throw new UserError($"{t.Host} ไม่ใช้ไฟล์ {(deb ? ".deb" : ".rpm")}");
                    var f = file.Files[0]; var put = new Parcel { Bytes = file.Bytes }; put.Files.Add((one, f.full, f.size, f.when, f.sha)); put.Put(t, d + "/new", x); var m = Ssh.Run(t, deb ? $"dpkg-deb -W --showformat='${{Package}} ${{Version}}' {n} 2>&1 | tail -n 1" : $"rpm -qp --qf '%{{NAME}} %{{EVR}}' {n} 2>/dev/null | tail -n 1", x).Trim().Split(' '); if (m.Length != 2) throw new UserError($"{file.Name} ไม่ใช่ไฟล์ติดตั้งที่ใช้ได้: {string.Join(" ", m)}"); plan.Main = m[0]; plan.MainTo = V(m[1].Replace("(none):", ""));
                }
                else plan.Main = string.Join(", ", packages);
                Prepare(t, plan, n, 1, "install", "install", x); plan.Changes.RemoveAll(c => V(c.from) == V(c.to)); return plan;
            }
            catch { Forget(t, plan); throw; }
        }
        /// <summary>ไม่ได้ติดตั้งตามแผน: ลบไฟล์ที่เตรียมไว้</summary>
        public static void Forget(Target t, Plan p) { try { Ssh.Run(t, $"rm -rf -- {Root}/{Stamp(p.Stamp)}", null, 60, true); } catch (UserError) { } }

        static Plan Prepare(Target t, Plan plan, string n, int count, string apt, string dnf, Ctx x)
        {
            x.Say("คำนวณและเก็บแพ็กเกจเวอร์ชันเดิม" + (count > 20 ? $" ({count} รายการ ใช้เวลาหลายนาที)" : ""));
            plan.Script = $"D={Root}/{plan.Stamp}; umask 077; mkdir -p $D/old $D/new; ls -1d {Root}/2*/ | sort -r | tail -n +{int.Parse(Keep) + 1} | while read -r o; do [ -e $o/wait ] || rm -rf $o; done; cd $D/old\nif command -v apt-get >/dev/null; then\n" + Apt + $"echo \"$G {apt} {n}\" > $D/cmd\n$G -s {apt} {n} > $D/sim 2>&1 || {{ echo @@fail; tail -n 12 $D/sim; exit 0; }}\n" + SaveDeb + $@"
echo @@remove; sed -nE 's/^Remv ([^ ]+).*/\1/p' $D/sim
sed -nE 's/^Inst ([^ ]+) \[([^]]+)\] \(([^ ]+) .*/\1 \2 \3/p' $D/sim > $D/info; sed -nE 's/^Inst ([^ ]+) \(.*/\1/p' $D/sim > $D/added
need=$(cut -d' ' -f1 $D/info | xargs -r dpkg-query -W -f '${{Installed-Size}}\n' | awk '{{s+=$1}} END {{print s*2+51200}}'); have=$(df -Pk $D | awk 'NR==2{{print $4}}'); [ ""$have"" -gt ""$need"" ] || {{ echo @@fail; echo ""พื้นที่ว่างใน /var ไม่พอสำหรับเก็บแพ็กเกจเดิม (ต้องการ $((need/1024)) MB)""; exit 0; }}
cut -d' ' -f1 $D/info | sed 's/:.*//' | xargs -r apt-cache madison 2>/dev/null | awk '{{print $1""=""$3}}' > $D/repo # ถามครั้งเดียวว่า repository ยังมีเวอร์ชันเดิมตัวใด
echo @@miss; while read -r p v w; do save ""$p"" ""$v"" >/dev/null 2>&1 </dev/null || echo ""$p $v""; done < $D/info
else
printf '%s\n' ""dnf -y {dnf} {n}"" > $D/cmd
dnf -y {dnf} --downloadonly --setopt=destdir=$D/new {n} > $D/sim 2>&1 || {{ echo @@fail; tail -n 12 $D/sim; exit 0; }}
if grep -q '^Downgrading:' $D/sim; then echo @@fail; echo ""เครื่องนี้มีเวอร์ชันใหม่กว่าอยู่แล้ว""; exit 0; fi # apt ไม่ยอมเองอยู่แล้ว
rpm -qp --qf '%{{NAME}} %{{ARCH}} %{{EVR}}\n' $D/new/*.rpm 2>/dev/null | while read -r p a w; do v=$(rpm -q --qf '%{{EVR}}\n' ""$p.$a"" 2>/dev/null | tail -n 1); case ""$v$p"" in *'not installed'*|kernel*) v=;; esac; case ""$p"" in kernel*) v=;; esac; if [ -n ""$v"" ]; then echo ""$p $v $w""; else echo ""$p"" >> $D/added; fi; done | sed 's/(none)://g' > $D/info
# dnf จดไฟล์ที่ดาวน์โหลดไว้ และลบทิ้งเมื่อติดตั้งครั้งถัดไปสำเร็จ จึงต้องย้ายออกมา
echo @@miss; while read -r p v w; do r=${{v#*:}}; dnf -y reinstall --downloadonly --setopt=destdir=$D/dl ""$p-$v"" >/dev/null 2>&1 </dev/null; mv $D/dl/*.rpm $D/old/ 2>/dev/null; ls $D/old/$p-$r.*.rpm >/dev/null 2>&1 || echo ""$p $v""; done < $D/info
fi
echo @@info; cat $D/info; echo @@add; cat $D/added 2>/dev/null; true"; var p = new Lin.Parts(Ssh.Run(t, plan.Script, x, 1800, true));
            if (p["fail"].Count > 0) throw new UserError($"เครื่องปลายทาง{(apt == "install" ? "ติดตั้ง" : "อัปเดต")}ชุดนี้ไม่ได้:\n" + string.Join("\n", p["fail"]));
            plan.Changes = p["info"].Select(l => l.Split(' ')).Where(f => f.Length == 3).Select(f => (f[0], f[1], f[2])).ToList(); plan.Missing = p["miss"]; plan.Removed = p["remove"]; plan.Added = p["add"]; return plan;
        }
        /// <summary>หา .deb เดิมจาก cache, จาก repository, หรือสร้างใหม่จากไฟล์ที่ติดตั้งอยู่ (วิธีเดียวกับ dpkg-repack)</summary>
        const string SaveDeb = @"save() {
 p=$1; v=$2; n=${p%%:*}; a=$(dpkg-query -W -f '${Architecture}' ""$p""); f=/var/cache/apt/archives/${n}_$(printf %s ""$v"" | sed 's/:/%3a/g')_$a.deb
 if [ -s ""$f"" ]; then cp ""$f"" .; return; fi
 if [ ""$n"" != ""$p"" ] || grep -qxF -- ""$n=$v"" $D/repo; then apt-get -q download ""$n:$a=$v"" && return; apt-get -q download ""$n=$v"" && return; fi
 b=$(mktemp -d ./pkg.XXXXXX); mkdir $b/DEBIAN; dpkg-query -s ""$p"" | awk '/^(Status|Config-Version|Conffiles):/{s=1;next} /^[^ ]/{s=0} !s' > $b/DEBIAN/control
 for i in /var/lib/dpkg/info/""$n"".* /var/lib/dpkg/info/""$n:$a"".*; do [ -f ""$i"" ] || continue; case ${i##*.} in preinst|postinst|prerm|postrm|config|templates|conffiles|triggers|shlibs|symbols) cp -p ""$i"" $b/DEBIAN/${i##*.};; esac; done
 [ -f $b/DEBIAN/conffiles ] && while read -r c; do [ -e ""${c##* }"" ] && echo ""$c""; done < $b/DEBIAN/conffiles > $b/c && mv $b/c $b/DEBIAN/conffiles
 dpkg-query -L ""$p"" | while IFS= read -r f; do
  case $f in /*) ;; *) continue;; esac; [ ""$f"" = /. ] && continue
  case $f in /lib|/lib32|/lib64|/libx32|/bin|/sbin) mkdir -p ""$b$f""; continue;; esac
  if [ -d ""$f"" ] && [ ! -L ""$f"" ]; then mkdir -p ""$b$f""; chmod --reference=""$f"" ""$b$f""; chown --reference=""$f"" ""$b$f""
  elif [ -e ""$f"" ] || [ -L ""$f"" ]; then mkdir -p ""$b${f%/*}""; cp -a ""$f"" ""$b$f"" || return 1; fi
 done
 chmod 755 $b $b/DEBIAN; dpkg-deb -Zgzip -b $b . ; r=$?; rm -rf ""$b""; return $r
}"; // shortcut: ไฟล์ที่ถูก dpkg-divert จะได้ฉบับที่ใช้งานอยู่, ใช้ dpkg-repack ถ้าเจอแพ็กเกจแบบนี้

        /// <summary>ให้ systemd เป็นผู้รัน งานจึงจบแม้ SSH หลุดหรือปิดโปรแกรมนี้; name = up, back หรือ purge</summary>
        public static void RunJob(Target t, string stamp, string name, string cmd, Ctx x)
        {
            var d = $"{Root}/{Stamp(stamp)}"; Ssh.Run(t, $"cd {d}; rm -f {name}.code; cat > {name}.sh <<'ITTB_END'\n{Apt}{{ {cmd}; }} > {d}/{name}.log 2>&1\necho $? > {d}/{name}.code\nITTB_END\nsystemd-run --quiet --unit=ittb-{stamp}-{name} --setenv=HOME=/root --setenv=PATH=$PATH --setenv=LC_ALL=C.UTF-8 sh {d}/{name}.sh 2>&1 || echo failed", x, 60, true); var lost = DateTime.MinValue;
            while (true)
            {
                x.Check(); x.Ct.WaitHandle.WaitOne(1500); Lin.Parts p;
                try { p = new Lin.Parts(Ssh.Run(t, $"cd {d}; echo @@code; cat {name}.code 2>/dev/null; echo @@live; systemctl is-active ittb-{stamp}-{name} 2>/dev/null; echo @@log; tail -c 3000 {name}.log 2>/dev/null; true", null, 60)); lost = DateTime.MinValue; }
                catch (UserError) { if (lost == DateTime.MinValue) lost = DateTime.Now; if (DateTime.Now - lost > TimeSpan.FromMinutes(5)) throw; x.Say("การเชื่อมต่อขาด กำลังต่อใหม่ (งานบนเครื่องปลายทางยังทำอยู่)"); x.Ct.WaitHandle.WaitOne(3000); continue; } // เช่น openssh เองกำลังอัปเดต
                if (p.One("code") == "0") return; if (p.One("code") != "" || p["live"].Count == 0 || Regex.IsMatch(p.One("live"), "inactive|failed")) if (new Lin.Parts(Ssh.Run(t, $"echo @@c; cat {d}/{name}.code 2>/dev/null; true")).One("c") is var c && c == "0") return; else throw new UserError($"เครื่องปลายทางทำไม่สำเร็จ (รหัส {(c == "" ? "ไม่ทราบ" : c)})\n{Tail(p["log"])}\n\nlog ฉบับเต็ม: {d}/{name}.log");
                x.Say(p["log"].LastOrDefault()?.Trim() ?? "กำลังเริ่ม");
            }
        }
        public static Dictionary<string, string> Versions(Target t, IEnumerable<string> names, Ctx x) => Ssh.Run(t, $"for p in {Names(names)}; do if command -v dpkg-query >/dev/null; then v=$(dpkg-query -W -f '${{Version}}' \"$p\"); else v=$(rpm -q --qf '%{{EVR}}\\n' \"$p\" | tail -n 1 | sed 's/^(none)://'); fi; echo \"$p $v\"; done; true", x).Split('\n').Select(l => l.Split(' ')).Where(f => f.Length == 2).GroupBy(f => f[0]).ToDictionary(g => g.Key, g => g.Last()[1]);
        static string V(string v) => Regex.Replace(v, "^0:", "");
        /// <summary>อัปเดตตามแผน แล้วตรวจเวอร์ชันจริงหลังติดตั้ง</summary>
        public static string Apply(Target t, Plan plan, Ctx x)
        {
            RunJob(t, plan.Stamp, "up", $"eval \"$(cat {Root}/{Stamp(plan.Stamp)}/cmd)\"", x); var now = plan.Changes.Count == 0 ? new Dictionary<string, string>() : Versions(t, plan.Changes.Select(c => c.name), x); var bad = plan.Changes.Where(c => !now.TryGetValue(c.name, out var v) || V(v) != V(c.to)).Select(c => c.name).ToList();
            if (bad.Count > 0) throw new UserError("ติดตั้งจบแล้ว แต่เวอร์ชันไม่เปลี่ยนตามแผน: " + string.Join(", ", bad)); return $"อัปเดตแล้ว {plan.Changes.Count + plan.Added.Count} แพ็กเกจ" + (NeedReboot(t) ? "\nต้องรีสตาร์ตเครื่องปลายทางจึงจะมีผลครบ" : "");
        }
        const string Boot = "[ -e /run/reboot-required ] && echo yes || { command -v needs-restarting >/dev/null && ! needs-restarting -r >/dev/null 2>&1 && echo yes || echo no; }";
        static bool NeedReboot(Target t) => Ssh.Run(t, Boot).Trim() == "yes";

        // ---------- ตั้งเวลา ----------
        /// <summary>systemd timer ปลุกทุก 5 นาที script ตรวจเวลาเอง แล้วคำนวณและเก็บแพ็กเกจเดิมใหม่ก่อนลงมือ เพราะเครื่องอาจเปลี่ยนไปหลังวันที่ตั้งเวลา</summary>
        public static void Later(Target t, Plan plan, When w, Ctx x)
        {
            string s = Stamp(plan.Stamp), d = $"{Root}/{s}", u = "ittb-later-" + s; long Unix(DateTime v) => new DateTimeOffset(v).ToUnixTimeSeconds();
            var off = Math.Abs(Unix(DateTime.UtcNow) - Lin.N(Ssh.Run(t, "date -u +%s", x))) / 60; if (off > 5) throw new UserError($"นาฬิกาของเครื่องนั้นต่างจากเครื่องนี้ {off:N0} นาที งานจะเริ่มผิดเวลา ตั้งนาฬิกาให้ตรงก่อน");
            var run = Apt + @"D=@D@; cd $D || exit 0; [ -e done ] || [ -e cancel ] && exit 0
open() { n=$(($(date -u +%s) - @FROM@)); [ $n -ge 0 ] && [ $((n / 86400)) -lt @DAYS@ ] && [ $((n % 86400)) -lt @LEN@ ]; }
end() { echo ""$1"" > state; date -u +%s > at; touch done; systemctl disable -q @U@.timer; rm -f /etc/systemd/system/@U@.timer /etc/systemd/system/@U@.service; systemctl daemon-reload; }
open || exit 0
if [ -e begun ]; then echo 'งานหยุดกลางคัน เครื่องอาจดับหรือรีสตาร์ตระหว่างทำ ตรวจที่เครื่องนั้นแล้วตั้งเวลาใหม่' > why; end fail; exit 0; fi
touch begun; rm -rf old added info; find new -type f ! -name 'p.*' -delete
command -v apt-get >/dev/null && timeout 300 apt-get -q update >/dev/null 2>&1
sh prep.sh > plan.txt 2>&1
part() { awk -v k=""@@$1"" '/^@@/{s=($0==k);next} s' plan.txt; }
if grep -q '^@@fail' plan.txt; then part fail > why; end fail; exit 0; fi
if [ -n ""$(part remove)"" ]; then { echo 'ไม่ทำให้ เพราะแพ็กเกจอื่นจะถูกถอนออก:'; part remove; } > why; end fail; exit 0; fi
{ eval ""$(cat cmd)""; } > up.log 2>&1; c=$?; echo $c > up.code
if [ $c != 0 ]; then { echo ""ทำไม่สำเร็จ (รหัส $c)""; tail -n 8 up.log; echo ""log ฉบับเต็ม: $D/up.log""; } > why; end fail; exit 0; fi
bad=; while read -r p v w; do if command -v dpkg-query >/dev/null; then n=$(dpkg-query -W -f '${Version}' ""$p""); else n=$(rpm -q --qf '%{EVR}\n' ""$p"" | tail -n 1 | sed 's/^(none)://'); fi; [ ""${n#0:}"" = ""${w#0:}"" ] || bad=""$bad $p""; done < info
if [ -n ""$bad"" ]; then echo ""จบแล้ว แต่เวอร์ชันไม่เปลี่ยนตามแผน:$bad"" > why; end fail; exit 0; fi
: > why; [ -s info ] || [ -s added ] || echo 'ไม่มีอะไรต้องเปลี่ยน' > why; go=
if [ ""$(@BOOT@)"" = yes ]; then if [ @RE@ = 0 ]; then echo 'ต้องรีสตาร์ตเครื่องนั้นจึงจะมีผลครบ' >> why; elif open; then echo 'รีสตาร์ตเครื่องให้แล้ว' >> why; go=1; else echo 'ยังไม่ได้รีสตาร์ต เพราะทำเสร็จหลังช่วงเวลาที่กำหนด ต้องรีสตาร์ตเอง' >> why; fi; fi
end ok; [ -z ""$go"" ] || shutdown -r +1 'IT Toolbox'"
                .Replace("@DAYS@", When.Days.ToString()).Replace("@FROM@", Unix(w.From).ToString()).Replace("@LEN@", ((long)(w.Until - w.From).TotalSeconds).ToString()).Replace("@BOOT@", Boot).Replace("@RE@", w.Reboot ? "1" : "0").Replace("@D@", d).Replace("@U@", u);
            string Put(string f, string body) => $"cat > {f} <<'ITTB_LATER'\n{body}\nITTB_LATER\n";
            Ssh.Run(t, $"set -e; umask 077; cd {d}\n" + Put("prep.sh", plan.Script) + Put("later.sh", run)
                + Put($"/etc/systemd/system/{u}.service", $"[Unit]\nDescription=IT Toolbox {s}\n[Service]\nType=oneshot\nEnvironment=HOME=/root LC_ALL=C.UTF-8 PATH=/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin\nExecStart=/bin/sh {d}/later.sh")
                + Put($"/etc/systemd/system/{u}.timer", $"[Unit]\nDescription=IT Toolbox\n[Timer]\nOnCalendar=*:{w.From.Minute % 5}/5\nAccuracySec=5s\n[Install]\nWantedBy=timers.target") + $"chmod 644 /etc/systemd/system/{u}.*; touch wait; systemctl daemon-reload; systemctl enable -q --now {u}.timer", x, 60, true);
        }
        /// <summary>state: wait, begun, ok, fail หรือว่างเมื่อไม่มีงานนี้แล้ว; ไฟล์ wait = ยังไม่มีใครอ่านผล จึงห้ามลบโฟลเดอร์เมื่อเตรียมงานอื่น</summary>
        public static Lin.Parts LaterState(Target t, string stamp, Ctx x) => new Lin.Parts(Ssh.Run(t, $"cd {Root}/{Stamp(stamp)} 2>/dev/null && [ -e later.sh ] || exit 0; echo @@state; if [ -e done ]; then cat state; rm -f wait; elif [ -e begun ]; then echo begun; else echo wait; fi; echo @@at; cat at 2>/dev/null; echo @@why; cat why 2>/dev/null; echo @@info; cat info 2>/dev/null; echo @@add; cat added 2>/dev/null; echo @@miss; awk '/^@@/{{s=($0==\"@@miss\");next}} s' plan.txt 2>/dev/null; true", x, 60, true));
        public static void LaterStop(Target t, string stamp, Ctx x)
        {
            string d = $"{Root}/{Stamp(stamp)}", u = "ittb-later-" + stamp; if (Ssh.Run(t, $"cd {d} 2>/dev/null || exit 0; touch cancel; sleep 1; if [ -e begun ]; then rm -f cancel; echo busy; exit 0; fi; systemctl disable -q --now {u}.timer; rm -f /etc/systemd/system/{u}.timer /etc/systemd/system/{u}.service; systemctl daemon-reload; cd /; rm -rf {d}", x, 60, true).Contains("busy")) throw new UserError("งานนี้เริ่มทำไปแล้ว ยกเลิกไม่ได้ กดตรวจสอบผลเพื่อดูผล");
        }

        // ---------- ประวัติและย้อนกลับ ----------
        public static DataTable History(Target t, Ctx x)
        {
            var r = Updates.HistoryTable(); foreach (var b in Regex.Split(Ssh.Run(t, $"for d in $(ls -1d {Root}/2*/ 2>/dev/null); do [ -e $d/up.code ] || continue; echo \"## $(basename $d) $(cat $d/up.code) $(cat $d/back.code 2>/dev/null || echo -) $(ls $d/old/*.deb $d/old/*.rpm 2>/dev/null | wc -l) $(test -e $d/fresh && echo 1)\"; cat $d/info; sed 's/$/ - ติดตั้งเพิ่ม/' $d/added 2>/dev/null; done; true", x, 60, true), "^## ", RegexOptions.Multiline).Where(b => b.Trim() != ""))
            {
                var l = b.Split('\n'); var h = l[0].Split(' '); var c = l.Skip(1).Select(i => i.Split(' ')).Where(f => f.Length == 3).ToList(); bool up = h[1] == "0", back = h[2] == "0", fresh = c.Any(f => f[1] == "-"), put = h.Length > 4 && h[4] == "1", all = Lin.N(h[3]) >= c.Count(f => f[1] != "-") && (put ? c.Count > 0 : c.Any(f => f[1] != "-"));
                r.Rows.Add(DateTime.ParseExact(h[0], "yyyyMMdd-HHmmss", null), "IT Toolbox", string.Join(", ", c.Select(f => f[0])), string.Join("\n", c.Select(f => f[1] == "-" ? $"{f[0]}  {f[2]}" : $"{f[0]}  {f[1]} → {f[2]}")), back ? "ย้อนกลับแล้ว" : up ? "สำเร็จ" : "ไม่สำเร็จ", !back && all ? "ใช่" : "ไม่", back ? "" : all ? (put && fresh ? "ถอนตัวที่ติดตั้งเพิ่ม" + (c.Any(f => f[1] != "-") ? " และใช้แพ็กเกจเดิมที่เก็บไว้ในเครื่องปลายทาง" : "") : "ใช้แพ็กเกจเดิมที่เก็บไว้ในเครื่องปลายทาง" + (fresh ? " (แพ็กเกจที่ติดตั้งเพิ่มจะยังอยู่)" : "")) : "เก็บแพ็กเกจเดิมได้ไม่ครบ ถ้าเป็น kernel ให้เลือกตัวเดิมที่เมนูตอนเปิดเครื่อง", !back && all ? h[0] : "");
            }
            r.DefaultView.Sort = "[เมื่อ] DESC"; return r;
        }
        public static string Rollback(Target t, string stamp, Ctx x)
        {
            var d = $"{Root}/{Stamp(stamp)}"; var p = new Lin.Parts(Ssh.Run(t, $"cd {d} 2>/dev/null || exit 0; echo @@info; cat info; echo @@add; [ -e fresh ] && cat added 2>/dev/null; echo @@back; cat back.code 2>/dev/null; true", x, 60, true)); var c = p["info"].Select(l => l.Split(' ')).Where(f => f.Length == 3).ToList(); var add = p["add"];
            if (c.Count + add.Count == 0) throw new UserError("ไม่พบข้อมูลของรายการนี้แล้ว เครื่องปลายทางเก็บไว้ 5 ครั้งล่าสุด"); if (p.One("back") == "0") throw new UserError("รายการนี้ย้อนกลับไปแล้ว"); var had = Versions(t, add, x); add = add.Where(a => had.TryGetValue(a, out var v) && v != "").ToList(); // บางตัวอาจถูกถอนไปก่อนแล้ว
            if (add.Count > 0) { var also = LinManage.PurgePlan(t, add, x).Select(g => g.Split(':')[0]).Except(add.Select(a => a.Split(':')[0]).Concat(c.Select(f => f[0].Split(':')[0]))).ToList(); if (also.Count > 0) throw new UserError("ไม่ย้อนให้ เพราะมีแพ็กเกจที่ติดตั้งทีหลังใช้งานอยู่ และจะถูกถอนไปด้วย: " + string.Join(", ", also.Take(10))); }
            var back = $"if command -v apt-get >/dev/null; then $G --purge --allow-downgrades install {(c.Count > 0 ? d + "/old/*.deb" : "")} {string.Join(" ", add.Select(a => Names(new[] { a }) + "-"))}; else {(c.Count > 0 ? $"dnf -y downgrade {d}/old/*.rpm" : "true")}{(add.Count > 0 ? $" && dnf -y remove {LinManage.Dnf} {Names(add)}" : "")}; fi";
            RunJob(t, stamp, "back", back, x); var now = Versions(t, c.Select(f => f[0]).Concat(add), x); var bad = c.Where(f => !now.TryGetValue(f[0], out var v) || V(v) != V(f[1])).Select(f => f[0]).Concat(add.Where(a => now.TryGetValue(a, out var v) && v != "")).ToList();
            if (bad.Count > 0) throw new UserError("ย้อนกลับจบแล้ว แต่เวอร์ชันไม่ตรงกับเดิม: " + string.Join(", ", bad)); return $"ย้อนกลับแล้ว {c.Count + add.Count} แพ็กเกจ\n" + string.Join("\n", c.Take(15).Select(f => $"{f[0]}  {f[2]} → {f[1]}").Concat(add.Take(15).Select(a => "ถอน " + a))) + (NeedReboot(t) ? "\nต้องรีสตาร์ตเครื่องปลายทางจึงจะมีผลครบ" : "");
        }

        // ---------- ไดรเวอร์ ----------
        public static DataTable Drivers(Target t)
        {
            var p = new Lin.Parts(Ssh.Run(t, @"echo @@pci; command -v lspci >/dev/null && lspci -D -vmm -k -nn 2>/dev/null | sed 's/^$/@/' || { echo @@none; echo 1; }
echo @@mod; for d in $(command -v lspci >/dev/null && lspci -k 2>/dev/null | sed -nE 's/.*Kernel driver in use: (.*)/\1/p' | sort -u); do printf '%s\t%s\t%s\n' ""$d"" ""$(modinfo -F version ""$d"" 2>/dev/null | head -n 1)"" ""$(modinfo -F filename ""$d"" 2>/dev/null | head -n 1)""; done
echo @@kernel; uname -r; true")); if (p.One("none") != "") throw new UserError($"{t.Host} ไม่มีคำสั่ง lspci จึงอ่านรายการอุปกรณ์ไม่ได้\nติดตั้งแพ็กเกจ pciutils ที่เครื่องนั้นก่อน");
            var mod = p["mod"].Select(l => l.Split('\t')).Where(f => f.Length == 3).ToDictionary(f => f[0]); var r = Util.Tab("ชนิด", "อุปกรณ์", "สถานะ", "ผู้ผลิต", "ไดรเวอร์", "เวอร์ชัน", "Hardware ID", "_id", "_url", "_from"); string Clean(string s) => Regex.Replace(s, @"\s*\[[0-9a-f]{4}\]$", ""); string Hex(string s) => Regex.Match(s, @"\[([0-9a-f]{4})\]$").Groups[1].Value;
            foreach (var d in Stanzas(p["pci"], @"^([A-Za-z]+):\s*(.*)$").OrderBy(d => Of(d, "Driver") == "" ? 0 : 1).ThenBy(d => Of(d, "Class")))
            {
                string drv = Of(d, "Driver"), cls = Clean(Of(d, "Class")), ven = Of(d, "Vendor"), dev = Of(d, "Device"); bool bridge = Regex.IsMatch(cls, "bridge|Host|Signal|System peripheral|SMBus|Performance|RAM memory|Unassigned", RegexOptions.IgnoreCase); mod.TryGetValue(drv, out var m); bool outside = m != null && Regex.IsMatch(m[2], "/(updates|extra|weak-updates|dkms)/");
                r.Rows.Add(cls, Clean(dev), drv != "" ? "OK" : bridge ? "ไม่ต้องใช้" : "ไม่มีไดรเวอร์", Clean(ven), drv, drv == "" ? "" : m != null && m[1] != "" ? m[1] : "มากับ kernel " + p.One("kernel"), $"{Hex(ven)}:{Hex(dev)}", "", Updates.Page(Clean(ven), $"https://linux-hardware.org/?id=pci:{Hex(ven)}-{Hex(dev)}"), outside ? "ติดตั้งแยกจาก kernel" : "kernel");
            }
            return r;
        }
    }
}
