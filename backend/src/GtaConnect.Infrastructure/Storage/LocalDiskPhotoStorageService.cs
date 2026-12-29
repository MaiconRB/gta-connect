using GtaConnect.Application.Common.Interfaces;
using Microsoft.AspNetCore.Hosting;

namespace GtaConnect.Infrastructure.Storage;

/// <summary>
/// Salva fotos de avatar em disco, dentro de wwwroot/uploads/avatars — servido depois
/// via UseStaticFiles() na Api. wwwroot pode não existir ainda num clone limpo do repo,
/// então a pasta é criada aqui mesmo, na primeira gravação.
/// </summary>
public class LocalDiskPhotoStorageService : IPhotoStorageService
{
    private readonly IWebHostEnvironment _environment;

    public LocalDiskPhotoStorageService(IWebHostEnvironment environment)
    {
        _environment = environment;
    }

    public Task<string> SaveAvatarAsync(Stream content, string fileName, CancellationToken cancellationToken = default) =>
        SavePhotoAsync(content, fileName, "avatars", cancellationToken);

    public Task<string> SavePostPhotoAsync(Stream content, string fileName, CancellationToken cancellationToken = default) =>
        SavePhotoAsync(content, fileName, "posts", cancellationToken);

    public Task DeleteAsync(string relativePath, CancellationToken cancellationToken = default)
    {
        var uploadsRoot = Path.GetFullPath(Path.Combine(WebRootPath, "uploads")) + Path.DirectorySeparatorChar;
        var fullPath = Path.GetFullPath(Path.Combine(WebRootPath, relativePath.TrimStart('/')));

        // O caminho vem do banco, mas nunca apagar nada fora de uploads/ não custa nada.
        if (fullPath.StartsWith(uploadsRoot, StringComparison.Ordinal) && File.Exists(fullPath))
        {
            File.Delete(fullPath);
        }

        return Task.CompletedTask;
    }

    private string WebRootPath => _environment.WebRootPath ?? Path.Combine(_environment.ContentRootPath, "wwwroot");

    private async Task<string> SavePhotoAsync(Stream content, string fileName, string subfolder, CancellationToken cancellationToken)
    {
        var directory = Path.Combine(WebRootPath, "uploads", subfolder);
        Directory.CreateDirectory(directory);

        // Nunca reaproveita o nome vindo do cliente além da extensão — evita colisão,
        // overwrite acidental e path traversal.
        var extension = Path.GetExtension(fileName);
        var generatedFileName = $"{Guid.NewGuid()}{extension}";
        var fullPath = Path.Combine(directory, generatedFileName);

        await using (var fileStream = File.Create(fullPath))
        {
            await content.CopyToAsync(fileStream, cancellationToken);
        }

        return $"/uploads/{subfolder}/{generatedFileName}";
    }
}
