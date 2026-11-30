using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Microsoft.Win32.SafeHandles;

namespace AstralLauncher
{
    sealed class Release
    {
        public long id { get; set; }
        public string tag_name { get; set; }
        public string published_at { get; set; }
        public bool draft { get; set; }
        public bool prerelease { get; set; }
        public string body { get; set; }
        public ReleaseAsset[] assets { get; set; }
    }

    sealed class ReleaseAsset
    {
        public string name { get; set; }
        public string state { get; set; }
        public string digest { get; set; }
        public string browser_download_url { get; set; }
        public long size { get; set; }
    }

    sealed class GameVersion
    {
        public long ReleaseId { get; set; }
        public string Tag { get; set; }
        public long PublishedTicks { get; set; }
        public string Digest { get; set; }
        public string Folder { get; set; }

        public bool IsNewerThan(GameVersion installed)
        {
            return installed == null || PublishedTicks > installed.PublishedTicks ||
                (PublishedTicks == installed.PublishedTicks &&
                 (ReleaseId > installed.ReleaseId ||
                  (ReleaseId == installed.ReleaseId && Digest != installed.Digest)));
        }
    }

    sealed class GamePackage
    {
        public GameVersion Version { get; set; }
        public Uri Download { get; set; }
        public long Size { get; set; }
        public string Notes { get; set; }
    }

    sealed class GameUpdate
    {
        public const string Repository = "https://github.com/imkita339-afk/AstralTest";
        const string ReleaseApi = "https://api.github.com/repos/imkita339-afk/AstralTest/releases?per_page=30";
        const string ArchiveName = "Astral-Windows-x64.zip";
        const long MiB = 1024L * 1024;
        const long MaxArchive = 2048L * MiB;
        const long MaxExpanded = 8192L * MiB;

        readonly HttpClient http;
        readonly string root;
        readonly string versions;
        readonly string current;

        public GameUpdate(HttpClient http, string root)
        {
            this.http = http;
            this.root = Path.GetFullPath(root);
            versions = Path.Combine(this.root, "versions");
            current = Path.Combine(this.root, "current.json");
        }

        public string Root { get { return root; } }

        public GameUpdate At(string folder) { return new GameUpdate(http, folder); }

        public string GameFolder(GameVersion version) { return Path.Combine(versions, version.Folder); }

        public void PrepareLocation()
        {
            string marker = Path.Combine(root, ".astral-install");
            if (File.Exists(marker)) return;
            if (!string.Equals(root, InstallLocation.DefaultFolder, StringComparison.OrdinalIgnoreCase) &&
                Directory.Exists(root) && Directory.EnumerateFileSystemEntries(root).Any() && Installed() == null)
                throw new IOException("В папке Astral уже есть другие файлы. Выберите другую папку установки.");
            Directory.CreateDirectory(root);
            File.WriteAllText(marker, "Astral Launcher");
        }

