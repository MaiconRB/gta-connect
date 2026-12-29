using System.Text;
using GtaConnect.Application.Common;

namespace GtaConnect.Application.Tests.Common;

public class ImageSignatureTests
{
    [Theory]
    [InlineData("FFD8FFE000104A4649460001", ".jpg")]
    [InlineData("89504E470D0A1A0A0000000D", ".png")]
    [InlineData("524946460000000057454250", ".webp")]
    [InlineData("524946460000000057415645", null)] // RIFF, mas é WAV
    [InlineData("474946383961010001000000", null)] // GIF
    [InlineData("FFD8FF", null)] // curto demais
    public async Task DetectExtensionAsync_DecidePeloConteudo(string hex, string? expected)
    {
        using var stream = new MemoryStream(Convert.FromHexString(hex));

        Assert.Equal(expected, await ImageSignature.DetectExtensionAsync(stream));
        Assert.Equal(0, stream.Position);
    }

    [Fact]
    public async Task DetectExtensionAsync_ComHtml_DevolveNull()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("<html><script>alert(1)</script></html>"));

        Assert.Null(await ImageSignature.DetectExtensionAsync(stream));
    }
}
