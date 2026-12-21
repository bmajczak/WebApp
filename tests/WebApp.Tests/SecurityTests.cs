using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using WebApp.Data;

namespace WebApp.Tests;

public class SecurityTests
{
    private sealed class Site(InMemoryDatabaseRoot root, bool demo = false) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("PublicDemo", demo.ToString());
            builder.UseSetting("ConnectionStrings:DefaultConnection", "Host=unused");
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<AppDbContext>>();
                services.AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase("site", root));
            });
        }

        public HttpClient Client() => CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false
        });
    }

    private static async Task<string> Token(HttpClient client, string path)
    {
        var html = await client.GetStringAsync(path);
        var match = Regex.Match(html, """name="__RequestVerificationToken"[^>]*value="([^"]+)""");
        Assert.True(match.Success);
        return match.Groups[1].Value;
    }

    private static async Task Register(HttpClient client, string email)
    {
        var password = Guid.NewGuid() + "!Aa1";
        var response = await client.PostAsync("/Account/Register", new FormUrlEncodedContent(
            new Dictionary<string, string>
            {
                ["Name"] = "Example", ["LastName"] = "User", ["Email"] = email,
                ["Password"] = password, ["ConfirmPassword"] = password,
                ["__RequestVerificationToken"] = await Token(client, "/Account/Register")
            }));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }

    [Fact]
    public async Task HttpDemoAllowsOnlyPublicReads()
    {
        using var site = new Site(new InMemoryDatabaseRoot(), demo: true);
        using var client = site.Client();
        client.BaseAddress = new Uri("http://localhost");
        var home = await client.GetStringAsync("/");
        Assert.DoesNotContain("/Account/", home);
        Assert.DoesNotContain("/User/", home);
        foreach (var path in new[] { "/Home/Privacy", "/health/live", "/health/ready" })
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(path)).StatusCode);
        foreach (var path in new[] { "/Account/Login", "/Account/Register", "/Post/Add", "/User/Index" })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(path)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync(path, null)).StatusCode);
        }
    }

    [Fact]
    public async Task PrivateFormsRequireLoginAndPostRequiresValidToken()
    {
        using var site = new Site(new InMemoryDatabaseRoot());
        using var client = site.Client();
        var login = await client.GetAsync("/Post/Add");
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        Assert.Contains("/Account/Login", login.Headers.Location!.ToString());
        await Register(client, "owner@example.test");
        var missing = await client.PostAsync("/Post/Add", new FormUrlEncodedContent([]));
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        var invalid = await client.PostAsync("/Account/Logout",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = "invalid" }));
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    [Fact]
    public async Task OnlyOwnersCanChangePostsAndAccounts()
    {
        using var site = new Site(new InMemoryDatabaseRoot());
        using var owner = site.Client();
        using var other = site.Client();
        await Register(owner, "owner@example.test");
        await Register(other, "other@example.test");
        var add = await owner.PostAsync("/Post/Add", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Title"] = "Example", ["UserId"] = "ignored",
            ["__RequestVerificationToken"] = await Token(owner, "/Post/Add")
        }));
        Assert.Equal(HttpStatusCode.Redirect, add.StatusCode);

        using var scope = site.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var post = await db.Posts.AsNoTracking().SingleAsync();
        Assert.Equal((await db.Users.SingleAsync(u => u.Email == "owner@example.test")).Id, post.UserId);
        var token = await Token(other, "/Post/Add");
        foreach (var path in new[] { $"/Post/Update/{post.Id}", $"/Post/Delete/{post.Id}",
                                     $"/User/Update/{post.UserId}", $"/User/Delete/{post.UserId}" })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync(path)).StatusCode);
            var result = await other.PostAsync(path, new FormUrlEncodedContent(
                new Dictionary<string, string> { ["__RequestVerificationToken"] = token }));
            Assert.Equal(HttpStatusCode.NotFound, result.StatusCode);
        }
        var updatePath = $"/Post/Update/{post.Id}";
        var edit = await owner.PostAsync(updatePath, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Title"] = "Edited", ["__RequestVerificationToken"] = await Token(owner, updatePath)
        }));
        Assert.Equal(HttpStatusCode.Redirect, edit.StatusCode);
        Assert.Equal("Edited", (await db.Posts.AsNoTracking().SingleAsync()).Title);
    }

    [Fact]
    public async Task ProfileFormsProtectLoginEmailAndPermitOwnerEdits()
    {
        using var site = new Site(new InMemoryDatabaseRoot());
        using var owner = site.Client();
        using var visitor = site.Client();
        const string email = "private@example.test";
        await Register(owner, email);
        using var scope = site.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var id = (await db.Users.AsNoTracking().SingleAsync()).Id;
        var path = $"/User/Update/{id}";
        var form = new Dictionary<string, string>
        {
            ["Name"] = "New", ["LastName"] = "Name", ["Email"] = "changed@example.test",
            ["__RequestVerificationToken"] = await Token(owner, path)
        };
        var denied = await owner.PostAsync(path, new FormUrlEncodedContent(form));
        Assert.Equal(HttpStatusCode.OK, denied.StatusCode);
        Assert.Equal(email, (await db.Users.AsNoTracking().SingleAsync()).Email);

        form["Email"] = email;
        var saved = await owner.PostAsync(path, new FormUrlEncodedContent(form));
        Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);
        var profile = await visitor.GetStringAsync($"/User/UserProfile/{id}");
        Assert.Contains("New Name", profile);
        Assert.DoesNotContain(email, profile);
        var delete = $"/User/Delete/{id}";
        var result = await owner.PostAsync(delete, new FormUrlEncodedContent(
            new Dictionary<string, string> { ["__RequestVerificationToken"] = await Token(owner, delete) }));
        Assert.Equal(HttpStatusCode.Redirect, result.StatusCode);
        Assert.False(await db.Users.AnyAsync());
    }

    [Fact]
    public async Task SecondReplicaAcceptsIdentityCookieAndAntiforgeryToken()
    {
        var root = new InMemoryDatabaseRoot();
        using var first = new Site(root);
        using var second = new Site(root);
        using var client = first.Client();
        await Register(client, "shared@example.test");
        var token = await Token(client, "/Post/Add");
        using var replica = second.Client();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/Post/Add");
        request.Content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Title"] = "Shared", ["__RequestVerificationToken"] = token
        });
        using var capture = await client.GetAsync("/Post/Add");
        request.Headers.Add("Cookie", capture.RequestMessage!.Headers.GetValues("Cookie"));
        var result = await replica.SendAsync(request);
        Assert.Equal(HttpStatusCode.Redirect, result.StatusCode);
        Assert.StartsWith("/User/UserProfile", result.Headers.Location!.ToString());
        using var scope = second.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.True(await db.DataProtectionKeys.AnyAsync());
    }
}
