namespace WebApp.Models;

public class PostInput
{
    public string? Title { get; set; }
    public string? Excerpt { get; set; }
    public string? Content { get; set; }

    public void ApplyTo(Post post)
    {
        post.Title = Title;
        post.Excerpt = Excerpt;
        post.Content = Content;
    }
}
