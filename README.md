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
