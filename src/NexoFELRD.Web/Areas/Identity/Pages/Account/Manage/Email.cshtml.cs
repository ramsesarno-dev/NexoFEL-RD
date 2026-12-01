using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
namespace NexoFELRD.Web.Areas.Identity.Pages.Account.Manage;
[Authorize]
public sealed class CorreoAdministradoModel(UserManager<IdentityUser> users) : PageModel
{
    public string Correo { get; private set; } = "";
    public async Task<IActionResult> OnGetAsync()
    {
        var u = await users.GetUserAsync(User);
        if (u == null) return NotFound();
        Correo = u.Email ?? u.UserName ?? "";
        return Page();
    }
    public IActionResult OnPost() => StatusCode(StatusCodes.Status405MethodNotAllowed);
}
