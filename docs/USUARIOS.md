# Administración de usuarios

Ampliación para la rama `develop`, preparada sobre `6631c6e54c1767ca998422c84e92961ecbc920f2`.
Conserva .NET 8, ASP.NET Core Identity, SQL Server y las reglas de facturación existentes.
No necesita una API, SMTP, Docker ni un túnel de Internet.

## 1. Qué incorpora

| Operación | Comportamiento |
| --- | --- |
| Listar y buscar | Solo Administrador; búsqueda por correo/usuario y páginas de 25 cuentas. |
| Crear | Correo único como nombre de acceso, rol permitido y contraseña temporal confirmada. |
| Editar | Cambia correo/nombre de acceso y rol; conserva el identificador y las referencias históricas. |
| Desactivar | Impide iniciar sesión y rechaza las sesiones anteriores en su siguiente petición. No elimina documentos. |
| Reactivar | Recupera el acceso administrativo; no quita por sí sola un bloqueo temporal ni el cambio de clave pendiente. |
| Desbloquear | Limpia el bloqueo por intentos fallidos y su contador en una cuenta activa. No cambia su contraseña. |
| Restablecer contraseña | El administrador entrega una nueva temporal; invalida sesiones previas y exige un cambio al titular. No reactiva cuentas. |
| Cambiar mi contraseña | Exige la actual, confirma la nueva e invalida las demás sesiones. La sesión que hace el cambio se renueva. |
| Consultar auditoría | Últimos 50 eventos por cuenta en pantalla; los demás permanecen almacenados en SQL Server. |

Los roles admitidos son exactamente `Administrador` y `Facturador`. No se introducen roles nuevos
ni se amplían los permisos comerciales del Facturador. Un correo no necesita recibir mensajes
para iniciar sesión: aquí funciona como identificador. No se verifica la propiedad del buzón.

## 2. Flujo de una cuenta nueva

1. Un Administrador abre **Usuarios → Crear usuario**.
2. Registra el correo, selecciona el rol y escribe dos veces una contraseña temporal.
3. La contraseña debe tener entre 8 y 128 caracteres, con mayúscula, minúscula, número y símbolo.
4. Entrega al titular la dirección de la aplicación y sus credenciales por un canal privado.
5. El titular inicia sesión y debe escribir la temporal como contraseña actual y escoger una nueva distinta.
6. Hasta completar ese cambio solo puede cambiar su contraseña o cerrar sesión; no puede facturar ni administrar.
7. Después accede a los módulos autorizados por su rol.

El administrador **no puede consultar la contraseña vigente** de otro usuario. Se utiliza el hash de
Identity; la temporal no se presenta después de guardar, ni se devuelve en formularios con errores.
Si se pierde, se restablece por otra temporal. No se envían claves por correo ni se genera una clave universal.

El enlace del correo en la barra superior conduce a **Cambiar mi contraseña**. El acceso directo a
`/Cuenta/CambiarClave` también está disponible para cualquier cuenta autenticada activa.

## 3. Controles de integridad y acceso

- Control de rol en el servidor, no solo ocultamiento del enlace del menú.
- El servicio vuelve a consultar el estado y el rol del operador antes de las escrituras administrativas.
- Los POST conservan la protección antifalsificación. Los formularios no aceptan roles arbitrarios.
- No se puede desactivar la propia cuenta ni quitarse el rol Administrador.
- Tampoco se puede desactivar ni degradar al último Administrador activo disponible.
- Un bloqueo transaccional SQL compartido por los cambios del módulo serializa las decisiones sobre roles/estados.
  Se prueban administradores que intentan desactivarse entre sí y altas simultáneas del mismo correo.
- La versión de concurrencia de Identity evita que un formulario viejo sobrescriba cambios posteriores.
- Usuario, rol, estado y auditoría se confirman en una misma transacción; un rechazo no deja un alta parcial.
- Las cookies se comprueban contra el sello de seguridad en cada petición. Al modificar correo/rol/estado/clave
  se invalidan las sesiones anteriores. Esto no cancela una petición que ya estaba en ejecución.
