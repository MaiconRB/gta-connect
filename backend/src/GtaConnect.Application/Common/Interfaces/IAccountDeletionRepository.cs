namespace GtaConnect.Application.Common.Interfaces;

public interface IAccountDeletionRepository
{
    /// <summary>
    /// Apaga a conta e tudo que pertence a ela numa transação só, e devolve os caminhos das fotos
    /// que ficaram sem dono. As notas que a pessoa deu continuam valendo para quem as recebeu,
    /// sem o comentário e sem vínculo com um perfil existente.
    /// </summary>
    Task<IReadOnlyList<string>> DeleteAccountAsync(Guid userId, CancellationToken cancellationToken = default);
}
