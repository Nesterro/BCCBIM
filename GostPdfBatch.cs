using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Autodesk.Revit.DB;
using Microsoft.Win32;

namespace BCCPlugIn
{
    internal static class GostPdfBatch
    {
        internal static void Export(Document doc, List<SheetExportItem> items, string outputDir,
            PdfExportSettings settings, UnifiedExportProfile profile, Action<string, double> onProgress)
        {
            if (items == null || items.Count == 0) return;
            if (!GostPdfSheetPrinter.IsAvailable)
                throw new InvalidOperationException("Для печати ГОСТ установите PDF24 Creator с принтером PDF24.");

            bool merge = settings.CombineSheets && items.Count > 1;
            string qpdf = merge ? FindQpdf() : null;
            var destinations = SheetExportEngine.PdfPaths(doc, items, outputDir, settings, profile);
            string id = Guid.NewGuid().ToString("N");
            string token = "BIMBCC_" + id;
            // Revit's per-session temp path can truncate the job title in the
            // PostScript header. Keep the sheet number and unique token together.
            string temp = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp");
            string work = Path.Combine(Directory.Exists(temp) ? temp : Path.GetTempPath(), token);
            var pages = Enumerable.Range(1, items.Count)
                .Select(i => Path.Combine(work, $"BIMBCC_{i:D5}_{id.Substring(0, 8)}.pdf")).ToArray();
            string combined = Path.Combine(work, token + "_combined.pdf");
            Directory.CreateDirectory(work);
            try
            {
                GostPdfSheetPrinter.Print(doc, items, settings, pages, onProgress);
                if (merge)
                {
                    onProgress?.Invoke($"Объединение листов • {pages.Length}", 92);
                    Merge(qpdf, work, pages, combined);
                }

                for (int i = 0; i < destinations.Length; i++)
                {
                    onProgress?.Invoke("Сохранение • " + Path.GetFileName(destinations[i]), 95.0 + 5.0 * i / destinations.Length);
                    // Publish only complete files. File.Move never replaces an existing destination.
                    string stage = Path.Combine(outputDir, token + ".tmp");
                    try
                    {
                        File.Copy(merge ? combined : pages[i], stage, false);
                        File.Move(stage, destinations[i]);
                    }
                    finally { if (File.Exists(stage)) File.Delete(stage); }
                }
                onProgress?.Invoke($"Сохранено PDF • {destinations.Length}", 100);
            }
            catch (Exception ex)
            {
                if (!Directory.EnumerateFileSystemEntries(work).Any())
                {
                    Directory.Delete(work);
                    throw;
                }
                throw new InvalidOperationException($"{ex.Message}\nФайлы задания оставлены в папке\n{work}", ex);
            }

            // Do not delete files from concurrent, unrelated jobs on the user's PDF24 queue.
            foreach (var path in pages.Concat(new[] { combined, Path.Combine(work, token + "_pages.txt") }))
                if (File.Exists(path)) File.Delete(path);
            if (Directory.EnumerateFileSystemEntries(work).Any())
                throw new InvalidOperationException($"Комплект сохранён. В PDF24 поступили дополнительные файлы. Проверьте папку\n{work}");
            Directory.Delete(work);
        }

        internal static void WaitForPdf(string file, DateTime submitted, Action<bool> refresh)
        {
            var timer = Stopwatch.StartNew();
            long checkAssistant = 150;
            while (timer.Elapsed < TimeSpan.FromMinutes(2))
            {
                if (IsCompletePdf(file)) return;
                if (timer.ElapsedMilliseconds >= checkAssistant)
                {
                    if (Pdf24JobRecovery.TrySave(file, submitted, () => refresh(true))) return;
                    checkAssistant = timer.ElapsedMilliseconds + 500;
                }
                Thread.Sleep(150);
                refresh(false);
            }
            throw new TimeoutException("PDF24 не завершил сохранение за 2 минуты. Проверьте очередь PDF24.");
        }

        internal static bool IsCompletePdf(string file)
        {
            if (!File.Exists(file)) return false;
            try
            {
                using (var input = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    if (input.Length < 10) return false;
                    var bytes = new byte[Math.Min(1024L, input.Length)];
                    input.Read(bytes, 0, 5);
                    if (Encoding.ASCII.GetString(bytes, 0, 5) != "%PDF-")
                        throw new InvalidDataException("Драйвер вернул файл другого формата.");
                    input.Seek(-bytes.Length, SeekOrigin.End);
                    int count = input.Read(bytes, 0, bytes.Length);
                    return Encoding.ASCII.GetString(bytes, 0, count).Contains("%%EOF");
                }
            }
            catch (IOException) { return false; } // The spooler/driver may still be writing.
        }

        internal static string ToolPath(string relativePath)
        {
            var root = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\PDF24", "InstallDir", null) as string;
            if (string.IsNullOrWhiteSpace(root))
                root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PDF24");
            return Path.Combine(root, relativePath);
        }

        private static string FindQpdf()
        {
            string exe = ToolPath(@"qpdf\bin\qpdf.exe");
            if (!File.Exists(exe))
                throw new InvalidOperationException("Для общего PDF нужен qpdf из комплекта PDF24 Creator. Можно сохранить листы отдельно.");
            return exe;
        }

        private static void Merge(string exe, string directory, string[] pages, string output)
        {
            // qpdf copies page objects, including page boxes, rotation and embedded fonts.
            // ASCII-only, generated relative names and a response file avoid command line limits.
            var args = new[] { "--empty", "--pages" }.Concat(pages.Select(p => Path.GetFileName(p)))
                .Concat(new[] { "--", Path.GetFileName(output) });
            var response = Path.GetFileName(directory) + "_pages.txt";
            File.WriteAllLines(Path.Combine(directory, response), args, Encoding.ASCII);
            RunQpdf(exe, directory, "@" + response);
            string count = RunQpdf(exe, directory, "--show-npages " + Path.GetFileName(output));
            if (!int.TryParse(count.Trim(), out int n) || n != pages.Length)
                throw new InvalidDataException($"Ожидалось страниц в комплекте — {pages.Length}, получено — {count.Trim()}.");
        }

        private static string RunQpdf(string exe, string directory, string arguments)
        {
            using (var process = Process.Start(new ProcessStartInfo(exe, arguments)
            {
                WorkingDirectory = directory, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardError = true, RedirectStandardOutput = true
            }))
            {
                var errors = process.StandardError.ReadToEndAsync();
                var output = process.StandardOutput.ReadToEndAsync();
                if (!process.WaitForExit(180000))
                {
                    process.Kill();
                    throw new TimeoutException("Истекло время объединения листов в qpdf.");
                }
                if (process.ExitCode != 0)
                    throw new InvalidOperationException($"Ошибка qpdf ({process.ExitCode}). {errors.GetAwaiter().GetResult()}");
                return output.GetAwaiter().GetResult();
            }
        }
    }
}
