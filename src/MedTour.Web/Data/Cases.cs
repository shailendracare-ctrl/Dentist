namespace MedTour.Web.Data;

/// <summary>Where an application is. Stored as a number: add new states at the end only.</summary>
public enum CaseState { NewEnquiry, AwaitingReports, Closed, DoctorReview, OptionsPresented, AwaitingConsultFee, DoctorChosen, ConsultScheduled, ConsultDone }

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
    public List<CaseForm> Forms { get; set; } = [];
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

    /// <summary>Consent to share the summary and reports with the shortlisted doctors.</summary>
    public DateTimeOffset? ShareConsentAt { get; set; }
    /// <summary>What shortlisted doctors read. It is written by the coordinator and holds no contact details.</summary>
    public string Summary { get; set; } = "";
    public string Recommendation { get; set; } = "";
    public int? ChosenEntryId { get; set; }
    public DateTimeOffset? FeePaidAt { get; set; }

    /// <summary>The patient's time zone (IANA name), confirmed by them when they pick call times.</summary>
    public string TimeZone { get; set; } = "";
    /// <summary>Call times the patient asked for: UTC instants, separated by semicolons.</summary>
    public string RequestedTimes { get; set; } = "";
    public List<VideoCall> Calls { get; set; } = [];
    public List<ShortlistEntry> Shortlist { get; set; } = [];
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

/// <summary>A doctor on an application's shortlist, with their answer. Money is in US cents.</summary>
public class ShortlistEntry
{
    public int Id { get; set; }
    public int PatientCaseId { get; set; }
    public PatientCase Case { get; set; } = null!;
    public int DoctorProfileId { get; set; }
    public DoctorProfile Doctor { get; set; } = null!;
    public string Reason { get; set; } = "";
    /// <summary>A commercial interest in the clinic, shown to the patient.</summary>
    public string Interest { get; set; } = "";
    public bool Withdrawn { get; set; }
    public DateTimeOffset? RespondedAt { get; set; }
    public bool Declined { get; set; }
    public string Opinion { get; set; } = "";
    public long QuoteUsdMinor { get; set; }
    public long ConsultFeeUsdMinor { get; set; }
    public List<DoctorMessage> Messages { get; set; } = [];
}

/// <summary>Coordinator and one doctor about one application. The patient never sees these.</summary>
public class DoctorMessage
{
    public int Id { get; set; }
    public int ShortlistEntryId { get; set; }
    public bool FromDoctor { get; set; }
    public string ByName { get; set; } = "";
    public string Body { get; set; } = "";
    public DateTimeOffset At { get; set; }
    public DateTimeOffset? ReadAt { get; set; }
}

public enum CallPurpose { FirstConsult, FurtherConsult, BeforeTravel, FollowUp }
public enum CallStatus { Scheduled, Done, Missed, Cancelled }

/// <summary>One video call on an application. The time is one exact moment; each person sees it in their zone.</summary>
public class VideoCall
{
    public int Id { get; set; }
    public int PatientCaseId { get; set; }
    public PatientCase Case { get; set; } = null!;
    public int DoctorProfileId { get; set; }
    public DoctorProfile Doctor { get; set; } = null!;
    public CallPurpose Purpose { get; set; }
    public DateTimeOffset StartsAt { get; set; }
    public int Minutes { get; set; }
    public CallStatus Status { get; set; }
    /// <summary>The room everyone joins.</summary>
    public Guid RoomId { get; set; }
    /// <summary>Seen by the coordinator and the doctor, never the patient.</summary>
    public string Notes { get; set; } = "";
    public DateTimeOffset? DayReminderAt { get; set; }
    public DateTimeOffset? HourReminderAt { get; set; }
}
