using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using ASB.Infrastructure;

namespace ASB.Desktop
{
    /// <summary>
    /// A running application cannot replace its own files. So the downloaded version is started with the argument <see cref="Argument"/>,
    /// it waits until the old one is closed, copies itself to its folder and starts it there.
    /// </summary>
    internal static class UpdateInstaller
    {
        private const string Argument = "--install";
        private static readonly TimeSpan MaximumWait = TimeSpan.FromMinutes(5);

        public static string Program => Path.GetFileName(Environment.ProcessPath);

        /// <summary>
        /// Starts the installation, the application has to be closed afterwards.
        /// </summary>
        public static void Start(string newFolder)
        {
            var start = new ProcessStartInfo(Path.Combine(newFolder, Program)) { WorkingDirectory = newFolder };
            foreach (var argument in new[] { Argument, AppContext.BaseDirectory, Environment.ProcessId.ToString() }.Concat(Environment.GetCommandLineArgs().Skip(1)))
                start.ArgumentList.Add(argument);
            Process.Start(start)?.Dispose();
        }

        public static bool IsInstallation(string[] arguments) => arguments.Length >= 3 && arguments[0] == Argument;

        /// <exception cref="IOException">The old version is still there.</exception>
        /// <exception cref="UnauthorizedAccessException">The old version is still there.</exception>
        public static void Run(string[] arguments)
        {
            var target = arguments[1];
            // the user can still cancel closing the old version
            if (!File.Exists(Path.Combine(target, Program)) || !WaitFor(int.Parse(arguments[2]))) return;
            var backup = Path.Combine(Path.GetTempPath(), "ASB.ModernUI." + Guid.NewGuid().ToString("N"));
            try
            {
                AppFiles.Replace(AppContext.BaseDirectory, target, backup);
                RemoveBackup(backup);
            }
            finally
            {
                var start = new ProcessStartInfo(Path.Combine(target, Program)) { WorkingDirectory = target };
                foreach (var argument in arguments.Skip(3)) start.ArgumentList.Add(argument);
                Process.Start(start)?.Dispose();
            }
        }

        private static void RemoveBackup(string folder)
        {
            try
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // only temporary files, the new version is already installed
            }
        }

        private static bool WaitFor(int processId)
        {
            try
            {
                using var process = Process.GetProcessById(processId);
                return process.WaitForExit(MaximumWait);
            }
            catch (ArgumentException)
            {
                // already closed
                return true;
            }
        }
    }
}
