using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebApp.Data;
using WebApp.Models;

namespace WebApp.Controllers;

public class PostController(AppDbContext db) : Controller
{
    private string OwnerId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    private Task<Post?> OwnedPost(int id) =>
        db.Posts.SingleOrDefaultAsync(p => p.Id == id && p.UserId == OwnerId);

    private IActionResult Profile() =>
        RedirectToAction("UserProfile", "User", new { id = OwnerId });

    [HttpGet, AllowAnonymous]
    public async Task<IActionResult> Details(int id)
    {
        var post = await db.Posts.FindAsync(id);
        return post == null ? NotFound() : View(post);
    }

    [HttpGet]
    public IActionResult Add() => View(new Post());

    [HttpPost]
    public async Task<IActionResult> Add(PostInput input)
    {
        var post = new Post { UserId = OwnerId };
        input.ApplyTo(post);
        if (!ModelState.IsValid) return View(post);

        db.Posts.Add(post);
        await db.SaveChangesAsync();
        return Profile();
    }

    [HttpGet]
    public async Task<IActionResult> Update(int id)
    {
        var post = await OwnedPost(id);
        return post == null ? NotFound() : View(post);
    }

    [HttpPost]
    public async Task<IActionResult> Update(int id, PostInput input)
    {
        var post = await OwnedPost(id);
        if (post == null) return NotFound();
        if (!ModelState.IsValid) return View(post);

        input.ApplyTo(post);
        await db.SaveChangesAsync();
        return Profile();
    }

    [HttpGet]
    public async Task<IActionResult> Delete(int id)
    {
        var post = await OwnedPost(id);
        return post == null ? NotFound() : View(post);
    }

    [HttpPost, ActionName("Delete")]
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        var post = await OwnedPost(id);
        if (post == null) return NotFound();

        db.Posts.Remove(post);
        await db.SaveChangesAsync();
        return Profile();
    }
}
