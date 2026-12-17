// LiteDesk 长线内存监测（无声窗口 exe，由计划任务每 5 分钟调用一次）。
// 采样正在运行的 LiteDesk.exe 的工作集/私有内存/句柄/GDI/USER/CPU，追加到 %APPDATA%\LiteDesk\memory\samples.csv，
// 并在私有内存或工作集相对基线明显增长时写 alerts.log / alert.txt。
// 编译：csc /codepage:65001 /target:winexe /optimize+ /out:bin\LiteDesk.MemMonitor.exe tools\MemMonitor.cs
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace LiteDesk
{
    internal static class MemMonitor
    {
        [DllImport("user32.dll")] private static extern uint GetGuiResources(IntPtr hProcess, uint flags);

        private const double PrivBaseLimitMb = 12.0;   // 相对基线增长超过 12MB 报警
        private const double WsBaseLimitMb = 20.0;     // 相对基线工作集增长超过 20MB 报警
        private const double PrivAbsLimitMb = 55.0;    // 私有内存绝对值超过 55MB 报警（预期 30~40MB）
        private const double WsAbsLimitMb = 110.0;     // 工作集绝对值超过 110MB 报警

        private static string F(double v) { return v.ToString("0.0", CultureInfo.InvariantCulture); }

        [STAThread]
        private static int Main()
        {
            try
            {
                string dir = Environment.GetEnvironmentVariable("LITEDESK_MEM_DIR");
                if (string.IsNullOrEmpty(dir))
                    dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LiteDesk", "memory");
                Directory.CreateDirectory(dir);
                string csv = Path.Combine(dir, "samples.csv");
                string stateFile = Path.Combine(dir, "state.txt");
                string alertLog = Path.Combine(dir, "alerts.log");
                string alertTxt = Path.Combine(dir, "alert.txt");
                string statusFile = Path.Combine(dir, "status.txt");
                string now = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                string header = "time,pid,uptime_h,ws_mb,priv_mb,paged_mb,peak_ws_mb,handles,gdi,user,threads,cpu_s,state";

                Process[] procs = Process.GetProcessesByName("LiteDesk");
                StringBuilder sb = new StringBuilder();
                if (!File.Exists(csv)) sb.AppendLine(header);
                if (procs.Length == 0)
                {
                    // 没运行时只在状态变化时记一条，避免 CSV 被空行刷满
                    bool wasRunning = false;
                    try { if (File.Exists(statusFile)) wasRunning = File.ReadAllText(statusFile).IndexOf("state=running") >= 0; } catch { }
                    if (wasRunning || !File.Exists(csv))
                        sb.AppendLine(now + ",,,,,,,,,,,notrunning");
                    File.AppendAllText(csv, sb.ToString(), Encoding.UTF8);
                    File.WriteAllText(statusFile, "time=" + now + "\r\nstate=notrunning\r\n", Encoding.UTF8);
                    try { if (File.Exists(alertTxt)) File.Delete(alertTxt); } catch { }
                    return 0;
                }

                // 读取每个 pid 的基线/峰值状态
                Dictionary<int, string[]> states = new Dictionary<int, string[]>();
                if (File.Exists(stateFile))
                {
                    foreach (string ln in File.ReadAllLines(stateFile))
                    {
                        string[] parts = ln.Split('|');
                        if (parts.Length >= 3)
                        {
                            int pid;
                            if (int.TryParse(parts[0], out pid)) states[pid] = parts;
                        }
                    }
                }
                List<string> newStates = new List<string>();
                List<string> alerts = new List<string>();
                long totalCpu = 0, totalHandles = 0; int totalGdi = 0, totalUser = 0, totalThreads = 0;
                double totalWs = 0, totalPriv = 0;
                string lastRow = "";

                for (int i = 0; i < procs.Length; i++)
                {
                    Process p = procs[i];
                    int pid = 0;
                    try
                    {
                        pid = p.Id;
                        double uptime = (DateTime.Now - p.StartTime).TotalHours;
                        if (uptime < 0) uptime = 0;
                        double ws = p.WorkingSet64 / 1048576.0;
                        double priv = p.PrivateMemorySize64 / 1048576.0;
                        double paged = p.PagedMemorySize64 / 1048576.0;
                        double peak = p.PeakWorkingSet64 / 1048576.0;
                        long handles = p.HandleCount;
                        int gdi = (int)GetGuiResources(p.Handle, 0);
                        int user = (int)GetGuiResources(p.Handle, 1);
                        int threads = p.Threads.Count;
                        double cpu = p.TotalProcessorTime.TotalSeconds;

                        totalCpu += (long)cpu; totalHandles += handles; totalGdi += gdi; totalUser += user; totalThreads += threads;
                        totalWs += ws; totalPriv += priv;

                        // state: pid|basePriv|baseWs|firstSeen|maxPriv|maxWs
                        string[] st;
                        if (!states.TryGetValue(pid, out st) || st.Length < 6)
                            st = new string[] { pid.ToString(), "", "", now, F(priv), F(ws) };
                        double basePriv, baseWs, maxPriv, maxWs;
                        if (uptime >= 0.05 && st[1] == "") { st[1] = F(priv); st[2] = F(ws); }
                        bool hasBase = st[1] != "" && st[2] != "";
                        if (!double.TryParse(st[1], NumberStyles.Float, CultureInfo.InvariantCulture, out basePriv)) basePriv = priv;
                        if (!double.TryParse(st[2], NumberStyles.Float, CultureInfo.InvariantCulture, out baseWs)) baseWs = ws;
                        if (!double.TryParse(st[4], NumberStyles.Float, CultureInfo.InvariantCulture, out maxPriv)) maxPriv = 0;
                        if (!double.TryParse(st[5], NumberStyles.Float, CultureInfo.InvariantCulture, out maxWs)) maxWs = 0;
                        if (priv > maxPriv) maxPriv = priv;
                        if (ws > maxWs) maxWs = ws;
                        st[4] = F(maxPriv); st[5] = F(maxWs);
                        newStates.Add(st[0] + "|" + st[1] + "|" + st[2] + "|" + st[3] + "|" + st[4] + "|" + st[5]);

                        string flag = "ok";
                        if (hasBase)
                        {
                            if (priv - basePriv > PrivBaseLimitMb)
                            {
                                flag = "ALERT";
                                alerts.Add(now + " pid=" + pid + " 私有内存较基线增长 " + F(priv - basePriv) + "MB (" + F(basePriv) + " -> " + F(priv) + "MB)");
                            }
                            if (ws - baseWs > WsBaseLimitMb)
                            {
                                flag = "ALERT";
                                alerts.Add(now + " pid=" + pid + " 工作集较基线增长 " + F(ws - baseWs) + "MB (" + F(baseWs) + " -> " + F(ws) + "MB)");
                            }
                        }
                        if (priv > PrivAbsLimitMb)
                        {
                            flag = "ALERT";
                            alerts.Add(now + " pid=" + pid + " 私有内存绝对值 " + F(priv) + "MB 超过 " + F(PrivAbsLimitMb) + "MB");
                        }
                        if (ws > WsAbsLimitMb)
                        {
                            flag = "ALERT";
                            alerts.Add(now + " pid=" + pid + " 工作集绝对值 " + F(ws) + "MB 超过 " + F(WsAbsLimitMb) + "MB");
                        }

                        lastRow = string.Format(CultureInfo.InvariantCulture,
                            "{0},{1},{2:F2},{3:F1},{4:F1},{5:F1},{6:F1},{7},{8},{9},{10},{11:F1},{12}",
                            now, pid, uptime, ws, priv, paged, peak, handles, gdi, user, threads, cpu, flag);
                        sb.AppendLine(lastRow);
                    }
                    catch { }
                }
                File.AppendAllText(csv, sb.ToString(), Encoding.UTF8);
                File.WriteAllText(stateFile, string.Join("\r\n", newStates.ToArray()) + "\r\n", Encoding.UTF8);

                string status = "time=" + now + "\r\nstate=running\r\nprocs=" + procs.Length +
                    "\r\ntotal_ws_mb=" + F(totalWs) + "\r\ntotal_priv_mb=" + F(totalPriv) +
                    "\r\ntotal_gdi=" + totalGdi + "\r\ntotal_user=" + totalUser +
                    "\r\ntotal_handles=" + totalHandles + "\r\ntotal_threads=" + totalThreads +
                    "\r\ntotal_cpu_s=" + totalCpu + "\r\nlast_row=" + lastRow + "\r\n";
                if (alerts.Count > 0)
                {
                    string block = string.Join("\r\n", alerts.ToArray()) + "\r\n";
                    File.AppendAllText(alertLog, block, Encoding.UTF8);
                    File.WriteAllText(alertTxt, now + "\r\n" + block, Encoding.UTF8);
                    status += "alerts=1\r\n";
                }
                else
                {
                    try { if (File.Exists(alertTxt)) File.Delete(alertTxt); } catch { }
                    status += "alerts=0\r\n";
                }
                File.WriteAllText(statusFile, status, Encoding.UTF8);
            }
            catch { }
            return 0;
        }
    }
}
