using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TaskFlow.Domain.Entities;

namespace TaskFlow.Infrastructure.Persistence.Configurations;

internal sealed class TaskItemConfiguration : IEntityTypeConfiguration<TaskItem>
{
    public void Configure(EntityTypeBuilder<TaskItem> b)
    {
        b.ToTable("Tasks");
        b.HasKey(t => t.Id);
        b.Property(t => t.Id).ValueGeneratedNever();
        b.Property(t => t.Title).HasMaxLength(TaskItem.MaxTitleLength).IsRequired();
        b.Property(t => t.Description).HasMaxLength(TaskItem.MaxDescriptionLength);
        b.Property(t => t.AiSummary).HasMaxLength(1000);
        b.Property(t => t.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(t => t.Priority).HasConversion<string>().HasMaxLength(20);

        b.HasOne<User>().WithMany().HasForeignKey(t => t.OwnerId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(t => new { t.OwnerId, t.Status });
        b.HasIndex(t => new { t.OwnerId, t.DueDateUtc });

        b.HasMany(t => t.Subtasks).WithOne().HasForeignKey(s => s.TaskItemId).OnDelete(DeleteBehavior.Cascade);
        b.Navigation(t => t.Subtasks).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class SubtaskConfiguration : IEntityTypeConfiguration<Subtask>
{
    public void Configure(EntityTypeBuilder<Subtask> b)
    {
        b.ToTable("Subtasks");
        b.HasKey(s => s.Id);
        b.Property(s => s.Id).ValueGeneratedNever();
        b.Property(s => s.Title).HasMaxLength(200).IsRequired();
    }
}
