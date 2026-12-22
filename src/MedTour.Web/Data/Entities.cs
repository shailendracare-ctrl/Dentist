using Microsoft.AspNetCore.Identity;

namespace MedTour.Web.Data;

public static class Roles
{
    public const string Admin = "Admin";
    public const string Coordinator = "Coordinator";
    public const string Doctor = "Doctor";
    public const string Patient = "Patient";
    public const string Reviewers = Admin + "," + Coordinator;
    public static readonly string[] All = [Admin, Coordinator, Doctor, Patient];
}

public class AppUser : IdentityUser
{
    public string FullName { get; set; } = "";
    public bool Disabled { get; set; }
    /// <summary>This person's identity in Azure Communication Services, created at their first call.</summary>
    public string? CommsUserId { get; set; }
}

public enum DoctorStatus { Registered, UnderReview, Approved, MoreNeeded, Rejected, Suspended }

public enum DocumentKind { Degree, Licence, Identity, Photo }

public class DoctorProfile
{
    public int Id { get; set; }
    public string UserId { get; set; } = "";
    public AppUser User { get; set; } = null!;
    public string Specialty { get; set; } = "";
    public string RegistrationNumber { get; set; } = "";
    public string MedicalCouncil { get; set; } = "";
    public string Languages { get; set; } = "";
    public string Qualifications { get; set; } = "";
    public string Bio { get; set; } = "";
    public DoctorStatus Status { get; set; }
    /// <summary>The zone the weekly call hours are written in (IANA name).</summary>
    public string TimeZone { get; set; } = "";
    public List<CallHours> CallHours { get; set; } = [];
    public List<Clinic> Clinics { get; set; } = [];
    public List<DoctorTreatment> Treatments { get; set; } = [];
    public List<DoctorDocument> Documents { get; set; } = [];
    public List<DoctorReview> Reviews { get; set; } = [];
}

public class Clinic : IEstablishment
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string City { get; set; } = "";
    public string Address { get; set; } = "";
    public string ContactPerson { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Email { get; set; } = "";
    public string? PhotoStoredName { get; set; }
    public string? PhotoContentType { get; set; }
    public List<DoctorProfile> Doctors { get; set; } = [];
}

public class DoctorDocument
{
    public int Id { get; set; }
    public int DoctorProfileId { get; set; }
    public DoctorProfile Doctor { get; set; } = null!;
    public DocumentKind Kind { get; set; }
    public string FileName { get; set; } = "";
    public string StoredName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public DateTimeOffset UploadedAt { get; set; }
}

/// <summary>Every change of a doctor's status, with who made it and when.</summary>
public class DoctorReview
{
    public int Id { get; set; }
    public int DoctorProfileId { get; set; }
    public string ByUserId { get; set; } = "";
    public string ByName { get; set; } = "";
    public DoctorStatus Status { get; set; }
    public string Note { get; set; } = "";
    public DateTimeOffset At { get; set; }
}

public enum PartnerKind { Hotel, TravelAgency }

/// <summary>The details a clinic, a hotel and a travel agency all carry.</summary>
public interface IEstablishment
{
    string Name { get; set; }
    string City { get; set; }
    string Address { get; set; }
    string ContactPerson { get; set; }
    string Phone { get; set; }
    string Email { get; set; }
    string? PhotoStoredName { get; set; }
    string? PhotoContentType { get; set; }
}

public class Partner : IEstablishment
{
    public int Id { get; set; }
    public PartnerKind Kind { get; set; }
    public string Name { get; set; } = "";
    public string City { get; set; } = "";
    public string Address { get; set; } = "";
    public string ContactPerson { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Email { get; set; } = "";
    public string? PhotoStoredName { get; set; }
    public string? PhotoContentType { get; set; }
    /// <summary>Travel agencies only: the cities they work in, separated by commas.</summary>
    public string OperatingCities { get; set; } = "";
    /// <summary>The single "email or phone" field used before; its value was copied to Phone or Email.</summary>
    public string Contact { get; set; } = "";
}

public class Setting
{
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
}

public class LoginCode
{
    public int Id { get; set; }
    public string UserId { get; set; } = "";
    public string CodeHash { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public int Attempts { get; set; }
    public bool Used { get; set; }
}

public class AuditEntry
{
    public int Id { get; set; }
    public DateTimeOffset At { get; set; }
    public string Actor { get; set; } = "";
    public string Action { get; set; } = "";
}

/// <summary>A patient's words, shown on the front page only with their consent.</summary>
public class Testimonial
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Country { get; set; } = "";
    public string Text { get; set; } = "";
    public string? PhotoStoredName { get; set; }
    public string? PhotoContentType { get; set; }
    public bool Published { get; set; } = true;
}

/// <summary>A kind of treatment advertised on the front page. It holds nothing about any patient.</summary>
public class Treatment
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    /// <summary>Matches a doctor's specialty, so the card can lead to those doctors.</summary>
    public string Specialty { get; set; } = "";
    public string? PhotoStoredName { get; set; }
    public string? PhotoContentType { get; set; }
    public bool Published { get; set; } = true;
}

/// <summary>A treatment a doctor says they perform. It is shown only once a reviewer has confirmed it.</summary>
public class DoctorTreatment
{
    public int DoctorProfileId { get; set; }
    public int TreatmentId { get; set; }
    public Treatment Treatment { get; set; } = null!;
    public bool Confirmed { get; set; }
}

/// <summary>A weekly period, in the doctor's own time zone, when video calls can be booked.</summary>
public class CallHours
{
    public int Id { get; set; }
    public int DoctorProfileId { get; set; }
    public DayOfWeek Day { get; set; }
    public TimeOnly From { get; set; }
    public TimeOnly To { get; set; }
}
