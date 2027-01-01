using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace ITToolbox
{
    public class NtlmInfo { public int Major, Minor, Build; public string Name = "", Domain = "", Dns = ""; }

    /// <summary>การเชื่อมต่อ 1 เส้น: ฝั่ง client (Src) → ฝั่ง server (Dst) ที่พอร์ตบริการ Port</summary>
    public class Conn
    {
        public string Src, Dst, SrcProc = "", DstProc = "";
        public int Port, Count;
    }
    public class TcpRow { public string LocalIP, RemoteIP, Proc = ""; public int LocalPort, RemotePort, State; }

    public static class Net
    {
        public static readonly SortedDictionary<int, string> Services = new SortedDictionary<int, string> {
            {20,"FTP-Data"},{21,"FTP"},{22,"SSH"},{23,"Telnet"},{25,"SMTP"},{53,"DNS"},{80,"HTTP"},{88,"Kerberos"},{110,"POP3"},{123,"NTP"},{135,"RPC"},{139,"NetBIOS"},
            {143,"IMAP"},{161,"SNMP"},{389,"LDAP"},{443,"HTTPS"},{445,"SMB"},{465,"SMTPS"},{514,"Syslog"},{515,"LPD"},{587,"SMTP Submission"},{636,"LDAPS"},{993,"IMAPS"},{995,"POP3S"},
            {1433,"SQL Server"},{1521,"Oracle"},{2049,"NFS"},{3268,"Global Catalog"},{3306,"MySQL"},{3389,"RDP"},{5432,"PostgreSQL"},{5900,"VNC"},{5985,"WinRM"},{5986,"WinRM HTTPS"},
            {6379,"Redis"},{8008,"Google Cast"},{8009,"Google Cast"},{8080,"HTTP Alt"},{8443,"HTTPS Alt"},{9100,"Printer"},{27017,"MongoDB"} };
        public static string Svc(int p) => Services.TryGetValue(p, out var s) ? s : "";

        public static List<IPAddress> LocalIPs() => NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up).SelectMany(n => n.GetIPProperties().UnicastAddresses).Select(u => u.Address).ToList();

        /// <summary>IPv4 หลักของเครื่อง (การ์ดที่มี gateway ก่อน)</summary>
        public static string PrimaryIP()
        {
            var a = NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .OrderByDescending(n => { try { return n.GetIPProperties().GatewayAddresses.Count; } catch { return 0; } })
                .SelectMany(n => n.GetIPProperties().UnicastAddresses).FirstOrDefault(u => u.Address.AddressFamily == AddressFamily.InterNetwork);
            return a?.Address.ToString() ?? "127.0.0.1";
        }

        static uint U(IPAddress a) { var b = a.GetAddressBytes(); return (uint)(b[0] << 24 | b[1] << 16 | b[2] << 8 | b[3]); }
        static IPAddress A(uint u) => new IPAddress(new[] { (byte)(u >> 24), (byte)(u >> 16), (byte)(u >> 8), (byte)u });
        static uint V4(string s) => Regex.IsMatch(s, @"^\d+\.\d+\.\d+\.\d+$") && IPAddress.TryParse(s, out var a) ? U(a) : throw new UserError("IP ไม่ถูกต้อง: " + s);

        /// <summary>รับ 192.168.1.0/24, 192.168.1.10-50, 192.168.1.10-192.168.2.20, IP เดี่ยว คั่นด้วย comma</summary>
        public static List<IPAddress> ParseRange(string text)
        {
            var list = new List<uint>();
            foreach (var part in (text ?? "").Split(new[] { ',', ';', ' ', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries))
            {
                uint lo, hi;
                if (part.Contains("/"))
                {
                    var p = part.Split('/');
                    if (!int.TryParse(p[1], out int bits) || bits < 16 || bits > 32) throw new UserError("รองรับ /16 ถึง /32: " + part);
                    uint mask = uint.MaxValue << (32 - bits);
                    lo = V4(p[0]) & mask; hi = lo | ~mask;
                    if (bits < 31) { lo++; hi--; }
                }
                else if (part.Contains("-"))
                {
                    var p = part.Split('-');
                    lo = V4(p[0]);
                    hi = p[1].Contains(".") ? V4(p[1]) : byte.TryParse(p[1], out var last) ? (lo & 0xFFFFFF00) | last : throw new UserError("ช่วง IP ไม่ถูกต้อง: " + part);
                }
                else lo = hi = V4(part);
                if (hi < lo || hi - lo > 65535) throw new UserError("ช่วง IP กลับด้านหรือใหญ่เกิน 65,536 เครื่อง: " + part);
                for (uint i = lo; ; i++) { list.Add(i); if (i == hi) break; }
            }
            if (list.Count == 0) throw new UserError("กรุณาระบุช่วง IP เช่น 192.168.1.0/24");
            return list.Distinct().Select(A).ToList();
        }

        public static List<int> ParsePorts(string text)
        {
            var r = new SortedSet<int>();
            foreach (var part in (text ?? "").Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var p = part.Split('-');
                if (!int.TryParse(p[0], out int lo) || !int.TryParse(p[p.Length - 1], out int hi) || p.Length > 2 || lo < 1 || hi > 65535 || hi < lo) throw new UserError("พอร์ตไม่ถูกต้อง: " + part);
                for (int i = lo; i <= hi; i++) r.Add(i);
            }
            return r.Count > 0 ? r.ToList() : throw new UserError("กรุณาระบุพอร์ต เช่น 80,443,3389 หรือ 1-1024");
        }

        /// <summary>เชื่อมต่อแบบ non-blocking ไม่พึ่ง thread pool ผลจึงไม่เพี้ยนเมื่อทดสอบพร้อมกันจำนวนมาก; คืน null ถ้าต่อไม่ได้</summary>
        internal static Socket Connect(string host, int port, int timeout, out string state)
        {
            if (!IPAddress.TryParse(host, out var ip))
                try { ip = Dns.GetHostAddresses(host).OrderBy(a => a.AddressFamily == AddressFamily.InterNetwork ? 0 : 1).First(); }
                catch (Exception e) when (e is SocketException || e is InvalidOperationException) { throw new UserError("หาชื่อเครื่องไม่พบใน DNS: " + host); }
            var c = new Socket(ip.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { Blocking = false }; int err = 0;
            try { c.Connect(new IPEndPoint(ip, port)); }
            catch (SocketException e) when (e.SocketErrorCode == SocketError.WouldBlock || e.SocketErrorCode == SocketError.InProgress)
            {
                var w = new List<Socket> { c }; var x = new List<Socket> { c }; Socket.Select(null, w, x, timeout * 1000);
                err = w.Count + x.Count == 0 ? (int)SocketError.TimedOut : (int)c.GetSocketOption(SocketOptionLevel.Socket, SocketOptionName.Error);
            }
            catch (SocketException e) { err = e.ErrorCode; }
            state = err == 0 ? "Open" : err == (int)SocketError.ConnectionRefused ? "Closed" : "Filtered";
            if (err == 0) { c.Blocking = true; return c; }
            c.Dispose(); return null;
        }

        /// <summary>คืน (ผล, เวลา ms): Open / Closed (ถูกปฏิเสธ) / Filtered (ไม่ตอบ)</summary>
        public static (string state, long ms) TcpTest(string host, int port, int timeout)
        {
            var sw = Stopwatch.StartNew(); Connect(host, port, timeout, out var s)?.Dispose(); return (s, sw.ElapsedMilliseconds);
        }

        public static DataTable TestPorts(string host, List<int> ports, int timeout, bool openOnly, Ctx x)
        {
            var t = Util.Tab("เครื่อง", "พอร์ต:i", "บริการ", "สถานะ", "เวลา (ms):i", "คำอธิบาย");
            int done = 0;
            Each(ports, x, p =>
            {
                var (s, ms) = TcpTest(host, p, timeout);
                x.Say($"ทดสอบพอร์ต {Interlocked.Increment(ref done)}/{ports.Count}");
                if (openOnly && s != "Open") return;
                lock (t) t.Rows.Add(host, p, Svc(p), s, ms, s == "Open" ? "เชื่อมต่อได้ปกติ" : s == "Closed" ? "ถึงเครื่องแล้ว แต่ไม่มีบริการรับที่พอร์ตนี้" : "ไม่มีการตอบกลับ อาจถูก Firewall บล็อกหรือเครื่องปิด");
            });
            t.DefaultView.Sort = "[พอร์ต] ASC";
            return t;
        }

        static void Each<T>(IEnumerable<T> items, Ctx x, Action<T> body)
        {
            ThreadPool.GetMinThreads(out _, out int io); ThreadPool.SetMinThreads(256, Math.Max(io, 64)); // งานรอ network ไม่กิน CPU
            try { Parallel.ForEach(items, new ParallelOptions { MaxDegreeOfParallelism = 64, CancellationToken = x.Ct }, body); }
            catch (AggregateException e) { throw e.InnerExceptions[0]; }
        }

        // ---------- สแกนเครือข่าย ----------
        [DllImport("iphlpapi.dll")] static extern int SendARP(uint dst, uint src, byte[] mac, ref int len);
        static string Mac(IPAddress ip)
        {
            var m = new byte[6]; int len = 6;
            try { return SendARP(BitConverter.ToUInt32(ip.GetAddressBytes(), 0), 0, m, ref len) == 0 && len == 6 ? BitConverter.ToString(m) : ""; } catch { return ""; }
        }
        static bool OnLink(IPAddress ip) => NetworkInterface.GetAllNetworkInterfaces().SelectMany(n => n.GetIPProperties().UnicastAddresses)
            .Any(u => u.Address.AddressFamily == AddressFamily.InterNetwork && u.IPv4Mask != null && U(u.IPv4Mask) != 0 && (U(u.Address) & U(u.IPv4Mask)) == (U(ip) & U(u.IPv4Mask)));

        static readonly int[] Probe = { 445, 5985, 135, 3389, 22, 80, 443, 9100 };

        public static DataTable Scan(List<IPAddress> ips, bool useWmi, Target cred, Ctx x)
        {
            var t = Util.Tab("เลือก:b", "IP", "ชื่อเครื่อง", "ระบบปฏิบัติการ", "ที่มาของ OS", "MAC", "Ping (ms)", "พอร์ตที่เปิด", "_sort:i");
            int done = 0; var gate = new object(); string no = null; bool asked = false;
            // ลองบัญชีที่เครื่องแรกเท่านั้นก่อนใช้กับเครื่องที่เหลือ รหัสผิดจึงไม่ทำให้บัญชีโดเมนถูกล็อก; shortcut: บัญชีที่เครื่องนี้ถามโดเมนเองไม่ได้ ต้องเจอเครื่องที่เปิดพอร์ต 445 จึงตรวจได้, ตรวจผ่าน WMI เมื่อพบเครือข่ายที่ปิด 445 แต่เปิด 135
            void Ask(Target to, bool smb) { lock (gate) { if (no == null && !asked) { no = to.Refused(new List<Target> { to, to }); asked = smb; } if (no != null) throw new UserError(no); } }
            Each(ips, x, ip =>
            {
                var row = ScanHost(ip, useWmi, cred, Ask);
                if (row != null) lock (t) t.Rows.Add(row);
                x.Say($"สแกน {Interlocked.Increment(ref done)}/{ips.Count} · พบ {t.Rows.Count} เครื่อง");
            });
            t.DefaultView.Sort = "_sort ASC";
            return t;
        }

        static string Banner(string ip)
        {
            try { using (var c = Connect(ip, 22, 700, out _)) { if (c == null) return ""; c.ReceiveTimeout = 1500; var b = new byte[255]; return Encoding.ASCII.GetString(b, 0, c.Receive(b)).Trim(); } } catch (SocketException) { return ""; }
        }
        /// <summary>เฉพาะที่ banner ระบุชัด; OpenSSH เปล่า ๆ บอกไม่ได้ว่าเป็น Linux, macOS หรืออุปกรณ์</summary>
        public static string SshOs(string banner)
        {
            foreach (var (k, v) in new[] { ("OpenSSH_for_Windows", "Windows"), ("Ubuntu", "Ubuntu Linux"), ("Raspbian", "Raspberry Pi OS (Linux)"), ("Debian", "Debian Linux"), ("FreeBSD", "FreeBSD"), ("Cisco", "Cisco"), ("dropbear", "Linux ขนาดเล็ก (dropbear)"), ("ROSSSH", "MikroTik RouterOS") }) if (banner.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0) return v;
            return "";
        }

        /// <summary>อ่านเครื่องที่สแกนพบได้ทางไหน: "windows", "linux" หรือว่างถ้าไม่เปิดช่องทางที่ใช้อ่าน</summary>
        public static string Way(bool own, string ports, string os)
        {
            bool Has(int p) => ports.Split(',').Any(i => i.Trim().Split(' ')[0] == p.ToString());
            return own ? "windows" : Has(22) && (os.Contains("Linux") || !Has(135)) ? "linux" : Has(135) ? "windows" : "";
        }
        static object[] ScanHost(IPAddress ip, bool useWmi, Target cred, Action<Target, bool> ask)
        {
            int ttl = 0; long ms = -1;
            try { using (var p = new Ping()) for (int i = 0; i < 2 && ms < 0; i++) { var r = p.Send(ip, 800); if (r.Status == IPStatus.Success) { ms = r.RoundtripTime; ttl = r.Options?.Ttl ?? 0; } } } catch (Exception e) when (e is PingException || e is NotSupportedException || e is InvalidOperationException) { }
            string mac = OnLink(ip) ? Mac(ip) : "";
            var tests = Probe.Select(p => Task.Run(() => (p, TcpTest(ip.ToString(), p, 700).state))).ToArray();
            Task.WaitAll(tests);
            var open = tests.Where(a => a.Result.state == "Open").Select(a => a.Result.p).ToList();
            // เครื่องที่ปิด ping: ตอบ ARP หรือมีพอร์ตที่เปิด/ปฏิเสธ ก็ถือว่ามีเครื่องอยู่
            if (ms < 0 && mac == "" && !tests.Any(a => a.Result.state != "Filtered")) return null;

            string name = "", os = "", how = "";
            try { name = Dns.GetHostEntry(ip).HostName; if (name == ip.ToString()) name = ""; } catch (SocketException) { }
            NtlmInfo n = null;
            if (open.Contains(445)) n = Ntlm.ViaSmb(ip.ToString());
            if (n == null && open.Contains(5985)) n = Ntlm.ViaWinRm(ip.ToString());
            if (n != null)
            {
                if (name == "") name = n.Dns != "" ? n.Dns : n.Name;
                os = Ntlm.OsName(n); how = "เครื่องแจ้งเอง (NTLM build)";
            }
            // SSH บอกชื่อระบบในข้อความทักทาย เช่น SSH-2.0-OpenSSH_9.6p1 Ubuntu-3ubuntu13
            if (os == "" && open.Contains(22) && Banner(ip.ToString()) is var b && b != "") { os = SshOs(b); if (os != "") how = "เครื่องแจ้งเอง (SSH)"; }
            bool self = LocalIPs().Contains(ip); if (self || useWmi && open.Contains(135))
            {
                var t = self ? new Target() : new Target { Host = ip.ToString(), User = cred.User, Pass = cred.Pass }; if (!self) ask(t, open.Contains(445));
                try
                {
                    var o = Wmi.Q(t, "SELECT Caption,BuildNumber,CSName FROM Win32_OperatingSystem")[0];
                    os = $"{Wmi.S(o, "Caption")} {Sys.Release(t)}".Trim() + " (build " + Wmi.S(o, "BuildNumber") + ")"; how = "WMI (แม่นยำ)"; if (name == "") name = Wmi.S(o, "CSName");
                }
                catch (UserError) { }
            }
            if (os == "")
            {
                if (open.Contains(9100)) { os = "เครื่องพิมพ์ (น่าจะ)"; how = "คาดเดาจากพอร์ต 9100"; }
                else if (ttl > 0) { os = ttl <= 64 ? "Linux / macOS / Android / อุปกรณ์" : ttl <= 128 ? "Windows" : "อุปกรณ์เครือข่าย"; how = $"คาดเดาจาก TTL={ttl}"; }
                else { os = "ไม่ทราบ"; how = "ไม่มีข้อมูลพอ"; }
            }
            return new object[] { false, ip.ToString(), name, os, how, mac, ms < 0 ? "ไม่ตอบ" : ms.ToString(), string.Join(", ", open.Select(p => $"{p} {Svc(p)}")), (long)U(ip) };
        }

        // ---------- พอร์ตที่ใช้งาน ----------
        static readonly string[] States = { "", "Closed", "Listen", "SynSent", "SynReceived", "Established", "FinWait1", "FinWait2", "CloseWait", "Closing", "LastAck", "TimeWait", "DeleteTCB" };

        public static string NormIp(string s)
        {
            int i = s.IndexOf('%'); if (i > 0) s = s.Substring(0, i);
            return IPAddress.TryParse(s, out var a) ? (a.IsIPv4MappedToIPv6 ? a.MapToIPv4() : a).ToString() : s;
        }

        static Dictionary<uint, string> Procs(Target t) => Wmi.Q(t, "SELECT ProcessId,Name FROM Win32_Process").GroupBy(o => (uint)Wmi.D(o, "ProcessId")).ToDictionary(g => g.Key, g => Wmi.S(g.First(), "Name"));
        static string Name(Dictionary<uint, string> d, uint pid) => d.TryGetValue(pid, out var s) ? s : "";

        public static List<TcpRow> TcpRows(Target t)
        {
            if (t.Linux) return Lin.Sockets(t).Where(s => !s.udp).Select(s => s.row).ToList();
            var procs = Procs(t); int me = t.IsLocal ? System.Diagnostics.Process.GetCurrentProcess().Id : -1; // การเชื่อมต่อที่โปรแกรมนี้ใช้อ่านเครื่องอื่นไม่ใช่สิ่งที่ผู้ใช้อยากเห็น
            return Wmi.Q(t, "SELECT LocalAddress,LocalPort,RemoteAddress,RemotePort,State,OwningProcess FROM MSFT_NetTCPConnection", "StandardCimv2").Where(o => (int)Wmi.D(o, "OwningProcess") != me).Select(o => new TcpRow
            {
                LocalIP = NormIp(Wmi.S(o, "LocalAddress")), RemoteIP = NormIp(Wmi.S(o, "RemoteAddress")), LocalPort = (int)Wmi.D(o, "LocalPort"), RemotePort = (int)Wmi.D(o, "RemotePort"),
                State = (int)Wmi.D(o, "State"), Proc = Wmi.D(o, "OwningProcess") == 0 ? "" : Name(procs, (uint)Wmi.D(o, "OwningProcess"))
            }).ToList();
        }

        public static DataTable UsedPorts(Target t, Ctx x)
        {
            x.Say("อ่านพอร์ตจาก " + t.Label);
            var r = Util.Tab("โปรโตคอล", "พอร์ต:i", "บริการ", "สถานะ", "IP ฝั่งเครื่องนี้", "ปลายทาง", "โปรแกรม", "PID:i");
            if (t.Linux)
            {
                foreach (var (udp, s, pid) in Lin.Sockets(t)) r.Rows.Add(udp ? "UDP" : "TCP", s.LocalPort, Svc(s.LocalPort), States[s.State], s.LocalIP, s.State == 2 ? "" : s.RemoteIP + " : " + s.RemotePort, s.Proc, pid);
                r.DefaultView.Sort = "[พอร์ต] ASC"; return r;
            }
            var procs = Procs(t);
            foreach (var o in Wmi.Q(t, "SELECT LocalAddress,LocalPort,RemoteAddress,RemotePort,State,OwningProcess FROM MSFT_NetTCPConnection", "StandardCimv2"))
            {
                int st = (int)Wmi.D(o, "State"), p = (int)Wmi.D(o, "LocalPort"); uint pid = (uint)Wmi.D(o, "OwningProcess");
                r.Rows.Add("TCP", p, Svc(p), st < States.Length ? States[st] : "Bound", Wmi.S(o, "LocalAddress"), st == 2 ? "" : Wmi.S(o, "RemoteAddress") + " : " + Wmi.S(o, "RemotePort"), Name(procs, pid), pid);
            }
            foreach (var o in Wmi.Q(t, "SELECT LocalAddress,LocalPort,OwningProcess FROM MSFT_NetUDPEndpoint", "StandardCimv2"))
            {
                int p = (int)Wmi.D(o, "LocalPort"); uint pid = (uint)Wmi.D(o, "OwningProcess");
                r.Rows.Add("UDP", p, Svc(p), "Listen", Wmi.S(o, "LocalAddress"), "", Name(procs, pid), pid);
            }
            r.DefaultView.Sort = "[พอร์ต] ASC";
            return r;
        }

        // ---------- แผนภาพการเชื่อมต่อ ----------
        public static bool IsPrivate(string s)
        {
            if (!IPAddress.TryParse(s, out var a)) return true;
            var b = a.GetAddressBytes();
            if (b.Length == 4) return b[0] == 10 || b[0] == 172 && (b[1] & 0xF0) == 16 || b[0] == 192 && b[1] == 168 || b[0] == 169 && b[1] == 254 || b[0] == 100 && (b[1] & 0xC0) == 64;
            return (b[0] & 0xFE) == 0xFC || b[0] == 0xFE && (b[1] & 0xC0) == 0x80;
        }

        /// <summary>แปลงตาราง TCP ของแต่ละเครื่องเป็นเส้นเชื่อม; เส้นเดียวกันที่เห็นจากสองฝั่งรวมเป็นเส้นเดียว</summary>
        public static List<Conn> BuildMap(Dictionary<string, List<TcpRow>> hosts, bool onlySelected, bool includeInternet)
        {
            var alias = new Dictionary<string, string>(); // IP ทุกใบของเครื่องหนึ่ง → IP ที่ใช้แทนเครื่องนั้น
            foreach (var h in hosts) alias[h.Key] = h.Key;
            bool Skip(string ip) => ip == "" || ip == "0.0.0.0" || ip == "::" || ip == "::1" || ip.StartsWith("127.");
            foreach (var h in hosts) foreach (var r in h.Value) if (!Skip(r.LocalIP) && !alias.ContainsKey(r.LocalIP)) alias[r.LocalIP] = h.Key;
            var seen = new Dictionary<(string, string, int), Conn>();
            foreach (var h in hosts)
            {
                var listen = new HashSet<int>(h.Value.Where(r => r.State == 2).Select(r => r.LocalPort));
                foreach (var g in h.Value.Where(r => r.State > 4 && r.State < 12 && !Skip(r.RemoteIP) && !Skip(r.LocalIP)).GroupBy(r =>
                {
                    string peer = alias.TryGetValue(r.RemoteIP, out var a) ? a : r.RemoteIP;
                    return listen.Contains(r.LocalPort) ? (peer, h.Key, r.LocalPort) : (h.Key, peer, r.RemotePort);
                }))
                {
                    var (s, d, port) = g.Key;
                    if (s == d) continue;
                    var peer = s == h.Key ? d : s;
                    if (onlySelected && !hosts.ContainsKey(peer)) continue;
                    if (!hosts.ContainsKey(peer) && !IsPrivate(peer)) { if (!includeInternet) continue; if (s == h.Key) d = "Internet"; else s = "Internet"; }
                    if (!seen.TryGetValue((s, d, port), out var c)) seen[(s, d, port)] = c = new Conn { Src = s, Dst = d, Port = port };
                    int n = g.Count(); var proc = string.Join(", ", g.Select(r => r.Proc).Where(p => p != "").Distinct());
                    if (peer != h.Key && (s == "Internet" || d == "Internet")) c.Count += n; else c.Count = Math.Max(c.Count, n);
                    if (s == h.Key) c.SrcProc = Join(c.SrcProc, proc); else c.DstProc = Join(c.DstProc, proc);
                }
            }
            return seen.Values.ToList();
        }
        static string Join(string a, string b) => string.Join(", ", (a + ", " + b).Split(new[] { ", " }, StringSplitOptions.RemoveEmptyEntries).Distinct());

        /// <summary>รวมผลหลายรอบ เพื่อจับการเชื่อมต่อสั้น ๆ ที่ภาพนิ่งครั้งเดียวไม่เห็น</summary>
        public static void Merge(List<Conn> into, List<Conn> add)
        {
            foreach (var c in add)
            {
                var o = into.FirstOrDefault(i => i.Src == c.Src && i.Dst == c.Dst && i.Port == c.Port);
                if (o == null) into.Add(c);
                else { o.Count = Math.Max(o.Count, c.Count); o.SrcProc = Join(o.SrcProc, c.SrcProc); o.DstProc = Join(o.DstProc, c.DstProc); }
            }
        }

        // ---------- คำสั่งพื้นฐาน ----------
        [DllImport("kernel32.dll")] static extern int GetOEMCP();
        public static int Command(string exe, string args, Action<string> line, CancellationToken ct)
        {
            var enc = Encoding.GetEncoding(GetOEMCP());
            var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, exe), args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = enc, StandardErrorEncoding = enc };
            using (var p = Process.Start(psi))
            using (ct.Register(() => { try { p.Kill(); } catch { } }))
            {
                p.OutputDataReceived += (s, e) => { if (e.Data != null) line(e.Data); };
                p.ErrorDataReceived += (s, e) => { if (e.Data != null) line(e.Data); };
                p.BeginOutputReadLine(); p.BeginErrorReadLine(); p.WaitForExit();
                ct.ThrowIfCancellationRequested();
                return p.ExitCode;
            }
        }

        public static void Telnet(string host, int port, Action<string> line)
        {
            line($"กำลังเชื่อมต่อ {host}:{port} ...");
            var sw = Stopwatch.StartNew();
            using (var c = Connect(host, port, 5000, out var s))
            {
                line(s == "Open" ? $"✔ เชื่อมต่อได้ใน {sw.ElapsedMilliseconds} ms {Svc(port)}" : s == "Closed" ? "✖ ถูกปฏิเสธ (Connection refused): ถึงเครื่องแล้ว แต่ไม่มีบริการที่พอร์ตนี้" : "✖ ไม่มีการตอบกลับ: เครื่องปิด, เส้นทางไม่ถึง หรือ Firewall บล็อก");
                if (c == null) return;
                c.ReceiveTimeout = 2000; var b = new byte[512]; int n = 0;
                try { n = c.Receive(b); } catch (SocketException) { }
                line(n > 0 ? "ข้อความต้อนรับ: " + Regex.Replace(Encoding.ASCII.GetString(b, 0, n), @"[^\x20-\x7E]+", " ").Trim() : "(บริการนี้ไม่ส่งข้อความต้อนรับ ซึ่งเป็นปกติของ HTTP/RDP/SMB)");
            }
        }
    }

    /// <summary>อ่านชื่อเครื่องและ build ของ Windows จาก NTLM CHALLENGE (MS-NLMP 2.2.1.2) โดยไม่ต้อง login</summary>
    public static class Ntlm
    {
        // NEGOTIATE_MESSAGE: ขอ UNICODE | REQUEST_TARGET | NTLM | EXTENDED_SESSIONSECURITY | TARGET_INFO | VERSION | 128
        static readonly byte[] Type1 = new byte[] { 0x4E, 0x54, 0x4C, 0x4D, 0x53, 0x53, 0x50, 0, 1, 0, 0, 0 }.Concat(BitConverter.GetBytes(0x22880205u)).Concat(new byte[16]).Concat(new byte[] { 10, 0, 0, 0, 0, 0, 0, 15 }).ToArray();

        static byte[] Smb2(ushort cmd, ulong id, byte[] body)
        {
            var m = new MemoryStream(); var w = new BinaryWriter(m);
            w.Write(IPAddress.HostToNetworkOrder(64 + body.Length));
            w.Write(0x424D53FEu); w.Write((ushort)64); w.Write((ushort)0); w.Write(0u); w.Write(cmd); w.Write((ushort)1); w.Write(0u); w.Write(0u); w.Write(id); w.Write(0u); w.Write(0u); w.Write(0ul); w.Write(new byte[16]);
            w.Write(body);
            return m.ToArray();
        }
        static byte[] ReadFrame(Stream s)
        {
            byte[] R(int n) { var b = new byte[n]; for (int i = 0; i < n;) { int k = s.Read(b, i, n - i); if (k <= 0) throw new IOException(); i += k; } return b; }
            var h = R(4); int len = h[1] << 16 | h[2] << 8 | h[3];
            return len <= 65536 ? R(len) : throw new IOException();
        }
        static T Try<T>(string host, int port, Func<NetworkStream, T> f) where T : class
        {
            try { using (var c = Net.Connect(host, port, 1500, out _)) { if (c == null) return null; c.ReceiveTimeout = c.SendTimeout = 3000; return f(new NetworkStream(c)); } }
            catch (Exception e) when (e is IOException || e is SocketException || e is AggregateException || e is FormatException) { return null; }
        }

        public static NtlmInfo ViaSmb(string host, int port = 445) => Try(host, port, s =>
        {
            var neg = new MemoryStream(); var w = new BinaryWriter(neg);
            w.Write((ushort)36); w.Write((ushort)2); w.Write((ushort)1); w.Write((ushort)0); w.Write(0u); w.Write(Guid.NewGuid().ToByteArray()); w.Write(0ul); w.Write((ushort)0x0202); w.Write((ushort)0x0210);
            var b = Smb2(0, 0, neg.ToArray()); s.Write(b, 0, b.Length); ReadFrame(s);
            var ses = new MemoryStream(); w = new BinaryWriter(ses);
            w.Write((ushort)25); w.Write((byte)0); w.Write((byte)1); w.Write(0u); w.Write(0u); w.Write((ushort)88); w.Write((ushort)Type1.Length); w.Write(0ul); w.Write(Type1);
            b = Smb2(1, 1, ses.ToArray()); s.Write(b, 0, b.Length);
            return Parse(ReadFrame(s));
        });

        public static NtlmInfo ViaWinRm(string host) => Try(host, 5985, s =>
        {
            var b = Encoding.ASCII.GetBytes($"POST /wsman HTTP/1.1\r\nHost: {host}\r\nContent-Length: 0\r\nAuthorization: Negotiate {Convert.ToBase64String(Type1)}\r\n\r\n");
            s.Write(b, 0, b.Length);
            var text = ""; var buf = new byte[4096];
            while (!text.Contains("\r\n\r\n") && text.Length < 16384) { int n = s.Read(buf, 0, buf.Length); if (n <= 0) break; text += Encoding.ASCII.GetString(buf, 0, n); }
            var m = Regex.Match(text, @"WWW-Authenticate:\s*Negotiate\s+([A-Za-z0-9+/=]+)", RegexOptions.IgnoreCase);
            return m.Success ? Parse(Convert.FromBase64String(m.Groups[1].Value)) : null;
        });

        public static NtlmInfo Parse(byte[] d)
        {
            int o = -1;
            for (int i = 0; i + 56 <= d.Length; i++) if (d[i] == 'N' && Encoding.ASCII.GetString(d, i, 7) == "NTLMSSP" && BitConverter.ToInt32(d, i + 8) == 2) { o = i; break; }
            if (o < 0) return null;
            var r = new NtlmInfo();
            if ((BitConverter.ToUInt32(d, o + 20) & 0x02000000) != 0) { r.Major = d[o + 48]; r.Minor = d[o + 49]; r.Build = BitConverter.ToUInt16(d, o + 50); }
            long p = o + (long)BitConverter.ToUInt32(d, o + 44), end = Math.Min(d.Length, p + BitConverter.ToUInt16(d, o + 40));
            while (p >= 0 && p + 4 <= end)
            {
                int id = BitConverter.ToUInt16(d, (int)p), len = BitConverter.ToUInt16(d, (int)p + 2);
                if (id == 0 || p + 4 + len > end) break;
                var s = Encoding.Unicode.GetString(d, (int)p + 4, id <= 5 ? len : 0);
                if (id == 1) r.Name = s; else if (id == 2) r.Domain = s; else if (id == 3) r.Dns = s;
                p += 4 + len;
            }
            return r;
        }

        // รุ่นที่อัปด้วย enablement package ยังแจ้ง build ของรุ่นฐานทาง NTLM (26H2 แจ้ง 26100) จึงบอกได้แค่ "ขึ้นไป"
        // build เดียวกันใช้ทั้งรุ่น client และ server จึงบอกได้แค่ "หรือ"; ใช้ WMI ถ้าต้องการชื่อที่แน่นอน
        static readonly Dictionary<int, string> Builds = new Dictionary<int, string> {
            {7600,"Windows 7 หรือ Server 2008 R2"},{7601,"Windows 7 SP1 หรือ Server 2008 R2 SP1"},{9200,"Windows 8 หรือ Server 2012"},{9600,"Windows 8.1 หรือ Server 2012 R2"},
            {10240,"Windows 10 1507"},{10586,"Windows 10 1511"},{14393,"Windows 10 1607 หรือ Server 2016"},{15063,"Windows 10 1703"},{16299,"Windows 10 1709"},{17134,"Windows 10 1803"},{17763,"Windows 10 1809 หรือ Server 2019"},
            {18362,"Windows 10 1903 หรือ 1909"},{18363,"Windows 10 1909"},{19041,"Windows 10 2004 ขึ้นไป"},{19042,"Windows 10 20H2"},{19043,"Windows 10 21H1"},{19044,"Windows 10 21H2"},{19045,"Windows 10 22H2"},{20348,"Windows Server 2022"},
            {22000,"Windows 11 21H2"},{22621,"Windows 11 22H2 หรือ 23H2"},{22631,"Windows 11 23H2"},{25398,"Windows Server version 23H2"},{26100,"Windows 11 24H2 ขึ้นไป หรือ Server 2025"},{26200,"Windows 11 25H2"},{26300,"Windows 11 26H2"},{28000,"Windows 11 26H1"} };
        public static string OsName(NtlmInfo n) => n.Build == 0 ? "Linux/NAS (Samba)" : (Builds.TryGetValue(n.Build, out var s) ? s : $"Windows {n.Major}.{n.Minor}") + $" (build {n.Build})";
    }
}
