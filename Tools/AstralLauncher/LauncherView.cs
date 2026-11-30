using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace AstralLauncher
{
    enum Glyph { None, Play, Download, Refresh }
    enum Indicator { None, Ready, Update, Busy, Problem }

    sealed class LauncherView : Canvas
    {
        // Palette follows the in-game Menus-v1 kit: near-black violet depth,
        // pearl text, lilac secondary outlines and a warm gold primary edge.
        static readonly Brush Ink = Brush(247, 240, 255);
        static readonly Brush Soft = Brush(222, 212, 236);
        static readonly Brush Muted = Brush(178, 164, 199);
        static readonly Brush Error = Brush(255, 170, 178);
        static readonly Brush Gold = Brush(236, 205, 140);
        static readonly Brush GoldDim = Brush(150, 124, 86);
        static readonly Brush Lilac = Brush(190, 164, 232);
        static readonly Brush Teal = Brush(126, 222, 205);
        static readonly Brush FocusRing = Brush(244, 222, 168);
        static readonly FontFamily Display = new FontFamily(new Uri("pack://application:,,,/"), "./fonts/#Lora");
        static readonly FontFamily Body = new FontFamily(new Uri("pack://application:,,,/"), "./fonts/#Golos Text");

        const string PlayGeometry = "M 1,0 L 11,6.5 L 1,13 Z";
        const string DownloadGeometry = "M 7,0 L 7,9.5 M 2.5,5.5 L 7,10 L 11.5,5.5 M 1,13.25 L 13,13.25";
        const string RefreshGeometry = "M 12,6.5 A 5.5,5.5 0 1 1 9.9,2.2 M 10.2,0 L 10.2,2.6 L 7.6,2.6";
        const string StarGeometry = "M 6,0 C 6.6,4.2 7.8,5.4 12,6 C 7.8,6.6 6.6,7.8 6,12 C 5.4,7.8 4.2,6.6 0,6 C 4.2,5.4 5.4,4.2 6,0 Z";
        const string FolderGeometry = "M 0.75,2.25 L 4.6,2.25 L 6,3.75 L 12.25,3.75 L 12.25,11.25 L 0.75,11.25 Z";

        public readonly Button Primary, Secondary, ChooseFolder, OpenFolder, Releases, UpgradeLauncher, Minimize, Exit;
        public readonly Border DragArea;
        public readonly ProgressBar Progress;
        readonly TextBlock current, detail, notes, folderPath, launcherVersion, percent, primaryLabel;
        readonly Path primaryGlyph;
        readonly Ellipse indicator;
        readonly Ellipse[] stars;
        readonly double[] starPhase, starSpeed, starBase;
        Indicator indicatorState;
        bool problem;

        public LauncherView(BitmapSource frame)
        {
            Width = WindowFrame.Width;
            Height = WindowFrame.Height;
            UseLayoutRounding = true;
            TextElement.SetFontFamily(this, Body);

            var gas = new Image { Source = frame, Stretch = Stretch.Fill, IsHitTestVisible = false };
            Place(gas, 0, 0, Width, Height);

            var art = new Image {
                Source = WindowFrame.Load("Astral.Cover"),
                Stretch = Stretch.UniformToFill,
                IsHitTestVisible = false,
                OpacityMask = Fade(new Point(.5, 0), new Point(.5, 1),
                    new GradientStop(Colors.Transparent, 0), new GradientStop(Colors.White, .12),
                    new GradientStop(Colors.White, .7), new GradientStop(Colors.Transparent, 1))
            };
            var illustration = new Border {
                Child = art,
                ClipToBounds = true,
                IsHitTestVisible = false,
                OpacityMask = Fade(new Point(0, .5), new Point(1, .5),
                    new GradientStop(Colors.Transparent, 0), new GradientStop(Colors.White, .3),
                    new GradientStop(Colors.White, .93), new GradientStop(Colors.Transparent, 1))
            };
            Place(illustration, 40, 26, 818, 439);

            // A quiet veil keeps the left column readable without a hard panel edge.
            var veil = new Rectangle {
                IsHitTestVisible = false,
                Fill = Fade(new Point(0, .5), new Point(1, .5),
                    new GradientStop(Color.FromArgb(0, 9, 6, 17), 0), new GradientStop(Color.FromArgb(120, 9, 6, 17), .1),
                    new GradientStop(Color.FromArgb(95, 9, 6, 17), .45), new GradientStop(Color.FromArgb(0, 9, 6, 17), .7)),
                OpacityMask = Fade(new Point(.5, 0), new Point(.5, 1),
                    new GradientStop(Colors.Transparent, 0), new GradientStop(Colors.White, .16),
                    new GradientStop(Colors.White, .84), new GradientStop(Colors.Transparent, 1))
            };
            Place(veil, 30, 30, 800, 440);

            // Pinprick stars drift in the empty space around the text, never on it.
            var text = new[] {
                new Rect(60, 50, 340, 30), new Rect(55, 70, 400, 140), new Rect(60, 180, 420, 56),
                new Rect(60, 246, 425, 72), new Rect(60, 326, 440, 96)
            };
            stars = new Ellipse[30];
            starPhase = new double[stars.Length];
            starSpeed = new double[stars.Length];
            starBase = new double[stars.Length];
            var random = new Random(7);
            for (int i = 0; i < stars.Length; i++)
            {
                double size = random.NextDouble() < .18 ? 2.2 : 1.3;
                Point at;
                do at = new Point(64 + random.NextDouble() * 520, 44 + random.NextDouble() * 376);
                while (Array.Exists(text, area => area.Contains(at)));
                stars[i] = new Ellipse { Fill = i % 5 == 0 ? Gold : Soft, IsHitTestVisible = false };
                starBase[i] = .18 + random.NextDouble() * .42;
                starPhase[i] = random.NextDouble() * Math.PI * 2;
                starSpeed[i] = .35 + random.NextDouble() * .9;
                stars[i].Opacity = starBase[i];
                Place(stars[i], at.X, at.Y, size, size);
            }

            var eyebrowStar = Icon(StarGeometry, null, Gold, 10, new Thickness(0, 0, 8, 0));
            var eyebrow = new StackPanel { Orientation = Orientation.Horizontal, IsHitTestVisible = false };
            eyebrow.Children.Add(eyebrowStar);
            var eyebrowText = Text("ТЕСТОВАЯ СБОРКА  ·  WINDOWS", 11, Gold, FontWeights.Medium);
            eyebrowText.VerticalAlignment = VerticalAlignment.Center;
            eyebrow.Children.Add(eyebrowText);
            Place(eyebrow, 69, 58, 320, 16);

            var title = Text("Astral", 86, Ink, FontWeights.SemiBold);
            title.FontFamily = Display;
            title.Effect = new DropShadowEffect { Color = Color.FromRgb(150, 110, 220), BlurRadius = 28, ShadowDepth = 0, Opacity = .45 };
            Place(title, 61, 70, 380, 116);

            var ornamentLine = new Rectangle {
                IsHitTestVisible = false,
                Fill = Fade(new Point(0, .5), new Point(1, .5),
                    new GradientStop(Color.FromArgb(200, 236, 205, 140), 0), new GradientStop(Color.FromArgb(0, 236, 205, 140), 1))
            };
            Place(Icon(StarGeometry, null, Gold, 12, new Thickness(0)), 68, 186, 12, 12);
            Place(ornamentLine, 88, 191.5, 230, 1);

            Place(Text("Кооперативный космический рогалик", 15, Soft, FontWeights.Normal), 68, 208, 380, 22);

            Primary = CreateButton(null, 0, ButtonKind.Primary);
            Primary.IsDefault = true;
            var primaryContent = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            primaryGlyph = Icon(PlayGeometry, Ink, Ink, 14, new Thickness(0, 0, 11, 0));
            primaryLabel = new TextBlock { FontSize = 17, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            primaryContent.Children.Add(primaryGlyph);
            primaryContent.Children.Add(primaryLabel);
            Primary.Content = primaryContent;
            Place(Primary, 67, 254, 204, 56);

            Secondary = CreateButton("Проверить обновления", 1, ButtonKind.Secondary);
            Secondary.FontSize = 14.5;
            Place(Secondary, 283, 254, 216, 56);

            indicator = new Ellipse { Width = 8, Height = 8, IsHitTestVisible = false };
            Place(indicator, 68, 341, 8, 8);
            current = Text("Игра не установлена", 15, Ink, FontWeights.SemiBold);
            Place(current, 84, 333, 400, 22);
            detail = Text("", 13, Muted, FontWeights.Normal);
            detail.TextWrapping = TextWrapping.Wrap;
            detail.TextTrimming = TextTrimming.CharacterEllipsis;
            AutomationProperties.SetLiveSetting(detail, AutomationLiveSetting.Polite);
            Place(detail, 84, 357, 400, 36);

            notes = Text("", 12.5, Muted, FontWeights.Normal);
            notes.TextWrapping = TextWrapping.Wrap;
            notes.TextTrimming = TextTrimming.WordEllipsis;
            Place(notes, 84, 380, 400, 34);

            Progress = CreateProgress();
            Place(Progress, 84, 388, 352, 6);
            percent = Text("", 12, Soft, FontWeights.Medium);
            percent.TextAlignment = TextAlignment.Right;
            Place(percent, 440, 381, 44, 18);
            Progress.ValueChanged += (sender, args) => percent.Text = ((int)Math.Round(Progress.Value)) + "%";
            SetProgress(false);

            var separator = new Rectangle {
                IsHitTestVisible = false,
                Fill = Fade(new Point(0, .5), new Point(1, .5),
                    new GradientStop(Color.FromArgb(0, 214, 190, 150), 0), new GradientStop(Color.FromArgb(90, 214, 190, 150), .12),
                    new GradientStop(Color.FromArgb(90, 214, 190, 150), .88), new GradientStop(Color.FromArgb(0, 214, 190, 150), 1))
            };
            Place(separator, 60, 428, 760, 1);

            Place(Icon(FolderGeometry, null, Muted, 13, new Thickness(0), 1.1), 67, 446, 13, 13);
            folderPath = Text("", 12.5, Soft, FontWeights.Normal);
            folderPath.TextTrimming = TextTrimming.CharacterEllipsis;
            folderPath.IsHitTestVisible = true;
            Place(folderPath, 88, 444, 256, 18);
            ChooseFolder = CreateButton("Выбрать папку", 2, ButtonKind.Link);
            Place(ChooseFolder, 350, 439, 116, 28);
            OpenFolder = CreateButton("Открыть папку", 3, ButtonKind.Link);
            Place(OpenFolder, 468, 439, 108, 28);

            Releases = CreateButton(null, 4, ButtonKind.Link);
            var gitLabel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var gitText = Text("Релизы", 12.5, Muted, FontWeights.Normal);
            gitText.VerticalAlignment = VerticalAlignment.Center;
            gitText.SetBinding(TextBlock.ForegroundProperty, new System.Windows.Data.Binding("Foreground") { Source = Releases });
            gitLabel.Children.Add(gitText);
            var arrow = Icon("M 2,10 L 10,2 M 4,2 L 10,2 L 10,8", Muted, null, 11, new Thickness(6, 0, 0, 0));
            arrow.SetBinding(Shape.StrokeProperty, new System.Windows.Data.Binding("Foreground") { Source = Releases });
            gitLabel.Children.Add(arrow);
            Releases.Content = gitLabel;
            Releases.ToolTip = "Открыть релизы на GitHub";
            AutomationProperties.SetName(Releases, "Релизы на GitHub");
            Place(Releases, 610, 439, 82, 28);

            launcherVersion = Text("", 12, GoldDim, FontWeights.Normal);
            launcherVersion.TextAlignment = TextAlignment.Right;
            Place(launcherVersion, 694, 445, 120, 18);
            UpgradeLauncher = CreateButton("Обновить лаунчер", 5, ButtonKind.Small);
            Place(UpgradeLauncher, 694, 438, 120, 30);

            DragArea = new Border { Background = Brushes.Transparent };
            Place(DragArea, 57, 29, 669, 40);
            Minimize = Caption("Свернуть", "M 2,7 L 12,7", 6);
            Exit = Caption("Закрыть", "M 3,3 L 11,11 M 3,11 L 11,3", 7);
            Place(Minimize, 742, 39, 34, 32);
            Place(Exit, 781, 39, 34, 32);
        }

        public void Animate(double seconds, bool motion)
        {
            for (int i = 0; i < stars.Length; i++)
            {
                double pulse = motion ? .5 + .5 * Math.Sin(seconds * starSpeed[i] + starPhase[i]) : .5;
                stars[i].Opacity = starBase[i] * (.45 + .75 * pulse);
            }
        }

        public void SetPrimary(string label, Glyph glyph)
        {
            primaryLabel.Text = label;
            AutomationProperties.SetName(Primary, label);
            primaryGlyph.Visibility = glyph == Glyph.None ? Visibility.Collapsed : Visibility.Visible;
            bool filled = glyph == Glyph.Play;
            primaryGlyph.Data = Geometry.Parse(glyph == Glyph.Download ? DownloadGeometry : glyph == Glyph.Refresh ? RefreshGeometry : PlayGeometry);
            primaryGlyph.Fill = filled ? Ink : null;
            primaryGlyph.StrokeThickness = filled ? 1 : 1.7;
        }

        public void SetIndicator(Indicator state)
        {
            indicatorState = state;
            if (problem && state != Indicator.Busy) state = Indicator.Problem;
            indicator.Visibility = state == Indicator.None ? Visibility.Collapsed : Visibility.Visible;
            indicator.Fill = state == Indicator.Ready ? Teal : state == Indicator.Update ? Gold :
                state == Indicator.Problem ? Error : Lilac;
            indicator.Effect = state == Indicator.None ? null :
                new DropShadowEffect { Color = ((SolidColorBrush)indicator.Fill).Color, BlurRadius = 10, ShadowDepth = 0, Opacity = .9 };
        }

        public void SetStatus(string text, bool error)
        {
            detail.Text = text;
            detail.Foreground = error ? Error : Muted;
            problem = error;
            SetIndicator(indicatorState);
        }

        public void SetVersion(string text) { current.Text = text; }

        public void SetNotes(string text)
        {
            notes.Text = string.IsNullOrWhiteSpace(text) ? "" : text;
            notes.ToolTip = string.IsNullOrWhiteSpace(text) ? null : text;
            RefreshNotes();
        }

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
            ChooseFolder.Content = installed ? "Перенести игру" : "Выбрать папку";
            ChooseFolder.IsEnabled = !busy;
            OpenFolder.Visibility = installed ? Visibility.Visible : Visibility.Collapsed;
            OpenFolder.IsEnabled = !busy;
        }

        public void SetProgress(bool visible)
        {
            Progress.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            percent.Visibility = Progress.Visibility;
            if (visible) percent.Text = ((int)Math.Round(Progress.Value)) + "%";
            RefreshNotes();
        }

        void RefreshNotes()
        {
            // Release notes sit below a one-line status; progress takes their place.
            bool shown = notes.Text.Length > 0 && Progress.Visibility != Visibility.Visible;
            notes.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
            detail.Height = shown ? 20 : Progress.Visibility == Visibility.Visible ? 20 : 36;
            detail.TextWrapping = shown || Progress.Visibility == Visibility.Visible ? TextWrapping.NoWrap : TextWrapping.Wrap;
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
            var button = CreateButton(null, tab, ButtonKind.Link);
            button.Content = Icon(geometry, Ink, null, 14, new Thickness(0));
            button.ToolTip = label;
            AutomationProperties.SetName(button, label);
            return button;
        }

        static Path Icon(string data, Brush stroke, Brush fill, double size, Thickness margin, double thickness = 1.25)
        {
            return new Path {
                Data = Geometry.Parse(data), Stroke = stroke, Fill = fill, StrokeThickness = thickness, Width = size, Height = size,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
                Stretch = Stretch.None, Margin = margin, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false
            };
        }

        enum ButtonKind { Primary, Secondary, Link, Small }

        static Button CreateButton(string label, int tab, ButtonKind kind)
        {
            var button = new Button {
                Content = label, TabIndex = tab,
                Foreground = kind == ButtonKind.Link ? Muted : kind == ButtonKind.Small ? Gold : Ink,
                FontSize = kind == ButtonKind.Secondary ? 15 : kind == ButtonKind.Primary ? 17 : 12.5,
                FontWeight = kind == ButtonKind.Primary ? FontWeights.SemiBold : kind == ButtonKind.Secondary || kind == ButtonKind.Small ? FontWeights.Medium : FontWeights.Normal,
                Cursor = System.Windows.Input.Cursors.Hand,
                FocusVisualStyle = null,
                Template = ButtonTemplate(kind)
            };
            return button;
        }

        static ControlTemplate ButtonTemplate(ButtonKind kind)
        {
            Brush normalFill, hoverFill, pressedFill, edge, hoverEdge;
            double radius = kind == ButtonKind.Link ? 6 : 11;
            switch (kind)
            {
                case ButtonKind.Primary:
                    normalFill = Fade(new Point(0, 0), new Point(0, 1), new GradientStop(Color.FromRgb(72, 46, 106), 0), new GradientStop(Color.FromRgb(46, 29, 70), 1));
                    hoverFill = Fade(new Point(0, 0), new Point(0, 1), new GradientStop(Color.FromRgb(92, 60, 134), 0), new GradientStop(Color.FromRgb(60, 38, 92), 1));
                    pressedFill = Brush(36, 23, 55);
                    edge = Gold;
                    hoverEdge = Brush(250, 226, 170);
                    break;
                case ButtonKind.Secondary:
                    normalFill = new SolidColorBrush(Color.FromArgb(190, 17, 13, 28));
                    hoverFill = Brush(52, 34, 76);
                    pressedFill = Brush(32, 22, 48);
                    edge = new SolidColorBrush(Color.FromArgb(200, 190, 164, 232));
                    hoverEdge = Brush(222, 202, 255);
                    break;
                case ButtonKind.Small:
                    normalFill = new SolidColorBrush(Color.FromArgb(150, 40, 28, 20));
                    hoverFill = Brush(70, 52, 34);
                    pressedFill = Brush(48, 34, 22);
                    edge = new SolidColorBrush(Color.FromArgb(200, 236, 205, 140));
                    hoverEdge = Gold;
                    radius = 8;
                    break;
                default:
                    normalFill = Brushes.Transparent;
                    hoverFill = new SolidColorBrush(Color.FromArgb(34, 230, 215, 255));
                    pressedFill = new SolidColorBrush(Color.FromArgb(60, 230, 215, 255));
                    edge = Brushes.Transparent;
                    hoverEdge = Brushes.Transparent;
                    break;
            }

            var face = new FrameworkElementFactory(typeof(Border), "face");
            face.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
            face.SetValue(Border.BackgroundProperty, normalFill);
            face.SetValue(Border.BorderBrushProperty, edge);
            face.SetValue(Border.BorderThicknessProperty, new Thickness(kind == ButtonKind.Link ? 0 : kind == ButtonKind.Primary ? 1.5 : 1));
            if (kind == ButtonKind.Primary)
                face.SetValue(UIElement.EffectProperty, new DropShadowEffect { Color = Color.FromRgb(236, 205, 140), BlurRadius = 16, ShadowDepth = 0, Opacity = .22 });
            var content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            content.SetValue(FrameworkElement.MarginProperty, new Thickness(kind == ButtonKind.Link ? 6 : 10, 0, kind == ButtonKind.Link ? 6 : 10, 1));
            content.SetValue(ContentPresenter.RecognizesAccessKeyProperty, true);
            var outline = new FrameworkElementFactory(typeof(Border), "outline");
            outline.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius + 3));
            outline.SetValue(Border.BorderThicknessProperty, new Thickness(1.5));
            outline.SetValue(Border.MarginProperty, new Thickness(-4));
            outline.SetValue(UIElement.IsHitTestVisibleProperty, false);
            var layers = new FrameworkElementFactory(typeof(Grid));
            layers.AppendChild(face);
            layers.AppendChild(content);
            layers.AppendChild(outline);
            var template = new ControlTemplate(typeof(Button)) { VisualTree = layers };

            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, hoverFill, "face"));
            hover.Setters.Add(new Setter(Border.BorderBrushProperty, hoverEdge, "face"));
            if (kind == ButtonKind.Primary)
                hover.Setters.Add(new Setter(UIElement.EffectProperty,
                    new DropShadowEffect { Color = Color.FromRgb(236, 205, 140), BlurRadius = 24, ShadowDepth = 0, Opacity = .42 }, "face"));
            if (kind == ButtonKind.Link) hover.Setters.Add(new Setter(Control.ForegroundProperty, Ink));
            template.Triggers.Add(hover);
            var down = new Trigger { Property = Button.IsPressedProperty, Value = true };
            down.Setters.Add(new Setter(Border.BackgroundProperty, pressedFill, "face"));
            template.Triggers.Add(down);
            var focused = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
            focused.Setters.Add(new Setter(Border.BorderBrushProperty, FocusRing, "outline"));
            template.Triggers.Add(focused);
            var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty, .45, "face"));
            disabled.Setters.Add(new Setter(Control.ForegroundProperty, Muted));
            disabled.Setters.Add(new Setter(Control.CursorProperty, System.Windows.Input.Cursors.Arrow));
            template.Triggers.Add(disabled);
            return template;
        }

        static ProgressBar CreateProgress()
        {
            var row = new FrameworkElementFactory(typeof(Grid));
            var track = new FrameworkElementFactory(typeof(Border), "PART_Track");
            track.SetValue(Border.BackgroundProperty, Brush(43, 32, 62));
            track.SetValue(Border.CornerRadiusProperty, new CornerRadius(3));
            row.AppendChild(track);
            var indicator = new FrameworkElementFactory(typeof(Border), "PART_Indicator");
            indicator.SetValue(Border.BackgroundProperty, Fade(new Point(0, .5), new Point(1, .5),
                new GradientStop(Color.FromRgb(143, 99, 222), 0), new GradientStop(Color.FromRgb(214, 186, 255), .85),
                new GradientStop(Color.FromRgb(240, 214, 160), 1)));
            indicator.SetValue(Border.CornerRadiusProperty, new CornerRadius(3));
            indicator.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
            indicator.SetValue(UIElement.EffectProperty, new DropShadowEffect { Color = Color.FromRgb(190, 150, 255), BlurRadius = 10, ShadowDepth = 0, Opacity = .7 });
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
