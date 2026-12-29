namespace GtaConnect.Application.Common;

/// <summary>
/// Reconhece JPEG, PNG e WebP pelos primeiros bytes. O nome do arquivo e o Content-Type vêm do
/// cliente e podem dizer qualquer coisa — só o conteúdo decide.
/// </summary>
public static class ImageSignature
{
    private const int HeaderLength = 12;

    /// <summary>Devolve a extensão correspondente ao conteúdo, ou null se não for uma imagem aceita. Rebobina o stream.</summary>
    public static async Task<string?> DetectExtensionAsync(Stream content, CancellationToken cancellationToken = default)
    {
        var header = new byte[HeaderLength];
        content.Position = 0;
        var read = await content.ReadAtLeastAsync(header, HeaderLength, throwOnEndOfStream: false, cancellationToken);
        content.Position = 0;

        return read < HeaderLength ? null : Detect(header);
    }

    private static string? Detect(ReadOnlySpan<byte> header)
    {
        if (header.StartsWith<byte>([0xFF, 0xD8, 0xFF]))
        {
            return ".jpg";
        }

        if (header.StartsWith<byte>([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]))
        {
            return ".png";
        }

        return header.StartsWith("RIFF"u8) && header[8..].StartsWith("WEBP"u8) ? ".webp" : null;
    }
}
