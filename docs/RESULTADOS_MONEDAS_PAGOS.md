# Verificación de moneda manual, pagos y revisión documental

Fecha: 29/11/2026. Base de código: `develop`, commit `27477c07db1c68b8096b86b282c7df173a22e687`.

## Resultado

| Comprobación | Resultado |
| --- | --- |
| Compilación Release de la solución | Correcta; 0 errores y 0 advertencias de compilación |
| Pruebas unitarias | 176 aprobadas; 0 fallidas; 0 omitidas |
| Pruebas de integración | 291 aprobadas; 0 fallidas; 0 omitidas |
| Total | 467 aprobadas |
| Modelo frente a la migración incluida | Sin cambios pendientes |
| JavaScript inline servido por los cinco formularios especiales | 10 scripts sin errores de sintaxis |
| Parche sobre el commit base, archivos LF y CRLF | Aplicación y comparación correctas |

Los registros TRX de la ejecución completa se incluyen en `resultados` del paquete. No se sustituyeron pruebas fallidas por omisiones.
La solución anterior tenía 412 pruebas: esta ampliación añade 55 casos y conserva la regresión anterior.
Las expectativas de anchura/número de columnas del Excel se actualizan por las tres columnas nuevas; no se retiran las comprobaciones monetarias.

## Qué se comprobó

- DOP con tasa 1; USD a 59 y 60; EUR; tasas inválidas, precisión, confirmación manual y desbordamientos.
- Conversión en el servidor, conservación de importes de origen y rechazo de totales manipulados desde el cliente.
- Umbral de identificación E32 aplicado al equivalente DOP y conservación del valor numérico del catálogo.
- Notas con la tasa histórica, rechazo de otra tasa enviada por el navegador y distribución de centavos de moneda original.
- PDF real con moneda de origen, tasa manual, equivalente DOP y retenciones. El caso sintético E47 de una línea conserva el QR en su primera página.
- Excel con seis hojas, columnas fiscales DOP y las tres columnas nuevas de moneda/tasa/total original, conservadas como valores numéricos cuando corresponde.
- E41/E47 a crédito, dos abonos, saldo final, retenciones proporcionales y residuo de redondeo.
- Registro al contado una sola vez, duplicados, reenvíos alterados, pagos simultáneos y límites de saldo.
- Fechas de pago, referencias, precisión, tokens de otro usuario y operaciones que cruzan el cambio de reglas de retención.
- Separación entre E43 y reembolso al personal; anulación interna con motivo e historial.
- Notas posteriores sin borrar pagos ni simular devoluciones; presentación de saldos a favor por conciliar.
- Separación del mes de emisión y la fecha del pago en reportes.
- Expediente pendiente/aprobado, PDF de soporte, contraparte compatible, ausencia de tasa ISR libre enviada por el Facturador y decisión inmutable.
- Roles, autorización y antifalsificación de las operaciones nuevas.

## Entorno y límites de la evidencia

Se utilizó .NET SDK 8.0.415 y SQL Server 2022 Developer en un entorno Linux de pruebas.
Las pruebas HTTP usan ASP.NET Core TestServer y SQL Server real; no una base en memoria ni la conexión del usuario.
Las migraciones se ejecutaron en bases temporales creadas por las pruebas. No se instaló en el Windows del usuario ni se probó restauración de su base.

Los PDF se renderizaron para revisión visual y las columnas nuevas del Excel se revisaron visualmente.
La comprobación de JavaScript es de sintaxis: no equivale a E2E en un navegador real.
No se realizaron prueba de carga, auditoría tributaria, consulta externa, firma, transmisión ni certificación DGII.
Las advertencias de diseño EF sobre los valores predeterminados de enumeraciones preexistentes no son errores de compilación ni cambios pendientes de modelo.

La revisión documental es una decisión interna respaldada por una copia, no una verificación oficial de autenticidad, residencia o exención.
Una tasa de cambio elegida manualmente no queda certificada como apropiada para declaraciones tributarias.
Los supuestos tributarios universales, las conciliaciones de cambios de régimen y las diferencias cambiarias de pagos posteriores siguen fuera del motor automático.

## Referencias técnicas y webgrafía

- Código y pruebas del proyecto: https://github.com/ramsesarno-dev/NexoFEL-RD/tree/develop
- Microsoft, pruebas de integración ASP.NET Core: https://learn.microsoft.com/en-us/aspnet/core/test/integration-tests?view=aspnetcore-8.0
- Microsoft, transacciones EF Core: https://learn.microsoft.com/en-us/ef/core/saving/transactions
- Microsoft, aplicación de migraciones: https://learn.microsoft.com/en-us/ef/core/managing-schemas/migrations/applying
- DGII, tipos y estructura e-CF: https://dgii.gov.do/cicloContribuyente/facturacion/comprobantesFiscalesElectronicosE-CF/Paginas/TipoyEstructurae-CF.aspx
