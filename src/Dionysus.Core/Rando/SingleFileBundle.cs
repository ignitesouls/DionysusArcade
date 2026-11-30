// SPDX-License-Identifier: GPL-3.0-only
using System.IO.Compression;
using System.Text;

namespace Dionysus.Core.Rando;

// Extracts the files bundled inside a .NET single-file app, such as Matt's EldenRingRandomizer.exe.
// Layout as written by Microsoft.NET.HostModel's Bundler (dotnet/runtime).
public static class SingleFileBundle
{
    // The bundle marker; the 8 bytes before it hold the offset of the bundle header
    private static readonly byte[] Signature =
    {
        0x8b, 0x12, 0x02, 0xb9, 0x6a, 0x61, 0x20, 0x38,
        0x72, 0x7b, 0x93, 0x02, 0x14, 0xd7, 0xa0, 0x32,
        0x13, 0xf5, 0xb9, 0xe6, 0xef, 0xae, 0x33, 0x18,
        0xee, 0x3b, 0x2d, 0xce, 0x24, 0xb3, 0x6a, 0xae,
    };

    public static int Extract(string exePath, string targetDir)
    {
        byte[] exe = File.ReadAllBytes(exePath);
        int at = exe.AsSpan().IndexOf(Signature);
        long headerOffset = at >= 8 ? BitConverter.ToInt64(exe, at - 8) : 0;
        if (headerOffset <= 0 || headerOffset >= exe.Length)
        {
            throw new InvalidDataException($"{Path.GetFileName(exePath)} isn't a .NET single-file app.");
        }

        using var reader = new BinaryReader(new MemoryStream(exe), Encoding.UTF8);
        reader.BaseStream.Position = headerOffset;
        uint major = reader.ReadUInt32();
        reader.ReadUInt32();                       // minor version
        int count = reader.ReadInt32();
        reader.ReadString();                       // bundle ID
        if (major >= 2)
        {
            reader.ReadInt64(); reader.ReadInt64(); // deps.json offset and size
            reader.ReadInt64(); reader.ReadInt64(); // runtimeconfig.json offset and size
            reader.ReadUInt64();                    // flags
        }

        string temp = targetDir + ".partial";
        if (Directory.Exists(temp)) Directory.Delete(temp, true);
        string tempRoot = Path.GetFullPath(temp) + Path.DirectorySeparatorChar;

        for (int i = 0; i < count; i++)
        {
            long offset = reader.ReadInt64();
            long size = reader.ReadInt64();
            long compressedSize = major >= 6 ? reader.ReadInt64() : 0;
            reader.ReadByte();                     // file type
            string relativePath = reader.ReadString();

            string destination = Path.GetFullPath(Path.Combine(temp, relativePath));
            if (!destination.StartsWith(tempRoot, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"Unsafe path in bundle: {relativePath}");
            }
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            using FileStream output = File.Create(destination);
            if (compressedSize > 0)
            {
                using var deflate = new DeflateStream(new MemoryStream(exe, (int)offset, (int)compressedSize), CompressionMode.Decompress);
                deflate.CopyTo(output);
            }
            else
            {
                output.Write(exe, (int)offset, (int)size);
            }
        }

        if (Directory.Exists(targetDir)) Directory.Delete(targetDir, true);
        Directory.Move(temp, targetDir);
        return count;
    }
}