- El bloqueo temporal por cinco intentos de login se conserva. Desactivación y bloqueo temporal son estados distintos.
- El administrador no puede usar el restablecimiento propio para saltarse la contraseña actual.
- No hay eliminación física desde la interfaz. Se bloquean el registro público y la eliminación propia predeterminados
  de Identity; los cambios de email/contraseña predeterminados no permiten saltarse los nuevos controles.
- Las pantallas administrativas y de contraseña envían cabeceras que evitan su almacenamiento en caché.

Un administrador sigue siendo una cuenta privilegiada capaz de administrar a otros. Conviene asignar ese rol
solo a responsables y mantener más de una cuenta administrativa autorizada con contraseñas individuales.
El módulo no sustituye la seguridad del equipo, SQL Server o los backups del negocio.

## 4. Auditoría

Se registra el usuario afectado, el identificador del operador, la acción, la fecha UTC y el detalle/motivo.
Las altas, cambios de correo/rol, activaciones, desactivaciones, desbloqueos, restablecimientos y cambios propios
de contraseña generan eventos. Una operación rechazada no se presenta como un cambio realizado.

No se guardan automáticamente contraseñas, hashes ni tokens en el detalle. Los motivos son texto administrativo:
**no escribas credenciales en ellos**. El restablecimiento también rechaza un motivo que incluya exactamente
la nueva contraseña temporal. Eso no constituye un detector universal de secretos escritos libremente.

La auditoría de este módulo empieza con su instalación. No se inventan eventos de las cuentas anteriores.
No es un registro inalterable frente a una persona que tenga permisos directos de escritura sobre la base de datos.

## 5. Migración y cuentas existentes

La migración `20261201042413_IncorporarAdministracionUsuarios` añade únicamente:

- `SeguridadUsuarios`: estado activo y obligación de cambiar contraseña, vinculados al ID existente.
- `AuditoriaUsuarios`: historial administrativo, con referencias al usuario y al operador.

No altera las columnas de `AspNetUsers`, no recalcula importes y no elimina/recrea cuentas ni documentos.
Los usuarios existentes sin fila en `SeguridadUsuarios` se interpretan como activos, sin cambio obligatorio.
Conservan su contraseña y su rol. Las cuentas nuevas o restablecidas sí requieren cambiar la temporal.

En Development se conserva la inicialización de roles y migraciones. `SeedAdmin` solo crea el primer
Administrador cuando la base no contiene usuarios, dentro de una transacción. Un reinicio no recrea un correo
antiguo después de renombrarlo, no devuelve roles retirados, no reactiva cuentas y no cambia contraseñas.
Si una base anterior ya tiene usuarios pero ninguno es Administrador, no se concede ese privilegio silenciosamente:
hay que revisar esa situación de forma controlada antes de integrar. En tu instalación actual ya debes disponer
del Administrador con el que abres el panel.

No uses `Drop-Database`, `EnsureDeleted`, una migración `InitialCreate` nueva ni borres la carpeta Migrations.
Revertir esta migración elimina las dos tablas nuevas y su historial; no es el procedimiento de integración.

## 6. Integración en Visual Studio y Windows

### Paso 1. Detener y guardar el estado actual

Detén la ejecución de Visual Studio. Abre **PowerShell para desarrolladores** en la carpeta que contiene
`NexoFELRD.sln`, no dentro de `src` ni de `tests`.

```powershell
git branch --show-current
git status --short
git log -1 --oneline
```

La rama de destino es `develop` y la base usada para preparar el paquete es `6631c6e`.
Si tienes cambios sin guardar, consérvalos en tu propio commit o en una copia antes de actualizar archivos.
Si estás en otra versión o has modificado los mismos archivos, no fuerces el parche.
No necesitas clonar otra base, cambiar User Secrets ni copiar contraseñas al repositorio.

### Paso 2. Extraer fuera del proyecto

Extrae el ZIP en una carpeta independiente. Encontrarás `cambios.patch`, `archivos`, `manifest.json`,
`LEEME_INTEGRACION.md` y los resultados de comprobación.
La carpeta `archivos` contiene solo los archivos añadidos/modificados, no un proyecto diferente.

### Paso 3. Aplicar una sola vez

