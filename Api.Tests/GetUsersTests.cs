using System.Linq;
using BlazorApp.Api;
using BlazorApp.Shared;
using Xunit;

namespace Api.Tests;

public class GetUsersTests
{
    [Fact]
    public void CountsAllRoutesByContactIdWithinTheCurrentClub()
    {
        var author = new UserContactInfo { Id = "a", UserName = "Alex" };
        var reviewer = new UserContactInfo { Id = "b", UserName = "Alex", IsAuthor = true };
        var routes = new[]
        {
            new Route { Tenant = "club", AuthorId = "a", ReviewerId = "b", IsReviewed = true },
            new Route { Tenant = "club", AuthorId = "a", IsNonPublic = true },
            new Route { Tenant = "other", AuthorId = "a" },
            new Route { Tenant = "club", AuthorId = "former-member" },
            new Route { Tenant = "club", AuthorId = null }
        };

        var authorIds = GetUsers.RouteAuthorIds(routes.AsQueryable(), "club");
        var members = GetUsers.WithRouteCounts(new[] { author, reviewer }, authorIds).ToList();

        Assert.Equal(2, members.Count);
        Assert.Same(author, members[0].ContactInfo);
        Assert.Equal(2, members[0].RouteCount);
        Assert.Same(reviewer, members[1].ContactInfo);
        Assert.Equal(0, members[1].RouteCount);
    }

    [Fact]
    public void KeepsMembersWhenThereAreNoRoutes()
    {
        var user = new UserContactInfo { Id = "member" };

        var member = Assert.Single(GetUsers.WithRouteCounts(new[] { user }, Enumerable.Empty<string>()));

        Assert.Equal(0, member.RouteCount);
    }
}
