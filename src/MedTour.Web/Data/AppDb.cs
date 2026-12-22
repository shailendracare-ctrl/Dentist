using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace MedTour.Web.Data;

public class AppDb(DbContextOptions<AppDb> options) : IdentityDbContext<AppUser>(options)
{
    public DbSet<DoctorProfile> Doctors => Set<DoctorProfile>();
    public DbSet<Clinic> Clinics => Set<Clinic>();
    public DbSet<DoctorDocument> Documents => Set<DoctorDocument>();
    public DbSet<DoctorReview> DoctorReviews => Set<DoctorReview>();
    public DbSet<PatientCase> Cases => Set<PatientCase>();
    public DbSet<ShortlistEntry> Shortlist => Set<ShortlistEntry>();
    public DbSet<VideoCall> Calls => Set<VideoCall>();
    public DbSet<CaseReport> CaseReports => Set<CaseReport>();
    public DbSet<Testimonial> Testimonials => Set<Testimonial>();
    public DbSet<Treatment> Treatments => Set<Treatment>();
    public DbSet<FormQuestion> FormQuestions => Set<FormQuestion>();
    public DbSet<CaseForm> CaseForms => Set<CaseForm>();
    public DbSet<CaseFormItem> CaseFormItems => Set<CaseFormItem>();
    public DbSet<Partner> Partners => Set<Partner>();
    public DbSet<Setting> Settings => Set<Setting>();
    public DbSet<LoginCode> LoginCodes => Set<LoginCode>();
    public DbSet<AuditEntry> Audit => Set<AuditEntry>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);
        b.Entity<Setting>().HasKey(s => s.Key);
        b.Entity<DoctorProfile>().HasIndex(d => d.UserId).IsUnique();
        b.Entity<DoctorProfile>().HasMany(d => d.Clinics).WithMany(c => c.Doctors);
        b.Entity<DoctorTreatment>().HasKey(t => new { t.DoctorProfileId, t.TreatmentId });
        b.Entity<LoginCode>().HasIndex(c => c.UserId);
        b.Entity<PatientCase>().HasIndex(c => c.Code).IsUnique();
        b.Entity<VideoCall>().HasOne(v => v.Doctor).WithMany().HasForeignKey(v => v.DoctorProfileId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<ShortlistEntry>().HasIndex(e => new { e.PatientCaseId, e.DoctorProfileId }).IsUnique();
        b.Entity<ShortlistEntry>().HasOne(e => e.Doctor).WithMany().HasForeignKey(e => e.DoctorProfileId).OnDelete(DeleteBehavior.Restrict);
        // An account with applications cannot be deleted from under them.
        b.Entity<PatientCase>().HasOne(c => c.Patient).WithMany().HasForeignKey(c => c.PatientUserId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<PatientCase>().HasOne(c => c.PreferredDoctor).WithMany().HasForeignKey(c => c.PreferredDoctorId).OnDelete(DeleteBehavior.ClientSetNull);
    }
}
