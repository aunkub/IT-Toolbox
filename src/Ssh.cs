using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using Renci.SshNet;
using Renci.SshNet.Common;

namespace ITToolbox
{
    /// <summary>รันคำสั่งบน Linux ผ่าน SSH: จำลายนิ้วมือเครื่อง ใช้ sudo เมื่อทำได้ และใช้การเชื่อมต่อเดิมซ้ำ</summary>
    public static class Ssh
    {
        class Session { public SshClient C; public Target T; public string Sudo = "none"; public readonly object Gate = new object(); }
        static readonly Dictionary<string, Session> All = new Dictionary<string, Session>();

        /// <summary>ถามผู้ใช้เมื่อเจอเครื่องครั้งแรก (ชื่อเครื่อง, ลายนิ้วมือ); ไม่ได้ตั้งไว้ = ไม่เชื่อมต่อ</summary>
        public static Func<string, string, bool> Confirm;
        static string KnownFile => Path.Combine(Util.DataDir("Ssh"), "known_hosts.txt");
        static string Q(string s) => "'" + s.Replace("'", "'\\''") + "'";
        /// <summary>ใส่ค่าลงใน script อย่างปลอดภัย</summary>
        public static string Arg(string s) => Q(s);

        static Session Open(Target t)
        {
            if (t.Host == "") throw new UserError("ใส่ IP หรือชื่อเครื่อง Linux ในช่องเครื่องเป้าหมาย");
            if (t.User == "") throw new UserError("ใส่ชื่อผู้ใช้ของเครื่อง Linux");
            Session s; var key = $"{t.User}@{t.Host}\n{t.Pass}";
            lock (All) if (!All.TryGetValue(key, out s)) All[key] = s = new Session { T = t };
            lock (s.Gate)
            {
                if (s.C != null && s.C.IsConnected) return s;
                s.C?.Dispose(); s.C = null;
                var c = Connect(t);
                try
                {
                    // ถ้า sudo ไม่ถามรหัส (NOPASSWD) cat จะได้รหัสผ่านกลับมา: ครั้งต่อไปจึงต้องไม่ส่งรหัสไป
                    if (Exec(c, "id -u", null, CancellationToken.None, 30).text.Trim() == "0") s.Sudo = "root";
                    else if (t.Pass == "") s.Sudo = Exec(c, "sudo -n true", null, CancellationToken.None, 30).code == 0 ? "free" : "none";
                    else { var (code, o, _) = Exec(c, "sudo -k -S -p '' cat", t.Pass, CancellationToken.None, 30); s.Sudo = code != 0 ? "none" : o.Trim() == "" ? "pass" : "free"; }
                    s.C = c; return s;
                }
                catch { c.Dispose(); throw; }
            }
        }

        /// <summary>ปิดการเชื่อมต่อที่เก็บไว้ (เช่น หลังเครื่องรีสตาร์ต)</summary>
        public static void Forget(Target t) { Session s; lock (All) { if (!All.TryGetValue($"{t.User}@{t.Host}\n{t.Pass}", out s)) return; All.Remove($"{t.User}@{t.Host}\n{t.Pass}"); } s.C?.Dispose(); }
        /// <summary>บัญชีที่เชื่อมต่อเครื่องนี้สำเร็จแล้ว: แผนภาพใช้เพื่อรวมเครื่อง Windows และ Linux ไว้ด้วยกัน</summary>
        public static Target Known(string host) { lock (All) return All.Values.Where(s => s.C != null && s.T.Name == host).Select(s => s.T).LastOrDefault(); }

