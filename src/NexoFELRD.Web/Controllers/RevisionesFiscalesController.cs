using System.Data;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NexoFELRD.Web.Data;
using NexoFELRD.Web.Models;
using NexoFELRD.Web.Models.ViewModels;
using NexoFELRD.Web.Services;
using NexoFELRD.Web.Services.ComprobantesEspeciales;

namespace NexoFELRD.Web.Controllers;

[Authorize(Roles = "Administrador")]
public sealed class RevisionesFiscalesController(ApplicationDbContext db) : Controller
{
    [HttpGet] public async Task<IActionResult> Index() => View(await db.RevisionesFiscales.AsNoTracking()
        .OrderByDescending(x => x.Id).Take(200).ToListAsync(HttpContext.RequestAborted));

    [HttpGet] public IActionResult Crear() => View(new RevisionFiscalCrearViewModel
        { VigenteDesde = ReglasComprobantesEspeciales.Hoy, VigenteHasta = ReglasComprobantesEspeciales.Hoy.AddYears(1) });

    [HttpPost, ValidateAntiForgeryToken, RequestSizeLimit(6000000)]
    public async Task<IActionResult> Crear(RevisionFiscalCrearViewModel m)
    {
        if (!ServicioRevisionFiscal.TipoAdmitido(m.TipoComprobante)) ModelState.AddModelError(nameof(m.TipoComprobante), "Selecciona E41, E44, E45, E46 o E47.");
        if (m.VigenteDesde == default || m.VigenteHasta < m.VigenteDesde) ModelState.AddModelError(nameof(m.VigenteHasta), "Revisa las fechas de vigencia.");
        if (m.TipoComprobante is TipoComprobante.Compras or TipoComprobante.PagosExterior)
        {
            if (m.TasaIsrAprobada is null || decimal.Round(m.TasaIsrAprobada.Value, 2) != m.TasaIsrAprobada)
                ModelState.AddModelError(nameof(m.TasaIsrAprobada), "Registra expresamente el ISR revisado, con hasta 2 decimales. Cero también requiere fundamento.");
        }
        else if (m.TasaIsrAprobada is not null) ModelState.AddModelError(nameof(m.TasaIsrAprobada), "Este tipo no admite una tasa ISR particular en esta ampliación.");
        var exterior = m.TipoComprobante is TipoComprobante.Exportaciones or TipoComprobante.PagosExterior;
        if (exterior && !ReglasComprobantesEspeciales.PaisExteriorValido(m.PaisCodigo)) ModelState.AddModelError(nameof(m.PaisCodigo), "Selecciona un país extranjero válido.");
        if (!exterior && !string.IsNullOrWhiteSpace(m.PaisCodigo)) ModelState.AddModelError(nameof(m.PaisCodigo), "Deja el país vacío para identificación nacional.");
        if (!string.IsNullOrWhiteSpace(m.UrlFuente) && (!Uri.TryCreate(m.UrlFuente, UriKind.Absolute, out var u) ||
            u.Scheme != "https" || !string.IsNullOrEmpty(u.UserInfo))) ModelState.AddModelError(nameof(m.UrlFuente), "La fuente debe ser una URL HTTPS sin credenciales. El sistema no la consulta automáticamente.");
        byte[]? soporte = null;
        if (m.Soporte != null)
        {
            if (m.Soporte.Length is <= 0 or > 5000000) ModelState.AddModelError(nameof(m.Soporte), "El soporte PDF debe ocupar entre 1 byte y 5 MB.");
            else
            {
                using var ms = new MemoryStream(); await m.Soporte.CopyToAsync(ms, HttpContext.RequestAborted); soporte = ms.ToArray();
                if (soporte.Length > 5000000 || !soporte.AsSpan().StartsWith("%PDF-"u8)) ModelState.AddModelError(nameof(m.Soporte), "El soporte no tiene una cabecera PDF válida.");
            }
        }
        if (!ModelState.IsValid) return View(m);
        var r = new RevisionFiscal
        {
            TipoComprobante = m.TipoComprobante, IdentificacionContraparte = m.IdentificacionContraparte.Trim(),
            NombreContraparte = m.NombreContraparte.Trim(), PaisCodigo = m.PaisCodigo?.Trim().ToUpperInvariant(),
            Fundamento = m.Fundamento.Trim(), ReferenciaSoporte = m.ReferenciaSoporte.Trim(), UrlFuente = m.UrlFuente?.Trim(),
            VigenteDesde = m.VigenteDesde.Date, VigenteHasta = m.VigenteHasta.Date, TasaIsrAprobada = m.TasaIsrAprobada,
            SoportePdf = soporte, NombreSoporte = soporte == null ? null : "soporte.pdf",
            Sha256Soporte = soporte == null ? null : Convert.ToHexString(SHA256.HashData(soporte)),
            UsuarioSolicitante = User.FindFirstValue(ClaimTypes.NameIdentifier)!
        };
        db.RevisionesFiscales.Add(r); await db.SaveChangesAsync(HttpContext.RequestAborted);
        return RedirectToAction(nameof(Detalle), new { id = r.Id });
    }

    [HttpGet] public async Task<IActionResult> Detalle(int id)
    {
        var r = await db.RevisionesFiscales.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id);
        return r == null ? NotFound() : View(r);
    }

    [HttpGet] public async Task<IActionResult> Soporte(int id)
    {
        var r = await db.RevisionesFiscales.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id);
        if (r?.SoportePdf == null) return NotFound();
        Response.Headers.CacheControl = "no-store"; Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(r.SoportePdf, "application/pdf", $"soporte-revision-{id}.pdf");
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Resolver(int id, bool aprobar, string motivo)
    {
        if (string.IsNullOrWhiteSpace(motivo) || motivo.Trim().Length is < 20 or > 500)
            return BadRequest("La decisión necesita un fundamento de 20 a 500 caracteres.");
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var r = await db.RevisionesFiscales.FromSqlInterpolated($"SELECT * FROM [RevisionesFiscales] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {id}").SingleOrDefaultAsync();
        if (r == null) return NotFound();
        if (r.Estado != EstadoRevisionFiscal.Pendiente) return Conflict("La decisión es inmutable. Crea otra revisión para un nuevo criterio.");
        if (aprobar && r.SoportePdf is not { Length: > 0 }) return BadRequest("No se puede aprobar sin soporte PDF. Crea una revisión con la evidencia completa.");
        r.Estado = aprobar ? EstadoRevisionFiscal.AprobadaInternamente : EstadoRevisionFiscal.Rechazada;
        r.MotivoDecision = motivo.Trim(); r.RevisadoUtc = DateTime.UtcNow;
        r.UsuarioRevisor = User.FindFirstValue(ClaimTypes.NameIdentifier);
        await db.SaveChangesAsync(); await tx.CommitAsync();
        return RedirectToAction(nameof(Detalle), new { id });
    }
}
