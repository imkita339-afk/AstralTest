using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace AstralLauncher
{
    sealed class LauncherView : Canvas
    {
        static readonly Brush Ink = Brush(247, 240, 255);
        static readonly Brush Muted = Brush(197, 185, 213);
        static readonly Brush Error = Brush(255, 182, 188);
        static readonly Brush FocusRing = Brush(244, 222, 255);
        static readonly Brush Violet = Brush(203, 170, 245);
        static readonly FontFamily Display = new FontFamily(new Uri("pack://application:,,,/"), "./fonts/#Lora");

        public readonly Button Primary, Secondary, ChooseFolder, OpenFolder, Releases, UpgradeLauncher, Minimize, Exit;
        public readonly Border DragArea;
        public readonly ProgressBar Progress;
        readonly TextBlock current, detail, folderPath, launcherVersion;
        readonly Rectangle rule;

        public LauncherView(BitmapSource frame)
        {
            Width = WindowFrame.Width;
            Height = WindowFrame.Height;
            UseLayoutRounding = true;

            var gas = new Image { Source = frame, Stretch = Stretch.Fill, IsHitTestVisible = false };
            Place(gas, 0, 0, Width, Height);

            var art = new Image {
                Source = WindowFrame.Load("Astral.Cover"),
                Stretch = Stretch.UniformToFill,
                IsHitTestVisible = false,
                OpacityMask = Fade(new Point(.5, 0), new Point(.5, 1),
                    new GradientStop(Colors.Transparent, 0), new GradientStop(Colors.White, .12),
                    new GradientStop(Colors.White, .68), new GradientStop(Colors.Transparent, 1))
            };
            var illustration = new Border {
                Child = art,
                ClipToBounds = true,
                IsHitTestVisible = false,
                OpacityMask = Fade(new Point(0, .5), new Point(1, .5),
                    new GradientStop(Colors.Transparent, 0), new GradientStop(Colors.White, .27),
                    new GradientStop(Colors.White, .93), new GradientStop(Colors.Transparent, 1))
            };
            Place(illustration, 22, 26, 836, 439);

            var title = Text("Astral", 89, Ink, FontWeights.SemiBold);
            title.FontFamily = Display;
            Place(title, 59, 119, 355, 112);
            Place(Text("Тестовая версия для Windows", 16, Muted, FontWeights.Normal), 67, 234, 356, 28);

            Primary = CreateButton("Проверить", 0, true);
            Primary.IsDefault = true;
            Place(Primary, 67, 304, 179, 48);
            Secondary = CreateButton("Проверить обновления", 1);
            Place(Secondary, 258, 304, 186, 48);

            Place(Text("Папка установки", 13, Muted, FontWeights.SemiBold), 67, 358, 470, 18);
            folderPath = Text("", 13, Ink, FontWeights.Normal);
            folderPath.TextTrimming = TextTrimming.CharacterEllipsis;
            folderPath.IsHitTestVisible = true;
            Place(folderPath, 67, 378, 468, 20);
            ChooseFolder = CreateButton("Выбрать папку", 2);
            Place(ChooseFolder, 550, 359, 128, 32);
            OpenFolder = CreateButton("Открыть папку", 3);
            Place(OpenFolder, 686, 359, 128, 32);

            rule = new Rectangle { Fill = Brush(63, 49, 83), IsHitTestVisible = false };
            Place(rule, 67, 402, 747, 1);
            Progress = CreateProgress();
            Place(Progress, 67, 400, 747, 5);
            Progress.Visibility = Visibility.Collapsed;

            current = Text("Игра не установлена", 15, Ink, FontWeights.SemiBold);
            detail = Text("", 13, Muted, FontWeights.Normal);
            detail.TextWrapping = TextWrapping.Wrap;
            detail.TextTrimming = TextTrimming.CharacterEllipsis;
            AutomationProperties.SetLiveSetting(detail, AutomationLiveSetting.Polite);
            Place(current, 67, 420, 550, 24);
            Place(detail, 67, 448, 563, 36);

            Releases = CreateButton(null, 4);
            var gitLabel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var gitText = Text("Релизы на GitHub", 13, Muted, FontWeights.Normal);
            gitText.VerticalAlignment = VerticalAlignment.Center;
            gitLabel.Children.Add(gitText);
            gitLabel.Children.Add(Icon("M 2,10 L 10,2 M 4,2 L 10,2 L 10,8", Muted, 12, new Thickness(9, 0, 0, 0)));
            Releases.Content = gitLabel;
            AutomationProperties.SetName(Releases, "Релизы на GitHub");
            Place(Releases, 660, 422, 154, 34);

            launcherVersion = Text("", 12, Muted, FontWeights.Normal);
            launcherVersion.TextAlignment = TextAlignment.Right;
            Place(launcherVersion, 645, 454, 154, 20);
            UpgradeLauncher = CreateButton("Обновить лаунчер", 5);
            UpgradeLauncher.FontSize = 12;
            Place(UpgradeLauncher, 653, 452, 161, 29);

            DragArea = new Border { Background = Brushes.Transparent };
            Place(DragArea, 57, 29, 669, 78);
            Minimize = Caption("Свернуть", "M 2,7 L 12,7", 6);
            Exit = Caption("Закрыть", "M 3,3 L 11,11 M 3,11 L 11,3", 7);
            Place(Minimize, 742, 39, 34, 32);
            Place(Exit, 781, 39, 34, 32);
        }

        public void SetStatus(string text, bool error)
        {
            detail.Text = text;
            detail.Foreground = error ? Error : Muted;
        }

        public void SetVersion(string text) { current.Text = text; }

        public void SetLauncherVersion(Version running, Version available, bool busy)
        {
            launcherVersion.Text = "Лаунчер " + running.ToString(3);
            launcherVersion.Visibility = available == null ? Visibility.Visible : Visibility.Collapsed;
            UpgradeLauncher.Visibility = available == null ? Visibility.Collapsed : Visibility.Visible;
            UpgradeLauncher.IsEnabled = !busy;
            UpgradeLauncher.ToolTip = available == null ? null : "Доступна версия " + available.ToString(3);
        }

        public void SetLocation(string path, bool installed, bool busy)
        {
            folderPath.Text = path;
            folderPath.ToolTip = path;
            folderPath.Width = installed ? 468 : 605;
            ChooseFolder.Content = installed ? "Перенести игру" : "Выбрать папку";
            SetLeft(ChooseFolder, installed ? 550 : 686);
            ChooseFolder.IsEnabled = !busy;
            OpenFolder.Visibility = installed ? Visibility.Visible : Visibility.Collapsed;
            OpenFolder.IsEnabled = !busy;
        }

        public void SetProgress(bool visible)
        {
            Progress.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            rule.Visibility = visible ? Visibility.Hidden : Visibility.Visible;
        }

        void Place(FrameworkElement element, double x, double y, double width, double height)
        {
            element.Width = width;
            element.Height = height;
            SetLeft(element, x);
            SetTop(element, y);
            Children.Add(element);
        }

        static TextBlock Text(string text, double size, Brush foreground, FontWeight weight)
        {
            return new TextBlock { Text = text, FontSize = size, FontWeight = weight, Foreground = foreground, IsHitTestVisible = false };
        }

        static Button Caption(string label, string geometry, int tab)
        {
            var button = CreateButton(null, tab);
            button.Content = Icon(geometry, Ink, 14, new Thickness(0));
            button.ToolTip = label;
            AutomationProperties.SetName(button, label);
            return button;
        }

        static Path Icon(string data, Brush stroke, double size, Thickness margin)
        {
            return new Path {
                Data = Geometry.Parse(data), Stroke = stroke, StrokeThickness = 1.25, Width = size, Height = size,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                Stretch = Stretch.None, Margin = margin, VerticalAlignment = VerticalAlignment.Center
            };
        }

        static Button CreateButton(string label, int tab, bool primary = false)
        {
            var button = new Button {
                Content = label, TabIndex = tab, Foreground = primary ? Brush(25, 17, 39) : Ink,
                Background = primary ? (Brush)Fade(new Point(0, 0), new Point(0, 1),
                    new GradientStop(Color.FromRgb(238, 219, 253), 0), new GradientStop(Color.FromRgb(197, 157, 238), 1)) : Brushes.Transparent,
                BorderBrush = primary ? Brush(233, 206, 254) : Brush(101, 80, 128),
                BorderThickness = label != null ? new Thickness(1) : new Thickness(0),
                FontSize = 14, FontWeight = primary ? FontWeights.SemiBold : FontWeights.Normal,
                Template = ButtonTemplate(primary)
            };
            return button;
        }

        static ControlTemplate ButtonTemplate(bool primary)
        {
            var face = new FrameworkElementFactory(typeof(Border), "face");
            face.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
            face.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            face.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            face.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            var content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            content.SetValue(ContentPresenter.RecognizesAccessKeyProperty, true);
            face.AppendChild(content);
            var outline = new FrameworkElementFactory(typeof(Border), "outline");
            outline.SetValue(Border.CornerRadiusProperty, new CornerRadius(9));
            outline.SetValue(Border.BorderThicknessProperty, new Thickness(2));
            outline.SetValue(Border.MarginProperty, new Thickness(-3));
            outline.SetValue(UIElement.IsHitTestVisibleProperty, false);
            var layers = new FrameworkElementFactory(typeof(Grid));
            layers.AppendChild(face);
            layers.AppendChild(outline);
            var template = new ControlTemplate(typeof(Button)) { VisualTree = layers };
            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, primary ? Brush(247, 226, 255) : Brush(43, 31, 59), "face"));
            template.Triggers.Add(hover);
            var down = new Trigger { Property = Button.IsPressedProperty, Value = true };
            down.Setters.Add(new Setter(Border.BackgroundProperty, primary ? Brush(187, 146, 231) : Brush(59, 41, 80), "face"));
            template.Triggers.Add(down);
            var focused = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
            focused.Setters.Add(new Setter(Border.BorderBrushProperty, FocusRing, "outline"));
            template.Triggers.Add(focused);
            var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty, .49, "face"));
            template.Triggers.Add(disabled);
            return template;
        }

        static ProgressBar CreateProgress()
        {
            var row = new FrameworkElementFactory(typeof(Grid));
            var track = new FrameworkElementFactory(typeof(Border), "PART_Track");
            track.SetValue(Border.BackgroundProperty, Brush(61, 46, 83));
            track.SetValue(Border.CornerRadiusProperty, new CornerRadius(2));
            row.AppendChild(track);
            var indicator = new FrameworkElementFactory(typeof(Border), "PART_Indicator");
            indicator.SetValue(Border.BackgroundProperty, Violet);
            indicator.SetValue(Border.CornerRadiusProperty, new CornerRadius(2));
            indicator.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
            row.AppendChild(indicator);
            var progress = new ProgressBar { Maximum = 100, Template = new ControlTemplate(typeof(ProgressBar)) { VisualTree = row } };
            AutomationProperties.SetName(progress, "Прогресс загрузки игры");
            return progress;
        }

        static SolidColorBrush Brush(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        static LinearGradientBrush Fade(Point start, Point end, params GradientStop[] stops)
        {
            var brush = new LinearGradientBrush(new GradientStopCollection(stops), start, end);
            brush.Freeze();
            return brush;
        }
    }
}
