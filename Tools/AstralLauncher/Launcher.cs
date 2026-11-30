using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

[assembly: AssemblyTitle("Astral Launcher")]
[assembly: AssemblyProduct("Astral Launcher")]
[assembly: AssemblyVersion("1.5.0.0")]
[assembly: AssemblyFileVersion("1.5.0.0")]

namespace AstralLauncher
{
    static class Program
    {
        public const string InstanceMutex = @"Local\AstralTestLauncher";
        public static readonly Version LauncherVersion = Assembly.GetExecutingAssembly().GetName().Version;

        [STAThread]
        static void Main(string[] args)
        {
            if (args.Length == 1 && args[0] == LauncherUpdate.ApplyArgument)
            {
                try { LauncherUpdate.ApplyAndRestart(); }
                catch (Exception exception)
                {
                    MessageBox.Show("Не удалось заменить лаунчер.\n" + exception.Message +
                        "\n\nАктуальную версию можно скачать на GitHub.", "Astral Launcher", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
                return;
            }

            bool firstInstance;
            using (var instance = new Mutex(true, InstanceMutex, out firstInstance))
            {
                if (!firstInstance)
                {
                    MessageBox.Show("Лаунчер Astral уже открыт.", "Astral", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                LauncherUpdate.CleanOldDownloads();
                using (var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) })
                {
                    http.DefaultRequestHeaders.UserAgent.ParseAdd("AstralLauncher/" + LauncherVersion.ToString(3));
                    var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
                    var location = InstallLocation.ForCurrentUser();
                    app.Run(new Launcher(new GameUpdate(http, location.Read()), location));
                }
            }
        }
    }

    sealed class Launcher : Window
    {
        GameUpdate updater;
        readonly InstallLocation location;
        readonly WindowFrame frame;
        readonly LauncherView view;
        readonly Stopwatch motionClock = new Stopwatch();
        readonly DispatcherTimer animation = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(40) };
        GameVersion installed;
        GamePackage update;
        LauncherPackage launcherUpdate;
        CancellationTokenSource operation;
        bool closeWhenFinished;

        public Launcher(GameUpdate updater, InstallLocation location)
        {
            this.updater = updater;
            this.location = location;
            Title = "Astral Launcher";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.CanMinimize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            var work = SystemParameters.WorkArea;
            double scale = Math.Min(1, Math.Min((work.Width - 24) / WindowFrame.Width, (work.Height - 24) / WindowFrame.Height));
            Width = WindowFrame.Width * scale;
            Height = WindowFrame.Height * scale;

            frame = new WindowFrame();
            view = new LauncherView(frame.Image);
            Content = new Viewbox { Child = view, Stretch = Stretch.Uniform };
            view.DragArea.MouseLeftButtonDown += (sender, args) => {
                if (args.ClickCount == 1 && args.ButtonState == MouseButtonState.Pressed) DragMove();
            };
            view.Minimize.Click += (sender, args) => WindowState = WindowState.Minimized;
            view.Exit.Click += (sender, args) => Close();
            view.ChooseFolder.Click += async (sender, args) => await ChooseFolder();
            view.OpenFolder.Click += (sender, args) => OpenGameFolder();
            view.UpgradeLauncher.Click += async (sender, args) => await UpgradeLauncher();
            view.Releases.Click += (sender, args) => {
                try { Process.Start(new ProcessStartInfo(GameUpdate.Repository + "/releases") { UseShellExecute = true }).Dispose(); }
                catch (Win32Exception) { SetStatus("Не удалось открыть браузер.", true); }
            };
            view.Primary.Click += async (sender, args) => {
                if (update != null) await Install();
                else if (installed != null) Play();
                else await Check();
            };
            view.Secondary.Click += async (sender, args) => {
                if (operation != null) operation.Cancel();
                else if (update != null && installed != null) Play();
                else await Check();
            };

            animation.Tick += (sender, args) => {
                double seconds = motionClock.Elapsed.TotalSeconds;
                frame.Animate(seconds, true);
                view.Animate(seconds, true);
            };
            IsVisibleChanged += (sender, args) => RefreshAnimation();
            StateChanged += (sender, args) => RefreshAnimation();
            Activated += (sender, args) => RefreshAnimation();
            ContentRendered += async (sender, args) => await Check();
            Closing += (sender, args) => {
                if (operation == null) return;
                args.Cancel = true;
                closeWhenFinished = true;
                operation.Cancel();
            };
            Closed += (sender, args) => animation.Stop();

            installed = updater.Installed();
            UpdateButtons();
        }

        void RefreshAnimation()
        {
            if (IsVisible && WindowState != WindowState.Minimized && SystemParameters.ClientAreaAnimation)
            {
                motionClock.Start();
                animation.Start();
            }
            else
            {
                animation.Stop();
                motionClock.Stop();
                if (!SystemParameters.ClientAreaAnimation)
                {
                    frame.Animate(0, false);
                    view.Animate(0, false);
                }
            }
        }

        async Task Check()
        {
            if (operation != null) return;
            update = null;
            await RunOperation("Проверка обновлений на GitHub…", false, async cancellation => {
                var releases = await updater.ReadReleases(cancellation);
                launcherUpdate = LauncherUpdate.Find(releases, Program.LauncherVersion);
                var available = GameUpdate.LatestGame(releases);
                if (available == null)
                {
                    SetStatus("На GitHub пока нет сборки для Windows.");
                    return;
                }
                if (available.Version.IsNewerThan(installed))
                {
                    update = available;
                    double megabytes = available.Size / (1024d * 1024);
                    SetStatus(string.Format("Доступна {0} · {1:N0} МБ", available.Version.Tag, megabytes));
                }
                else SetStatus("Установлена актуальная версия.");
            });
        }

        async Task UpgradeLauncher()
        {
            var package = launcherUpdate;
            if (package == null) return;
            await RunOperation("Загрузка новой версии лаунчера…", true, async cancellation => {
                var status = new Progress<string>(message => SetStatus(message));
                var percent = new Progress<int>(value => view.Progress.Value = value);
                try { await LauncherUpdate.Start(updater, package, status, percent, cancellation); }
                catch (UnauthorizedAccessException)
                {
                    throw new IOException("Нет доступа к папке с лаунчером. Скачайте новый EXE из релизов GitHub.");
                }
                catch (Win32Exception)
                {
                    throw new IOException("Не удалось запустить замену лаунчера. Скачайте новый EXE из релизов GitHub.");
                }
                closeWhenFinished = true;
            });
        }

        async Task Install()
        {
            if (GameUpdate.GameRunning())
            {
                SetStatus("Закройте игру и повторите установку.", true);
                return;
            }
            var package = update;
            await RunOperation("Подключение к GitHub…", true, async cancellation => {
                var messages = new Progress<string>(message => SetStatus(message));
                var percent = new Progress<int>(value => view.Progress.Value = value);
                await updater.Install(package, messages, percent, cancellation);
                installed = updater.Installed();
                update = null;
                SetStatus("Установка завершена. Можно играть.");
            });
        }

        async Task ChooseFolder()
        {
            if (installed != null && GameUpdate.GameRunning())
            {
                SetStatus("Закройте Astral перед переносом игры.", true);
                return;
            }
            string selected;
            using (var dialog = new System.Windows.Forms.FolderBrowserDialog {
                Description = installed == null ? "Выберите место для папки игры Astral." : "Выберите, куда перенести папку игры Astral.",
                SelectedPath = Directory.Exists(updater.Root) ? updater.Root : Path.GetDirectoryName(updater.Root),
                ShowNewFolderButton = true
            })
            {
                var owner = new FolderDialogOwner(new WindowInteropHelper(this).Handle);
                if (dialog.ShowDialog(owner) != System.Windows.Forms.DialogResult.OK) return;
                selected = dialog.SelectedPath;
            }
            await ChangeLocation(InstallLocation.FromSelectedFolder(selected));
        }

        async Task ChangeLocation(string folder)
        {
            if (string.Equals(updater.Root, folder, StringComparison.OrdinalIgnoreCase)) return;
            await RunOperation(installed == null ? "Проверка папки установки…" : "Перенос игры…", false, async cancellation => {
                var previous = updater;
                var sourceVersion = installed;
                var target = updater.At(folder);
                string message = await Task.Run(() => {
                    var targetVersion = target.Installed();
                    bool copied = sourceVersion != null && targetVersion == null;
                    if (copied) targetVersion = previous.CopyVersionTo(target, sourceVersion, cancellation);
                    else if (sourceVersion != null && (sourceVersion.Tag != targetVersion.Tag || sourceVersion.Digest != targetVersion.Digest))
                        throw new IOException("В выбранной папке уже есть другая версия Astral. Выберите другую папку.");
                    else target.PrepareLocation();

                    try
                    {
                        cancellation.ThrowIfCancellationRequested();
                        location.Save(target.Root);
                    }
                    catch
                    {
                        if (copied) target.RemoveMovedVersion(targetVersion);
                        throw;
                    }

                    if (copied) return previous.RemoveMovedVersion(sourceVersion)
                        ? "Игра перенесена. Можно играть."
                        : "Игра перенесена. Старая копия осталась на диске.";
                    return targetVersion == null ? "Папка установки выбрана." : "Выбрана установленная копия игры.";
                }, cancellation);

                updater = target;
                installed = target.Installed();
                if (update != null && !update.Version.IsNewerThan(installed)) update = null;
                SetStatus(message);
            });
        }

        void OpenGameFolder()
        {
            if (installed == null) return;
            string folder = updater.GameFolder(installed);
            if (!Directory.Exists(folder))
            {
                SetStatus("Папка с Astral.exe недоступна.", true);
                return;
            }
            try { Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true }).Dispose(); }
            catch (Win32Exception) { SetStatus("Не удалось открыть папку игры.", true); }
        }

