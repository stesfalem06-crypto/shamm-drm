using System.Diagnostics;
using Watermark.Core;
using Xunit;

namespace Watermark.Tests;

public class MarkRoundtripTests
{
    [Fact]
    public void ShopList_ParsesLinesAndCsv()
    {
        var shops = ShopList.ParseText("Alpha Shop\nBeta Shop\nAlpha Shop\n");
        Assert.Equal(new[] { "Alpha Shop", "Beta Shop" }, shops);

        var csv = ShopList.ParseText("shop,city\nMerkato Films,Addis\nPiazza Movies,Addis\n");
        Assert.Equal(new[] { "Merkato Films", "Piazza Movies" }, csv);
    }

    [Fact]
    public void KeyFile_Roundtrip()
    {
        var key = MarkCrypto.GenerateKey();
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".shwmkey");
        try
        {
            KeyFile.Export(path, key, "owner-secret");
            var restored = KeyFile.Import(path, "owner-secret");
            Assert.Equal(key, restored);
            Assert.Throws<System.Security.Cryptography.CryptographicException>(() => KeyFile.Import(path, "wrong"));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Theory]
    [InlineData("mp4")]
    [InlineData("mkv")]
    [InlineData("avi")]
    public void Mark_Copy_Read_And_Unmarked(string ext)
    {
        if (!HasFfmpeg())
            return;

        var work = Path.Combine(Path.GetTempPath(), "shwm-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        try
        {
            var source = Path.Combine(work, "sample." + ext);
            MakeSample(source, ext);

            var unmarked = ContainerMarker.Read(source, MarkCrypto.GenerateKey());
            Assert.Equal(ReadStatus.NoCode, unmarked.Status);

            var key = MarkCrypto.GenerateKey();
            var marked = Path.Combine(work, "marked." + ext);
            var engine = new MarkEngine(key);
            engine.MarkOne(source, marked, "Test Shop");

            var copy = Path.Combine(work, "copy." + ext);
            File.Copy(marked, copy);

            var read = ContainerMarker.Read(copy, key);
            Assert.Equal(ReadStatus.Found, read.Status);
            Assert.Equal("Test Shop", read.Payload!.Shop);
            Assert.Equal("sample." + ext, read.Payload.Movie);

            var wrongKey = ContainerMarker.Read(copy, MarkCrypto.GenerateKey());
            Assert.Equal(ReadStatus.Damaged, wrongKey.Status);

            TamperEnvelope(copy);
            var damaged = ContainerMarker.Read(copy, key);
            Assert.Equal(ReadStatus.Damaged, damaged.Status);
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }

    private static void TamperEnvelope(string path)
    {
        var data = File.ReadAllBytes(path);
        var magic = "SHWM"u8.ToArray();
        var index = data.AsSpan().LastIndexOf(magic);
        Assert.True(index >= 0, "Marked file should contain the envelope magic.");
        data[index + 20] ^= 0xFF;
        File.WriteAllBytes(path, data);
    }

    private static bool HasFfmpeg()
    {
        try
        {
            var p = Process.Start(new ProcessStartInfo
            {
                FileName = "ffmpeg",
                Arguments = "-version",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false
            });
            p!.WaitForExit(5000);
            return p.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    private static void MakeSample(string path, string ext)
    {
        var args = ext switch
        {
            "mp4" => $"-y -f lavfi -i testsrc=duration=1:size=320x240:rate=25 -f lavfi -i sine=duration=1 -c:v libx264 -pix_fmt yuv420p -c:a aac -shortest \"{path}\"",
            "mkv" => $"-y -f lavfi -i testsrc=duration=1:size=320x240:rate=25 -f lavfi -i sine=duration=1 -c:v libx264 -pix_fmt yuv420p -c:a aac -shortest \"{path}\"",
            "avi" => $"-y -f lavfi -i testsrc=duration=1:size=320x240:rate=25 -f lavfi -i sine=duration=1 -c:v mpeg4 -c:a mp3 -shortest \"{path}\"",
            _ => throw new ArgumentOutOfRangeException(nameof(ext))
        };

        var p = Process.Start(new ProcessStartInfo
        {
            FileName = "ffmpeg",
            Arguments = args,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        })!;
        var err = p.StandardError.ReadToEnd();
        p.WaitForExit();
        if (p.ExitCode != 0 || !File.Exists(path))
            throw new InvalidOperationException("ffmpeg failed: " + err);
    }
}
