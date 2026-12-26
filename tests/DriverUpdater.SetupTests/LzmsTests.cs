using System.ComponentModel;
using DriverUpdater.Setup;
using Xunit;

public sealed class LzmsTests
{
    // Noise, twice: the second half can only shrink if what repeats far away is found.
    static byte[] Sample()
    {
        var noise = new byte[2 << 20];
        new Random(1).NextBytes(noise);
        return noise.Concat(noise).ToArray();
    }

    [Fact]
    public void What_is_packed_comes_back_the_same()
    {
        var data = Sample();
        var packed = Lzms.Compress(data);
        Assert.True(packed.Length < data.Length * 0.6, $"{packed.Length} octets sur {data.Length}");
        Assert.True(data.SequenceEqual(Lzms.Decompress(packed)));
    }

    [Fact]
    public void A_cut_package_is_refused()
    {
        var packed = Lzms.Compress(Sample());
        Assert.Throws<Win32Exception>(() => Lzms.Decompress(packed.Take(packed.Length / 2).ToArray()));
    }
}
