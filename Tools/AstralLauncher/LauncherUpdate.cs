using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace AstralLauncher
{
    sealed class LauncherPackage
    {
        public Version Version { get; set; }
        public Uri Download { get; set; }
        public long Size { get; set; }
        public string Digest { get; set; }
    }

    sealed class LauncherReplacement
    {
        public string Target { get; set; }
        public string OriginalDigest { get; set; }
        public string UpdateDigest { get; set; }
        public int ParentId { get; set; }
        public long ParentStarted { get; set; }
    }

    static class LauncherUpdate
    {
        public const string ApplyArgument = "--apply-launcher-update";
        const string LauncherFile = "AstralLauncher.exe";
        const string RequestFile = "replacement.json";
        const long MaxLauncherBytes = 32 * 1024 * 1024;

        static readonly string UpdatesDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AstralLauncher", "updates");

        public static LauncherPackage Find(Release[] releases, Version running)
        {
            LauncherPackage result = null;
            foreach (var release in releases)
            {
                if (release.draft || release.prerelease || string.IsNullOrEmpty(release.published_at)) continue;
                var tag = Regex.Match(release.tag_name ?? "", @"\Alauncher-v([0-9]+\.[0-9]+\.[0-9]+)\z");
                Version version;
                if (!tag.Success || !Version.TryParse(tag.Groups[1].Value + ".0", out version) ||
                    version <= running || (result != null && version <= result.Version)) continue;

                foreach (var asset in release.assets ?? new ReleaseAsset[0])
                {
                    var download = GameUpdate.PublishedAssetUri(asset, LauncherFile);
                    if (download == null || asset.size > MaxLauncherBytes) continue;
                    result = new LauncherPackage { Version = version, Download = download, Size = asset.size, Digest = asset.digest };
                    break;
                }
            }
            return result;
        }

        public static async Task Start(GameUpdate updater, LauncherPackage update, IProgress<string> status,
                                       IProgress<int> progress, CancellationToken cancellation)
        {
            string target = Assembly.GetExecutingAssembly().Location;
            string id = Guid.NewGuid().ToString("N");
            string folder = Path.Combine(UpdatesDirectory, id);
            string helper = Path.Combine(folder, LauncherFile);
            string candidate = SideFile(target, id, ".new");
            Directory.CreateDirectory(folder);
            try
            {
                await updater.Download(update.Download, update.Size, helper, status, progress, cancellation);
                await Task.Run(() => {
                    status.Report("Проверка обновления лаунчера…");
                    GameUpdate.VerifyDownload(helper, update.Digest, cancellation);
                    if (ReadVersion(helper) != update.Version) throw new InvalidDataException("Версия файла лаунчера не совпала с релизом.");

                    using (var parent = Process.GetCurrentProcess())
                    {
                        var request = new LauncherReplacement {
                            Target = target, OriginalDigest = GameUpdate.FileDigest(target, cancellation),
                            UpdateDigest = update.Digest, ParentId = parent.Id, ParentStarted = parent.StartTime.ToUniversalTime().Ticks
                        };
                        File.Copy(helper, candidate);
                        File.WriteAllText(Path.Combine(folder, RequestFile), new JavaScriptSerializer().Serialize(request));
                    }
                }, cancellation);

                cancellation.ThrowIfCancellationRequested();
                using (var process = Process.Start(new ProcessStartInfo(helper, ApplyArgument) {
                    WorkingDirectory = folder, UseShellExecute = false
                }))
                {
                    if (process == null) throw new IOException("Не удалось запустить обновление лаунчера.");
                }
            }
            catch
            {
                DeleteFile(candidate);
                DeleteUpdateFolder(folder);
                throw;
            }
        }

        public static void ApplyAndRestart()
        {
            string helper = Assembly.GetExecutingAssembly().Location;
            var folder = new DirectoryInfo(Path.GetDirectoryName(helper));
            Guid id;
            if (!string.Equals(folder.Parent.FullName, UpdatesDirectory, StringComparison.OrdinalIgnoreCase) ||
                !Guid.TryParseExact(folder.Name, "N", out id)) throw new InvalidDataException("Папка обновления лаунчера недействительна.");

            var request = new JavaScriptSerializer().Deserialize<LauncherReplacement>(File.ReadAllText(Path.Combine(folder.FullName, RequestFile)));
            if (request == null || !Path.IsPathRooted(request.Target)) throw new InvalidDataException("Не удалось найти установленный лаунчер.");
            WaitForParent(request);
            string target = Path.GetFullPath(request.Target);
            string candidate = SideFile(target, folder.Name, ".new");
            string backup = SideFile(target, folder.Name, ".bak");
            try
            {
                using (var instance = new Mutex(false, Program.InstanceMutex))
                {
                    bool held;
                    try { held = instance.WaitOne(TimeSpan.FromSeconds(15)); }
                    catch (AbandonedMutexException) { held = true; }
                    if (!held) throw new IOException("Закройте предыдущий лаунчер и повторите обновление.");
                    try { ReplaceLauncher(target, candidate, backup, request, ReadVersion(helper)); }
                    finally { instance.ReleaseMutex(); }
                }

                try
                {
                    using (var next = Process.Start(new ProcessStartInfo(target) {
                        WorkingDirectory = Path.GetDirectoryName(target), UseShellExecute = false
                    }))
                    {
                        if (next == null) throw new IOException("Не удалось открыть обновлённый лаунчер.");
                    }
                }
                catch
                {
                    File.Replace(backup, target, null);
                    throw;
                }
                DeleteFile(backup);
            }
            finally { DeleteFile(candidate); }
        }

        internal static void ReplaceLauncher(string target, string candidate, string backup,
                                            LauncherReplacement request, Version expectedVersion)
        {
            if (ReadVersion(target) >= expectedVersion || ReadVersion(candidate) != expectedVersion)
                throw new InvalidDataException("Не удалось подтвердить версии лаунчера.");
            GameUpdate.VerifyDownload(target, request.OriginalDigest, CancellationToken.None);
            GameUpdate.VerifyDownload(candidate, request.UpdateDigest, CancellationToken.None);
            File.Replace(candidate, target, backup);
        }

        static Version ReadVersion(string file)
        {
            var assembly = AssemblyName.GetAssemblyName(file);
            if (assembly.Name != "AstralLauncher") throw new InvalidDataException("Файл не является лаунчером Astral.");
            return assembly.Version;
        }

        static void WaitForParent(LauncherReplacement request)
        {
            Process parent;
            try { parent = Process.GetProcessById(request.ParentId); }
            catch (ArgumentException) { return; }
            using (parent)
            {
                try
                {
                    if (parent.StartTime.ToUniversalTime().Ticks == request.ParentStarted && !parent.WaitForExit(20000))
                        throw new IOException("Закройте предыдущий лаунчер и повторите обновление.");
                }
                catch (InvalidOperationException) { }
            }
        }

        public static void CleanOldDownloads()
        {
            try
            {
                if (!Directory.Exists(UpdatesDirectory)) return;
                foreach (var folder in new DirectoryInfo(UpdatesDirectory).EnumerateDirectories())
                {
                    Guid id;
                    if (Guid.TryParseExact(folder.Name, "N", out id) && folder.LastWriteTimeUtc < DateTime.UtcNow.AddDays(-1))
                        DeleteUpdateFolder(folder.FullName);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        static string SideFile(string target, string id, string extension)
        {
            return Path.Combine(Path.GetDirectoryName(target), ".astral-launcher-" + id + extension);
        }

        static void DeleteFile(string path)
        {
            try { File.Delete(path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        static void DeleteUpdateFolder(string path)
        {
            try
            {
                if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0) Directory.Delete(path, true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
