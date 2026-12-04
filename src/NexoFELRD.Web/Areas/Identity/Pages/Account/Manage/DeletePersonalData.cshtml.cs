using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
namespace NexoFELRD.Web.Areas.Identity.Pages.Account.Manage;
[Authorize]
public sealed class EliminarCuentaDeshabilitadoModel : PageModel
{
    public void OnGet() { }
    public IActionResult OnPost() => StatusCode(StatusCodes.Status405MethodNotAllowed);
}
