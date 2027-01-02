using System;
using System.Drawing;
using System.IO;

namespace ASB.Application
{
    /// <summary>
    /// Picture of the game.
    /// </summary>
    /// <param name="Pixels">Four bytes per pixel: blue, green, red and one that is not used. No gaps between the lines.</param>
    public sealed record ScreenImage(int Width, int Height, byte[] Pixels)
    {
        private const int HeaderSize = 54;

        /// <returns>Null if the area is outside of the picture.</returns>
        public ScreenImage Crop(Rectangle area)
        {
            area.Intersect(new Rectangle(0, 0, Width, Height));
            if (area.Width <= 0 || area.Height <= 0) return null;
            var pixels = new byte[area.Width * area.Height * 4];
            for (var y = 0; y < area.Height; y++) Array.Copy(Pixels, ((area.Y + y) * Width + area.X) * 4, pixels, y * area.Width * 4, area.Width * 4);
            return new ScreenImage(area.Width, area.Height, pixels);
        }

        /// <summary>
        /// Content of a BMP file, every browser can display it.
        /// </summary>
        public byte[] ToBmp()
        {
            var stream = new MemoryStream(HeaderSize + Pixels.Length);
            using var writer = new BinaryWriter(stream);
            writer.Write((ushort)0x4d42);
            writer.Write(HeaderSize + Pixels.Length);
            writer.Write(0);
            writer.Write(HeaderSize);
            writer.Write(40);
            writer.Write(Width);
            // negative: the first line is at the top
            writer.Write(-Height);
            writer.Write((ushort)1);
            writer.Write((ushort)32);
            writer.Write(new byte[24]);
            writer.Write(Pixels);
            return stream.ToArray();
        }

        public string ToDataUrl() => "data:image/bmp;base64," + Convert.ToBase64String(ToBmp());

        /// <summary>
        /// Reads a file written by <see cref="ToBmp"/>.
        /// </summary>
        public static ScreenImage FromBmp(byte[] file)
        {
            if (file.Length < HeaderSize || BitConverter.ToUInt16(file, 0) != 0x4d42 || BitConverter.ToUInt16(file, 28) != 32) return null;
            var (width, height) = (BitConverter.ToInt32(file, 18), -BitConverter.ToInt32(file, 22));
            return width <= 0 || height <= 0 || file.Length - HeaderSize != (long)width * height * 4 ? null : new ScreenImage(width, height, file[HeaderSize..]);
        }
    }
}
