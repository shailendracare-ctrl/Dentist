# Setting up your own copy

This repository holds no keys or live data. Create your own services and put their values in your own settings.

## Just trying it on your computer

You need the .NET 10 SDK and SQL Server LocalDB. No settings are needed:

    dotnet run --project src/MedTour.Web --launch-profile http

Open http://localhost:5080. Demo accounts are in `src/MedTour.Web/appsettings.Development.json`, and sign-in codes
appear at http://localhost:5080/Dev/Outbox. Video calls need the Communication Services key below.

## Settings

On your computer, keep secrets outside the repository:

    dotnet user-secrets set "Email:ConnectionString" "<value>" --project src/MedTour.Web

On Azure App Service, add them under Settings > Environment variables, writing `:` as `__`
(for example `Email__ConnectionString`).

| Setting | Needed | Value |
|---|---|---|
| `ConnectionStrings:Default` | On a server | Your SQL Server connection string. For Azure SQL with the web app's own identity: `Server=tcp:<server>.database.windows.net,1433;Database=<database>;Authentication=Active Directory Managed Identity;Encrypt=True;Connect Timeout=90` |
| `Email:ConnectionString` | Outside Development | Azure Communication Services > Keys |
| `Email:From` | Outside Development | A sender address on your Email Communication Service domain |
| `Communication:ConnectionString` | No | Only if video uses a different resource from email |
| `Site:BaseUrl` | On a server | Your site's address, such as `https://<your-app>.azurewebsites.net` |
| `Storage:Path` | On a server | Folder for uploads that survives deployments, such as `/home/data/uploads` |
| `Google:ClientId` | No | Google Cloud > Google Auth Platform > Clients |
| `Google:ClientSecret` | No | Same page. Shown only when created |
| `Seed:Users:0:Name` | First start | Your first admin's name |
| `Seed:Users:0:Email` | First start | Your first admin's email |
| `Seed:Users:0:Role` | First start | `Admin` |
| `Seed:Users:0:Password` | First start | A strong password you choose |
| `Seed:DemoVideo` | No | `true` loads a sample front-page video |
| `Seed:DemoTreatment` | No | `true` adds one sample treatment when there is none |

Behind Azure App Service, also set `ASPNETCORE_FORWARDEDHEADERS_ENABLED` to `true`.

For Google sign-in, create a Web application client with the redirect address
`https://<your-site>/signin-google` (locally `http://localhost:5080/signin-google`).
