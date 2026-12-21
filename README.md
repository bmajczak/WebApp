# WebApp

Open `WebApp.sln` at the repository root with the .NET 8 SDK.
The ASP.NET Core application and EF migrations live in `src/WebApp`.
The xUnit tests in `tests/WebApp.Tests` use EF Core InMemory.

```sh
dotnet build WebApp.sln
dotnet test WebApp.sln
```

Set `ConnectionStrings__DefaultConnection` for local PostgreSQL before
running `dotnet run --project src/WebApp`. Keep credentials outside Git.

Build the Docker image from this directory. Jenkins uses the [application
chart](helm/webapp/README.md) to run migrations and deploy the same image.
The devsec repository manages the namespace and database secret.

## Identity and shared keys

Run the SharedDataProtectionKeys migration before starting this version.
The existing Helm migration hook runs it during upgrade. All replicas use
the same PostgreSQL database and the Data Protection application name
`WebApp`. Keep that name stable. Cookies and forms issued before the
switch to shared keys may require a new login and page reload.

Treat DataProtectionKeys and database backups as secrets. The EF key
repository stores key XML without separate application-level encryption.
Restrict read/write access and use a separate key ring per environment.
Do not delete old keys while protected cookies may still be in use.

MVC requires an authenticated user ID by default. Reading posts and public
profiles, login and registration are explicitly anonymous. Use POST forms
with the MVC form tag helper for mutations. The global antiforgery filter
validates unsafe HTTP methods. Only owners may change their data. Changing
the login email also requires the current password.
