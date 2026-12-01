using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using NexoFELRD.Web.Data;
using NexoFELRD.Web.Filters;
using NexoFELRD.Web.Services;
using NexoFELRD.Web.Services.Documentos;
using NexoFELRD.Web.Services.ComprobantesEspeciales;

// Proyecto académico: revisar elegibilidad antes de un uso comercial.
QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
QuestPDF.Settings.UseSystemFonts = false;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException(
        "No se encontró la cadena DefaultConnection.");

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(connectionString));

builder.Services
    .AddDefaultIdentity<IdentityUser>(options =>
    {
        options.SignIn.RequireConfirmedAccount = false;

        options.Password.RequiredLength = 8;
        options.Password.RequireUppercase = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireDigit = true;
        options.Password.RequireNonAlphanumeric = true;

        options.User.RequireUniqueEmail = true;
        options.Lockout.MaxFailedAccessAttempts = 5;
    })
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddSignInManager<SignInManagerControlado>();

// Los cambios administrativos invalidan las cookies en la siguiente petición.
builder.Services.Configure<SecurityStampValidatorOptions>(options => options.ValidationInterval = TimeSpan.Zero);

builder.Services.AddControllersWithViews();
builder.Services.AddRazorPages();
builder.Services.AddScoped<ProteccionEmision>();
builder.Services.AddScoped<ServicioPagosComprobante>();
builder.Services.AddScoped<ServicioRevisionFiscal>();
builder.Services.AddScoped<ServicioUsuarios>();
builder.Services.AddScoped<EmisionIdempotenteFilter>();
builder.Services.Configure<DocumentoPdfOpciones>(
    builder.Configuration.GetSection(DocumentoPdfOpciones.Seccion));
builder.Services.AddScoped<ServicioComprobantePdf>();
builder.Services.AddScoped<IReglaComprobanteEspecial, ReglaComprasE41>();
builder.Services.AddScoped<IReglaComprobanteEspecial, ReglaGastosMenoresE43>();
builder.Services.AddScoped<IReglaComprobanteEspecial, ReglaRegimenesEspecialesE44>();
builder.Services.AddScoped<IReglaComprobanteEspecial, ReglaExportacionesE46>();
builder.Services.AddScoped<IReglaComprobanteEspecial, ReglaPagosExteriorE47>();
builder.Services.AddScoped<ServicioEmisionEspecial>();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    await InicializadorDesarrollo.InicializarAsync(
        app.Services,
        app.Configuration);
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseMiddleware<ControlAccesoUsuariosMiddleware>();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.MapRazorPages();

app.Run();

// Permite arrancar el host real desde WebApplicationFactory, sin cambiar su comportamiento.
public partial class Program { }
