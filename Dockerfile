FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY src/WebApp/WebApp.csproj ./
RUN dotnet restore WebApp.csproj && dotnet tool install dotnet-ef --version 8.0.8 --tool-path /tools
COPY src/WebApp/ ./
RUN dotnet publish WebApp.csproj -c Release --no-restore -o /app/publish
# Program.cs requires a connection string at design time. Never use live credentials here.
RUN ConnectionStrings__DefaultConnection="Host=localhost;Database=design_only" \
    /tools/dotnet-ef migrations bundle --project WebApp.csproj --context AppDbContext \
    --configuration Release --no-build --output /app/publish/efbundle

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .
ENV ASPNETCORE_URLS=http://0.0.0.0:5000
EXPOSE 5000
CMD [ "dotnet", "WebApp.dll" ]