        static SshClient Connect(Target t)
        {
            var info = Info(t); int port = info.Port; string id = $"{info.Host}:{port}";
            for (int round = 0; ; round++)
            {
                var file = KnownFile; string known = Trusted(id), seen = null;
                var c = new SshClient(round == 0 ? info : Info(t)) { KeepAliveInterval = TimeSpan.FromSeconds(30) };
                c.HostKeyReceived += (o, e) => { seen = "SHA256:" + e.FingerPrintSHA256; e.CanTrust = seen == known; };
                try { c.Connect(); return c; }
                catch (Exception e)
                {
                    c.Dispose();
                    if (seen != null && known != null && seen != known) throw new UserError($"หยุดเชื่อมต่อ: ลายนิ้วมือของ {id} เปลี่ยนไปจากเดิม\nอาจลงเครื่องใหม่ หรือมีเครื่องอื่นปลอมตัวอยู่\n\nเดิม: {known}\nตอนนี้: {seen}\n\nถ้าแน่ใจว่าลงเครื่องใหม่ ให้ลบบรรทัด {id} ในไฟล์\n{file}");
                    if (seen != null && known == null && round == 0)
                    {
                        if (Confirm == null || !Confirm(id, seen)) throw new OperationCanceledException();
                        lock (All) File.AppendAllText(file, id + " " + seen + Environment.NewLine); continue; // หลายเครื่องต่อพร้อมกันได้
                    }
                    if (e is SshAuthenticationException) throw new UserError($"{id} ไม่รับชื่อผู้ใช้หรือรหัสผ่านนี้" + (t.Pass == "" ? "\nไม่ได้ใส่รหัสผ่าน จึงลองใช้ SSH key ใน " + KeyDir : ""));
                    if (e is SocketException || e is SshOperationTimeoutException || e is SshConnectionException) { string say = $"ติดต่อ SSH ของ {id} ไม่ได้: {e.Message}\nตรวจว่าเครื่องเปิดอยู่ มี openssh-server และ Firewall เปิดพอร์ต {port}"; throw e.Message.IndexOf("auth", StringComparison.OrdinalIgnoreCase) < 0 ? new Offline(say) : new UserError(say); } // เซิร์ฟเวอร์ตัดสายเพราะลองรหัสเกินครั้ง: ห้ามลองซ้ำเอง
                    throw;
                }
            }
        }
        static ConnectionInfo Info(Target t) { var p = t.Host.Split(':'); return new ConnectionInfo(p.Length == 2 ? p[0] : t.Host, p.Length == 2 && int.TryParse(p[1], out var n) ? n : 22, t.User, Auth(t)) { Timeout = TimeSpan.FromSeconds(12) }; }
        static string Trusted(string id) => (File.Exists(KnownFile) ? File.ReadAllLines(KnownFile) : new string[0]).Select(l => l.Split(' ')).Where(l => l.Length == 2 && l[0] == id).Select(l => l[1]).LastOrDefault();

