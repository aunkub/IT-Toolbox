using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace ITToolbox
{
    /// <summary>งานบน Linux ที่ลบของจริง: ลบไฟล์ ล้างไฟล์ขยะ และถอนแพ็กเกจ</summary>
    public static class LinManage
    {
        // ---------- ลบไฟล์ ----------
        /// <summary>true = ห้ามลบ; path ที่ไม่ได้เขียนแบบเต็ม (มี . .. หรือ / ซ้ำ) ถือว่าห้าม เพราะเทียบไม่ได้</summary>
        public static bool IsProtected(string p) => !p.StartsWith("/") || p.Substring(1).Split('/').Any(s => s == "" || s == "." || s == "..")
            // ห้ามทั้งโฟลเดอร์และทุกอย่างข้างใน
            || Regex.IsMatch(p, @"^/(boot|efi|etc|usr(?!/local/[^/]+/.)|(bin|sbin|lib(32|64|x32)?)(\.usr-is-merged)?|proc|sys|dev|run|snap|nix|ostree|sysroot|lost\+found|var/(run|lock|spool/cron|log/journal|lib/(dpkg|rpm|apt|dnf|yum|systemd|pam|sudo|dbus|polkit-1|selinux|NetworkManager|snapd|ittoolbox)))(/|$)")
            // ห้ามเฉพาะตัวมันเอง ข้างในลบได้
            || Regex.IsMatch(p, @"^/(home|root|opt|srv|mnt|media|tmp|var|var/[^/]+|home/[^/]+|(home/[^/]+|root)/\.ssh(/authorized_keys)?|init|vmlinuz[^/]*|initrd[^/]*|swapfile|swap\.img)$");

        /// <summary>ตรวจซ้ำที่เครื่องปลายทางก่อนลบ เพราะลิงก์ จุด mount ไฟล์ของแพ็กเกจ และไฟล์ที่ใช้อยู่ ดูจากชื่ออย่างเดียวไม่ได้; ไม่มีถังรีไซเคิล</summary>
        public static void Delete(Target t, string path, Ctx x)
        {
            if (IsProtected(path)) throw new UserError("ป้องกันไว้ ไม่อนุญาตให้ลบ");
            var o = Ssh.Run(t, $"P={Ssh.Arg(path)}; export P" + @"; d=${P%/*}; b=${P##*/}
cd -P -- ""${d:-/}"" 2>/dev/null || { echo ""ไม่พบโฟลเดอร์ $d หรือไม่มีสิทธิ์""; exit 0; }
r=$(pwd -P); [ ""${r%/}/$b"" = ""$P"" ] || { echo ""path นี้ผ่านลิงก์ ของจริงอยู่ที่ ${r%/}/$b""; exit 0; }
[ -e ""./$b"" ] || [ -L ""./$b"" ] || { echo ""ไม่พบแล้ว อาจถูกลบหรือเปลี่ยนชื่อไปก่อน""; exit 0; }
w=$({ while read -r i j k l m z; do printf '%b\tมีดิสก์หรือระบบไฟล์อื่นต่ออยู่ข้างใน\n' ""$m""; done < /proc/self/mountinfo
tail -n +2 /proc/swaps | awk '{print $1 ""\tเป็น swap ที่ใช้งานอยู่""}'
awk -F: '{print $6 ""\tเป็นโฟลเดอร์หลักของผู้ใช้ "" $1}' /etc/passwd
if command -v dpkg-query >/dev/null; then grep -Fx -e ""$P"" /var/lib/dpkg/info/*.list | sed -nE '1s#^/var/lib/dpkg/info/([^:]+)[^/]*\.list:(.*)#\2\tเป็นของแพ็กเกจ \1#p' | sed 's/\.list$//'; elif command -v rpm >/dev/null; then rpm -qa --qf '[%{FILENAMES}\tเป็นของแพ็กเกจ %{=NAME}\n]'; fi
find /proc/[0-9]*/fd /proc/[0-9]*/cwd /proc/[0-9]*/exe -type l ! -lname '* (deleted)' -printf '%l\tกำลังถูกใช้โดย PID %p\n' 2>/dev/null; } | awk -F'\t' '$1==ENVIRON[""P""] || index($1, ENVIRON[""P""] ""/"")==1 {print; exit}')
if [ -n ""$w"" ] && [ ! -L ""./$b"" ]; then m=${w##*	}; case $m in *' PID /proc/'*) n=${m##*/proc/}; n=${n%%/*}; m=""${m%% PID *} $(cat /proc/$n/comm 2>/dev/null) (PID $n)"";; esac; echo ""$m""; [ ""${w%%	*}"" = ""$P"" ] || echo ""${w%%	*}""; exit 0; fi
e=$(rm -rf --one-file-system -- ""./$b"" 2>&1 | tail -n 3); if [ -e ""./$b"" ] || [ -L ""./$b"" ]; then echo ""ลบไม่หมด: $e""; else echo ok; fi", x, 1800).Trim();
            if (o != "ok") throw new UserError(o);
        }

        // ---------- ไฟล์ขยะ ----------
        const string KeepLogs = "ถ้ากฎหมายหรือองค์กรให้เก็บ log ให้ตั้งจำนวนวันเป็น 90 ขึ้นไป";
        /// <summary>Paths = โฟลเดอร์, แล้วเงื่อนไขของ find เป็นตัวสุดท้าย</summary>
        public static readonly CleanItem[] Junk = {
            new CleanItem("แคชแพ็กเกจ (apt / dnf)", true, "ตัวติดตั้งที่ดาวน์โหลดไว้ ระบบโหลดใหม่ได้", "/var/cache/apt/archives", "/var/cache/dnf", "/var/cache/yum", "/var/cache/libdnf5", @"-name '*.deb' -o -name '*.rpm'"),
            new CleanItem("ไฟล์ชั่วคราว", true, "/tmp และ /var/tmp ที่ไม่มีการอ่านหรือเขียนเลยในช่วงนี้", "/tmp", "/var/tmp", "! -name '.X*-lock'"),
            new CleanItem("Journal เก่า", false, "ประวัติที่หน้าวิเคราะห์ Log ใช้ · " + KeepLogs, "/var/log/journal", "-name '*@*.journal' -o -name '*.journal~'"), // ตัวที่กำลังเขียนไม่มี @ ในชื่อ
            new CleanItem("Log ที่หมุนแล้ว", false, "เช่น syslog.1 และ .gz ใน /var/log ไม่รวม audit · " + KeepLogs, "/var/log", "( -name '*.gz' -o -name '*.xz' -o -name '*.bz2' -o -name '*.zst' -o -name '*.[0-9]' -o -name '*.[0-9][0-9]' -o -name '*.old' -o -name '*-20[0-9][0-9][01][0-9][0-3][0-9]' ) ! -path '/var/log/journal/*' ! -path '/var/log/audit/*'"),
        };
        /// <summary>วัดหรือลบ; ใช้ -delete ของ find เพราะไม่เดินตามลิงก์ที่ผู้ใช้อื่นสลับเข้ามาใน /tmp ระหว่างลบ; -links +0 ให้ find อ่านขนาดไว้ก่อนลบ</summary>
        public static (long bytes, int files, int locked) Clean(Target t, CleanItem item, int days, bool delete, Ctx x)
        {
            var dirs = item.Paths.Take(item.Paths.Length - 1).ToList(); var min = "+" + days * 1440; string Esc(string s) => s.Replace("(", "\\(").Replace(")", "\\)").Replace("! ", "\\! ");
            var age = days == 0 ? "" : $"-mmin {min} -cmin {min}" + (dirs.Contains("/tmp") ? $" -amin {min}" : "");
            var f = Ssh.Run(t, $"s=; for d in {string.Join(" ", dirs)}; do [ -d $d ] && [ ! -L $d ] && s=\"$s $d\"; done; [ -n \"$s\" ] || {{ echo 0 0 0; exit 0; }}\n"
                + $"busy=$(find /proc/[0-9]*/fd /proc/[0-9]*/exe -type l \\( {string.Join(" -o ", dirs.Select(d => $"-lname '{d}/*'"))} \\) -print 2>/dev/null | xargs -r stat -Lc '-o -inum %i' 2>/dev/null | sort -u | tr '\\n' ' ')\n"
                + $"find $s -xdev -type f -links +0 {age} \\( {Esc(item.Paths.Last())} \\) \\( \\( -false $busy \\) -printf 'L\\n' -o {(delete ? "-delete " : "")}-printf 'F %b\\n' \\) 2>&1 | awk '$1==\"F\"{{n++; b+=$2; next}} {{l++}} END{{printf \"%.0f %d %d\\n\", b*512, n, l}}'", x, 1800).Trim().Split(' ');
            return (long.Parse(f[0]), int.Parse(f[1]), int.Parse(f[2]));
        }

        // ---------- ถอนแพ็กเกจ ----------
        /// <summary>แพ็กเกจที่ถอนแล้วเข้าเครื่องไม่ได้ เปิดเครื่องไม่ขึ้น หรือถอน/ติดตั้งอะไรต่อไม่ได้</summary>
        public static bool IsVital(string name) => Regex.IsMatch(name.Split(':')[0], @"^(openssh.*|ssh|dropbear.*|tinysshd|sudo.*|systemd.*|udev|init|dbus.*|linux-(image|modules|generic|virtual|lowlatency|server|kvm|aws|azure|gcp|oracle|raspi|base).*|kernel.*|grub.*|shim.*|efibootmgr|initramfs-tools.*|dracut.*|login|passwd|util-linux.*|shadow-utils|libpam.*|pam|libc6|glibc.*|bash|dash|coreutils.*|apt|dpkg|dnf.*|yum|rpm.*|libdnf.*|network-manager|NetworkManager.*|netplan.*|ifupdown.*|filesystem|base-files|base-passwd|setup|(centos|rocky|redhat|almalinux|oraclelinux|fedora)-release.*)$");
        internal const string Dnf = "--setopt=clean_requirements_on_remove=False"; // ให้เหมือน apt: ไม่ถอนของที่ไม่มีใครใช้แล้วพ่วงไปเอง

        /// <summary>จำลองการถอน คืนชื่อทุกแพ็กเกจที่จะหายไป ยังไม่เปลี่ยนอะไร</summary>
        public static List<string> PurgePlan(Target t, string name, Ctx x) => PurgePlan(t, new[] { name }, x);
        public static List<string> PurgePlan(Target t, IList<string> names, Ctx x)
        {
            var name = string.Join(", ", names); var n = LinUpdates.Names(names); var p = new Lin.Parts(Ssh.Run(t, $@"if command -v apt-get >/dev/null; then o=$(apt-get -s purge {n} 2>&1); r=$?; echo @@gone; echo ""$o"" | sed -nE 's/^(Purg|Remv) ([^ ]+).*/\2/p' | sort -u; [ $r = 0 ] || {{ echo @@fail; echo ""$o"" | tail -n 8; }}
echo @@vital; dpkg-query -W -f '${{binary:Package}}\t${{Essential}}\t${{Protected}}\t${{Priority}}\n' | awk -F'\t' '$2==""yes"" || $3==""yes"" || $4==""required"" {{print $1}}'
else o=$(dnf remove --assumeno {Dnf} {n} 2>&1); echo @@gone; echo ""$o"" | awk '/^Removing/{{on=1; next}} /^Transaction Summary/{{on=0}} on && /^ [^ ]/{{print $1}}' | sort -u; echo @@fail; echo ""$o"" | grep -A 12 '^Error' | head -n 12; fi; true", x, 300, true));
            var gone = p["gone"]; var vital = new HashSet<string>(p["vital"].Select(v => v.Split(':')[0])); var stop = gone.Concat(names).Where(g => IsVital(g) || vital.Contains(g.Split(':')[0])).Distinct().ToList();
            if (stop.Count > 0) throw new UserError($"ไม่ถอนให้ เพราะ {string.Join(", ", stop.Take(8))} จำเป็นต่อระบบ" + (stop.Contains(name) ? "" : $"\nและจะหายไปด้วยถ้าถอน {name}") + "\nถอนแล้วอาจเข้าเครื่องไม่ได้หรือเปิดเครื่องไม่ขึ้น");
            if (gone.Count == 0 || p["fail"].Any(l => !l.StartsWith("Error: Operation aborted"))) throw new UserError($"เครื่องปลายทางถอน {name} ไม่ได้\n" + string.Join("\n", p["fail"])); return gone;
        }
        /// <summary>ถอนตามรายการที่ผู้ใช้ยืนยันแล้วเท่านั้น และตรวจว่าหายไปจริง</summary>
        public static string Purge(Target t, string name, List<string> agreed, Ctx x)
        {
            if (!new HashSet<string>(PurgePlan(t, name, x)).SetEquals(agreed)) throw new UserError("รายการที่จะหายไปเปลี่ยนจากตอนที่ยืนยัน จึงยังไม่ถอน ลองใหม่อีกครั้ง");
            var n = LinUpdates.Names(agreed); var stamp = "rm-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"); var d = LinUpdates.Root + "/" + stamp;
            Ssh.Run(t, $"umask 077; mkdir -p {d}; ls -1d {LinUpdates.Root}/rm-*/ | sort -r | tail -n +6 | xargs -r rm -rf", x, 60, true);
            LinUpdates.RunJob(t, stamp, "purge", $"if command -v apt-get >/dev/null; then $G purge {n}; else dnf -y remove {Dnf} {n}; fi", x);
            var left = LinUpdates.Versions(t, agreed, x).Where(v => v.Value != "").Select(v => v.Key).ToList(); if (left.Count > 0) throw new UserError("ถอนจบแล้ว แต่ยังเหลือ: " + string.Join(", ", left));
            var kept = Ssh.Run(t, $"sed -nE 's/.* saved as (.*\\.rpmsave).*/\\1/p; s/.*while removing .*directory .(\\/[^ ]*[^ .]). not empty.*/\\1/p' {d}/purge.log | sort -u | head -n 10", x, 60, true).Trim();
            return $"ถอนแล้ว {agreed.Count} แพ็กเกจ" + (kept == "" ? "" : "\n\nยังมีไฟล์เหลืออยู่ที่\n" + kept);
        }
    }
}