Opción recomendada, desde la raíz de tu repositorio. Ajusta la ruta al lugar en que extrajiste el ZIP:

```powershell
$paqueteUsuarios = "C:\Users\arnor\Downloads\NexoFELRD_Usuarios_Administracion"
Test-Path "$paqueteUsuarios\cambios.patch"
git apply --check "$paqueteUsuarios\cambios.patch"
```

`Test-Path` debe devolver `True`. `git apply --check` debe terminar sin errores; no muestra un mensaje
de éxito. **Solo entonces** aplica:

```powershell
git apply "$paqueteUsuarios\cambios.patch"
git status --short
```

Si falla la comprobación, detente: no uses `--reject`, no fuerces reemplazos y no vuelvas a aplicarlo.
El error puede significar una versión diferente, un archivo que ya contiene el módulo o cambios locales superpuestos.

Alternativa manual, solo si tu copia coincide con la base: copia el contenido de `archivos` en la raíz del proyecto,
conservando rutas y revisando los reemplazos. **Escoge el parche o la copia; no hagas ambas cosas.**
No hay que ejecutar un nuevo instalador PowerShell ni cambiar la política de ejecución de Windows.

### Paso 4. Restaurar y compilar

```powershell
dotnet restore NexoFELRD.sln
dotnet build NexoFELRD.sln --configuration Release --no-restore
```

No continúes si aparece un error. No se añaden paquetes NuGet nuevos con esta ampliación.

### Paso 5. Actualizar el esquema existente

En Visual Studio abre **Herramientas → Administrador de paquetes NuGet → Consola del Administrador de paquetes**.
Mantén `NexoFELRD.Web` como proyecto de inicio y ejecuta:

```powershell
Update-Database -Project NexoFELRD.Web -StartupProject NexoFELRD.Web
```

Aplica las migraciones pendientes a tu misma conexión configurada. Si la base ya estaba al día,
solo debe añadirse `IncorporarAdministracionUsuarios`. No cambies a la base de Docker ni borres la actual.
El inicio en Development también aplica migraciones, pero este paso permite ver cualquier error antes de abrir el panel.

### Paso 6. Ejecutar las pruebas

En **PowerShell para desarrolladores**, no en la consola NuGet, utiliza el verificador existente:

```powershell
.\tests\Verificar-Funcionalidad.ps1 -ServidorSql ".\SQLEXPRESS"
```

Si tu SQL Server es LocalDB, utiliza en su lugar:

```powershell
.\tests\Verificar-Funcionalidad.ps1 -ServidorSql "(localdb)\MSSQLLocalDB"
```

Usa tu instancia real; son alternativas, no dos comandos necesarios. Las pruebas requieren permiso para
crear y eliminar sus bases aleatorias `NexoFELRD_Tests_<GUID>`; no utilizan ni borran la base de la aplicación.
No establezcas `NEXOFEL_TEST_SQL_CONNECTION` con tu base de negocio. El comando cuenta los casos realmente
ejecutados y se detiene ante fallos u omisiones. La integración puede tardar varios minutos.
Consulta `tests/README.md` si la conexión de pruebas no está configurada.

### Paso 7. Abrir el módulo

1. Ejecuta con F5 e inicia sesión con tu Administrador actual. Su contraseña no se ha reemplazado.
2. Debe aparecer **Usuarios** en la barra superior; también puedes ir a `/Usuarios`.
3. Crea una cuenta de Facturador con un correo único y una temporal nueva, no una contraseña de ejemplo compartida.
4. Abre una ventana privada de tu navegador, entra por tu dirección local y usa esa cuenta.
5. Cambia la temporal cuando se solicite. Luego comprueba que la cuenta entra a facturación sin ver Usuarios.
6. Vuelve al Administrador y abre su detalle para ver la auditoría.

Esto es una revisión visual breve; no reemplaza las pruebas automatizadas. `localhost` funciona en tu PC:
instalar este módulo no publica la aplicación para otros equipos ni modifica los túneles anteriores.

### Paso 8. Subir a tu repositorio cuando tú lo decidas

Revisa **Git Changes**, excluye secretos, `bin`, `obj`, archivos de tu base y resultados generados del entorno local.
Como mensaje de commit puedes usar:

