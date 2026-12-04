# NexoFEL RD

Sistema académico de facturación e inventario básico para pequeñas empresas.

## Estado actual

Incluye autenticación con roles, clientes, productos, ventas E31/E32/E45 y formularios independientes para E41, E43, E44, E46 y E47 dentro de escenarios académicos delimitados. Incorpora notas, rangos e-NCF, inventario, dashboard, reportes, retenciones y pruebas automatizadas con SQL Server. Los documentos se descargan en PDF con un QR de consulta interna que requiere sesión.

E45 exige comprador identificado y declaración gubernamental. Los nuevos tipos separan compras, gastos, regímenes especiales, exportaciones y pagos al exterior; no se habilitan como una venta genérica. Los límites de los escenarios, requisitos, retenciones versionadas y notas compatibles se explican en `docs/COMPROBANTES_ESPECIALES.md`. No se consulta el padrón ni se acreditan condiciones tributarias ante DGII.

El proyecto no incorpora firma, envío ni aceptación de documentos ante DGII. El QR interno no es un mecanismo de validación oficial.

La ampliación funcional incluye DOP/USD/EUR con tasa manual histórica y conversión a DOP en PDF/reportes,
E41/E47 a crédito con abonos y retenciones practicadas, reembolsos E43 y revisión documental interna sin API.
Los límites, moneda de los precios, conservación de los datos anteriores y casos particulares se detallan en
`docs/MONEDAS_PAGOS_REVISION.md`. Una tasa manual o aprobación interna no implica validación oficial.

La administración de cuentas se realiza en **Usuarios**, visible únicamente para Administrador.
Incluye roles, activación/desactivación, desbloqueo, contraseñas temporales con cambio obligatorio,
revocación de sesiones y auditoría. No hay registro público ni eliminación física desde la interfaz.
Las cuentas anteriores conservan sus credenciales y referencias. Instalación y uso: `docs/USUARIOS.md`.

## Tecnologías

- .NET 8 LTS
- ASP.NET Core MVC
- ASP.NET Core Identity
- Entity Framework Core
- SQL Server
- Bootstrap 5
- Git y GitHub Actions

## Requisitos

- Visual Studio 2022 versión 17.8 o superior con la carga de trabajo ASP.NET y desarrollo web
- .NET 8 SDK
- SQL Server 2022 o SQL Server Express LocalDB
- Git

## Primer inicio

1. Abrir `NexoFELRD.sln`.
2. Configurar `ConnectionStrings:DefaultConnection`, `SeedAdmin:Email` y `SeedAdmin:Password` en User Secrets para desarrollo.
3. Restaurar paquetes NuGet.
4. Abrir la Consola del Administrador de Paquetes.
5. La solución ya contiene migraciones: no generar otra `InitialCreate`.
6. Para una instalación nueva, aplicar las migraciones existentes con `Update-Database`. El arranque en Development también las aplica. No recrear una base existente.
7. Iniciar `NexoFELRD.Web`.

También puede utilizarse la terminal:

```bash
dotnet restore
dotnet ef database update --project src/NexoFELRD.Web
dotnet run --project src/NexoFELRD.Web
```

## Flujo de ramas

- `main`: versión estable y demostrable.
- `develop`: integración del trabajo del equipo.
- `feature/nombre-breve`: desarrollo de cada módulo o tarea.

Cada cambio debe entrar a `develop` mediante una solicitud de cambios revisada por otro integrante.

## Documentación

- `docs/USUARIOS.md`: administración, seguridad, cuentas anteriores e integración paso a paso.
- `docs/RESULTADOS_USUARIOS.md`: alcance y resultados de la comprobación del módulo de cuentas.
- `docs/COMPROBANTES_ESPECIALES.md`: cinco flujos, validaciones independientes, instalación, migración, escenarios admitidos y fuentes.
- `docs/RESULTADOS_COMPROBANTES_ESPECIALES.md`: resultados y límites de verificación de esta ampliación.

- `docs/E45_GUBERNAMENTAL.md`: alcance, instalación, validaciones y comprobación del nuevo flujo.
- `docs/RESULTADOS_E45.md`: resultados locales y límites de la verificación de E45.
- `docs/PDF_Y_QR.md`: descarga de facturas/notas, configuración del emisor y QR de consulta interna.
- `docs/RESULTADOS_PDF_QR.md`: alcance y resultados de las pruebas del nuevo módulo.
- `docs/ENTORNO.md`: preparación del entorno.
- `docs/ESTRUCTURA.md`: organización de carpetas y responsabilidades.
- `docs/ROADMAP.md`: orden técnico de implementación.
