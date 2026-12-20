namespace MedTour.Web.Data;

/// <summary>Where an application is. Later parts of the build add the states between these.</summary>
public enum CaseState { NewEnquiry, AwaitingReports, Closed }

/// <summary>One application: the enquiry as submitted, and everything recorded against its ID since.</summary>
public class PatientCase
{
    public int Id { get; set; }
    /// <summary>The application ID, such as MT-26-7KQ4XD. A reference only: knowing it gives no access.</summary>
    public string Code { get; set; } = "";
    public string PatientUserId { get; set; } = "";
    public AppUser Patient { get; set; } = null!;
    public CaseState State { get; set; }
    public int FormVersion { get; set; } = 1;
    public DateTimeOffset CreatedAt { get; set; }

    public string Name { get; set; } = "";
    public string Country { get; set; } = "";
    public string Email { get; set; } = "";
    public string Phone { get; set; } = "";
    public string PreferredChannel { get; set; } = "";
    public string Language { get; set; } = "";
    public string Condition { get; set; } = "";
    public string Description { get; set; } = "";
    public string ForWhom { get; set; } = "";
    public string AgeRange { get; set; } = "";
    public string Urgency { get; set; } = "";
    public string TravelWindow { get; set; } = "";
    public string Companions { get; set; } = "";
    public string Budget { get; set; } = "";
    public int? PreferredDoctorId { get; set; }
    public DoctorProfile? PreferredDoctor { get; set; }
    public string PreferredLocation { get; set; } = "";
    public string Source { get; set; } = "";

    public DateTimeOffset ContactConsentAt { get; set; }
    /// <summary>Separate consent for medical reports, given with the first upload.</summary>
    public DateTimeOffset? ReportConsentAt { get; set; }

    public List<CaseMessage> Messages { get; set; } = [];
    public List<CaseReport> Reports { get; set; } = [];
    public List<CaseEvent> Events { get; set; } = [];
}

/// <summary>Messages are never edited or deleted. An internal note is never shown to the patient.</summary>
public class CaseMessage
{
    public int Id { get; set; }
    public int PatientCaseId { get; set; }
    public bool FromPatient { get; set; }
    public bool Internal { get; set; }
    public string ByName { get; set; } = "";
    public string Body { get; set; } = "";
    public DateTimeOffset At { get; set; }
    /// <summary>When the other side first opened it.</summary>
    public DateTimeOffset? ReadAt { get; set; }
}

public class CaseReport
{
    public int Id { get; set; }
    public int PatientCaseId { get; set; }
    public PatientCase Case { get; set; } = null!;
    public string FileName { get; set; } = "";
    public string StoredName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public string ByName { get; set; } = "";
    public DateTimeOffset UploadedAt { get; set; }
}

/// <summary>Every state change of an application, with who made it and when.</summary>
public class CaseEvent
{
    public int Id { get; set; }
    public int PatientCaseId { get; set; }
    public CaseState State { get; set; }
    public string ByName { get; set; } = "";
    public string Note { get; set; } = "";
    public DateTimeOffset At { get; set; }
}
