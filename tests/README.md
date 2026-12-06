# Pruebas automatizadas de NexoFEL RD

Las pruebas de comprobantes especiales comparten una fecha reemplazable entre formularios,
notas y reportes. `FechasComprobantesEspecialesTests` comprueba la diferencia de día entre UTC
y República Dominicana y conserva las fechas explícitas. Consulte `docs/CORRECCION_FECHA_PRUEBAS.md`.

La administración de cuentas añade `UsuariosTests` en ambos proyectos: validación, roles, contraseñas
temporales, revocación de cookies, cuentas desactivadas, CSRF, registro público cerrado, auditoría,
formularios obsoletos, concurrencia, migración con datos anteriores y arranque que no recrea cuentas privilegiadas.
Consulte `docs/USUARIOS.md` y `docs/RESULTADOS_USUARIOS.md`. El verificador siguiente incluye estos casos
automáticamente; no hace falta cambiar sus filtros ni fijar una cantidad de pruebas en el script.

La ampliación de moneda, pagos y revisión añade pruebas `MonedaPagosRevisionTests` en ambos proyectos.
Incluye tasas manuales 59/60 y EUR, conversión y precisión, PDF/Excel, identificación E32 por DOP,
pagos a crédito, abonos simultáneos, reenvíos, retenciones, reembolsos E43, notas y controles documentales sin API.
El comando único de Windows de este documento sigue siendo válido y cuenta las pruebas realmente ejecutadas.

La solución incluye dos proyectos. Las pruebas no envían documentos a DGII ni usan datos del negocio.

| Proyecto | Alcance |
| --- | --- |
| `NexoFELRD.UnitTests` | Clasificación fiscal, idempotencia, PDF real, paginación, datos históricos y configuración del QR. No necesita SQL Server. |
| `NexoFELRD.IntegrationTests` | Solicitudes HTTP a la aplicación, login real de Identity, antifalsificación, permisos, migraciones, transacciones, inventario, secuencias, reportes y descargas PDF con SQL Server. |

## Verificación funcional con un solo comando en Windows

Desde la carpeta de la solución, con el SQL Server local ya disponible:

```powershell
powershell -NoProfile -File .\tests\Verificar-Funcionalidad.ps1 -ServidorSql ".\SQLEXPRESS"
```

Cambie el nombre de instancia si usa otra. Se utiliza autenticación integrada. Si ya definió
`NEXOFEL_TEST_SQL_CONNECTION`, se respeta esa conexión de pruebas; debe ser local y apuntar a
`master`, nunca a la base de desarrollo. El usuario de SQL necesita poder crear y eliminar sus bases de prueba.
El script restaura paquetes, compila Release y ejecuta los dos proyectos completos. Se detiene si falla
un comando o si el TRX indica pruebas omitidas; no presenta una ejecución parcial como correcta.
No abre la aplicación ni requiere registrar a mano cada operación. No realiza respaldo/restauración ni una instalación en otro equipo.

### Cobertura adicional del cierre funcional

- Reportes Excel auténticos con seis hojas y PDF paginado: filtros, períodos vacíos, cabeceras privadas,
  tipos/fechas inválidos, separación de ventas y compras, notas y retenciones.
- Más de 200 documentos sin truncar la descarga; rechazo explícito de más de 5000, sin entregar un archivo parcial.
- Importes y fechas numéricos en Excel, e-NCF como texto y protección frente a fórmulas introducidas en nombres.
- Selector único de los ocho comprobantes base, rutas especializadas intactas y notas ligadas al original.
- Países en español, conceptos legibles y distinción entre exención y flujos sin ITBIS.
- Cinco operaciones como las de las capturas: inventario 22→23→23→22→21→21; bruto de compras/gastos/exterior 268,
  retención ITBIS 18, ISR 27 y neto 223. Créditos posteriores de E47 compensan sus retenciones sin mover bienes.
- Clientes con ambos roles; alta/edición de bienes y servicios; existencias protegidas al editar;
  entradas, salidas y ajustes manuales auditados, incluidos rechazos que no alteran el saldo.

