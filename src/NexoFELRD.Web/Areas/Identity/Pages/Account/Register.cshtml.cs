using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace NexoFELRD.Web.Areas.Identity.Pages.Account;

[AllowAnonymous]
public sealed class RegistroAdministrativoModel : PageModel
{
    public IActionResult OnGet() => User.IsInRole("Administrador")
        ? RedirectToAction("Crear", "Usuarios") : NotFound();
    public IActionResult OnPost() => NotFound();
}