        async Task RunOperation(string message, bool installing, Func<CancellationToken, Task> operationBody)
        {
            if (operation != null) return;
            operation = new CancellationTokenSource();
            view.Progress.Value = 0;
            view.SetProgress(installing);
            SetStatus(message);
            UpdateButtons();
            try { await operationBody(operation.Token); }
            catch (OperationCanceledException)
            {
                SetStatus(operation.IsCancellationRequested ? "Действие отменено." : "GitHub не ответил вовремя. Попробуйте ещё раз.",
                    !operation.IsCancellationRequested);
            }
            catch (HttpRequestException) { SetStatus("Не удалось связаться с GitHub. Проверьте подключение и повторите попытку.", true); }
            catch (UnauthorizedAccessException) { SetStatus("Нет доступа к папке установки Astral.", true); }
            catch (InvalidDataException exception) { SetStatus(exception.Message, true); }
            catch (PathTooLongException) { SetStatus("Выберите папку с более коротким путём.", true); }
            catch (IOException exception) { SetStatus(exception.Message, true); }
            catch (ArgumentException) { SetStatus("GitHub вернул неожиданный ответ. Повторите проверку позже.", true); }
            catch (InvalidOperationException) { SetStatus("Не удалось прочитать данные о релизе. Повторите проверку позже.", true); }
            finally
            {
                operation.Dispose();
                operation = null;
                view.SetProgress(false);
                UpdateButtons();
                if (closeWhenFinished) Close();
            }
        }