Las pruebas HTTP emplean el servidor real de ASP.NET Core mediante TestServer y SQL Server real,
no un motor en memoria. Eso no equivale por sí solo a ejecutar JavaScript en un navegador.

## 1. Seguridad de los datos

- Integración lee exclusivamente `NEXOFEL_TEST_SQL_CONNECTION`; no utiliza la conexión de `appsettings` como alternativa.
- La conexión debe apuntar a un SQL Server **local**, con `Database=master`, sin `AttachDBFilename`.
- Se rechaza explícitamente una conexión a `NexoFELRD_Dev` o a cualquier otra base nombrada por el usuario.
- Cada caso crea una base `NexoFELRD_Tests_` seguida de un GUID aleatorio y aplica las migraciones de la aplicación.
- Al finalizar, elimina únicamente la base creada por ese caso. Antes de eliminarla verifica su nombre y su cadena de conexión.
- `master` se usa para conectarse al servidor y administrar las bases temporales, no para guardar entidades de la aplicación.
- El usuario de SQL necesita permisos para crear y eliminar **bases temporales**. No cambie los permisos de un servidor ajeno para ejecutar las pruebas.
- Si se interrumpe el proceso de forma abrupta, puede quedar una base temporal. Su eliminación posterior debe revisar el nombre completo; nunca elimine bases mediante comodines.

## 2. Pruebas unitarias, sin base de datos

En una terminal abierta en la carpeta que contiene `NexoFELRD.sln`:

```powershell
dotnet test tests/NexoFELRD.UnitTests/NexoFELRD.UnitTests.csproj --configuration Release
```

## 3. Integración local en Windows, con LocalDB

Requisitos: SDK .NET 8, SQL Server Express LocalDB instalado y su instancia disponible. No es necesario Docker para esta opción.

En PowerShell, en la raíz del repositorio:

```powershell
$env:NEXOFEL_TEST_SQL_CONNECTION = 'Server=(localdb)\MSSQLLocalDB;Database=master;Integrated Security=True;Encrypt=False;TrustServerCertificate=True'
dotnet test tests/NexoFELRD.IntegrationTests/NexoFELRD.IntegrationTests.csproj --configuration Release --logger 'trx;LogFileName=integracion.trx' --results-directory TestResults/integracion
```

Si utiliza SQL Server Express en otra instancia local, sustituya únicamente `Server`, por ejemplo `Server=localhost\SQLEXPRESS`. Mantenga `Database=master`. Si la conexión falla, confirme el nombre de su instancia antes de continuar.

No ejecute `Add-Migration`, `Update-Database`, `EnsureDeleted` ni scripts manuales sobre su base de desarrollo para preparar estas pruebas.

## 4. Qué valida la batería de integración

