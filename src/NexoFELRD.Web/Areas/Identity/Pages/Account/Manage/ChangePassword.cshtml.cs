using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
namespace NexoFELRD.Web.Areas.Identity.Pages.Account.Manage;
[Authorize]
public sealed class ClaveCentralizadaModel : PageModel
{
    public IActionResult OnGet() => RedirectToAction("CambiarClave", "Cuenta");
    public IActionResult OnPost() => StatusCode(StatusCodes.Status405MethodNotAllowed);
}