        void Play()
        {
            if (GameUpdate.GameRunning())
            {
                SetStatus("Astral уже запущена.");
                return;
            }
            try { updater.Play(installed); }
            catch (Win32Exception) { SetStatus("Не удалось запустить Astral.exe. Проверьте папку установки.", true); }
        }

        void UpdateButtons()
        {
            bool busy = operation != null;
            view.SetVersion(installed == null ? "Игра не установлена" : "Установлена " + installed.Tag);
            view.SetLocation(updater.Root, installed != null, busy);
            view.SetLauncherVersion(Program.LauncherVersion, launcherUpdate == null ? null : launcherUpdate.Version, busy);
            view.SetNotes(update == null || busy ? null : update.Notes);
            view.Primary.IsEnabled = !busy;
            if (update != null) view.SetPrimary(installed == null ? "Установить" : "Обновить", Glyph.Download);
            else if (installed != null) view.SetPrimary("Играть", Glyph.Play);
            else view.SetPrimary("Проверить", Glyph.Refresh);
            view.SetIndicator(busy ? Indicator.Busy : update != null ? Indicator.Update : installed != null ? Indicator.Ready : Indicator.None);
            view.Secondary.Visibility = busy || installed != null ? Visibility.Visible : Visibility.Collapsed;
            view.Secondary.Content = busy ? "Отмена" : update != null ? "Играть сейчас" : "Проверить обновления";
        }

        void SetStatus(string message, bool error = false) { view.SetStatus(message, error); }

        sealed class FolderDialogOwner : System.Windows.Forms.IWin32Window
        {
            public IntPtr Handle { get; private set; }
            public FolderDialogOwner(IntPtr handle) { Handle = handle; }
        }
    }
}
