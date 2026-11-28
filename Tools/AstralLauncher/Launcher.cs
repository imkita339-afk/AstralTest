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
using System.Windows.Media;
using System.Windows.Threading;

[assembly: AssemblyTitle("Astral Launcher")]
[assembly: AssemblyProduct("Astral Launcher")]
[assembly: AssemblyVersion("1.2.0.0")]
[assembly: AssemblyFileVersion("1.2.0.0")]

namespace AstralLauncher
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            bool firstInstance;
            using (var instance = new Mutex(true, @"Local\AstralTestLauncher", out firstInstance))
            {
                if (!firstInstance)
                {
                    MessageBox.Show("Лаунчер Astral уже открыт.", "Astral", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                using (var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) })
                {
                    http.DefaultRequestHeaders.UserAgent.ParseAdd("AstralLauncher/1.2");
                    var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
                    string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AstralTest");
                    app.Run(new Launcher(new GameUpdate(http, root)));
                }
            }
        }
    }

    sealed class Launcher : Window
    {
        readonly GameUpdate updater;
        readonly WindowFrame frame;
        readonly LauncherView view;
        readonly Stopwatch motionClock = new Stopwatch();
        readonly DispatcherTimer animation = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(40) };
        GameVersion installed;
        GamePackage update;
        CancellationTokenSource operation;
        bool closeWhenFinished;

        public Launcher(GameUpdate updater)
        {
            this.updater = updater;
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

            animation.Tick += (sender, args) => frame.Animate(motionClock.Elapsed.TotalSeconds, true);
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
                if (!SystemParameters.ClientAreaAnimation) frame.Animate(0, false);
            }
        }

        async Task Check()
        {
            if (operation != null) return;
            update = null;
            await RunOperation("Проверка обновлений на GitHub…", false, async cancellation => {
                var available = await updater.Latest(cancellation);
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
            view.SetVersion(installed == null ? "Игра не установлена" : "Установлена " + installed.Tag);
            view.Primary.IsEnabled = operation == null;
            view.Primary.Content = update != null ? (installed == null ? "Установить" : "Обновить") :
                (installed == null ? "Проверить" : "Играть");
            view.Secondary.Visibility = operation != null || installed != null ? Visibility.Visible : Visibility.Collapsed;
            view.Secondary.Content = operation != null ? "Отмена" : update != null ? "Играть сейчас" : "Проверить обновления";
        }

        void SetStatus(string message, bool error = false) { view.SetStatus(message, error); }
    }
}
