using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace TutorStudy
{
    // Portable, engine-neutral image primitives for bounded visual evidence.
    // This file intentionally has no UnityEngine dependency so the same code
    // can be compiled and exercised offline as well as inside the Editor.
    public sealed class VisualRgbaImage
    {
        public const int MaxDimension = 4096;
        public const int MaxPixels = 9000000;
        public readonly int Width, Height;
        public readonly byte[] Pixels;

        public VisualRgbaImage(int width, int height, byte[] pixels)
        {
            if(width < 1 || width > MaxDimension) throw new ArgumentOutOfRangeException(nameof(width), "Image width is out of bounds.");
            if(height < 1 || height > MaxDimension) throw new ArgumentOutOfRangeException(nameof(height), "Image height is out of bounds.");
            if((long)width * height > MaxPixels) throw new ArgumentOutOfRangeException(nameof(width), "Image pixel count is out of bounds.");
            if(pixels == null) throw new ArgumentNullException(nameof(pixels));
            if(pixels.LongLength != (long)width * height * 4)
                throw new ArgumentException("RGBA pixel buffer length does not match image dimensions.", nameof(pixels));
            Width = width;
            Height = height;
            Pixels = pixels;
        }
    }

    public static class VisualPng
    {
        private const int MaxDecodeBytes = 4000000;

        public static byte[] Encode(VisualRgbaImage image)
        {
            if(image == null) throw new ArgumentNullException(nameof(image));
            int rowBytes = checked(image.Width * 4);
            int rawLength = checked((rowBytes + 1) * image.Height);
            byte[] raw = new byte[rawLength];
            for(int y = 0; y < image.Height; y++)
            {
                int rawRow = y * (rowBytes + 1);
                raw[rawRow] = 0; // No per-row filter; lossless RGBA scanlines.
                Buffer.BlockCopy(image.Pixels, y * rowBytes, raw, rawRow + 1, rowBytes);
            }

            byte[] zlib;
            using(var output = new MemoryStream())
            {
                output.WriteByte(0x78);
                output.WriteByte(0x9c);
                using(var deflate = new DeflateStream(output, CompressionLevel.Optimal, true))
                    deflate.Write(raw, 0, raw.Length);
                uint adler = Adler32(raw);
                WriteUInt32BigEndian(output, adler);
                zlib = output.ToArray();
            }

            byte[] ihdr = new byte[13];
            WriteInt32BigEndian(ihdr, 0, image.Width);
            WriteInt32BigEndian(ihdr, 4, image.Height);
            ihdr[8] = 8;  // bit depth
            ihdr[9] = 6;  // color type: truecolor with alpha
            ihdr[10] = 0; // compression method
            ihdr[11] = 0; // filter method
            ihdr[12] = 0; // no interlace

            using(var png = new MemoryStream())
            {
                png.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, 0, 8);
                WriteChunk(png, "IHDR", ihdr);
                WriteChunk(png, "IDAT", zlib);
                WriteChunk(png, "IEND", Array.Empty<byte>());
                return png.ToArray();
            }
        }

        public static VisualRgbaImage Decode(byte[] png, int maxWidth, int maxHeight)
        {
            if(png == null) throw new ArgumentNullException(nameof(png));
            if(maxWidth < 1 || maxWidth > VisualRgbaImage.MaxDimension) throw new ArgumentOutOfRangeException(nameof(maxWidth));
            if(maxHeight < 1 || maxHeight > VisualRgbaImage.MaxDimension) throw new ArgumentOutOfRangeException(nameof(maxHeight));
            if(png.Length < 8 + 12 + 12 + 12 || png.Length > MaxDecodeBytes) throw Invalid();
            if(png[0] != 137 || png[1] != 80 || png[2] != 78 || png[3] != 71 ||
               png[4] != 13 || png[5] != 10 || png[6] != 26 || png[7] != 10) throw Invalid();

            int width = 0, height = 0, colorType = 0;
            bool sawHeader = false, sawEnd = false;
            var idat = new MemoryStream();
            int pos = 8;
            while(pos < png.Length)
            {
                if(sawEnd || pos + 12 > png.Length) throw Invalid();
                long lengthLong = ReadUInt32BigEndian(png, pos);
                if(lengthLong < 0 || lengthLong > MaxDecodeBytes) throw Invalid();
                int length = (int)lengthLong;
                if(pos + 12L + length > png.Length) throw Invalid();
                int typePos = pos + 4;
                for(int i = 0; i < 4; i++)
                {
                    byte c = png[typePos + i];
                    if(!((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z'))) throw Invalid();
                }
                string type = Encoding.ASCII.GetString(png, typePos, 4);
                int dataPos = pos + 8;
                uint storedCrc = ReadUInt32BigEndian(png, dataPos + length);
                uint computedCrc = Crc32(png, typePos, 4 + length);
                if(storedCrc != computedCrc) throw Invalid();

                if(!sawHeader)
                {
                    if(type != "IHDR" || length != 13) throw Invalid();
                    long w = ReadUInt32BigEndian(png, dataPos);

                    long h = ReadUInt32BigEndian(png, dataPos + 4);
                    if(w < 1 || h < 1 || w > maxWidth || h > maxHeight || w > VisualRgbaImage.MaxDimension || h > VisualRgbaImage.MaxDimension)
                        throw Invalid();
                    if(w * h > VisualRgbaImage.MaxPixels) throw Invalid();
                    width = (int)w;
                    height = (int)h;
                    if(png[dataPos + 8] != 8) throw Invalid();
                    colorType = png[dataPos + 9];
                    if(colorType != 6 && colorType != 2) throw Invalid();
                    if(png[dataPos + 10] != 0 || png[dataPos + 11] != 0 || png[dataPos + 12] != 0) throw Invalid();
                    sawHeader = true;
                    pos = dataPos + length + 4;
                    continue;
                }
                else if(type == "IHDR")
                {
                    throw Invalid();
                }

                if(type == "IDAT")
                {
                    if(!sawHeader || sawEnd) throw Invalid();
                    if(idat.Length + length > MaxDecodeBytes) throw Invalid();
                    idat.Write(png, dataPos, length);
                }
                else if(type == "IEND")
                {
                    if(length != 0) throw Invalid();
                    sawEnd = true;
                }
                else if((png[typePos] & 0x20) == 0)
                {
                    // Unknown critical chunk must not be ignored.
                    throw Invalid();
                }

                pos = dataPos + length + 4;
                if(sawEnd && pos != png.Length) throw Invalid();
            }
            if(!sawHeader || !sawEnd || pos != png.Length) throw Invalid();

            byte[] idatBytes = idat.ToArray();
            if(idatBytes.Length < 6) throw Invalid();
            int cmf = idatBytes[0], flg = idatBytes[1];
            if((cmf & 0x0f) != 8 || (cmf >> 4) > 7) throw Invalid();
            if(((cmf << 8) | flg) % 31 != 0) throw Invalid();
            if((flg & 0x20) != 0) throw Invalid(); // preset dictionary is not allowed

            int bpp = colorType == 6 ? 4 : 3;
            long rowBytesLong = (long)width * bpp;
            long rawLengthLong = (rowBytesLong + 1) * height;
            if(rawLengthLong < 1 || rawLengthLong > (long)VisualRgbaImage.MaxPixels * 4 + VisualRgbaImage.MaxDimension)
                throw Invalid();
            int rowBytes = (int)rowBytesLong;
            int rawLength = (int)rawLengthLong;
            byte[] raw = new byte[rawLength];
            int compressedLength = idatBytes.Length - 6; // exclude 2-byte zlib header and 4-byte Adler-32
            if(compressedLength < 1) throw Invalid();
            try
            {
                using(var compressed = new MemoryStream(idatBytes, 2, compressedLength, false))
                using(var deflate = new DeflateStream(compressed, CompressionMode.Decompress))
                {
                    int readTotal = 0;
                    while(readTotal < rawLength)
                    {
                        int read = deflate.Read(raw, readTotal, rawLength - readTotal);
                        if(read <= 0) break;
                        readTotal += read;
                    }
                    if(readTotal != rawLength) throw Invalid();
                    byte[] extra = new byte[1];
                    if(deflate.Read(extra, 0, 1) != 0) throw Invalid();
                }
            }
            catch(InvalidDataException) { throw Invalid(); }
            uint expectedAdler = ReadUInt32BigEndian(idatBytes, idatBytes.Length - 4);
            if(expectedAdler != Adler32(raw)) throw Invalid();

            byte[] pixels = new byte[checked(width * height * 4)];
            byte[] previous = new byte[rowBytes];
            byte[] current = new byte[rowBytes];
            for(int y = 0; y < height; y++)
            {
                int rawRow = y * (rowBytes + 1);
                int filter = raw[rawRow];
                if(filter < 0 || filter > 4) throw Invalid();
                int encodedStart = rawRow + 1;
                for(int x = 0; x < rowBytes; x++)
                {
                    int a = x >= bpp ? current[x - bpp] : 0;
                    int b = previous[x];
                    int c = x >= bpp ? previous[x - bpp] : 0;
                    int predictor;
                    switch(filter)
                    {
                        case 0: predictor = 0; break;
                        case 1: predictor = a; break;
                        case 2: predictor = b; break;
                        case 3: predictor = (a + b) >> 1; break;
                        default: predictor = Paeth(a, b, c); break;
                    }
                    current[x] = (byte)(raw[encodedStart + x] + predictor);
                }
                int outRow = y * width * 4;
                if(colorType == 6)
                {
                    Buffer.BlockCopy(current, 0, pixels, outRow, rowBytes);
                }
                else
                {
                    for(int x = 0; x < width; x++)
                    {
                        int src = x * 3;
                        int dst = outRow + x * 4;
                        pixels[dst] = current[src];
                        pixels[dst + 1] = current[src + 1];
                        pixels[dst + 2] = current[src + 2];
                        pixels[dst + 3] = 255;
                    }
                }
                byte[] swap = previous;
                previous = current;
                current = swap;
            }
            return new VisualRgbaImage(width, height, pixels);
        }

        private static InvalidDataException Invalid()
        {
            return new InvalidDataException("PNG image is invalid or exceeds bounds.");
        }

        private static int Paeth(int a, int b, int c)
        {
            int p = a + b - c;
            int pa = Math.Abs(p - a);
            int pb = Math.Abs(p - b);
            int pc = Math.Abs(p - c);
            if(pa <= pb && pa <= pc) return a;
            if(pb <= pc) return b;
            return c;
        }

        private static void WriteChunk(Stream stream, string type, byte[] data)
        {
            byte[] typeBytes = Encoding.ASCII.GetBytes(type);
            WriteUInt32BigEndian(stream, (uint)data.Length);
            stream.Write(typeBytes, 0, 4);
            stream.Write(data, 0, data.Length);
            byte[] crcInput = new byte[4 + data.Length];
            Buffer.BlockCopy(typeBytes, 0, crcInput, 0, 4);
            Buffer.BlockCopy(data, 0, crcInput, 4, data.Length);
            WriteUInt32BigEndian(stream, Crc32(crcInput, 0, crcInput.Length));
        }

        private static uint[] crcTable;
        private static uint Crc32(byte[] data, int offset, int length)
        {
            if(crcTable == null)
            {
                var table = new uint[256];
                for(uint n = 0; n < 256; n++)
                {
                    uint c = n;
                    for(int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xedb88320u ^ (c >> 1) : c >> 1;
                    table[n] = c;
                }
                crcTable = table;
            }
            uint crc = 0xffffffffu;
            for(int i = 0; i < length; i++)
                crc = crcTable[(crc ^ data[offset + i]) & 0xff] ^ (crc >> 8);
            return crc ^ 0xffffffffu;
        }

        private static uint Adler32(byte[] data)
        {
            uint a = 1, b = 0;
            for(int i = 0; i < data.Length; i++)
            {
                a = (a + data[i]) % 65521;
                b = (b + a) % 65521;
            }
            return (b << 16) | a;
        }

        private static void WriteUInt32BigEndian(Stream stream, uint value)
        {
            stream.WriteByte((byte)(value >> 24));
            stream.WriteByte((byte)(value >> 16));
            stream.WriteByte((byte)(value >> 8));
            stream.WriteByte((byte)value);
        }

        private static void WriteInt32BigEndian(byte[] buffer, int offset, int value)
        {
            buffer[offset] = (byte)(value >> 24);
            buffer[offset + 1] = (byte)(value >> 16);
            buffer[offset + 2] = (byte)(value >> 8);
            buffer[offset + 3] = (byte)value;
        }

        private static uint ReadUInt32BigEndian(byte[] data, int offset)
        {
            return ((uint)data[offset] << 24) | ((uint)data[offset + 1] << 16) |
                   ((uint)data[offset + 2] << 8) | data[offset + 3];
        }
    }

    [Serializable]
    public sealed class VisualPixelDiff
    {
        public bool dimensionsMatch;
        public int beforeWidth, beforeHeight, afterWidth, afterHeight;
        public int changedPixels, maxChannelDelta, tolerance;
        public double changedRatio, meanAbsDelta;
        public bool hasChangeBounds;
        public int changeX, changeY, changeWidth, changeHeight;
        public string classification;
    }

    public static class VisualImageMath
    {
        public static VisualRgbaImage FitDownscale(VisualRgbaImage source, int maxDimension)
        {
            if(source == null) throw new ArgumentNullException(nameof(source));
            if(maxDimension < 1 || maxDimension > VisualRgbaImage.MaxDimension)
                throw new ArgumentOutOfRangeException(nameof(maxDimension));
            int maxSide = Math.Max(source.Width, source.Height);
            if(maxSide <= maxDimension) return source;

            double scale = maxDimension / (double)maxSide;
            int width = Math.Max(1, (int)Math.Round(source.Width * scale, MidpointRounding.AwayFromZero));
            int height = Math.Max(1, (int)Math.Round(source.Height * scale, MidpointRounding.AwayFromZero));
            if(width > maxDimension) width = maxDimension;
            if(height > maxDimension) height = maxDimension;
            byte[] pixels = new byte[width * height * 4];
            double xScale = source.Width / (double)width;
            double yScale = source.Height / (double)height;

            for(int dy = 0; dy < height; dy++)
            {
                double sy0 = dy * yScale;
                double sy1 = (dy + 1) * yScale;
                int iy0 = Math.Max(0, (int)Math.Floor(sy0));
                int iy1 = Math.Min(source.Height, (int)Math.Ceiling(sy1));
                for(int dx = 0; dx < width; dx++)
                {
                    double sx0 = dx * xScale;
                    double sx1 = (dx + 1) * xScale;
                    int ix0 = Math.Max(0, (int)Math.Floor(sx0));
                    int ix1 = Math.Min(source.Width, (int)Math.Ceiling(sx1));
                    double r = 0, g = 0, b = 0, a = 0, weightSum = 0;
                    for(int sy = iy0; sy < iy1; sy++)
                    {
                        double wy = Math.Min(sy + 1, sy1) - Math.Max(sy, sy0);
                        if(wy <= 0) continue;
                        for(int sx = ix0; sx < ix1; sx++)
                        {
                            double wx = Math.Min(sx + 1, sx1) - Math.Max(sx, sx0);
                            if(wx <= 0) continue;
                            double w = wx * wy;
                            int p = (sy * source.Width + sx) * 4;
                            r += source.Pixels[p] * w;
                            g += source.Pixels[p + 1] * w;
                            b += source.Pixels[p + 2] * w;
                            a += source.Pixels[p + 3] * w;
                            weightSum += w;
                        }
                    }
                    if(weightSum <= 0) weightSum = 1;
                    int o = (dy * width + dx) * 4;
                    pixels[o] = ClampByte(r / weightSum);
                    pixels[o + 1] = ClampByte(g / weightSum);
                    pixels[o + 2] = ClampByte(b / weightSum);
                    pixels[o + 3] = ClampByte(a / weightSum);
                }
            }
            return new VisualRgbaImage(width, height, pixels);
        }

        private static byte ClampByte(double value)
        {
            double rounded = Math.Round(value, MidpointRounding.AwayFromZero);
            if(rounded < 0) return 0;
            if(rounded > 255) return 255;
            return (byte)rounded;
        }

        public static int AverageLuma(VisualRgbaImage image)
        {
            if(image == null) throw new ArgumentNullException(nameof(image));
            long pixels = (long)image.Width * image.Height;
            long total = 0;
            byte[] data = image.Pixels;
            for(int i = 0; i < data.Length; i += 4)
                total += 2126L * data[i] + 7152L * data[i + 1] + 722L * data[i + 2];
            double average = total / (pixels * 10000.0);
            int rounded = (int)Math.Round(average, MidpointRounding.AwayFromZero);
            if(rounded < 0) return 0;
            if(rounded > 255) return 255;
            return rounded;
        }

        public static VisualPixelDiff Diff(VisualRgbaImage before, VisualRgbaImage after, int tolerance = 0)
        {
            if(before == null) throw new ArgumentNullException(nameof(before));
            if(after == null) throw new ArgumentNullException(nameof(after));
            if(tolerance < 0 || tolerance > 255) throw new ArgumentOutOfRangeException(nameof(tolerance));
            var diff = new VisualPixelDiff {
                beforeWidth = before.Width, beforeHeight = before.Height,
                afterWidth = after.Width, afterHeight = after.Height,
                tolerance = tolerance
            };
            if(before.Width != after.Width || before.Height != after.Height)
            {
                diff.dimensionsMatch = false;
                diff.changedPixels = -1;
                diff.maxChannelDelta = -1;
                diff.changedRatio = -1;
                diff.meanAbsDelta = -1;
                diff.hasChangeBounds = false;
                diff.classification = "dimensions-differ";
                return diff;
            }
            diff.dimensionsMatch = true;
            int width = before.Width, height = before.Height;
            int totalPixels = checked(width * height);
            int changed = 0, maxDelta = 0;
            long deltaSum = 0;
            int minX = int.MaxValue, minY = int.MaxValue, maxX = -1, maxY = -1;
            byte[] a = before.Pixels, b = after.Pixels;
            for(int y = 0; y < height; y++)
            {
                for(int x = 0; x < width; x++)
                {
                    int p = (y * width + x) * 4;
                    int dr = Math.Abs(a[p] - b[p]);
                    int dg = Math.Abs(a[p + 1] - b[p + 1]);
                    int db = Math.Abs(a[p + 2] - b[p + 2]);
                    int da = Math.Abs(a[p + 3] - b[p + 3]);
                    int pixelMax = Math.Max(Math.Max(dr, dg), Math.Max(db, da));
                    if(pixelMax > maxDelta) maxDelta = pixelMax;
                    deltaSum += dr + dg + db + da;
                    if(pixelMax > tolerance)
                    {
                        changed++;
                        if(x < minX) minX = x;
                        if(x > maxX) maxX = x;
                        if(y < minY) minY = y;
                        if(y > maxY) maxY = y;
                    }
                }
            }
            diff.changedPixels = changed;
            diff.maxChannelDelta = maxDelta;
            diff.changedRatio = changed / (double)totalPixels;
            diff.meanAbsDelta = deltaSum / (totalPixels * 4.0);
            if(changed > 0)
            {
                diff.hasChangeBounds = true;
                diff.changeX = minX;
                diff.changeY = minY;
                diff.changeWidth = maxX - minX + 1;
                diff.changeHeight = maxY - minY + 1;
            }
            diff.classification = changed == 0 ? "identical" :
                diff.changedRatio <= .05 ? "minor-change" : "substantial-change";
            return diff;
        }
    }

    public static class VisualCaptureHash
    {
        public static string Sha256Hex(byte[] data)
        {
            if(data == null) throw new ArgumentNullException(nameof(data));
            using(var sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(data);
                var builder = new StringBuilder(hash.Length * 2);
                for(int i = 0; i < hash.Length; i++) builder.Append(hash[i].ToString("x2"));
                return builder.ToString();
            }
        }
    }
}