```text
feat(usuarios): incorporar administración segura de cuentas y auditoría

- Crear, buscar y editar usuarios con roles Administrador y Facturador.
- Gestionar activación, bloqueo y contraseñas temporales con cambio obligatorio.
- Revocar sesiones y proteger el último administrador y los cambios concurrentes.
- Cerrar registro público y eliminación propia; registrar operaciones con auditoría.
- Añadir migración no destructiva, pruebas y guía de integración.
```

No se ha hecho push, commit remoto ni cambios en tu base desde la preparación de este paquete.

## 7. Diagnóstico rápido

| Situación | Qué revisar |
| --- | --- |
| No aparece Usuarios | Entraste como Administrador, integraste `_Layout.cshtml`, compilaste y reiniciaste. Una cuenta Facturador no debe verlo. |
| Tabla SeguridadUsuarios inexistente | Falta aplicar la migración en la conexión usada por esa ejecución. No crees una base nueva para resolverlo. |
| Cambió desde que abriste el formulario | Otra operación o un intento de login cambió la versión. Abre nuevamente el detalle; no fuerces el formulario viejo. |
| Se cierra una sesión al editar | Es el comportamiento previsto de revocación. Vuelve a entrar con el correo y la clave vigentes. |
| Vuelve siempre a Cambiar contraseña | La cuenta todavía tiene cambio obligatorio. Completa el formulario con su temporal y una nueva distinta. |
| No puede entrar una cuenta reactivada | Comprueba el bloqueo temporal y la contraseña vigente; activar no restablece la clave. |
| Cambiar User Secrets no cambia la clave | Es deliberado: el seed solo sirve para la primera cuenta de una base vacía. Utiliza el cambio propio o el restablecimiento administrativo. |
| No llega un email | Este módulo no envía correos. Entrega la temporal de forma privada; la recuperación no depende de SMTP. |

## 8. Alcance de la comprobación

Los escenarios se ejecutan con Identity y solicitudes HTTP reales de la aplicación en TestServer,
SQL Server real, migraciones, cookies y antifalsificación. No se sustituye SQL por una base en memoria.
Los resultados exactos de la ejecución del paquete están en `docs/RESULTADOS_USUARIOS.md` y en los TRX incluidos.

La batería no garantiza la inexistencia de cualquier defecto. No es una auditoría externa de seguridad,
una prueba de carga, una comprobación visual automatizada de navegador ni una certificación de facturación ante DGII.
No se modifica la versión del framework para esta instalación local; un alojamiento público necesita revisar
soporte/actualizaciones, HTTPS, credenciales, recuperación y operación segura por separado.

## Fuentes técnicas y bibliografía

- Microsoft. *Introducción a Identity en ASP.NET Core*. https://learn.microsoft.com/es-es/aspnet/core/security/authentication/identity?view=aspnetcore-8.0
- Microsoft. *Autorización basada en roles en ASP.NET Core*. https://learn.microsoft.com/es-es/aspnet/core/security/authorization/roles?view=aspnetcore-8.0
- Microsoft. *UserManager.UpdateSecurityStampAsync*. https://learn.microsoft.com/en-us/dotnet/api/microsoft.aspnetcore.identity.usermanager-1.updatesecuritystampasync?view=aspnetcore-8.0
- Microsoft. *Configuración de ASP.NET Core Identity*. https://learn.microsoft.com/es-es/aspnet/core/security/authentication/identity-configuration?view=aspnetcore-8.0
- Microsoft. *Aplicación de migraciones de EF Core*. https://learn.microsoft.com/es-es/ef/core/managing-schemas/migrations/applying
- Microsoft. *Pruebas de integración en ASP.NET Core*. https://learn.microsoft.com/es-es/aspnet/core/test/integration-tests?view=aspnetcore-8.0
- Código base del equipo: https://github.com/ramsesarno-dev/NexoFEL-RD/tree/6631c6e54c1767ca998422c84e92961ecbc920f2

Las decisiones específicas, el código añadido y los escenarios de prueba se prepararon para este repositorio;
las referencias documentan las primitivas de Identity, autorización y migraciones utilizadas.
