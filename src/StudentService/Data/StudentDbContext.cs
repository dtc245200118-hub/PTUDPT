using Microsoft.EntityFrameworkCore;
using StudentService.Entities;

namespace StudentService.Data;

public sealed class StudentDbContext(DbContextOptions<StudentDbContext> options) : DbContext(options)
{
    public DbSet<StudentEntity> Students => Set<StudentEntity>();
    public DbSet<EnrollmentEntity> Enrollments => Set<EnrollmentEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<StudentEntity>(entity =>
        {
            entity.ToTable("students");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.StudentCode).HasMaxLength(32).IsRequired();
            entity.Property(x => x.FullName).HasMaxLength(150).IsRequired();
            entity.Property(x => x.Email).HasMaxLength(150).IsRequired();
            entity.Property(x => x.Major).HasMaxLength(120).IsRequired();
            entity.Property(x => x.AcademicStatus).HasMaxLength(32).IsRequired();
            entity.HasIndex(x => x.StudentCode).IsUnique();
            entity.HasIndex(x => x.Email).IsUnique();
        });

        modelBuilder.Entity<EnrollmentEntity>(entity =>
        {
            entity.ToTable("enrollments");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.CourseCode).HasMaxLength(32).IsRequired();
            entity.Property(x => x.Semester).HasMaxLength(32).IsRequired();
            entity.Property(x => x.Status).HasMaxLength(32).IsRequired();
            entity.Property(x => x.LetterGrade).HasMaxLength(8);
            entity.HasIndex(x => new { x.StudentId, x.CourseId, x.Semester });
            entity.HasOne(x => x.Student)
                .WithMany(s => s.Enrollments)
                .HasForeignKey(x => x.StudentId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
