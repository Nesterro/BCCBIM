using System;
using System.Collections.Generic;
using System.Threading;
using Microsoft.Win32;

namespace BCCPlugIn
{
    // The classic PDF24 print queue reads these per-user settings on receipt of a job.
    // Never change the machine-wide service or any third-party PDF24 queue.
    internal sealed class Pdf24AutoSave : IDisposable
    {
        private const string Service = @"SOFTWARE\PDF24\Services\PDF";
        private readonly Mutex mutex = new Mutex(false, @"Local\BIMBCC_PDF24_AutoSave");
        private readonly Stack<Action> undo = new Stack<Action>();
        private bool ownsMutex;
        private bool created;
        private RegistryKey key;

        internal Pdf24AutoSave(string directory)
        {
            try
            {
                try { ownsMutex = mutex.WaitOne(0); }
                catch (AbandonedMutexException) { ownsMutex = true; }
                if (!ownsMutex)
                    throw new InvalidOperationException("Другая сессия BIMBCC уже печатает через PDF24.");

                using (var defaults = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\PDF24"))
                using (var machine = Registry.LocalMachine.OpenSubKey(Service))
                {
                    var user = machine?.GetValue("AutoSaveUser", defaults?.GetValue("AutoSaveUser", "")) as string;
                    if (machine == null || Convert.ToInt32(machine.GetValue("NoUserOverride", 0)) != 0 ||
                        Convert.ToInt32(machine.GetValue("AutoSaveAsService", defaults?.GetValue("AutoSaveAsService", 0))) != 0 ||
                        Convert.ToInt32(machine.GetValue("AutoSaveUseUser", string.IsNullOrEmpty(user) ? 0 : 1)) != 0)
                        throw new InvalidOperationException("Для принтера PDF24 недоступно пользовательское автосохранение.");
                }
                key = Registry.CurrentUser.OpenSubKey(Service, true);
                if (key == null)
                {
                    key = Registry.CurrentUser.CreateSubKey(Service);
                    created = true;
                }

                foreach (string name in new[] { "AutoSaveShowProgress", "AutoSaveUseFileChooser",
                    "AutoSaveUseFileCmd", "AutoSaveOpenDir", "AutoSaveOpenFile", "AutoSavePrint", "LoadInCreatorIfOpen",
                    "AutoSaveOverwriteFile", "ControlCodesEnabled" })
                    Set(name, 0);
                Set("FilenameErasements", "");
                Set("AutoSaveDir", directory);
                Set("AutoSaveFilename", "$fileName");
                Set("AutoSaveProfile", "default/best");
                Set("Handler", "autoSave"); // Enable last and restore first.
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        private void Set(string name, object value)
        {
            object before = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            var kind = before == null ? RegistryValueKind.Unknown : key.GetValueKind(name);
            key.SetValue(name, value);
            undo.Push(() =>
            {
                if (!Equals(key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames), value))
                    return; // Respect concurrent manual changes.
                if (before == null) key.DeleteValue(name, false);
                else key.SetValue(name, before, kind);
            });
        }

        public void Dispose()
        {
            Exception failure = null;
            try
            {
                while (undo.Count != 0)
                {
                    try { undo.Pop()(); }
                    catch (Exception e) { failure = failure ?? e; }
                }
                if (created && key != null && key.ValueCount == 0 && key.SubKeyCount == 0)
                    Registry.CurrentUser.DeleteSubKey(Service, false);
            }
            finally
            {
                key?.Dispose();
                if (ownsMutex) mutex.ReleaseMutex();
                mutex.Dispose();
            }
            if (failure != null)
                throw new InvalidOperationException("Не удалось восстановить параметры PDF24. " + failure.Message, failure);
        }
    }
}
