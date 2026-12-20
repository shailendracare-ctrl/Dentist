namespace MedTour.Web.Data;

/// <summary>Stored as a number: add new kinds at the end only.</summary>
public enum QuestionKind { ShortText, LongText, Choice, YesNo, Information, File }

/// <summary>A question the coordinator adds to the enquiry form for one treatment.</summary>
public class FormQuestion
{
    public int Id { get; set; }
    public int TreatmentId { get; set; }
    public Treatment Treatment { get; set; } = null!;
    public int Position { get; set; }
    public string Text { get; set; } = "";
    public QuestionKind Kind { get; set; }
    /// <summary>For a choice question: one choice per line.</summary>
    public string Options { get; set; } = "";
    public bool Required { get; set; }
    /// <summary>A file the coordinator attached to an information block, for patients to read.</summary>
    public string FileName { get; set; } = "";
    public string StoredName { get; set; } = "";
    public string ContentType { get; set; } = "";

    public string[] Choices => ChoicesOf(Kind, Options);

    public static string[] ChoicesOf(QuestionKind kind, string options) => kind switch
    {
        QuestionKind.YesNo => ["Yes", "No"],
        QuestionKind.Choice => options.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
        _ => [],
    };
}

/// <summary>
/// A form sent to one patient. Its items are copies, so editing or deleting a question
/// never changes a form already sent.
/// </summary>
public class CaseForm
{
    public int Id { get; set; }
    public int PatientCaseId { get; set; }
    public string Name { get; set; } = "";
    public string SentByName { get; set; } = "";
    public DateTimeOffset SentAt { get; set; }
    public DateTimeOffset? SubmittedAt { get; set; }
    public List<CaseFormItem> Items { get; set; } = [];
}

public class CaseFormItem
{
    public int Id { get; set; }
    public int CaseFormId { get; set; }
    public CaseForm CaseForm { get; set; } = null!;
    public string Text { get; set; } = "";
    public QuestionKind Kind { get; set; }
    public string Options { get; set; } = "";
    public bool Required { get; set; }
    public string FileName { get; set; } = "";
    public string StoredName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public string Answer { get; set; } = "";

    public string[] Choices => FormQuestion.ChoicesOf(Kind, Options);
}
