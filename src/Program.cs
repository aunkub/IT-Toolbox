using System;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows;

namespace ITToolbox
{
    static class Program
    {
        [STAThread]
        static int Main(string[] a)
        {
            // en-US: ปีเป็น ค.ศ. เสมอบน Windows ภาษาไทย และ EventRecord.FormatDescription คืนค่าว่างในบาง culture อื่น
            CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = Thread.CurrentThread.CurrentCulture = Thread.CurrentThread.CurrentUICulture = new CultureInfo("en-US");
            var cmd = a.Length > 0 ? a[0].ToLowerInvariant() : "";
            try
            {
                switch (cmd)
                {
                    case "/job": var r = Jobs.Run(a.Length > 1 ? a[1] : "", a.Length > 2 ? a[2] : "", new Ctx()); Jobs.Save(a[1], r.title, r.tables); return 0;
                    case "/start": case "/work": case "/plan": case "/window": case "/forget": return Remote.Main(cmd, a.Length > 1 ? a[1] : ""); // เครื่องอื่นสั่งมา
                    case "/removetasks": Sched.DeleteAll(); return 0; // ตัวถอนการติดตั้งเรียก
                    case "/selftest": // [ไฟล์ผลลัพธ์.html]
                        var t = SelfTest.Run(new Ctx()); var f = a.Length > 1 ? a[1] : Path.Combine(Jobs.ReportDir, "selftest.html"); Util.SaveHtml(f, "ผลทดสอบ IT Toolbox", ("ผลทดสอบ", t)); return t.Select("[ผล] = 'ไม่สำเร็จ'").Length;
                }
            }
            catch (Exception e)
            {
                try { File.AppendAllText(Path.Combine(Jobs.ReportDir, "error.log"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {string.Join(" ", a)}: {(e is UserError ? e.Message : e.ToString())}\r\n"); } catch { }
                return 1;
            }
            return Ui();
        }
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)] // Server Core ไม่มี WPF: คำสั่งด้านบนต้องไม่โหลดส่วนนี้
        static int Ui()
        {
            var app = new Application();
            app.DispatcherUnhandledException += (o, e) => { e.Handled = true; Dlg.Info("เกิดข้อผิดพลาด", e.Exception.Message + "\n\n" + e.Exception.GetType().Name); };
            return app.Run(new Shell());
        }
    }
}
