using EventManager.Events.Infrastructure.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EventManager.Events.Infrastructure.DataAccess.Configurations;

/// <summary>Задаёт уникальный ключ подтверждения в базе Events.</summary>
internal class ProcessedBookingConfirmationConfiguration : IEntityTypeConfiguration<ProcessedBookingConfirmation>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ProcessedBookingConfirmation> builder)
    {
        builder.ToTable("processed_booking_confirmations");
        builder.HasKey(confirmation => confirmation.BookingId);
        builder.Property(confirmation => confirmation.BookingId).HasColumnName("booking_id").ValueGeneratedNever();
    }
}
