# Resultados de la administración de usuarios

Comprobación local realizada el 1 de diciembre de 2026 sobre `develop`, base
`6631c6e54c1767ca998422c84e92961ecbc920f2`, con los archivos de este paquete aplicados.
No es un resultado ejecutado en la PC del usuario ni en GitHub Actions.

## Resultado final

| Comprobación | Resultado |
| --- | --- |
| Compilación de la solución en Release | Correcta; 0 errores y 0 advertencias. |
| Proyecto unitario completo | 198 ejecutadas, 198 aprobadas, 0 fallidas, 0 omitidas. |
| Proyecto de integración completo | 324 ejecutadas, 324 aprobadas, 0 fallidas, 0 omitidas. |
| Total de ambas baterías | 522 aprobadas, sin fallos ni omisiones. |
| Casos nuevos del módulo | 22 unitarios y 33 de integración, incluidos en los totales anteriores. |

Las 33 pruebas de integración de usuarios también se ejecutaron como diagnóstico independiente y pasaron.
**No se suman de nuevo** a las 324 de la ejecución completa. La integración completa tardó aproximadamente
5 minutos y 8 segundos en este entorno; en otros equipos puede tardar más.

## Entorno y evidencia

- SDK .NET 8.0.415; destino de los proyectos `net8.0`, conservando las dependencias del repositorio.
- SQL Server 2022 Developer 16.0.4205.1 en un entorno exclusivo de comprobación.
- Identidades, productos y documentos simulados; cada caso crea una base con nombre aleatorio.
- Solicitudes HTTP, formularios, cookies, antifalsificación y login real de Identity mediante TestServer.
- Migraciones reales de EF Core y transacciones sobre SQL Server; no se utiliza una base en memoria.
- TRX de las dos baterías y del diagnóstico del módulo incluidos en `resultados` del ZIP.
- La conexión de la aplicación, las credenciales del usuario y su base existente no se utilizaron ni modificaron.
- No se publicaron commits, ramas ni cambios en GitHub desde esta preparación.

## Escenarios del módulo comprobados

- Validación de correo, rol, confirmación de contraseña y versión de concurrencia.
- Alta con hash de Identity, rol, estado y evento de auditoría; ausencia de contraseña en campos devueltos.
- Acceso a Usuarios denegado para visitantes y Facturador, incluidos POST directos y solicitudes sin CSRF.
- Registro público cerrado y eliminación propia de Identity bloqueada.
- Rutas predeterminadas de cambio de correo/contraseña sin posibilidad de saltarse la administración.
- Temporal obligatoria, nueva clave distinta y permanencia de la sesión que realiza el cambio.
- Desactivación con rechazo de la cookie previa y del nuevo login; reactivación conservando el identificador.
- Cambio de rol, revocación de sesión y nuevos permisos al iniciar sesión nuevamente.
- Restablecimiento con cambio obligatorio y sin reactivar una cuenta desactivada.
- Rechazo del restablecimiento propio que intentaría evitar la contraseña actual.
- Bloqueo después de cinco intentos incorrectos y desbloqueo administrativo.
- Protección del último Administrador, formularios viejos y auditoría sin duplicados por el rechazo.
- Altas simultáneas de un mismo correo y administradores que intentan desactivarse entre sí.
- Validación del operador también en el servicio, fuera de los controles del controlador.
- Búsqueda y paginación sin repetir cuentas ni exponer hashes.
- Migración desde el esquema anterior conservando factura, clave, sellos de seguridad y cuentas existentes.
- Reinicio que no recrea el correo anterior del Administrador ni reasigna roles/reactiva cuentas.
- Primer inicio en una base temporal vacía: creación atómica del Administrador y rollback ante clave inválida.
- Rechazo de un motivo de restablecimiento que copie la nueva temporal al historial.
- Regresión completa de los casos anteriores de facturación, moneda, pagos, inventario, notas, PDF y reportes.

Durante el desarrollo se revisó la inicialización anterior del administrador: buscar únicamente su correo
habría permitido recrear la cuenta original después de renombrarla. El nuevo inicializador solo crea la
primera cuenta en una base vacía y ese comportamiento tiene pruebas específicas.

## Límites de estos resultados

No se ha ejecutado una prueba visual de navegador en el Windows del usuario, ni una prueba de carga,
pentesting externo, recuperación operativa, servicio SMTP o certificación ante DGII. Los escenarios
de concurrencia no prueban la ausencia de todas las carreras posibles. Pasar esta batería no garantiza
que cualquier defecto futuro o cualquier instalación particular estén libres de errores.

No se incorporan entrega automática de credenciales, gestión nueva de MFA, caducidad automática de temporales
ni una publicación para otros equipos. La integración local y la revisión visual breve se explican en
`docs/USUARIOS.md`, que también incluye las fuentes técnicas y la bibliografía.