        /// <summary>ส่งไฟล์ผ่าน SFTP ด้วยสิทธิ์ของผู้ใช้ที่ล็อกอิน (ไม่ใช่ root)</summary>
        public static void Upload(Target t, IEnumerable<(string from, string to)> files, Ctx x, Action<long> sent)
        {
            Open(t); var info = Info(t); string known = Trusted($"{info.Host}:{info.Port}"); // Open ให้ผู้ใช้ยืนยันลายนิ้วมือไว้แล้ว
            using (var c = new SftpClient(info) { KeepAliveInterval = TimeSpan.FromSeconds(30), OperationTimeout = TimeSpan.FromSeconds(60) })
            {
                c.HostKeyReceived += (o, e) => e.CanTrust = "SHA256:" + e.FingerPrintSHA256 == known;
                try { c.Connect(); foreach (var (from, to) in files) using (var s = new Watched(from, x, n => sent?.Invoke(n))) c.UploadFile(s, to, true); }
                catch (Exception e) when (e is SshException || e is SocketException) { throw new UserError($"ส่งไฟล์ผ่าน SFTP ไป {t.Host} ไม่ได้: {e.Message}\nตรวจว่าเปิด Subsystem sftp ใน /etc/ssh/sshd_config และพื้นที่ /var/tmp ไม่เต็ม"); }
                catch (IOException e) { throw new UserError("อ่านไฟล์ต้นทางไม่ได้: " + e.Message); }
            }
        }
        static string KeyDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ssh");
        static AuthenticationMethod[] Auth(Target t)
        {
            if (t.Pass == "")
            {
                var keys = new List<IPrivateKeySource>();
                foreach (var f in new[] { "id_ed25519", "id_ecdsa", "id_rsa" }.Select(k => Path.Combine(KeyDir, k)).Where(File.Exists)) try { keys.Add(new PrivateKeyFile(f)); } catch (SshException) { } // key ที่ตั้งรหัสไว้ใช้ไม่ได้
                if (keys.Count == 0) throw new UserError("ใส่รหัสผ่าน หรือวาง SSH key (id_ed25519, id_ecdsa, id_rsa แบบไม่มีรหัส) ไว้ใน " + KeyDir);
                return new AuthenticationMethod[] { new PrivateKeyAuthenticationMethod(t.User, keys.ToArray()) };
            }
            var ask = new KeyboardInteractiveAuthenticationMethod(t.User); ask.AuthenticationPrompt += (o, e) => { foreach (var q in e.Prompts) q.Response = t.Pass; };
            return new AuthenticationMethod[] { new PasswordAuthenticationMethod(t.User, t.Pass), ask };
        }

        static (int code, string text, string err) Exec(SshClient c, string cmd, string input, CancellationToken ct, int seconds)
        {
            using (var k = c.CreateCommand(cmd, new UTF8Encoding(false)))
            {
                k.CommandTimeout = TimeSpan.FromSeconds(seconds); var run = k.ExecuteAsync(ct);
                if (input != null) using (var i = k.CreateInputStream()) { var b = new UTF8Encoding(false).GetBytes(input + "\n"); i.Write(b, 0, b.Length); }
                run.GetAwaiter().GetResult(); return (k.ExitStatus ?? -1, k.Result, k.Error);
            }
        }

        /// <summary>true = คำสั่งได้สิทธิ์ root</summary>
        public static bool IsRoot(Target t) => Open(t).Sudo != "none";

        /// <summary>รัน script ด้วย sh (สิทธิ์ root ถ้าทำได้) คืนข้อความที่ได้; seconds = เวลาสูงสุด</summary>
        public static string Run(Target t, string script, Ctx x = null, int seconds = 60, bool needRoot = false)
        {
            var s = Open(t); if (needRoot && s.Sudo == "none") throw new UserError($"ผู้ใช้ {t.User} ไม่มีสิทธิ์ sudo บน {t.Host}");
            var sh = "env LC_ALL=C.UTF-8 PATH=/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin ITTB_SSH=\"$SSH_CONNECTION\" sh -c " + Q(script.Replace("\r", ""));
            // -k ไม่ใช้สิทธิ์ที่จำไว้: sudo จึงอ่านรหัสผ่านเสมอ รหัสผ่านไม่หลุดไปเป็น input ของคำสั่ง
            var cmd = s.Sudo == "root" || s.Sudo == "none" ? sh : s.Sudo == "free" ? "sudo -n " + sh : "sudo -k -S -p '' " + sh;
            try
            {
                var (code, o, e) = Exec(s.C, cmd, s.Sudo == "pass" ? t.Pass : null, x?.Ct ?? CancellationToken.None, seconds);
                if (code != 0 && o.Trim() == "") throw new UserError($"คำสั่งบน {t.Host} ไม่สำเร็จ (รหัส {code}): {e.Trim()}");
                return o;
            }
            catch (SshOperationTimeoutException) { throw new Offline($"{t.Host} ใช้เวลาเกิน {seconds} วินาที"); }
            catch (SshException e) { throw new Offline($"การเชื่อมต่อ SSH กับ {t.Host} ขาด: {e.Message}"); }
        }
    }
}
