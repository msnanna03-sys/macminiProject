using Microsoft.EntityFrameworkCore;

namespace WeatherApi;

public class Post
{
    public int Id { get; set; }
    public required string Title { get; set; }
    public required string Summary { get; set; }
    public required string Content { get; set; }
    public DateTime CreatedAt { get; set; }
}

public record PostSummaryDto(int Id, string Title, string Summary, DateTime CreatedAt);

public record PostDto(int Id, string Title, string Summary, string Content, DateTime CreatedAt);

public static class PostEndpoints
{
    public static void MapPosts(this IEndpointRouteBuilder app)
    {
        var posts = app.MapGroup("/api/posts").WithTags("Posts");

        posts.MapGet("/", async (AppDbContext db, CancellationToken ct) =>
        {
            var items = await db.Posts
                .OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id)
                .Select(p => new PostSummaryDto(p.Id, p.Title, p.Summary, p.CreatedAt))
                .ToListAsync(ct);
            return Results.Ok(items.Select(p => p with { CreatedAt = DateTime.SpecifyKind(p.CreatedAt, DateTimeKind.Utc) }));
        })
        .WithName("GetPosts")
        .Produces<List<PostSummaryDto>>();

        posts.MapGet("/{id:int}", async (int id, AppDbContext db, CancellationToken ct) =>
            await db.Posts.FindAsync([id], ct) is { } p
                ? Results.Ok(new PostDto(p.Id, p.Title, p.Summary, p.Content, DateTime.SpecifyKind(p.CreatedAt, DateTimeKind.Utc)))
                : Results.NotFound())
        .WithName("GetPost")
        .Produces<PostDto>()
        .Produces(StatusCodes.Status404NotFound);
    }

    /// <summary>frontend/src/data/posts.js에 있던 정적 글. 기존 주소(/posts/1, /posts/2)를 유지한다.</summary>
    public static void SeedPosts(this AppDbContext db)
    {
        if (db.Posts.Any()) return;
        db.Posts.AddRange(
            new Post
            {
                Id = 1,
                Title = "홈서버 프로젝트를 시작하며",
                Summary = "React + .NET Core로 홈서버를 만드는 여정을 기록합니다.",
                Content = "이 블로그는 맥미니 홈서버 프로젝트의 기록입니다. 프론트엔드는 React(Vite), 백엔드는 ASP.NET Core Web API를 사용하고, Docker와 Harness, k3s까지 단계별로 확장해 나갈 예정입니다.",
                CreatedAt = new DateTime(2026, 9, 1, 0, 0, 0, DateTimeKind.Utc),
            },
            new Post
            {
                Id = 2,
                Title = "1단계: 블로그 레이아웃 잡기",
                Summary = "react-router로 헤더, 목록, 상세 페이지 라우팅을 구성했습니다.",
                Content = "Git, 터미널, 배포 흐름을 익히는 것이 이번 단계의 목표입니다. 다음 단계에서는 .NET Core CLI 도구로 날씨 데이터를 가져와 이 블로그 헤더에 붙일 예정입니다.",
                CreatedAt = new DateTime(2026, 9, 5, 0, 0, 0, DateTimeKind.Utc),
            });
        db.SaveChanges();
    }
}
