using System.Buffers.Binary;
using System.IO.Compression;

namespace BBG.Rides.Infrastructure.Maps;

/// <summary>
/// Heights in a "terrarium" map tile: a 256 × 256 PNG whose colours are metres (red × 256 + green + blue / 256 − 32768).
/// Reads just the kind of PNG these tiles are (8-bit RGB or RGBA, not interlaced), so no image library is needed.
/// </summary>
internal sealed class TerrainTile
{
    public const int Size = 256;
    private readonly float[] _metres;

    private TerrainTile(float[] metres) => _metres = metres;

    /// <summary>The height at a position in the tile (0 to 256), between its four nearest pixels.</summary>
    public double At(double x, double y)
    {
        x = Math.Clamp(x - 0.5, 0, Size - 1);
        y = Math.Clamp(y - 0.5, 0, Size - 1);
        int x0 = (int)x, y0 = (int)y, x1 = Math.Min(x0 + 1, Size - 1), y1 = Math.Min(y0 + 1, Size - 1);
        double fx = x - x0, fy = y - y0;
        return (_metres[y0 * Size + x0] * (1 - fx) + _metres[y0 * Size + x1] * fx) * (1 - fy)
             + (_metres[y1 * Size + x0] * (1 - fx) + _metres[y1 * Size + x1] * fx) * fy;
    }

    public static TerrainTile Read(byte[] png)
    {
        ReadOnlySpan<byte> file = png;
        if (file.Length < 33 || !file[..8].SequenceEqual((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A])) throw new InvalidDataException("Not a PNG.");

        var channels = 0;
        using var packed = new MemoryStream();
        for (var at = 8; at + 12 <= file.Length;)
        {
            var length = BinaryPrimitives.ReadInt32BigEndian(file[at..]);
            if (length < 0 || at + 12 + length > file.Length) throw new InvalidDataException("The PNG is cut short.");
            var type = file.Slice(at + 4, 4);
            var data = file.Slice(at + 8, length);
            if (type.SequenceEqual("IHDR"u8))
            {
                channels = data[9] switch { 2 => 3, 6 => 4, _ => 0 };
                if (channels == 0 || data[8] != 8 || data[12] != 0
                    || BinaryPrimitives.ReadInt32BigEndian(data) != Size || BinaryPrimitives.ReadInt32BigEndian(data[4..]) != Size)
                    throw new InvalidDataException("Not a terrain tile.");
            }
            else if (type.SequenceEqual("IDAT"u8)) packed.Write(data);
            else if (type.SequenceEqual("IEND"u8)) break;
            at += 12 + length;
        }
        if (channels == 0) throw new InvalidDataException("Not a terrain tile.");

        packed.Position = 0;
        using var pixels = new ZLibStream(packed, CompressionMode.Decompress);
        var metres = new float[Size * Size];
        byte[] row = new byte[Size * channels], above = new byte[Size * channels];
        for (var y = 0; y < Size; y++)
        {
            var filter = pixels.ReadByte();
            pixels.ReadExactly(row);
            for (var i = 0; i < row.Length; i++)
            {
                int left = i >= channels ? row[i - channels] : 0, up = above[i], corner = i >= channels ? above[i - channels] : 0;
                row[i] += (byte)(filter switch
                {
                    0 => 0,
                    1 => left,
                    2 => up,
                    3 => (left + up) / 2,
                    4 => Paeth(left, up, corner),
                    _ => throw new InvalidDataException("Unknown PNG filter.")
                });
            }
            for (var x = 0; x < Size; x++)
                metres[y * Size + x] = row[x * channels] * 256f + row[x * channels + 1] + row[x * channels + 2] / 256f - 32768f;
            (row, above) = (above, row);
        }
        return new TerrainTile(metres);
    }

    private static int Paeth(int left, int up, int corner)
    {
        var guess = left + up - corner;
        int a = Math.Abs(guess - left), b = Math.Abs(guess - up), c = Math.Abs(guess - corner);
        return a <= b && a <= c ? left : b <= c ? up : corner;
    }
}
