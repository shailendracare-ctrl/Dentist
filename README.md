# MedTour

A standalone medical tourism app (ASP.NET Core Razor Pages, .NET 10, SQL Server). Parts 1 and 2 of 4, and the first half of part 3.

## Run

    dotnet run --project src/MedTour.Web --launch-profile http

Open http://localhost:5080. It uses SQL Server LocalDB and creates the `MedTour` database on first start.

- Demo accounts for Development are in `src/MedTour.Web/appsettings.Development.json`.
- No real email is sent: sign-in codes and links appear on http://localhost:5080/Dev/Outbox.
- It refuses to start outside Development until real email is set up.

## Real email (Azure Communication Services)

1. In the Azure portal, create a Communication Services resource and an Email Communication Service,
   add a domain to the latter, and connect that domain to the former.
2. Store the connection string and sender address outside the repository:

       dotnet user-secrets set "Email:ConnectionString" "<connection string>" --project src/MedTour.Web
       dotnet user-secrets set "Email:From" "DoNotReply@<your domain>" --project src/MedTour.Web

3. Restart the app. In Development, `*.test` demo addresses still go to /Dev/Outbox.

## Test

    dotnet test tests/MedTour.Tests

## Done in part 1

Sign-in (patient code; staff password and code), roles, doctor registration with document upload,
review and approval, public doctor list, admin users, directory and settings.

## Done in part 2

Patient enquiry without an account, application ID, patient status page, message thread with the coordinator
and internal notes, medical report uploads with consent, coordinator case inbox, close and reopen.

## Done in part 3 so far

Consent to share a case, shortlist with reasons, doctor opinions, quotes and call fees, private doctor and
coordinator messages, options shown to the patient, the patient's choice, manual fee confirmation.

Video call scheduling: doctors' weekly hours, time zones, the patient's preferred times, booking, notes,
email invitations and reminders, WhatsApp message buttons for the coordinator.

Live video calls in the browser (Azure Communication Services, same resource and key as email).

Online payments and bookings come later.

## Google sign-in for staff

In Google Cloud Console create an OAuth client (Web application) with these redirect URIs:

    http://localhost:5080/signin-google
    https://<your site>/signin-google

Then set `Google:ClientId` and `Google:ClientSecret` (user secrets locally; `Google__ClientId` and
`Google__ClientSecret` app settings on Azure). The button appears once both are set. It signs in existing
admin, coordinator and doctor accounts only.

## Video room script

`wwwroot/call.bundle.js` is committed, so running the app needs no Node. After changing `client/call.js`:

    cd src/MedTour.Web/client
    npm ci
    npm run build
