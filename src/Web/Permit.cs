using Microsoft.EntityFrameworkCore;

namespace Web;

public class Permit
{
    public required string Id { get; set; }
    public required string Number { get; set; }
    public string Status { get; set; } = "";
    public string Type { get; set; } = "";
    public DateOnly Applied { get; set; }
    public DateOnly Issued { get; set; }
    public int DaysToIssue { get; set; }
    public int? CommunityArea { get; set; }
    public decimal? ReportedCost { get; set; }
    public required string Description { get; set; }
    // Read out of the description text; null when the text does not say.
    public double? ArrayKw { get; set; }
    public double? InverterKw { get; set; }
    public double? BatteryKwh { get; set; }
    public string? Roof { get; set; }
    /// <summary>Why the size should be checked by a person, or null.</summary>
    public string? SizeWarning { get; set; }
    public List<Note> Notes { get; set; } = [];
}

public class Note
{
    public int Id { get; set; }
    public required string PermitId { get; set; }
    public required string Text { get; set; }
    public DateTime Created { get; set; }
}

public class Db(DbContextOptions<Db> options) : DbContext(options)
{
    public DbSet<Permit> Permits => Set<Permit>();
    public DbSet<Note> Notes => Set<Note>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Permit>().HasIndex(p => p.Issued);
        b.Entity<Permit>().HasIndex(p => p.ArrayKw);
        b.Entity<Permit>().Property(p => p.ReportedCost).HasConversion<double?>();
        b.Entity<Permit>().HasMany(p => p.Notes).WithOne().HasForeignKey(n => n.PermitId);
        b.Entity<Note>().Property(n => n.Text).HasMaxLength(500);
    }
}
