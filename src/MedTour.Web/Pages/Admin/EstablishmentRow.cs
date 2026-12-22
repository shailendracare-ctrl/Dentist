using MedTour.Web.Data;

namespace MedTour.Web.Pages.Admin;

/// <summary>One clinic or partner on the Directory page, or (with no item) the form that adds one.</summary>
public record EstablishmentRow(IEstablishment? Item, int Id, string Handler, string RemoveHandler, PartnerKind? Kind, string? PhotoUrl, string Warning);
