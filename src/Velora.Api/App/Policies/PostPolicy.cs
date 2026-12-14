using Velora.Api.App.Models;
using Velora.Api.Framework;

namespace Velora.Api.App.Policies;

public static class PostPolicy
{
    public static void Register(Gate gate)
    {
        static bool OwnerOrAdmin(User? user, Post? post) =>
            user is not null && post is not null && (user.Role == "admin" || post.UserId == user.Id);

        gate.Policy<Post>("update", OwnerOrAdmin);
        gate.Policy<Post>("delete", OwnerOrAdmin);
    }
}
