using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace GtaConnect.Infrastructure.Persistence;

/// <summary>
/// O datetime2 do SQL Server não guarda o Kind, então toda data volta do banco como
/// Unspecified e o JSON sai sem o "Z" — o navegador lê como hora local e mostra o horário
/// errado. Todas as datas do projeto são gravadas em UTC; aqui só devolvemos essa informação.
/// </summary>
public class UtcDateTimeConverter : ValueConverter<DateTime, DateTime>
{
    public UtcDateTimeConverter()
        : base(value => value, value => DateTime.SpecifyKind(value, DateTimeKind.Utc))
    {
    }
}
