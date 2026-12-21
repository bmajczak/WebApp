using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebApp.Models;

namespace WebApp.Controllers;

public class UserController(UserManager<User> users, SignInManager<User> signIn) : Controller
{
    private Task<User?> Owner(string id) =>
        id == users.GetUserId(User) ? users.GetUserAsync(User) : Task.FromResult<User?>(null);

    [HttpGet, AllowAnonymous]
    public async Task<IActionResult> Index() => View(await users.Users.AsNoTracking().ToListAsync());

    [HttpGet, AllowAnonymous]
    public async Task<IActionResult> UserProfile(string id)
    {
        var user = await users.Users.AsNoTracking().Include(u => u.Posts)
            .SingleOrDefaultAsync(u => u.Id == id);
        return user == null ? NotFound() : View(user);
    }

    [HttpGet, AllowAnonymous]
    public IActionResult Add() => RedirectToAction("Register", "Account");

    [HttpGet]
    public async Task<IActionResult> Update(string id)
    {
        var user = await Owner(id);
        if (user == null) return NotFound();
        return View(new ProfileInput
        {
            Name = user.Name, LastName = user.LastName, Email = user.Email ?? "",
            Bio = user.Bio, Location = user.Location, Interests = user.Interests
        });
    }

    [HttpPost]
    public async Task<IActionResult> Update(string id, ProfileInput input)
    {
        var user = await Owner(id);
        if (user == null) return NotFound();
        if (!ModelState.IsValid) return View(input);

        if (input.Email != user.Email)
        {
            if (string.IsNullOrEmpty(input.CurrentPassword) ||
                !await users.CheckPasswordAsync(user, input.CurrentPassword))
            {
                ModelState.AddModelError(nameof(input.CurrentPassword),
                    "Enter your current password to change your email.");
                return View(input);
            }
            user.Email = user.UserName = input.Email;
            user.EmailConfirmed = false;
            user.SecurityStamp = Guid.NewGuid().ToString();
        }

        user.Name = input.Name;
        user.LastName = input.LastName;
        user.Bio = input.Bio;
        user.Location = input.Location;
        user.Interests = input.Interests;
        if (input.ProfilePicture is { Length: > 0 } file)
        {
            using var stream = new MemoryStream();
            await file.CopyToAsync(stream);
            user.ProfilePicture = stream.ToArray();
        }

        var result = await users.UpdateAsync(user);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
                ModelState.AddModelError("", error.Description);
            return View(input);
        }
        await signIn.RefreshSignInAsync(user);
        return RedirectToAction(nameof(UserProfile), new { id });
    }

    [HttpGet]
    public async Task<IActionResult> Delete(string id)
    {
        var user = await Owner(id);
        return user == null ? NotFound() : View(user);
    }

    [HttpPost, ActionName("Delete")]
    public async Task<IActionResult> DeleteConfirmed(string id)
    {
        var user = await Owner(id);
        if (user == null) return NotFound();
        var result = await users.DeleteAsync(user);
        if (!result.Succeeded) return Conflict();
        await signIn.SignOutAsync();
        return RedirectToAction("Index", "Home");
    }
}
