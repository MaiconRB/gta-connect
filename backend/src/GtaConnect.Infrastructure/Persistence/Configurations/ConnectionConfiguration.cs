using GtaConnect.Domain.Entities;
using GtaConnect.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GtaConnect.Infrastructure.Persistence.Configurations;

public class ConnectionConfiguration : IEntityTypeConfiguration<Connection>
{
    public void Configure(EntityTypeBuilder<Connection> builder)
    {
        builder.HasKey(c => c.Id);

        builder.Property(c => c.RequesterProfileId).IsRequired();
        builder.Property(c => c.AddresseeProfileId).IsRequired();
        builder.Property(c => c.Status).IsRequired();
        builder.Property(c => c.CreatedAtUtc).IsRequired();

        // Rede de segurança contra corrida — a checagem "já existe pedido nos dois
        // sentidos" roda na Application antes de criar (ver ConnectionService).
        // Recusadas ficam fora do índice: pedir de novo depois de uma recusa cria outra
        // linha para o mesmo par, e sem o filtro isso estourava como erro 500.
        builder.HasIndex(c => new { c.RequesterProfileId, c.AddresseeProfileId })
            .IsUnique()
            .HasFilter($"\"{nameof(Connection.Status)}\" <> {(int)ConnectionStatus.Declined}");

        // Sustenta a listagem de "pedidos recebidos" (filtro por AddresseeProfileId).
        builder.HasIndex(c => c.AddresseeProfileId);
    }
}