- Venta de seis unidades de RD$27.00 con 16 % de ITBIS incluido: base RD$139.66, ITBIS RD$22.34 y total RD$162.00.
- Cálculos de 16 % y 18 %, tanto incluidos como no incluidos en el precio.
- Descuento del stock, movimiento de salida y consumo exacto de una secuencia.
- Rechazo por existencias insuficientes, rango agotado, vencido, inactivo o inexistente, sin escrituras parciales.
- Uso de la última secuencia disponible y posterior bloqueo del rango.
- Rechazo de POST sin token antifalsificación.
- Crédito parcial con y sin reintegro físico; el reporte toma cantidades de los movimientos reales.
- Rechazo de cantidades superiores al saldo después de una acreditación parcial.
- Anulación total y mantenimiento del efecto histórico de la factura original, incluso si la nota tiene otra fecha.
- Corrección de texto sin efecto monetario ni reintegros; rechazo si se intenta cambiar cantidades.
- Nota de débito con aumento monetario y sin salida ficticia de mercancía.
- Permisos de Administrador, Facturador y visitante; también se prueba un POST administrativo directo.
- Dos ventas por la última unidad, dos créditos sobre el mismo saldo y conservación de secuencias únicas.
- Reenvío del mismo formulario de venta o crédito, secuencial y simultáneo, para detectar duplicados.
- Reenvío de notas de débito, anulaciones totales y correcciones de texto.
- Claves ligadas al usuario, flujo y factura; rechazo de solicitudes manipuladas y cambios en una operación ya procesada.
- Formularios nuevos legítimos, reintentos después de validación fallida o rollback, índice único, dos hosts independientes y conservación de documentos al migrar.
- PDF descargable para Administrador/Facturador, denegación de anónimos y usuarios sin rol, 404 y cabeceras sin caché.
- PDF de crédito parcial, débito y factura anulada; contenido histórico y rechazo de configuración incorrecta sin escrituras.
- Cinco descargas PDF simultáneas sin cambios en facturas, detalles, pagos, productos, clientes, movimientos ni rangos.
- URL interna del QR tomada de configuración, nunca de la cabecera Host de la solicitud.
- E45 con comprador identificado, declaración gubernamental obligatoria y rechazo de identificación inválida, cliente inexistente o inactivo.
- Secuencias E45 independientes, impuestos incluidos/no incluidos, servicios sin salida de bienes, PDF histórico y notas E33/E34 sobre E45.
- Dashboard en fecha comercial dominicana, reportes y filtro por E45; reenvíos secuenciales/simultáneos y rechazo de declaración alterada.
- E41/E43/E44/E46/E47 no se activan mediante un POST al formulario genérico: cada uno usa su ruta y reglas independientes. La huella de E31/E32 conserva compatibilidad con la versión anterior.
- Devoluciones sucesivas sobre dos unidades E31/E32/E45 conservan base, ITBIS y total original, sin crear un centavo por redondeo independiente.
- Formularios E41/E43/E44/E46/E47, condiciones obligatorias, costos frente a precios de venta y rechazo de datos incompatibles.
- E41 con retención completa de ITBIS, ISR por concepto/fecha y entrada de bienes; E43 y E47 sin movimientos ficticios.
- E44 exento frente a E46 a tasa cero, comprador extranjero, exclusión de servicios y preservación del catálogo.
- Créditos sobre los cinco tipos, salida de devolución al proveedor, control de existencia y distribución de retenciones por centavos.
- Permisos, CSRF, tokens entre usuarios/tipos, cambio de ruta, reenvíos simultáneos y transacciones fallidas sin consumo parcial.
- Dashboard sin compras/gastos ni sus créditos dentro de ventas, resumen de retenciones y PDF históricos de los cinco tipos.
- Migración del esquema anterior con una venta conservada. Esa prueba utiliza exclusivamente su base aleatoria de QA.

El proceso de integración configura el sondeo de archivos documentado por .NET para evitar agotar instancias inotify al crear numerosos hosts aislados en Linux. Esto afecta únicamente al hospedador de pruebas, no cambia los permisos del sistema ni la configuración de la aplicación normal y no excluye casos.

Las pruebas de concurrencia se envían con clientes/solicitudes independientes y una salida coordinada. Son comprobaciones de integridad bajo los escenarios incluidos, no una demostración de ausencia de todas las condiciones de carrera. La prueba de secuencias permite un rechazo controlado por contención y exige que no deje escrituras parciales; no mide rendimiento ni garantiza que ambas ventas legítimas se confirmen sin reintento.

## 5. GitHub Actions

El flujo `.github/workflows/build.yml` ejecuta:

1. Restauración, compilación y pruebas unitarias.
2. SQL Server 2022 Developer en un contenedor exclusivo del runner de integración.
3. Pruebas de integración completas.
4. Publicación de los resultados `.trx` como artefactos, también cuando falle alguna prueba.
5. Parada del contenedor temporal.

La contraseña SQL del runner se genera en cada ejecución, se enmascara en los logs y no necesita un secreto del repositorio. No es una contraseña de su SQL Server ni se envía la conexión de desarrollo a GitHub. La edición Developer se utiliza únicamente para desarrollo/pruebas; la ejecución del contenedor requiere aceptar los términos de Microsoft, indicados por `ACCEPT_EULA=Y`.

