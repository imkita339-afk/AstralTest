using System;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AstralLauncher
{
    sealed class WindowFrame
    {
        public const int Width = 880;
        public const int Height = 518;
        const int EdgeWidth = 86;
        const int EdgeHeight = 80;

        readonly int[] source;
        readonly int[] surface = new int[Width * Height];
        readonly int sourceWidth, sourceHeight;
        readonly float[] u = Slice(Width, 74, .06f, .805f);
        readonly float[] v = Slice(Height, 68, .09f, .775f);
        readonly float[] rise = new float[Width];
        readonly float[] drift = new float[Height];
        readonly int[] featherX = Feather(Width);
        readonly int[] featherY = Feather(Height);
        readonly int[] halo = HaloOpacity();
        int previousFrame = int.MinValue;

        public WriteableBitmap Image { get; private set; }

        public WindowFrame()
        {
            var atlas = Load("Astral.TooltipAtlas");
            sourceWidth = atlas.PixelWidth / 2;
            sourceHeight = atlas.PixelHeight / 2;
            var cell = new CroppedBitmap(atlas, new Int32Rect(sourceWidth, sourceHeight, sourceWidth, sourceHeight));
            var premultiplied = new FormatConvertedBitmap(cell, PixelFormats.Pbgra32, null, 0);
            source = new int[sourceWidth * sourceHeight];
            premultiplied.CopyPixels(source, sourceWidth * 4, 0);
            Image = new WriteableBitmap(Width, Height, 96, 96, PixelFormats.Pbgra32, null);
            Paint(new Int32Rect(0, 0, Width, Height));
        }

        public static BitmapSource Load(string resource)
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
            {
                var bitmap = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                bitmap.Freeze();
                return bitmap;
            }
        }

        public void Animate(double seconds, bool motion)
        {
            int frame = motion ? (int)(seconds * 25) : -1;
            if (frame == previousFrame) return;
            previousFrame = frame;
            double time = frame / 25.0;

            // The HUD uses two UV waves in its painted map texture. Here the
            // same texture supplies the transparent silhouette of the window.
            for (int y = 0; y < Height; y++)
                drift[y] = motion ? Flow(y / (float)Height, time, .6) : 0;
            for (int x = 0; x < Width; x++)
                rise[x] = motion ? Flow(x / (float)Width, time, -.7) : 0;

            Paint(new Int32Rect(0, 0, Width, EdgeHeight));
            Paint(new Int32Rect(0, Height - EdgeHeight, Width, EdgeHeight));
            Paint(new Int32Rect(0, EdgeHeight, EdgeWidth, Height - 2 * EdgeHeight));
            Paint(new Int32Rect(Width - EdgeWidth, EdgeHeight, EdgeWidth, Height - 2 * EdgeHeight));
        }

        void Paint(Int32Rect area)
        {
            for (int y = area.Y; y < area.Y + area.Height; y++)
            {
                int offset = y * Width + area.X;
                for (int x = area.X; x < area.X + area.Width; x++)
                {
                    float sx = (u[x] + drift[y]) * (sourceWidth - 1);
                    float sy = (v[y] + rise[x]) * (sourceHeight - 1);
                    int row = (int)sy * sourceWidth + (int)sx;
                    int blendX = (int)((sx - (int)sx) * 256);
                    int blendY = (int)((sy - (int)sy) * 256);
                    int top = Mix(source[row], source[row + 1], blendX);
                    int bottom = Mix(source[row + sourceWidth], source[row + sourceWidth + 1], blendX);
                    int color = Mix(top, bottom, blendY);
                    int alpha = (int)((uint)color >> 24);
                    int opacity = halo[alpha] * Math.Min(featherX[x], featherY[y]) / 256;
                    surface[offset++] = Mix(0, color, opacity);
                }
            }
            Image.WritePixels(area, surface, Width * 4, area.X, area.Y);
        }

        static float[] Slice(int length, int corner, float start, float span)
        {
            var coords = new float[length];
            int middleLength = length - 2 * corner;
            // The middle half of the painted cell is twice as wide as a corner.
            // Follow the closest odd number of reflected strips at the same
            // scale. Vary the turn points to keep the rim from repeating in lockstep.
            int repeats = 2 * Math.Max(0, (int)Math.Round((middleLength / (2.0 * corner) - 1) / 2)) + 1;
            var turns = new float[repeats + 1];
            var travelled = new float[repeats + 1];
            for (int i = 0; i <= repeats; i++)
            {
                turns[i] = i % 2 == 0 ? .25f : .75f;
                if (i > 0 && i < repeats) turns[i] += .042f * (float)Math.Sin(i * 2.37 + length * .04);
                if (i > 0) travelled[i] = travelled[i - 1] + Math.Abs(turns[i] - turns[i - 1]);
            }
            int strip = 0;
            for (int pixel = 0; pixel < length; pixel++)
            {
                float p = pixel + .5f;
                float sample;
                if (p < corner) sample = .25f * p / corner;
                else if (p >= length - corner) sample = .75f + .25f * (p - length + corner) / corner;
                else
                {
                    float distance = (p - corner) / middleLength * travelled[repeats];
                    while (strip < repeats - 1 && distance >= travelled[strip + 1]) strip++;
                    float offset = distance - travelled[strip];
                    sample = turns[strip] + (strip % 2 == 0 ? offset : -offset);
                }
                coords[pixel] = start + span * sample;
            }
            return coords;
        }

        static float Flow(float position, double time, double speed)
        {
            return (float)(.006 * Math.Sin(position * 10 + time * speed) + .002 * Math.Sin(position * 24 - time * speed * .65));
        }

        static int[] Feather(int length)
        {
            var alpha = new int[length];
            for (int i = 0; i < length; i++) alpha[i] = Math.Min(256, Math.Min(i, length - 1 - i) * 37);
            return alpha;
        }

        static int[] HaloOpacity()
        {
            var opacity = new int[256];
            for (int i = 0; i < opacity.Length; i++)
            {
                double t = Math.Max(0, Math.Min(1, (i - 11) / 56.0));
                opacity[i] = (int)(256 * t * t * (3 - 2 * t));
            }
            return opacity;
        }

        static int Mix(int first, int second, int fraction)
        {
            const uint pair = 0x00ff00ff;
            uint a = (uint)first, b = (uint)second;
            uint left = (uint)(256 - fraction), right = (uint)fraction;
            uint rb = (((a & pair) * left + (b & pair) * right) >> 8) & pair;
            uint ag = ((((a >> 8) & pair) * left + ((b >> 8) & pair) * right) >> 8) & pair;
            return (int)(rb | (ag << 8));
        }
    }
}