        public GameVersion Installed()
        {
            try
            {
                if (!File.Exists(current)) return null;
                var version = new JavaScriptSerializer().Deserialize<GameVersion>(File.ReadAllText(current));
                Guid folder;
                return version != null && Guid.TryParseExact(version.Folder, "N", out folder) &&
                       IsGameFolder(GameFolder(version)) ? version : null;
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
        }

        public async Task<GamePackage> Latest(CancellationToken cancellation)
        {
            return LatestGame(await ReadReleases(cancellation).ConfigureAwait(false));
        }

        public async Task<Release[]> ReadReleases(CancellationToken cancellation)
        {
            using (var response = await http.GetAsync(ReleaseApi, cancellation).ConfigureAwait(false))
            {
                if ((int)response.StatusCode == 403 || (int)response.StatusCode == 429)
                    throw new IOException("GitHub ограничил число запросов. Повторите проверку позже.");
                if (!response.IsSuccessStatusCode)
                    throw new IOException("GitHub недоступен (HTTP " + (int)response.StatusCode + ").");

                var json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                return new JavaScriptSerializer().Deserialize<Release[]>(json);
            }
        }

        public static GamePackage LatestGame(Release[] releases)
        {
            return releases.Where(release => !release.draft).Select(GetPackage)
                .Where(package => package != null)
                .OrderByDescending(package => package.Version.PublishedTicks)
                .ThenByDescending(package => package.Version.ReleaseId).FirstOrDefault();
        }

        static GamePackage GetPackage(Release release)
        {
            DateTimeOffset published;
            if (release.id <= 0 || string.IsNullOrWhiteSpace(release.tag_name) ||
                !DateTimeOffset.TryParse(release.published_at, CultureInfo.InvariantCulture, DateTimeStyles.None, out published))
                return null;

            var asset = (release.assets ?? new ReleaseAsset[0]).FirstOrDefault(item =>
                item.name == ArchiveName && item.state == "uploaded" && item.size > 0 && item.size < MaxArchive);
            Uri download = PublishedAssetUri(asset, ArchiveName);
            if (download == null) return null;

            return new GamePackage {
                Version = new GameVersion {
                    ReleaseId = release.id,
                    Tag = release.tag_name,
                    PublishedTicks = published.UtcTicks,
                    Digest = asset.digest.ToLowerInvariant()
                },
                Download = download,
                Size = asset.size,
                Notes = Summary(release.body)
            };
        }

        // The first paragraph of the release notes, stripped of Markdown, is
        // shown under the update status as a short "what's new" line.
        public static string Summary(string body)
        {
            if (string.IsNullOrWhiteSpace(body)) return null;
            foreach (var line in Regex.Split(body, @"\r?\n"))
            {
                string text = line.Trim();
                if (text.Length == 0 || text.StartsWith("#") || text.StartsWith("<!--")) continue;
                text = Regex.Replace(text, @"\[([^\]]*)\]\([^)]*\)", "$1");
                text = Regex.Replace(text, @"[*_`]+", "").TrimStart('-', ' ');
                if (text.Length > 220) text = text.Substring(0, 217).TrimEnd() + "…";
                return text.Length == 0 ? null : text;
            }
            return null;
        }

        public static Uri PublishedAssetUri(ReleaseAsset asset, string name)
        {
            Uri download;
            if (asset == null || asset.name != name || asset.state != "uploaded" || asset.size <= 0 ||
                !Regex.IsMatch(asset.digest ?? "", @"\Asha256:[0-9a-fA-F]{64}\z") ||
                !Uri.TryCreate(asset.browser_download_url, UriKind.Absolute, out download) ||
                download.Scheme != Uri.UriSchemeHttps || download.Host != "github.com" || !download.IsDefaultPort ||
                !download.AbsoluteUri.StartsWith(Repository + "/releases/download/", StringComparison.OrdinalIgnoreCase) ||
                !download.AbsolutePath.EndsWith("/" + name, StringComparison.Ordinal)) return null;
            return download;
        }

        public async Task Install(GamePackage package, IProgress<string> status, IProgress<int> progress,
                                  CancellationToken cancellation)
        {
            PrepareLocation();
            var stage = Path.Combine(root, "staging-" + Guid.NewGuid().ToString("N"));
            var archive = Path.Combine(stage, ArchiveName);
            var unpacked = Path.Combine(stage, "game");
            Directory.CreateDirectory(stage);
            try
            {
                if (FreeBytes() < package.Size)
                    throw new IOException("На диске мало места для загрузки архива.");

                await Download(package.Download, package.Size, archive, status, progress, cancellation).ConfigureAwait(false);
                await Task.Run(() => {
                    status.Report("Проверка архива…");
                    VerifyDownload(archive, package.Version.Digest, cancellation);
                    status.Report("Установка игры…");
                    InstallArchive(package.Version, archive, unpacked, stage, cancellation);
                }, cancellation).ConfigureAwait(false);
            }
            finally { DeleteFolder(stage); }
        }

        public async Task Download(Uri download, long expectedSize, string file, IProgress<string> status,
                                   IProgress<int> progress, CancellationToken cancellation)
        {
            using (var request = new HttpRequestMessage(HttpMethod.Get, download))
            using (var reply = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellation).ConfigureAwait(false))
            {
                if (!reply.IsSuccessStatusCode)
                    throw new IOException("Не удалось скачать сборку (HTTP " + (int)reply.StatusCode + ").");
                using (var stream = await reply.Content.ReadAsStreamAsync().ConfigureAwait(false))
                using (var output = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None, 131072, true))
                using (var idle = CancellationTokenSource.CreateLinkedTokenSource(cancellation))
                {
                    var buffer = new byte[131072];
                    long received = 0;
                    int lastPercent = -1;
                    int read;
                    idle.CancelAfter(TimeSpan.FromSeconds(45));
                    while ((read = await stream.ReadAsync(buffer, 0, buffer.Length, idle.Token).ConfigureAwait(false)) != 0)
                    {
                        idle.CancelAfter(TimeSpan.FromSeconds(45));
                        received += read;
                        if (received > expectedSize) throw new IOException("Размер файла отличается от указанного на GitHub.");
                        await output.WriteAsync(buffer, 0, read, cancellation).ConfigureAwait(false);
                        int percent = (int)(100 * received / expectedSize);
                        if (percent == lastPercent) continue;
                        lastPercent = percent;
                        progress.Report(percent);
                        status.Report(string.Format("Загрузка с GitHub · {0:N1} / {1:N1} МБ", received / (double)MiB, expectedSize / (double)MiB));
                    }
                    if (received != expectedSize) throw new IOException("Загрузка прервалась. Попробуйте ещё раз.");
                }
            }
        }

