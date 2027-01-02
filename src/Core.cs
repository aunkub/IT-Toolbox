using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace ITToolbox
{
    /// <summary>ข้อความที่แสดงให้ผู้ใช้อ่านได้ตรง ๆ</summary>
    public class UserError : Exception { public UserError(string m) : base(m) { } }
    /// <summary>Windows รุ่นนั้นใช้ฟังก์ชันนี้ไม่ได้ แต่ฟังก์ชันอื่นใช้ได้ตามปกติ: แสดงเป็นคำเตือน ไม่ใช่ข้อผิดพลาด</summary>
    public class Unsupported : UserError { public Unsupported(string m) : base(m) { } }

    /// <summary>ต่อเครื่องไม่ได้ในตอนนี้ (ปิดอยู่ กำลังเปิด หรือเครือข่าย) ลองใหม่เองได้โดยบัญชีไม่ถูกล็อก</summary>
    public class Offline : UserError
    {
        public Offline(string m) : base(m) { }
        static readonly int[] Codes = { 2, 3, 21, 51, 53, 54, 55, 59, 64, 67, 71, 121, 1203, 1231, 1232, 1236, 1311 }; // หาแชร์ เครื่อง หรือ Domain Controller ไม่พบ: รหัสผ่านยังไม่ถูกตรวจ
        public static bool Is(int code) => Codes.Contains(code);
        public static bool Is(Exception e) => e is Offline || e is IOException && Is(e.HResult & 0xFFFF); // หลุดกลางทางขณะอ่านไฟล์ผล
    }

    /// <summary>ตัวยกเลิก + ช่องรายงานความคืบหน้าของงานหนึ่งงาน</summary>
    public class Ctx
    {
        public CancellationToken Ct = CancellationToken.None;
        public Action<string> Say = _ => { };
        public void Check() => Ct.ThrowIfCancellationRequested();
    }

    /// <summary>เครื่องเป้าหมาย: เครื่องนี้, Windows เครื่องอื่นผ่าน WMI/SMB หรือ Linux ผ่าน SSH</summary>
    public class Target
    {
        public string Host = "", User = "", Pass = ""; public bool Linux;
        /// <summary>ชื่อหรือ IP ที่ไม่มีเลขพอร์ต SSH ต่อท้าย</summary>
        public string Name => Linux && Host.Split(':').Length == 2 ? Host.Split(':')[0] : Host;

        public static string CleanHost(string h)
        {
            h = (h ?? "").Trim();
            if (h == "" || h == ".") return "";
            // ค่านี้ถูกส่งต่อเป็น argument ของ ping/tracert และ path ของ WMI จึงรับเฉพาะอักขระของชื่อเครื่อง/IP
            if (!Regex.IsMatch(h, @"^[A-Za-z0-9][A-Za-z0-9._:\-]*$")) throw new UserError("ชื่อเครื่องหรือ IP ไม่ถูกต้อง: " + h);
            return h;
        }

        public bool IsLocal
        {
            get
            {
                if (Linux) return false;
                if (Host == "" || Host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || Host == "127.0.0.1" || Host == "::1"
                    || Host.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase)) return true;
                return IPAddress.TryParse(Host, out var ip) && Net.LocalIPs().Contains(ip);
            }
        }
        public string Label => IsLocal ? Environment.MachineName : Host;

        // shortcut: เครื่องปลายทางถือว่า Windows อยู่ที่ C$, เพิ่มช่องเลือกไดรฟ์ถ้ามีเครื่องที่ลงไดรฟ์อื่น
        public string Root => IsLocal ? Path.GetPathRoot(Environment.SystemDirectory).TrimEnd('\\') : @"\\" + Host + @"\C$";

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool LogonUser(string user, string domain, string pass, int type, int provider, out IntPtr token);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("netapi32.dll", CharSet = CharSet.Unicode)] static extern int NetGetJoinInformation(string server, out IntPtr name, out int status);
        [DllImport("netapi32.dll")] static extern int NetApiBufferFree(IntPtr p);
        /// <summary>โดเมนที่เครื่องนี้เป็นสมาชิก ("" = ไม่ได้อยู่ในโดเมน); การทดสอบกำหนดเองได้</summary>
        public static string Home;
        static string Joined()
        {
            if (Home != null) return Home; if (NetGetJoinInformation(null, out var p, out int kind) != 0) return "";
            try { return kind == 3 ? Marshal.PtrToStringUni(p) : ""; } finally { NetApiBufferFree(p); } // 3 = NetSetupDomainName
        }

        /// <summary>ลองบัญชีครั้งเดียวก่อนไปหลายเครื่อง: รหัสผิดต้องไม่ถูกลองซ้ำทุกเครื่องจนบัญชีถูกล็อก; ถามโดเมนของเครื่องนี้ ถ้าเป็นโดเมนอื่นหรือเครื่องนี้อยู่นอกโดเมน ให้เครื่องแรกที่ติดต่อได้ใน on ตรวจแทน; คืนเหตุผลที่ใช้ไม่ได้ หรือ null เมื่อผ่านหรือตรวจไม่ได้</summary>
        public string Refused(List<Target> on)
        {
            if (Linux) return null; int cut = User.IndexOf('\\'), at = User.LastIndexOf('@'); string dom = cut > 0 ? User.Substring(0, cut) : at > 0 ? User.Substring(at + 1) : "", home = dom == "" ? "" : Joined();
            int e; string at1 = "โดเมน", left = "ยังไม่ได้ลองที่เครื่องนี้";
            if (home == "" || !new[] { home, IPGlobalProperties.GetIPGlobalProperties().DomainName }.Contains(dom, StringComparer.OrdinalIgnoreCase))
            {
                if (dom == "" || dom == "." || on.Count < 2) return null; // บัญชีในเครื่องนับแยกกันทุกเครื่อง
                var one = on.AsParallel().WithDegreeOfParallelism(16).FirstOrDefault(t => { try { Groups.Reach(t, 445); return true; } catch (Offline) { return false; } }); if (one == null) return null;
                e = one.Connect(); at1 = one.Host + " "; left = "หยุดที่เครื่องแรกเพื่อไม่ให้บัญชีถูกล็อก ถ้าเครื่องนั้นอยู่นอกโดเมนให้แยกออกจากกลุ่ม";
            }
            else if (LogonUser(cut > 0 ? User.Substring(cut + 1) : User, cut > 0 ? dom : null, Pass, 3, 0, out var token)) { CloseHandle(token); return null; } // 3 = network: ไม่เก็บบัญชีไว้ในเครื่อง
            else e = Marshal.GetLastWin32Error();
            string why = e == 1326 ? "ชื่อหรือรหัสผ่านไม่ถูก กดปุ่มรูปตาตรวจรหัสแล้วลองใหม่" : e == 1909 ? "บัญชีถูกล็อกอยู่" : e == 1330 || e == 1907 ? "รหัสผ่านหมดอายุหรือต้องเปลี่ยนก่อน" : e == 1331 ? "บัญชีถูกปิดใช้งาน" : e == 1793 ? "บัญชีหมดอายุ" : e == 1328 ? "อยู่นอกเวลาที่อนุญาตให้ใช้บัญชีนี้" : null;
            return why == null ? null : $"{at1}ไม่รับชื่อผู้ใช้ {User}: {why} (รหัส {e}) · {left}";
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct NETRESOURCE { public int Scope, Type, Display, Usage; public string Local, Remote, Comment, Provider; }
        [DllImport("mpr.dll", CharSet = CharSet.Unicode)]
        static extern int WNetAddConnection2(ref NETRESOURCE r, string pass, string user, int flags);
        [DllImport("mpr.dll", CharSet = CharSet.Unicode)]
        static extern int WNetCancelConnection2(string name, int flags, bool force);
        static readonly Dictionary<string, string> Opened = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); // เครื่องที่โปรแกรมเปิด session ไว้เอง → บัญชี

        /// <summary>ตัด session ที่โปรแกรมเปิดไว้ด้วยบัญชีก่อนหน้า ไม่แตะการเชื่อมต่อที่ผู้ใช้เปิดเอง</summary>
        bool Drop()
        {
            lock (Opened) if (!Opened.Remove(Host)) return false;
            foreach (var s in Enumerable.Range('A', 26).Select(c => (char)c + "$").Concat(new[] { "IPC$" })) WNetCancelConnection2($@"\\{Host}\{s}", 0, true); return true;
        }

        [DllImport("mpr.dll", CharSet = CharSet.Unicode)]
        static extern int WNetGetLastError(out int code, StringBuilder text, int size, StringBuilder provider, int size2);
        int Connect()
        {
            var r = new NETRESOURCE { Type = 0, Remote = @"\\" + Host + @"\IPC$" }; int e = WNetAddConnection2(ref r, Pass, User, 0);
            if (e == 1219 && Drop()) e = WNetAddConnection2(ref r, Pass, User, 0); // เปลี่ยนบัญชีจากครั้งก่อน
            if (e == 0) lock (Opened) Opened[Host] = User;
            return e == 1219 ? 0 : e; // 1219 = ผู้ใช้เปิด session กับเครื่องนี้ไว้เอง ใช้ต่อ
        }

        /// <summary>เปิด session SMB ด้วยบัญชีที่กรอก เพื่อให้เข้า \\host\C$ ได้</summary>
        public void ConnectShare()
        {
            if (IsLocal) return;
            if (User == "") // เว้นว่าง = บัญชีที่เปิดโปรแกรม แต่ Windows ยังใช้ session ของบัญชีก่อนหน้าต่อแม้สั่งตัดแล้ว จึงต้องบอก ไม่ใช้บัญชีผิดเงียบๆ
            {
                string was; lock (Opened) Opened.TryGetValue(Host, out was); if (was == null || was.Equals(Environment.UserDomainName + "\\" + Environment.UserName, StringComparison.OrdinalIgnoreCase)) return;
                throw new UserError($"{Host} ยังเชื่อมต่อด้วยบัญชี {was} ที่ใส่ไว้ก่อนหน้า: ใส่บัญชีที่ต้องการใช้ให้ชัดเจนแทนการเว้นว่าง");
            }
            int e = Connect(); if (e == 0) return; string real = new System.ComponentModel.Win32Exception(e).Message;
            if (e == 1208) { var s = new StringBuilder(500); var by = new StringBuilder(200); if (WNetGetLastError(out int k, s, s.Capacity, by, by.Capacity) == 0) { e = k; real = s.ToString().Trim(); } } // 1208 = สาเหตุอยู่ที่ตัวเชื่อมเครือข่าย ต้องถามใน thread เดิมทันที
            string say = $@"เข้า \\{Host}\IPC$ ไม่ได้: {real} (รหัส {e})" + (e == 1311 ? "\nตรวจบัญชีกับ Domain Controller ไม่ได้ในตอนนี้ ลองใหม่อีกครั้ง หรือเพิ่มเครื่องด้วยชื่อแทน IP" : ""); throw Offline.Is(e) ? new Offline(say) : new UserError(say);
        }
    }

    public static class Wmi
    {
        public static ManagementScope Scope(Target t, string ns)
        {
            var o = new ConnectionOptions { Impersonation = ImpersonationLevel.Impersonate, Timeout = TimeSpan.FromSeconds(20) };
            if (!t.IsLocal)
            {
                o.Authentication = AuthenticationLevel.PacketPrivacy;
                if (t.User != "") { o.Username = t.User; o.Password = t.Pass; }
            }
            return new ManagementScope($@"\\{(t.IsLocal ? "." : t.Host)}\root\{ns}", o);
        }

        [ThreadStatic] static bool _in;
        /// <summary>เครื่องอื่นที่ยังไม่มีใครเฝ้า: งานที่อ่าน registry หลายร้อยค่าต้องเฝ้าทั้งงานครั้งเดียว ทุกค่าจึงอยู่ใน thread เดียว</summary>
        public static bool Far(Target t) => !_in && !t.IsLocal; // ถาม _in ก่อน: IsLocal ของ IP อ่านการ์ดเครือข่ายทั้งหมดใหม่ ราว 14 ms ต่อค่า
        /// <summary>เครื่องที่หลุดกลางการอ่านทำให้ RPC รอนิ่งได้ราว 15 นาทีและยกเลิกไม่ได้ จึงถามพอร์ตเป็นระยะ ไม่ตอบ 3 ครั้งติดกันคือหลุด</summary>
        public static T Watch<T>(Target t, Func<T> read, int every = 15000)
        {
            if (!Far(t)) return read();
            var k = new TaskCompletionSource<T>();
            var h = new Thread(() => { _in = true; try { k.SetResult(read()); } catch (Exception e) { k.SetException(e); } }) { IsBackground = true };
            h.Start();
            for (int lost = 0; Task.WaitAny(new Task[] { k.Task }, every) < 0;)
                try { Groups.Reach(t, 135); lost = 0; } catch (Offline) { if (++lost == 3) throw new Offline($"{t.Label} ขาดการติดต่อระหว่างอ่านข้อมูล: เครื่องปิดไปหรือเครือข่ายหลุด ลองใหม่อีกครั้งเมื่อเครื่องกลับมา"); }
            return k.Task.GetAwaiter().GetResult();
        }

        public static List<ManagementObject> Q(Target t, string wql, string ns = "cimv2")
        {
            try
            {
                var s = Scope(t, ns);
                s.Connect();
                return Watch(t, () => { using (var q = new ManagementObjectSearcher(s, new ObjectQuery(wql))) return q.Get().Cast<ManagementObject>().ToList(); });
            }
            catch (Exception e) when (!(e is UserError)) { throw new UserError(Explain(t, e)); }
        }

        /// <summary>เริ่มโปรแกรมที่เครื่องนั้น (ไม่มีหน้าต่าง) คืนเลข process</summary>
        public static uint Start(Target t, string cmd)
        {
            try
            {
                var s = Scope(t, "cimv2"); s.Connect(); using (var c = new ManagementClass(s, new ManagementPath("Win32_Process"), null)) using (var p = c.GetMethodParameters("Create"))
                {
                    p["CommandLine"] = cmd; using (var r = c.InvokeMethod("Create", p, null)) { var e = Convert.ToUInt32(r["ReturnValue"]); if (e != 0) throw new UserError($"{t.Label} ไม่ยอมรันคำสั่ง (รหัส {e}{(e == 2 || e == 3 ? " ไม่มีสิทธิ์" : e == 9 ? " ไม่พบไฟล์" : "")})\n{cmd}"); return Convert.ToUInt32(r["ProcessId"]); }
                }
            }
            catch (Exception e) when (!(e is UserError)) { throw new UserError(Explain(t, e)); }
        }

        public const string NoAnswer = "RPC unavailable";
        public const string HowToOpen = "เครื่องปิดอยู่ ไม่ใช่ Windows หรือ Firewall ยังไม่เปิด\nถ้าเป็น Windows: รันตัวติดตั้ง IT Toolbox ที่เครื่องนั้น ติ๊ก \"ให้เครื่องอื่นดูข้อมูลเครื่องนี้ได้\" (Allow other PCs to inspect this PC) และตั้งเครือข่ายเป็น Private หรือ Domain";
        const string Early = "\nถ้าเครื่องเพิ่งเปิด ให้รอ 2 ถึง 3 นาทีแล้วลองใหม่"; // หลังอัปเดตรายเดือน Windows รีสตาร์ตเองอีกรอบได้ ระหว่างนั้นบัญชีที่ถูกต้องก็ถูกปฏิเสธ
        public static string Explain(Target t, Exception e)
        {
            if (t.IsLocal) return "อ่าน WMI ของเครื่องนี้ไม่ได้: " + e.Message;
            if (e is UnauthorizedAccessException)
                return (string.IsNullOrEmpty(t.User) ? $"{t.Host} ปฏิเสธสิทธิ์ของบัญชีที่เปิดโปรแกรมอยู่: ใส่บัญชีและรหัสผ่านผู้ดูแลก่อน แล้วลองอีกครั้ง\n" : $"{t.Host} ปฏิเสธสิทธิ์: ชื่อหรือรหัสผ่านไม่ถูก หรือบัญชีไม่มีสิทธิ์ · ") + "ใช้บัญชีที่เป็น Administrator ของเครื่องนั้น (เครื่องที่ไม่อยู่ใน Domain อาจติด UAC remote restrictions)" + Early;
            if (e is COMException c && (uint)c.ErrorCode == 0x800706BA)
                return $"ติดต่อ WMI ของ {t.Host} ไม่ได้ ({NoAnswer}): {HowToOpen}";
            return $"อ่าน WMI ของ {t.Host} ไม่ได้: {e.Message.Trim()}{Early}";
        }

        public static object V(ManagementObject o, string p) { try { return o[p]; } catch { return null; } }
        public static string S(ManagementObject o, string p)
        {
            var v = V(o, p);
            return v is Array a ? string.Join(", ", a.Cast<object>()) : v?.ToString().Trim() ?? "";
        }
        public static double D(ManagementObject o, string p) { try { return Convert.ToDouble(V(o, p) ?? 0); } catch { return 0; } }
        public static DateTime? T(ManagementObject o, string p)
        {
            try { var s = V(o, p) as string; return string.IsNullOrEmpty(s) ? (DateTime?)null : ManagementDateTimeConverter.ToDateTime(s); } catch { return null; }
        }
    }

    /// <summary>อ่าน HKLM ของเครื่องนี้ หรือเครื่องอื่นผ่าน WMI StdRegProv</summary>
    public class Reg
    {
        const uint HKLM = 0x80000002;
        readonly ManagementClass _p; readonly Target _t;
        readonly RegistryKey _local;
        public Reg(Target t)
        {
            if (t.IsLocal) { _local = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64); return; }
            try { var s = Wmi.Scope(t, "default"); s.Connect(); _p = new ManagementClass(s, new ManagementPath("StdRegProv"), null); _t = t; }
            catch (Exception e) { throw new UserError(Wmi.Explain(t, e)); }
        }
        object Call(string method, string key, string value, string result)
        {
            try
            {
                using (var a = _p.GetMethodParameters(method))
                {
                    a["hDefKey"] = HKLM; a["sSubKeyName"] = key;
                    if (value != null) a["sValueName"] = value;
                    return Wmi.Watch(_t, () => { using (var r = _p.InvokeMethod(method, a, null)) return Convert.ToUInt32(r["ReturnValue"]) == 0 ? r[result] : null; });
                }
            }
            catch (Exception e) when (!(e is UserError)) { throw new UserError(Wmi.Explain(_t, e)); }
        }
        public string[] Keys(string key)
        {
            if (_local == null) return Call("EnumKey", key, null, "sNames") as string[] ?? new string[0];
            using (var k = _local.OpenSubKey(key)) return k?.GetSubKeyNames() ?? new string[0];
        }
        public string Str(string key, string name)
        {
            if (_local == null) return Call("GetStringValue", key, name, "sValue") as string ?? "";
            using (var k = _local.OpenSubKey(key)) return k?.GetValue(name)?.ToString() ?? "";
        }
        public string[] Values(string key)
        {
            if (_local == null) return Call("EnumValues", key, null, "sNames") as string[] ?? new string[0];
            using (var k = _local.OpenSubKey(key)) return k?.GetValueNames() ?? new string[0];
        }
        public int? Dword(string key, string name)
        {
            if (_local == null) { var v = Call("GetDWORDValue", key, name, "uValue"); return v == null ? (int?)null : unchecked((int)Convert.ToUInt32(v)); }
            using (var k = _local.OpenSubKey(key)) return k?.GetValue(name) as int?;
        }
    }

    public static class Util
    {
        public const double MB = 1024 * 1024, GB = 1024 * 1024 * 1024;
        [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint s);
        /// <summary>ไม่ให้เครื่องนี้ sleep เองระหว่างทำงาน เช่น ดาวน์โหลดทิ้งไว้ข้ามคืน; จอยังดับได้ตามปกติ</summary>
        public static T Awake<T>(Func<T> work) { SetThreadExecutionState(0x80000001); try { return work(); } finally { SetThreadExecutionState(0x80000000); } } // ES_CONTINUOUS | ES_SYSTEM_REQUIRED

        /// <summary>สร้างตาราง: ต่อท้ายชื่อคอลัมน์ด้วย :n ทศนิยม :i จำนวนเต็ม :b เลือก :d วันเวลา</summary>
        public static DataTable Tab(params string[] cols)
        {
            var t = new DataTable();
            foreach (var c in cols)
            {
                int i = c.LastIndexOf(':');
                var type = i < 0 ? typeof(string) : c[i + 1] == 'n' ? typeof(double) : c[i + 1] == 'i' ? typeof(long) : c[i + 1] == 'b' ? typeof(bool) : typeof(DateTime);
                t.Columns.Add(i < 0 ? c : c.Substring(0, i), type);
            }
            return t;
        }
        public static object Db(DateTime? d) => d.HasValue ? (object)d.Value : DBNull.Value;
        public static double Mb(double bytes) => Math.Round(bytes / MB, 4);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] internal static extern bool GetDiskFreeSpaceEx(string dir, out ulong free, IntPtr total, IntPtr all);
        /// <summary>พื้นที่ว่างที่บัญชีนี้ใช้ได้ ทั้งไดรฟ์และแชร์</summary>
        public static long Free(string dir) => GetDiskFreeSpaceEx(dir.TrimEnd('\\') + "\\", out var f, IntPtr.Zero, IntPtr.Zero) ? (long)f : throw new UserError($"อ่านพื้นที่ว่างของ {dir} ไม่ได้: {new System.ComponentModel.Win32Exception().Message}");
        public static string Size(double b) => b >= GB ? $"{b / GB:N2} GB" : b >= MB ? $"{b / MB:N1} MB" : b >= 1024 ? $"{b / 1024:N0} KB" : $"{b:N0} B";

        /// <summary>โฟลเดอร์รายงาน/สำรอง: เฉพาะ Administrators+SYSTEM เพราะงานตามเวลารันด้วยสิทธิ์ SYSTEM</summary>
        public static string DataDir(string sub)
        {
            var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "ITToolbox"); Lock(root);
            return Directory.CreateDirectory(Path.Combine(root, sub)).FullName;
        }
        /// <summary>สร้างหรือตั้งสิทธิ์โฟลเดอร์หลักใหม่ทุกครั้ง: ผู้ใช้ทั่วไปอาจสร้างดักไว้ก่อนใน ProgramData; root เป็น path ของเครื่องอื่นได้</summary>
        public static void Lock(string root)
        {
            var acl = new DirectorySecurity();
            acl.SetAccessRuleProtection(true, false);
            var admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
            acl.SetOwner(admins);
            foreach (var sid in new[] { admins, new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null) })
                acl.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            if (Directory.Exists(root))
            {
                if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0) throw new UserError(root + " เป็นลิงก์ ไม่ปลอดภัยที่จะเขียนรายงาน");
                Directory.SetAccessControl(root, acl);
            }
            else Directory.CreateDirectory(root, acl);
        }

        static string Cell(object v) => v is DateTime d ? d.ToString("yyyy-MM-dd HH:mm:ss") : v is double n ? n.ToString("0.##") : v?.ToString() ?? "";
        static IEnumerable<DataColumn> Cols(DataTable t) => t.Columns.Cast<DataColumn>().Where(c => !c.ColumnName.StartsWith("_") && c.DataType != typeof(bool));

        // กันสูตรแฝงเมื่อเปิดหรือวางใน Excel (ชื่อไฟล์/ข้อความ log มาจากภายนอก)
        static string Safe(string s) => s.Length > 0 && "=+-@".IndexOf(s[0]) >= 0 && !double.TryParse(s, out _) ? "'" + s : s;

        /// <summary>แถวที่แสดงอยู่ (หลังกรองและเรียง) คั่นด้วย tab: วางใน Excel ได้ตรงช่อง</summary>
        public static string Tsv(DataTable t)
        {
            string C(string s) => Safe(System.Text.RegularExpressions.Regex.Replace(s, @"[\t\r\n]+", " "));
            return string.Join("\r\n", new[] { string.Join("\t", Cols(t).Select(c => c.ColumnName)) }.Concat(t.DefaultView.Cast<DataRowView>().Select(r => string.Join("\t", Cols(t).Select(c => C(Cell(r[c.ColumnName])))))));
        }

        public static void SaveCsv(string path, DataTable t)
        {
            string Q(string s) => "\"" + Safe(s).Replace("\"", "\"\"") + "\"";
            using (var w = new StreamWriter(path, false, new UTF8Encoding(true)))
            {
                w.WriteLine(string.Join(",", Cols(t).Select(c => Q(c.ColumnName))));
                foreach (DataRowView r in t.DefaultView) w.WriteLine(string.Join(",", Cols(t).Select(c => Q(Cell(r[c.ColumnName])))));
            }
        }

        public static void SaveHtml(string path, string title, params (string name, DataTable t)[] tables)
        {
            string E(string s) => WebUtility.HtmlEncode(s);
            using (var w = new StreamWriter(path, false, new UTF8Encoding(true)))
            {
                w.Write("<!DOCTYPE html><html lang=th><meta charset=utf-8><title>" + E(title) + "</title><style>body{font:14px 'Segoe UI','Leelawadee UI',sans-serif;margin:0;background:#f1f5f9;color:#0f172a}" +
                    "header{background:linear-gradient(120deg,#1d4ed8,#0891b2);color:#fff;padding:24px 32px}h1{margin:0;font-size:24px}h2{margin:24px 32px 8px;font-size:17px}" +
                    ".b{margin:0 32px 24px;overflow:auto;background:#fff;border-radius:12px;box-shadow:0 4px 16px #0f172a22}table{border-collapse:collapse;width:100%}th{background:#e2e8f0;text-align:left}" +
                    "th,td{padding:8px 12px;border-bottom:1px solid #e2e8f0;vertical-align:top}tr:nth-child(even) td{background:#f8fafc}</style>");
                w.Write($"<header><h1>{E(title)}</h1>{E(Environment.MachineName)} · {DateTime.Now:yyyy-MM-dd HH:mm}</header>");
                foreach (var (name, t) in tables)
                {
                    w.Write($"<h2>{E(name)} ({t.DefaultView.Count:N0} รายการ)</h2><div class=b><table><tr>" + string.Concat(Cols(t).Select(c => "<th>" + E(c.ColumnName))) + "</tr>");
                    foreach (DataRowView r in t.DefaultView) w.Write("<tr>" + string.Concat(Cols(t).Select(c => "<td>" + E(Cell(r[c.ColumnName])))) + "</tr>\n");
                    w.Write("</table></div>");
                }
            }
        }
    }
}
