using MedTour.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedTour.Web.Pages.Dev;

public class OutboxModel(OutboxEmailSender outbox, IWebHostEnvironment env) : AppPage
{
    public IEnumerable<EmailMessage> Messages => outbox.Messages.Reverse();

    // It shows sign-in codes, so it must not exist outside a developer's machine.
    public IActionResult OnGet() =>
        env.IsDevelopment() && HttpContext.Connection.RemoteIpAddress is { } ip && System.Net.IPAddress.IsLoopback(ip) ? Page() : NotFound();
}
