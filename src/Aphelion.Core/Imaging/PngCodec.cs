using System;
using System.IO;
using System.IO.Compression;
using Aphelion.Rendering;

namespace Aphelion.Imaging;

/// <summary>Dependency-free PNG reader/writer. Reads non-interlaced PNGs (all color types, 1-16 bit); writes RGBA8.</summary>
public static class PngCodec
{
    static readonly byte[] Signature = { 137, 80, 78, 71, 13, 10, 26, 10 };

    public static Texture2D Decode(byte[] data, string name = "png")
    {
        if (data.Length < 8) throw new InvalidDataException("Not a PNG file.");
        for (int i = 0; i < 8; i++) if (data[i] != Signature[i]) throw new InvalidDataException("Not a PNG file.");

        int pos = 8, width = 0, height = 0, bitDepth = 0, colorType = 0, interlace = 0;
        byte[]? palette = null, trns = null;
        using var idat = new MemoryStream();

        while (pos + 8 <= data.Length)
        {
            int len = ReadInt(data, pos);
            string type = System.Text.Encoding.ASCII.GetString(data, pos + 4, 4);
            int body = pos + 8;
            if (len < 0 || body + len > data.Length) throw new InvalidDataException("Truncated PNG chunk.");
            switch (type)
            {
                case "IHDR":
                    width = ReadInt(data, body); height = ReadInt(data, body + 4);
                    bitDepth = data[body + 8]; colorType = data[body + 9]; interlace = data[body + 12];
                    break;
                case "PLTE": palette = new byte[len]; Array.Copy(data, body, palette, 0, len); break;
                case "tRNS": trns = new byte[len]; Array.Copy(data, body, trns, 0, len); break;
                case "IDAT": idat.Write(data, body, len); break;
            }
            pos = body + len + 4; // skip CRC
            if (type == "IEND") break;
        }
        if (width <= 0 || height <= 0) throw new InvalidDataException("PNG has no IHDR.");
        if (interlace != 0) throw new NotSupportedException("Interlaced PNGs are not supported.");

        int channels = colorType switch { 0 => 1, 2 => 3, 3 => 1, 4 => 2, 6 => 4, _ => throw new NotSupportedException("PNG color type " + colorType) };
        int bitsPerPixel = channels * bitDepth;
        int bpp = Math.Max(1, bitsPerPixel / 8);
        int stride = (width * bitsPerPixel + 7) / 8;

        idat.Position = 0;
        var raw = new byte[(stride + 1) * height];
        using (var z = new ZLibStream(idat, CompressionMode.Decompress))
        {
            int read = 0;
            while (read < raw.Length) { int n = z.Read(raw, read, raw.Length - read); if (n <= 0) break; read += n; }
            if (read < raw.Length) throw new InvalidDataException("PNG image data is truncated.");
        }

        var img = new byte[stride * height];
        for (int y = 0; y < height; y++)
        {
            int filter = raw[y * (stride + 1)];
            int src = y * (stride + 1) + 1, dst = y * stride, prev = (y - 1) * stride;
            for (int x = 0; x < stride; x++)
            {
                int a = x >= bpp ? img[dst + x - bpp] : 0;
                int b = y > 0 ? img[prev + x] : 0;
                int c = (x >= bpp && y > 0) ? img[prev + x - bpp] : 0;
                int v = raw[src + x];
                switch (filter)
                {
                    case 0: break;
                    case 1: v += a; break;
                    case 2: v += b; break;
                    case 3: v += (a + b) / 2; break;
                    case 4: v += Paeth(a, b, c); break;
                    default: throw new InvalidDataException("Bad PNG filter " + filter);
                }
                img[dst + x] = (byte)v;
            }
        }

        var rgba = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int o = (y * width + x) * 4;
                int row = y * stride;
                byte r, g, bl, al = 255;
                switch (colorType)
                {
                    case 0: r = g = bl = Sample(img, row, x, 0, 1, bitDepth); break;
                    case 2: r = Sample(img, row, x, 0, 3, bitDepth); g = Sample(img, row, x, 1, 3, bitDepth); bl = Sample(img, row, x, 2, 3, bitDepth); break;
                    case 3:
                        {
                            int idx = RawSample(img, row, x, 0, 1, bitDepth);
                            if (palette == null || idx * 3 + 2 >= palette.Length) throw new InvalidDataException("Bad palette index.");
                            r = palette[idx * 3]; g = palette[idx * 3 + 1]; bl = palette[idx * 3 + 2];
                            if (trns != null && idx < trns.Length) al = trns[idx];
                            break;
                        }
                    case 4: r = g = bl = Sample(img, row, x, 0, 2, bitDepth); al = Sample(img, row, x, 1, 2, bitDepth); break;
                    default: r = Sample(img, row, x, 0, 4, bitDepth); g = Sample(img, row, x, 1, 4, bitDepth); bl = Sample(img, row, x, 2, 4, bitDepth); al = Sample(img, row, x, 3, 4, bitDepth); break;
                }
                rgba[o] = r; rgba[o + 1] = g; rgba[o + 2] = bl; rgba[o + 3] = al;
            }
        return new Texture2D(width, height, rgba) { Name = name };
    }

    /// <summary>Raw sample value (not scaled to 8 bit).</summary>
    static int RawSample(byte[] img, int rowStart, int x, int channel, int channels, int bitDepth)
    {
        if (bitDepth == 8) return img[rowStart + x * channels + channel];
        if (bitDepth == 16) return (img[rowStart + (x * channels + channel) * 2] << 8) | img[rowStart + (x * channels + channel) * 2 + 1];
        int bitIndex = (x * channels + channel) * bitDepth;
        int b = img[rowStart + bitIndex / 8];
        int shift = 8 - bitDepth - (bitIndex % 8);
        return (b >> shift) & ((1 << bitDepth) - 1);
    }

    static byte Sample(byte[] img, int rowStart, int x, int channel, int channels, int bitDepth)
    {
        int v = RawSample(img, rowStart, x, channel, channels, bitDepth);
        if (bitDepth == 8) return (byte)v;
        if (bitDepth == 16) return (byte)(v >> 8);
        return (byte)(v * 255 / ((1 << bitDepth) - 1));
    }

    static int Paeth(int a, int b, int c)
    {
        int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        return (pa <= pb && pa <= pc) ? a : (pb <= pc ? b : c);
    }

    static int ReadInt(byte[] d, int p) => (d[p] << 24) | (d[p + 1] << 16) | (d[p + 2] << 8) | d[p + 3];

    // ------------------------------------------------------------------ encoder
    public static byte[] Encode(Texture2D tex)
    {
        using var ms = new MemoryStream();
        ms.Write(Signature, 0, 8);

        var ihdr = new byte[13];
        WriteInt(ihdr, 0, tex.Width); WriteInt(ihdr, 4, tex.Height);
        ihdr[8] = 8; ihdr[9] = 6; ihdr[10] = 0; ihdr[11] = 0; ihdr[12] = 0;
        WriteChunk(ms, "IHDR", ihdr);

        var raw = new byte[(tex.Width * 4 + 1) * tex.Height];
        for (int y = 0; y < tex.Height; y++)
        {
            raw[y * (tex.Width * 4 + 1)] = 0;
            Array.Copy(tex.Pixels, y * tex.Width * 4, raw, y * (tex.Width * 4 + 1) + 1, tex.Width * 4);
        }
        using var comp = new MemoryStream();
        using (var z = new ZLibStream(comp, CompressionLevel.Optimal, leaveOpen: true)) z.Write(raw, 0, raw.Length);
        WriteChunk(ms, "IDAT", comp.ToArray());
        WriteChunk(ms, "IEND", Array.Empty<byte>());
        return ms.ToArray();
    }

    static void WriteInt(byte[] d, int p, int v) { d[p] = (byte)(v >> 24); d[p + 1] = (byte)(v >> 16); d[p + 2] = (byte)(v >> 8); d[p + 3] = (byte)v; }

    static void WriteChunk(Stream s, string type, byte[] body)
    {
        var len = new byte[4]; WriteInt(len, 0, body.Length); s.Write(len, 0, 4);
        var t = System.Text.Encoding.ASCII.GetBytes(type);
        s.Write(t, 0, 4); s.Write(body, 0, body.Length);
        uint crc = Crc(t, 0xFFFFFFFFu); crc = Crc(body, crc) ^ 0xFFFFFFFFu;
        var c = new byte[4]; WriteInt(c, 0, unchecked((int)crc)); s.Write(c, 0, 4);
    }

    static uint[]? _table;
    static uint Crc(byte[] data, uint crc)
    {
        if (_table == null)
        {
            var t = new uint[256];
            for (uint n = 0; n < 256; n++) { uint c = n; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1; t[n] = c; }
            _table = t;
        }
        foreach (var b in data) crc = _table[(crc ^ b) & 0xFF] ^ (crc >> 8);
        return crc;
    }
}