El flujo se activa al hacer push o abrir/actualizar un pull request hacia `develop`/`main`; también admite ejecución manual cuando GitHub muestre `Run workflow`. No se ha publicado ni ejecutado este cambio en su cuenta desde este paquete.

Si desea impedir fusiones con pruebas fallidas, configure las comprobaciones obligatorias de la rama en GitHub. Un workflow rojo por sí solo no establece esa regla.

## 6. Interpretación de resultados y hallazgos conocidos

En el commit base `42d651b`, las pruebas de reenvío secuencial detectaron duplicación de ventas y notas de crédito. La corrección posterior de idempotencia resuelve esos dos casos manteniendo sus comprobaciones; no se eliminaron, omitieron ni suavizaron para obtener una ejecución verde.

Cada formulario obtiene un token protegido por Data Protection. Un filtro adquiere un bloqueo SQL por clave y reconoce un comprobante ya emitido antes de consultar el estado comercial del original. La clave y la huella de entrada se guardan junto al comprobante dentro de su transacción. Un índice único impide claves repetidas. Dos formularios nuevos siguen siendo operaciones distintas.

`Categoria=Idempotencia` etiqueta esos casos para diagnosticarlos individualmente; el workflow ejecuta toda la batería y no excluye esta categoría.

```powershell
dotnet test tests/NexoFELRD.IntegrationTests/NexoFELRD.IntegrationTests.csproj --configuration Release --filter 'Categoria=Idempotencia'
```

Los fallos de conexión, autenticación o infraestructura también hacen fallar las pruebas; no se convierten en pruebas omitidas.

## 7. Limitaciones

- No son pruebas de navegador: no ejecutan JavaScript, no comprueban el aspecto visual ni generan capturas. Para eso se puede añadir posteriormente una batería pequeña de Playwright.
- No evalúan certificación, firma o comunicación con DGII.
- Los usuarios, contraseñas y productos del entorno de pruebas son simulados y solo se crean en sus bases temporales.
- La batería cubre los escenarios implementados, no todos los supuestos legales posibles de los diez códigos. Consulte `docs/COMPROBANTES_ESPECIALES.md`.
- El alojamiento de tests sigue utilizando `public partial class Program { }`. La corrección posterior sí modifica la emisión y agrega la migración `20261121212033_ProtegerEmisionIdempotente`; consulte `docs/INSTALAR_IDEMPOTENCIA.md` antes de actualizar su base de desarrollo.
- Los dos hosts del test son instancias independientes dentro de un proceso de pruebas; no equivalen a una prueba de carga distribuida en producción.

## Referencias

- Descarga PDF y QR: `docs/PDF_Y_QR.md` y `docs/RESULTADOS_PDF_QR.md`.
- Microsoft. Pruebas de integración en ASP.NET Core: https://learn.microsoft.com/en-us/aspnet/core/test/integration-tests?view=aspnetcore-8.0
- Microsoft. Elección de una estrategia de pruebas de EF Core: https://learn.microsoft.com/en-us/ef/core/testing/choosing-a-testing-strategy
- xUnit.net. Introducción a xUnit.net v2: https://xunit.net/docs/getting-started/v2/getting-started
- GitHub. Compilar y probar .NET: https://docs.github.com/es/actions/tutorials/build-and-test-code/net
- Microsoft. Configuración de SQL Server mediante variables: https://learn.microsoft.com/en-us/sql/linux/configure/environment-variables?view=sql-server-ver16
- Microsoft. Bloqueos SQL Server: https://learn.microsoft.com/en-us/sql/relational-databases/system-stored-procedures/sp-getapplock-transact-sql?view=sql-server-ver16
- Microsoft. Data Protection, aislamiento por propósito: https://learn.microsoft.com/en-us/aspnet/core/security/data-protection/consumer-apis/purpose-strings
- Microsoft. Aplicación de migraciones EF Core: https://learn.microsoft.com/en-us/ef/core/managing-schemas/migrations/applying
