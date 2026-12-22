using MedTour.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace MedTour.Web.Services;

public record DoctorDetails(string Specialty, string RegistrationNumber, string MedicalCouncil, string Languages,
    string Qualifications, string Bio);

/// <summary>Who is acting, for the review history and the audit log.</summary>
public record Actor(string Id, string Name);

/// <summary>Every doctor status change goes through here. Only Approved doctors are shown on the site.</summary>
public class DoctorService(AppDb db, DocumentStore store, BusinessSettings settings, IEmailSender email, AuditLog audit, TimeProvider time)
{
    public IQueryable<DoctorProfile> WithDetails() =>
        db.Doctors.Include(d => d.User).Include(d => d.Clinics).Include(d => d.Documents).Include(d => d.Reviews)
            .Include(d => d.Treatments).ThenInclude(t => t.Treatment).AsSplitQuery();

    public async Task<DoctorProfile> ForUserAsync(string userId) =>
        await WithDetails().SingleOrDefaultAsync(d => d.UserId == userId) ?? throw new RuleException("No doctor profile for this account.");

    /// <summary>The doctor's own ticks. A new one waits for a reviewer; one already confirmed stays so.</summary>
    public async Task ClaimTreatmentsAsync(DoctorProfile doctor, IReadOnlyCollection<int> ids)
    {
        var known = await db.Treatments.Where(t => ids.Contains(t.Id)).Select(t => t.Id).ToListAsync();
        doctor.Treatments.RemoveAll(t => !known.Contains(t.TreatmentId));
        foreach (var id in known.Where(id => doctor.Treatments.All(t => t.TreatmentId != id)))
            doctor.Treatments.Add(new DoctorTreatment { TreatmentId = id });
        await db.SaveChangesAsync();
    }

    /// <summary>A reviewer's decision: exactly the ticked treatments are confirmed.</summary>
    public async Task ConfirmTreatmentsAsync(DoctorProfile doctor, IReadOnlyCollection<int> ids)
    {
        var known = await db.Treatments.Where(t => ids.Contains(t.Id)).Select(t => t.Id).ToListAsync();
        foreach (var t in doctor.Treatments) t.Confirmed = known.Contains(t.TreatmentId);
        foreach (var id in known.Where(id => doctor.Treatments.All(t => t.TreatmentId != id)))
            doctor.Treatments.Add(new DoctorTreatment { TreatmentId = id, Confirmed = true });
        await db.SaveChangesAsync();
    }

    public async Task<Clinic> ClinicAsync(string name, string city)
    {
        name = name.Trim(); city = city.Trim();
        return await db.Clinics.FirstOrDefaultAsync(c => c.Name == name && c.City == city)
               ?? db.Clinics.Add(new Clinic { Name = name, City = city }).Entity;
    }

    public async Task UpdateDetailsAsync(DoctorProfile doctor, DoctorDetails d, Actor actor)
    {
        // Credentials must be approved again when they change; a bio or language edit does not.
        var credentialsChanged = doctor.Specialty != d.Specialty || doctor.RegistrationNumber != d.RegistrationNumber
            || doctor.MedicalCouncil != d.MedicalCouncil || doctor.Qualifications != d.Qualifications;
        (doctor.Specialty, doctor.RegistrationNumber, doctor.MedicalCouncil, doctor.Languages, doctor.Qualifications, doctor.Bio) =
            (d.Specialty, d.RegistrationNumber, d.MedicalCouncil, d.Languages, d.Qualifications, d.Bio);
        if (credentialsChanged && doctor.Status == DoctorStatus.Approved)
            Record(doctor, DoctorStatus.UnderReview, "Credentials changed by the doctor", actor);
        await db.SaveChangesAsync();
    }

    public async Task UploadAsync(DoctorProfile doctor, DocumentKind kind, string fileName, Stream content, long length, Actor actor)
    {
        if (!Enum.IsDefined(kind)) throw new RuleException("Choose the type of document.");
        var maxBytes = await settings.GetAsync(BusinessSettings.MaxUploadMb) * 1024 * 1024;
        var (stored, contentType) = kind == DocumentKind.Photo
            ? await store.SavePhotoAsync(content, length, maxBytes)
            : await store.SaveAsync(content, length, maxBytes);
        // Older versions stay on record: a reviewer's earlier decision was based on them.
        doctor.Documents.Add(new DoctorDocument
        {
            Kind = kind, FileName = Path.GetFileName(fileName), StoredName = stored, ContentType = contentType, UploadedAt = time.GetUtcNow(),
        });
        if (doctor.Status == DoctorStatus.Approved)
            Record(doctor, DoctorStatus.UnderReview, $"New {kind} document uploaded", actor);
        await db.SaveChangesAsync();
    }

    public static DocumentKind[] Missing(DoctorProfile doctor) =>
        // A photo is welcome but not required: the site shows initials until there is one.
        [.. Enum.GetValues<DocumentKind>().Where(k => k != DocumentKind.Photo && doctor.Documents.All(d => d.Kind != k))];

    public async Task SubmitAsync(DoctorProfile doctor, Actor actor)
    {
        if (doctor.Status is not (DoctorStatus.Registered or DoctorStatus.MoreNeeded or DoctorStatus.Rejected))
            throw new RuleException("This registration cannot be submitted now.");
        if (Missing(doctor) is { Length: > 0 } missing)
            throw new RuleException("Upload these documents first: " + string.Join(", ", missing) + ".");
        Record(doctor, DoctorStatus.UnderReview, "Submitted for review", actor);
        await db.SaveChangesAsync();
    }

    public async Task DecideAsync(DoctorProfile doctor, DoctorStatus decision, string note, bool licenceChecked, Actor actor)
    {
        note = note.Trim();
        var from = doctor.Status;
        var allowed = decision switch
        {
            DoctorStatus.Approved => from is DoctorStatus.UnderReview or DoctorStatus.Suspended,
            DoctorStatus.MoreNeeded or DoctorStatus.Rejected => from is DoctorStatus.UnderReview,
            DoctorStatus.Suspended => from is DoctorStatus.Approved,
            _ => false,
        };
        if (!allowed) throw new RuleException($"A doctor who is {from} cannot be changed to {decision}.");
        if (decision == DoctorStatus.Approved)
        {
            if (!licenceChecked) throw new RuleException("Confirm that you checked the licence with the medical council.");
            if (Missing(doctor).Length > 0) throw new RuleException("Some documents are missing.");
        }
        else if (note.Length == 0) throw new RuleException("Give a reason.");

        Record(doctor, decision, note, actor);
        await db.SaveChangesAsync();
        await audit.AddAsync(actor.Name, $"Doctor {doctor.User.Email}: {from} to {decision}");
        await email.SendAsync(doctor.User.Email!, "Your MedTour registration",
            $"Your registration is now: {decision}." + (note.Length > 0 ? $" Comment: {note}" : ""));
    }

    private void Record(DoctorProfile doctor, DoctorStatus status, string note, Actor actor)
    {
        doctor.Status = status;
        doctor.Reviews.Add(new DoctorReview { ByUserId = actor.Id, ByName = actor.Name, Status = status, Note = note, At = time.GetUtcNow() });
    }
}
