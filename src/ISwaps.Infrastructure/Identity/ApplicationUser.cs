using Microsoft.AspNetCore.Identity;

namespace ISwaps.Infrastructure.Identity;

public sealed class ApplicationUser : IdentityUser<Guid>
{
    public ApplicationUser()
    {
        Id = Guid.NewGuid();
    }

    public bool IsDisabled { get; set; }
}