        public static void VerifyDownload(string file, string expected, CancellationToken cancellation)
        {
            if (!string.Equals(FileDigest(file, cancellation), expected, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Контрольная сумма не совпала. Повторите загрузку.");
        }

        public static string FileDigest(string file, CancellationToken cancellation)
        {
            using (var stream = File.OpenRead(file))
            using (var sha = SHA256.Create())
            {
                var buffer = new byte[131072];
                int read;
                while ((read = stream.Read(buffer, 0, buffer.Length)) != 0)
                {
                    cancellation.ThrowIfCancellationRequested();
                    sha.TransformBlock(buffer, 0, read, null, 0);
                }
                sha.TransformFinalBlock(buffer, 0, 0);
                return "sha256:" + BitConverter.ToString(sha.Hash).Replace("-", "").ToLowerInvariant();
            }
        }

        void InstallArchive(GameVersion version, string archive, string unpacked, string staging, CancellationToken cancellation)
        {
            Directory.CreateDirectory(unpacked);
            string boundary = Path.GetFullPath(unpacked + Path.DirectorySeparatorChar);
            using (var zip = ZipFile.OpenRead(archive))
            {
                long expandedSize = zip.Entries.Sum(entry => entry.Length);
                if (expandedSize > MaxExpanded || expandedSize > FreeBytes())
                    throw new IOException("На диске мало места для распаковки игры или архив слишком большой.");

                foreach (var entry in zip.Entries)
                {
                    cancellation.ThrowIfCancellationRequested();
                    string relative = entry.FullName.Replace('\\', '/');
                    string destination = Path.GetFullPath(Path.Combine(unpacked, relative));
                    if (relative.Contains(":") || !destination.StartsWith(boundary, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Недопустимый путь в архиве игры.");

                    if (relative.EndsWith("/", StringComparison.Ordinal))
                    {
                        Directory.CreateDirectory(destination);
                        continue;
                    }
                    Directory.CreateDirectory(Path.GetDirectoryName(destination));
                    entry.ExtractToFile(destination);
                }
            }

            if (!IsGameFolder(unpacked)) throw new InvalidDataException("В архиве не хватает файлов игры.");
            cancellation.ThrowIfCancellationRequested();
            if (GameRunning()) throw new IOException("Закройте Astral перед установкой обновления.");

            var installed = CommitVersion(version, unpacked, staging);
            foreach (string folder in Directory.GetDirectories(versions))
            {
                Guid versionId;
                string name = Path.GetFileName(folder);
                if (name != installed.Folder && Guid.TryParseExact(name, "N", out versionId)) DeleteFolder(folder);
            }
        }

        GameVersion CommitVersion(GameVersion version, string payload, string staging)
        {
            var next = new GameVersion {
                ReleaseId = version.ReleaseId,
                Tag = version.Tag,
                PublishedTicks = version.PublishedTicks,
                Digest = version.Digest,
                Folder = Guid.NewGuid().ToString("N")
            };
            Directory.CreateDirectory(versions);
            string folder = GameFolder(next);
            string metadata = Path.Combine(staging, "current.json");
            File.WriteAllText(metadata, new JavaScriptSerializer().Serialize(next));
            Directory.Move(payload, folder);
            try
            {
                if (File.Exists(current)) File.Replace(metadata, current, null);
                else File.Move(metadata, current);
            }
            catch { DeleteFolder(folder); throw; }
            return next;
        }

        public GameVersion CopyVersionTo(GameUpdate target, GameVersion version, CancellationToken cancellation)
        {
            CheckSeparate(root, target.root);
            target.PrepareLocation();
            string targetPath = FinalPath(target.root);
            CheckSeparate(FinalPath(root), targetPath);
            CheckSeparate(FinalPath(GameFolder(version)), targetPath);
            if (target.Installed() != null) throw new IOException("В выбранной папке уже есть Astral. Выберите другую папку для переноса.");
            if (GameRunning()) throw new IOException("Закройте Astral перед переносом игры.");

            string stage = Path.Combine(target.root, "staging-" + Guid.NewGuid().ToString("N"));
            string payload = Path.Combine(stage, "game");
            try
            {
                CopyGame(new DirectoryInfo(GameFolder(version)), payload, cancellation);
                if (!IsGameFolder(payload)) throw new IOException("Не удалось скопировать все файлы Astral.");
                cancellation.ThrowIfCancellationRequested();
                if (GameRunning()) throw new IOException("Закройте Astral перед переносом игры.");
                return target.CommitVersion(version, payload, stage);
            }
            finally { DeleteFolder(stage); }
        }

        public bool RemoveMovedVersion(GameVersion version)
        {
            try
            {
                var active = Installed();
                if (active == null || active.Folder != version.Folder || GameRunning()) return false;
                Directory.Delete(GameFolder(version), true);
                File.Delete(current);
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        static void CopyGame(DirectoryInfo from, string to, CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            if ((from.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Папка игры содержит ссылку на другое место. Перенос остановлен.");

            Directory.CreateDirectory(to);
            foreach (var file in from.EnumerateFiles())
            {
                cancellation.ThrowIfCancellationRequested();
                if ((file.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Папка игры содержит ссылку на другое место. Перенос остановлен.");
                file.CopyTo(Path.Combine(to, file.Name));
            }
            foreach (var child in from.EnumerateDirectories()) CopyGame(child, Path.Combine(to, child.Name), cancellation);
        }

        static void CheckSeparate(string first, string second)
        {
            first = first.TrimEnd('\\') + "\\";
            second = second.TrimEnd('\\') + "\\";
            if (first.StartsWith(second, StringComparison.OrdinalIgnoreCase) ||
                second.StartsWith(first, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Выберите папку вне текущей папки игры.");
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security,
            uint creationMode, uint flags, IntPtr template);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern uint GetFinalPathNameByHandle(SafeFileHandle handle, StringBuilder path, uint length, uint flags);

        static string FinalPath(string folder)
        {
            const uint openExisting = 3, openDirectory = 0x02000000, shareAll = 7;
            using (var handle = CreateFile(folder, 0, shareAll, IntPtr.Zero, openExisting, openDirectory, IntPtr.Zero))
            {
                if (handle.IsInvalid) throw new IOException("Не удалось открыть папку игры для переноса.");
                var buffer = new StringBuilder(512);
                uint length = GetFinalPathNameByHandle(handle, buffer, (uint)buffer.Capacity, 0);
                if (length >= buffer.Capacity)
                {
                    buffer.EnsureCapacity((int)length + 1);
                    length = GetFinalPathNameByHandle(handle, buffer, (uint)buffer.Capacity, 0);
                }
                if (length == 0 || length >= buffer.Capacity) throw new IOException("Не удалось проверить путь для переноса.");
                return buffer.ToString();
            }
        }

        static bool IsGameFolder(string folder)
        {
            return File.Exists(Path.Combine(folder, "Astral.exe")) && File.Exists(Path.Combine(folder, "UnityPlayer.dll")) &&
                   File.Exists(Path.Combine(folder, "Astral_Data", "globalgamemanagers")) &&
                   Directory.Exists(Path.Combine(folder, "MonoBleedingEdge"));
        }

        public static bool GameRunning()
        {
            var games = Process.GetProcessesByName("Astral");
            foreach (var game in games) game.Dispose();
            return games.Length > 0;
        }

        public void Play(GameVersion version)
        {
            string folder = GameFolder(version);
            Process.Start(new ProcessStartInfo(Path.Combine(folder, "Astral.exe")) {
                WorkingDirectory = folder,
                UseShellExecute = true
            }).Dispose();
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool GetDiskFreeSpaceEx(string path, out ulong available, out ulong total, out ulong totalFree);

        long FreeBytes()
        {
            ulong available, total, free;
            if (!GetDiskFreeSpaceEx(root.TrimEnd('\\') + "\\", out available, out total, out free))
                throw new IOException("Не удалось проверить свободное место в папке установки.");
            return (long)Math.Min(available, (ulong)long.MaxValue);
        }

        static void DeleteFolder(string folder)
        {
            try { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
