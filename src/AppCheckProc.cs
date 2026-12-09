using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace ResourceLens;

/// <summary>
/// The process-management part of `--check` (Phase 2): every proc.* method is called through the same entry point the page
/// uses. Read paths are called for real; actions are called with bad arguments (they must be refused) and on programs this
/// check starts itself, which it ends and cleans up afterwards. Nothing here is aimed at a program of the user's.
/// </summary>
internal static class AppCheckProc
{
    static JsonElement Parse(string s) => JsonDocument.Parse(s).RootElement;

    public static void Run(Func<string, string, string> call, Action<string, string, string> expect, StringBuilder sb)
    {
        string dir = Path.Combine(Path.GetTempPath(), "rl-proc-check-" + Environment.ProcessId);
        Directory.CreateDirectory(dir);
        var children = new List<Process>();
        try
        {
            string self = $"\"pid\":{Environment.ProcessId},\"started\":{ProcNative.SelfCreatedMs}";

            // ---- read paths
            string users = call("proc.users", "{}");
            expect("proc.users names this app's owner", users, "\"mine\":true");
            expect("proc.users lists the never-suspended names", users, "\"explorer\"");
            expect("proc.suspended is empty at rest", call("proc.suspended", "{}"), "\"items\":[]");
            expect("proc.policy lists the window actions", call("proc.policy", "{}"), "\"untopmost\"");

            // ---- refusals (arguments that must not reach an action)
            expect("proc.suspend needs a start time", call("proc.suspend", "{\"pid\":1234}"), "\"error\":\"invalid\"");
            expect("proc.suspend refuses ResourceLens itself", call("proc.suspend", "{" + self + "}"), "\"error\":\"self\"");
            expect("proc.suspend refuses a changed start time", call("proc.suspend", $"{{\"pid\":{Environment.ProcessId},\"started\":{ProcNative.SelfCreatedMs + 1}}}"), "\"error\":\"changed\"");
            expect("proc.suspend refuses a system PID", call("proc.suspend", "{\"pid\":4,\"started\":1}"), "\"error\":\"invalid\"");
            expect("proc.resume of what was not suspended", call("proc.resume", "{" + self + "}"), "\"error\":\"not-suspended\"");
            expect("proc.bulk refuses an unknown action", call("proc.bulk", "{\"action\":\"explode\",\"items\":[]}"), "\"error\":\"invalid\"");
            expect("proc.bulk refuses 'realtime'", call("proc.bulk", "{\"action\":\"priority\",\"level\":\"realtime\",\"items\":[{" + self + "}]}"), "\"error\":\"invalid\"");
            expect("proc.bulk end refuses ResourceLens", call("proc.bulk", "{\"action\":\"end\",\"items\":[{" + self + "}]}"), "\"error\":\"self\"");
            expect("proc.windows refuses ResourceLens", call("proc.windows", "{" + self + "}"), "\"error\":\"self\"");
            expect("proc.window refuses an unknown action", call("proc.window", "{" + self + ",\"hwnd\":65538,\"action\":\"explode\"}"), "\"error\":\"invalid\"");
            expect("proc.window refuses ResourceLens's windows", call("proc.window", "{" + self + ",\"hwnd\":65538,\"action\":\"close\"}"), "\"error\":\"self\"");
            expect("proc.lockers refuses a relative path", call("proc.lockers", "{\"path\":\"a.txt\"}"), "\"error\":\"invalid\"");
            expect("proc.lockers refuses a folder", call("proc.lockers", "{\"path\":" + JsonSerializer.Serialize(dir) + "}"), "\"error\":\"directory\"");
            expect("proc.lockers reports a missing file", call("proc.lockers", "{\"path\":" + JsonSerializer.Serialize(Path.Combine(dir, "none.txt")) + "}"), "\"error\":\"no-file\"");
            expect("proc.restartExplorer asks for the confirmation", call("proc.restartExplorer", "{}"), "\"error\":\"not-confirmed\"");

            // a program of another user (or the system) is refused, and left as it was
            string foreignPid = "";
            try
            {
                foreach (var e in Parse(users).GetProperty("users").EnumerateArray())
                {
                    if (e.GetProperty("mine").GetBoolean() || e.GetProperty("pid").GetUInt32() <= 4) continue;
                    foreignPid = $"\"pid\":{e.GetProperty("pid").GetUInt32()},\"started\":{e.GetProperty("started").GetInt64()}";
                    break;
                }
            }
            catch (Exception ex) { sb.AppendLine("check foreign process lookup: FAIL " + ex.Message); }
            if (foreignPid.Length > 0)
            {
                string r = call("proc.suspend", "{" + foreignPid + "}");
                sb.AppendLine(r.Contains("\"ok\":false") && r.Contains("\"error\":\"") ? "check another user's program is refused: ok" : "check another user's program is refused: FAIL " + r);
                expect("nothing was suspended by that", call("proc.suspended", "{}"), "\"items\":[]");
            }

            // ---- a program of our own, with a window and a file it holds open
            string lockFile = Path.Combine(dir, "locked.txt");
            File.WriteAllText(lockFile, "x");
            var child = ProcTestChild.WindowAndLock(lockFile); children.Add(child);
            var (cpid, cstart) = ProcTestChild.Id(child);
            string cid = $"\"pid\":{cpid},\"started\":{cstart}";
            string lockers = "";
            JsonElement? holder = null;
            for (int i = 0; i < 80 && holder is null; i++)
            {
                lockers = call("proc.lockers", "{\"path\":" + JsonSerializer.Serialize(lockFile) + "}");
                try
                {
                    foreach (var l in Parse(lockers).GetProperty("lockers").EnumerateArray())
                        if (l.GetProperty("pid").GetUInt32() == cpid) holder = l.Clone();
                }
                catch { }
                if (holder is null) Thread.Sleep(250);
            }
            sb.AppendLine(holder is { } hl && hl.GetProperty("canEnd").GetBoolean() && hl.GetProperty("started").GetInt64() == cstart
                ? "check proc.lockers lists the program holding the file, with its start time: ok"
                : "check proc.lockers lists the program holding the file: FAIL " + lockers);

            // its window
            long hwnd = 0;
            for (int i = 0; i < 80 && hwnd == 0; i++)
            {
                try
                {
                    foreach (var w in Parse(call("proc.windows", "{" + cid + "}")).GetProperty("windows").EnumerateArray())
                        if (w.GetProperty("title").GetString() == "RLTEST window") hwnd = w.GetProperty("hwnd").GetInt64();
                }
                catch { }
                if (hwnd == 0) Thread.Sleep(250);
            }
            sb.AppendLine(hwnd != 0 ? "check proc.windows lists the window of that program: ok" : "check proc.windows lists the window of that program: FAIL");
            if (hwnd != 0)
            {
                var h = new IntPtr(hwnd);
                bool Became(Func<bool> cond) { for (int i = 0; i < 20; i++) { if (cond()) return true; Thread.Sleep(150); } return false; }
                string W(string action) => call("proc.window", "{" + cid + ",\"hwnd\":" + hwnd + ",\"action\":\"" + action + "\"}");

                expect("window minimize answers ok", W("minimize"), "\"ok\":true");
                sb.AppendLine(Became(() => ProcNative.IsIconic(h)) ? "check window minimized: ok" : "check window minimized: FAIL");
                expect("window restore answers ok", W("restore"), "\"ok\":true");
                sb.AppendLine(Became(() => !ProcNative.IsIconic(h)) ? "check window restored: ok" : "check window restored: FAIL");
                expect("window maximize answers ok", W("maximize"), "\"ok\":true");
                sb.AppendLine(Became(() => ProcNative.IsZoomed(h)) ? "check window maximized: ok" : "check window maximized: FAIL");
                W("restore");
                expect("window always-on-top answers ok", W("topmost"), "\"ok\":true");
                sb.AppendLine(Became(() => (ProcNative.GetWindowLongPtr(h, ProcNative.GWL_EXSTYLE) & ProcNative.WS_EX_TOPMOST) != 0) ? "check window always on top: ok" : "check window always on top: FAIL");
                expect("window not-on-top answers ok", W("untopmost"), "\"ok\":true");
                sb.AppendLine(Became(() => (ProcNative.GetWindowLongPtr(h, ProcNative.GWL_EXSTYLE) & ProcNative.WS_EX_TOPMOST) == 0) ? "check window no longer on top: ok" : "check window no longer on top: FAIL");
                expect("window show answers ok", W("show"), "\"ok\":true");

                // a handle that belongs to another program is refused, whoever's it is
                var shell = ProcNative.GetShellWindow();
                if (shell != IntPtr.Zero)
                    expect("a window of another program is refused for this PID",
                        call("proc.window", "{" + cid + ",\"hwnd\":" + shell.ToInt64() + ",\"action\":\"show\"}"), "\"error\":\"window-mismatch\"");
                expect("a window handle that does not exist", call("proc.window", "{" + cid + ",\"hwnd\":2147483646,\"action\":\"show\"}"), "\"error\":\"window-gone\"");
            }

            // bulk priority, suspend, resume on it
            expect("proc.bulk priority", call("proc.bulk", "{\"action\":\"priority\",\"level\":\"below\",\"items\":[{" + cid + "}]}"), "\"done\":1");
            child.Refresh();
            sb.AppendLine(child.PriorityClass == ProcessPriorityClass.BelowNormal ? "check priority changed by proc.bulk: ok" : "check priority changed by proc.bulk: FAIL " + child.PriorityClass);
            expect("proc.suspend", call("proc.suspend", "{" + cid + "}"), "\"ok\":true");
            expect("proc.suspended lists it", call("proc.suspended", "{}"), $"\"pid\":{cpid}");
            sb.AppendLine(ProcTestChild.MinSuspendCount(cpid) >= 1 ? "check every thread is suspended: ok" : "check every thread is suspended: FAIL");
            expect("proc.resume", call("proc.resume", "{" + cid + "}"), "\"ok\":true");
            sb.AppendLine(ProcTestChild.MinSuspendCount(cpid) == 0 ? "check no thread is held after resume: ok" : "check no thread is held after resume: FAIL");

            // the window is asked to close (WM_CLOSE), not killed: the program ends by itself
            if (hwnd != 0)
            {
                expect("window close answers ok", call("proc.window", "{" + cid + ",\"hwnd\":" + hwnd + ",\"action\":\"close\"}"), "\"ok\":true");
                sb.AppendLine(child.WaitForExit(8000) ? "check closing the window ended its program: ok" : "check closing the window ended its program: FAIL still running");
            }

            // end the holder of a file through the list Restart Manager gave (a second program)
            File.WriteAllText(Path.Combine(dir, "locked2.txt"), "x");
            var second = ProcTestChild.WindowAndLock(Path.Combine(dir, "locked2.txt")); children.Add(second);
            var (spid, sstart) = ProcTestChild.Id(second);
            string lockers2 = "";
            bool found = false;
            for (int i = 0; i < 80 && !found; i++)
            {
                lockers2 = call("proc.lockers", "{\"path\":" + JsonSerializer.Serialize(Path.Combine(dir, "locked2.txt")) + "}");
                found = lockers2.Contains($"\"pid\":{spid}");
                if (!found) Thread.Sleep(250);
            }
            sb.AppendLine(found ? "check lockers (second program): ok" : "check lockers (second program): FAIL " + lockers2);
            if (found)
            {
                expect("proc.bulk end on the program holding the file", call("proc.bulk", "{\"action\":\"end\",\"items\":[{\"pid\":" + spid + ",\"started\":" + sstart + "}]}"), "\"done\":1");
                sb.AppendLine(second.WaitForExit(5000) ? "check the holder was ended: ok" : "check the holder was ended: FAIL still running");
                expect("a file nobody holds has no holder", call("proc.lockers", "{\"path\":" + JsonSerializer.Serialize(Path.Combine(dir, "locked2.txt")) + "}"), "\"lockers\":[]");
            }
            expect("nothing is left suspended", call("proc.suspended", "{}"), "\"items\":[]");
        }
        catch (Exception ex) { sb.AppendLine("check process management: FAIL " + ex); }
        finally
        {
            ProcSuspend.ResumeAll();
            foreach (var p in children) ProcTestChild.Kill(p);
            try { Directory.Delete(dir, true); } catch { }
        }
    }
}
