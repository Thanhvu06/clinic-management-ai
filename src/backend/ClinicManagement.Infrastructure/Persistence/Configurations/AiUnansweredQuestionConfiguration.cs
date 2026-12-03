using ClinicManagement.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClinicManagement.Infrastructure.Persistence.Configurations;

public class AiUnansweredQuestionConfiguration : IEntityTypeConfiguration<AiUnansweredQuestion>
{
    public void Configure(EntityTypeBuilder<AiUnansweredQuestion> builder)
    {
        builder.ToTable("AiUnansweredQuestions");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Channel).IsRequired().HasMaxLength(32);
        builder.Property(x => x.Role).IsRequired().HasMaxLength(32);
        builder.Property(x => x.Outcome).IsRequired().HasMaxLength(16);
        builder.Property(x => x.IntentGroup).IsRequired().HasMaxLength(64);
        builder.Property(x => x.MaskedQuestion).IsRequired().HasMaxLength(500);
        builder.Property(x => x.Fingerprint).IsRequired().HasMaxLength(500);
        builder.HasIndex(x => x.OccurredAtUtc);
        builder.HasIndex(x => new { x.Fingerprint, x.OccurredAtUtc });
    }
}
