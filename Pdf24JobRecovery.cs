using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace BCCPlugIn
{
    // Older PDF24 clients can ignore a newly set AutoSave handler. Recover only a
    // verified spool file for this exact job. Never stop the client or resubmit a sheet.
    internal static class Pdf24JobRecovery
    {
        internal static bool TrySave(string target, DateTime submitted, Action refresh)
        {
            var assistants = Process.GetProcessesByName("pdf24-Assistant");
            try
            {
                bool shared = false;
                string copy = Path.ChangeExtension(target, ".ps");
                foreach (var assistant in assistants)
                {
                    string source = Identify(assistant, target, submitted, out bool existing);
                    shared |= existing;
                    if (source == null || !CopyJob(source, copy, false)) continue;
                    SaveCopy(copy, target, refresh);
                    CloseJob(assistant, source, submitted, refresh);
                    return true;
                }

                // An already open Assistant may receive another job in the same
                // process. It belongs to the user. Never close or edit that window.
                if (shared && (DateTime.UtcNow - submitted).TotalSeconds >= 2 && !File.Exists(target))
                {
                    foreach (var temp in TempFolders().Where(t => !string.IsNullOrWhiteSpace(t)).Distinct(StringComparer.OrdinalIgnoreCase))
                    {
                        string spool = Path.Combine(temp, "PDF24");
                        if (!Directory.Exists(spool)) continue;
                        foreach (var file in new DirectoryInfo(spool).EnumerateFiles("*.ps"))
                        {
                            if (file.CreationTimeUtc < submitted.AddSeconds(-1) ||
                                file.LastWriteTimeUtc > DateTime.UtcNow.AddMilliseconds(-500) ||
                                (file.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                            if (!CopyJob(file.FullName, copy, true)) continue;
                            SaveCopy(copy, target, refresh);
                            return true;
                        }
                    }
                }
                return false;
            }
            finally
            {
                foreach (var assistant in assistants) assistant.Dispose();
            }
        }

        private static void SaveCopy(string copy, string target, Action refresh)
        {
            // Let a late normal autosave finish without overwriting its output.
            string staged = Path.ChangeExtension(copy, ".converted.pdf");
            refresh();
            ConvertJob(copy, staged, refresh);
            var timer = Stopwatch.StartNew();
            while (!GostPdfBatch.IsCompletePdf(staged))
            {
                if (timer.Elapsed.TotalSeconds >= 5)
                    throw new InvalidDataException("PDF24 DocTool вернул неполный PDF.");
                Thread.Sleep(100);
                refresh();
            }
            try { File.Move(staged, target); }
            catch (IOException) when (GostPdfBatch.IsCompletePdf(target)) { File.Delete(staged); }
            File.Delete(copy);
        }

        private static string Identify(Process assistant, string target, DateTime submitted, out bool existing)
        {
            existing = false;
            try
            {
                using (var current = Process.GetCurrentProcess())
                    if (assistant.SessionId != current.SessionId) return null;
                if (!Same(assistant.MainModule.FileName, GostPdfBatch.ToolPath("pdf24-Assistant.exe")))
                    return null;

                using (var process = new ManagementObject("Win32_Process.Handle='" + assistant.Id + "'"))
                {
                    bool older = assistant.StartTime.ToUniversalTime() < submitted;
                    if (older && (DateTime.UtcNow - submitted).TotalSeconds < 2) return null;
                    using (var owner = process.InvokeMethod("GetOwnerSid", null, null))
                    using (var user = WindowsIdentity.GetCurrent())
                        if (owner == null || !Same(owner["Sid"] as string, user.User?.Value)) return null;
                    if (assistant.HasExited) return null;
                    existing = older;
                    return existing ? null : MatchJob(process["CommandLine"] as string, target);
                }
            }
            // A process can exit or belong to another user. Never infer ownership from its title.
            catch (ManagementException) { return null; }
            catch (COMException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (Win32Exception) { return null; }
            catch (InvalidOperationException) { return null; }
            catch (ArgumentException) { return null; }
        }

        private static bool Same(string a, string b) =>
            string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern IntPtr CommandLineToArgvW(string command, out int count);

        [DllImport("kernel32.dll")]
        private static extern IntPtr LocalFree(IntPtr handle);

        // Fail closed on unknown switches, multiple documents or an unrelated queue.
        internal static string MatchJob(string command, string target)
        {
            if (string.IsNullOrWhiteSpace(command)) return null;
            var args = CommandLineToArgvW(command, out int count);
            if (args == IntPtr.Zero) return null;
            try
            {
                if (count != 11) return null;
                string Arg(int i) => Marshal.PtrToStringUni(Marshal.ReadIntPtr(args, i * IntPtr.Size));
                if (!Same(Arg(0), GostPdfBatch.ToolPath("pdf24-Assistant.exe")) ||
                    !Same(Arg(1), "-deleteFile") ||
                    !Same(Arg(2), "-dir") || !Same(Arg(3), Path.GetDirectoryName(target)) ||
                    !Same(Arg(4), "-name") || !Same(Arg(5), Path.GetFileNameWithoutExtension(target)) ||
                    !Same(Arg(6), "-serviceName") || !Same(Arg(7), "PDF") ||
                    !Same(Arg(8), "-owner") || !Same(Arg(9), Environment.UserName)) return null;
                var source = Arg(10);
                if (source.Length < 4 || source[1] != ':' || source[2] != '\\' ||
                    !Same(Path.GetExtension(source), ".ps") ||
                    !Same(Path.GetFileName(Path.GetDirectoryName(source)), "PDF24")) return null;
                return source;
            }
            finally { LocalFree(args); }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint GetFinalPathNameByHandle(SafeFileHandle file, StringBuilder path, uint length, uint flags);

        private static bool IsSpoolFile(FileStream input)
        {
            // The client may pass an 8.3 path. Resolve the open handle, including
            // any reparse points, before reading the file.
            var path = new StringBuilder(1024);
            uint length = GetFinalPathNameByHandle(input.SafeFileHandle, path, (uint)path.Capacity, 0);
            if (length == 0 || length >= path.Capacity) return false;
            var full = path.ToString();
            if (full.StartsWith(@"\\?\", StringComparison.Ordinal)) full = full.Substring(4);
            if (!Same(Path.GetExtension(full), ".ps")) return false;
            var directory = Path.GetDirectoryName(full);
            return TempFolders().Any(temp =>
                !string.IsNullOrWhiteSpace(temp) && Same(directory, Path.Combine(temp, "PDF24")));
        }

        private static string[] TempFolders() => new[] {
            Path.GetTempPath(),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp"),
            Environment.GetEnvironmentVariable("TEMP", EnvironmentVariableTarget.User),
            Environment.GetEnvironmentVariable("TMP", EnvironmentVariableTarget.User)
        };

        private static bool CopyJob(string source, string copy, bool shared)
        {
            // The spool title can be truncated after 127 characters. The unique
            // directory is also present in the title before the page number.
            string token = Path.GetFileName(Path.GetDirectoryName(copy));
            FileStream input;
            try { input = File.Open(source, FileMode.Open, FileAccess.Read, FileShare.Read); }
            catch (IOException) { return false; } // The print processor may still be writing.
            catch (UnauthorizedAccessException) when (shared) { return false; }
            using (input)
            {
                if (!IsSpoolFile(input)) return false;
                var header = new byte[512];
                var text = Encoding.ASCII.GetString(header, 0, input.Read(header, 0, header.Length));
                var lines = text.Split('\n');
                var title = lines.Length > 1 ? lines[1].TrimEnd('\r') : "";
                if (shared)
                {
                    // The reused process has no command line for this page.
                    // Require the exact unique folder AND complete filename in %%Title.
                    var suffix = "\\" + token + "\\" + Path.GetFileNameWithoutExtension(copy) + ".pdf";
                    if (!title.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) return false;
                    input.Seek(-Math.Min(512L, input.Length), SeekOrigin.End);
                    string trailer = Encoding.ASCII.GetString(header, 0, input.Read(header, 0, header.Length));
                    if (!trailer.Contains("%%EOF")) return false;
                }
                if (!text.StartsWith("%!PS-Adobe-", StringComparison.Ordinal) ||
                    !title.StartsWith("%%Title:", StringComparison.Ordinal) ||
                    title.IndexOf(token, StringComparison.OrdinalIgnoreCase) < 0 ||
                    (title.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) &&
                     !title.EndsWith(Path.GetFileNameWithoutExtension(copy) + ".pdf", StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidDataException("Не удалось подтвердить имя задания PDF24.");
                input.Position = 0;
                using (var output = new FileStream(copy, FileMode.CreateNew, FileAccess.Write))
                    input.CopyTo(output);
            }
            return true;
        }

        private static void ConvertJob(string source, string target, Action refresh)
        {
            var exe = GostPdfBatch.ToolPath("pdf24-DocTool.exe");
            if (!File.Exists(exe)) throw new FileNotFoundException("В PDF24 Creator отсутствует DocTool.", exe);
            var start = new ProcessStartInfo(exe,
                $"-applyProfile -profile default/best -silent -outputFile \"{target}\" \"{source}\"")
            {
                WorkingDirectory = Path.GetDirectoryName(source),
                UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden
            };
            using (var converter = Process.Start(start))
            {
                try
                {
                    var timer = Stopwatch.StartNew();
                    while (!converter.WaitForExit(150))
                    {
                        refresh();
                        if (timer.Elapsed.TotalMinutes >= 2)
                            throw new TimeoutException("PDF24 DocTool не завершил сохранение за 2 минуты.");
                    }
                    if (converter.ExitCode != 0)
                        throw new InvalidOperationException($"Ошибка сохранения PDF24 DocTool ({converter.ExitCode}).");
                }
                finally
                {
                    // Only our private converter, never the PDF24 client or service.
                    if (!converter.HasExited)
                    {
                        try { converter.Kill(); }
                        catch (InvalidOperationException) { } // Exited between the two calls.
                        converter.WaitForExit(5000);
                    }
                }
            }
        }

        private static void CloseJob(Process assistant, string source, DateTime submitted, Action refresh)
        {
            var timer = Stopwatch.StartNew();
            bool sent = false;
            while (!assistant.HasExited && timer.Elapsed.TotalSeconds < 5)
            {
                assistant.Refresh();
                if (!sent && !assistant.HasExited)
                {
                    // A second job may have joined this window during conversion.
                    // If ownership is now ambiguous, leave the Assistant open.
                    try
                    {
                        var spool = new DirectoryInfo(Path.GetDirectoryName(source));
                        if (spool.EnumerateFiles("*.ps").Any(p => !Same(p.Name, Path.GetFileName(source)) &&
                            p.CreationTimeUtc >= submitted.AddSeconds(-1))) return;
                        sent = assistant.CloseMainWindow();
                    }
                    catch (IOException) { return; }
                    catch (UnauthorizedAccessException) { return; }
                    catch (InvalidOperationException) when (assistant.HasExited) { return; }
                }
                if (assistant.WaitForExit(100)) return;
                refresh();
            }
            if (!assistant.HasExited)
                throw new InvalidOperationException("PDF создан, но окно задания PDF24 не закрылось.");
        }
    }
}
