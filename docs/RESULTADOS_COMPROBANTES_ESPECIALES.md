# Resultados de los cinco comprobantes especializados

## Base y entorno

Entrega preparada el 23/11/2026 sobre `c8a62eb25b60745c912ceb3b220d3873e48b602c`, rama local `develop`, en una copia separada. No se modificó la carpeta de Windows del usuario, su base de desarrollo, sus secretos ni su configuración de GitHub. No se hicieron commit, push o PR.

Entorno: Linux x64, SDK .NET 8.0.415 y SQL Server 2022 Developer exclusivo de QA. Contraseña aleatoria en memoria, puerto local aislado y bases temporales diferentes para cada caso. El servidor quedó detenido al finalizar.

## Ejecución final

| Comprobación | Resultado |
| --- | --- |
| Compilación Release | Correcta, 0 errores y 0 advertencias de compilación |
| Pruebas unitarias | 131 aprobadas, 0 fallidas, 0 omitidas |
| Integración con SQL Server real | 219 aprobadas, 0 fallidas, 0 omitidas |
| Total automatizado .NET | 350 aprobadas |
| Comprobaciones anteriores conservadas | 83 unitarias y 129 de integración |
| Casos nuevos | 48 unitarios y 90 de integración |
| Duración de integración final | 3 minutos y 31 segundos |
| JavaScript renderizado de los cinco formularios | Sintaxis, estimaciones y filas dinámicas comprobadas con controles simulados en Node.js |
| PDF de los cinco tipos | Generados y descargados desde la aplicación de pruebas; una página por ejemplo sintético y revisión visual del renderizado |
| Diferencias de espacios | `git diff --check` sin hallazgos |
| Windows y Visual Studio del usuario | Pendiente de instalación y comprobación manual |
| CI del nuevo código | Pendiente de publicación por el usuario |

Los informes TRX finales y los PDF sintéticos acompañan al paquete. Los controles JavaScript no forman parte del contador de 350 pruebas .NET.

## Cobertura por tipo

- E41: costo real frente a precio de venta, ITBIS incluido/no incluido, retención completa del impuesto, clasificación de servicios y fecha de cambio de ISR. Entrada de compras y salida de devolución al proveedor, con rechazo si no hay existencia.
- E43: personal responsable y motivo laboral, importe sin transparentar ITBIS, ausencia de inventario y rechazo de créditos que intenten crear existencias.
- E44: cliente identificado y activo, fundamento, soporte y vigencia, exención de la operación sin modificar catálogo, notas y conservación del historial.
- E46: comprador extranjero, país, dirección y declaración; rechazo de servicios, tasa cero distinta de exención y control compartido de existencias.
- E47: no residencia y renta gravada declaradas, conceptos de retención, tasas y fecha, separación de bruto/retención/neto, sin inventario y sin mezclarse con ventas.
- Casos transversales: ambos roles, visitante, CSRF, claves de otro usuario, ruta/tipo alterados, duplicados secuenciales y simultáneos, estados del rango y última secuencia, stock concurrente entre tipos y rollback por fallo real de restricción SQL.
- Notas: ajustes parciales, anulaciones totales, conservación de centavos y retención histórica, sin recalcular desde la tasa actual.
- Datos: ampliación aditiva del esquema anterior con una venta conservada; archivos y catálogos vivos no alteran el PDF ya emitido.
- Reportes: ventas separadas de compras/gastos y sus notas. El caso mixto produce ventas de RD$108.00, compras/gastos brutos ajustados de RD$316.00, ITBIS retenido RD$16.00, ISR retenido RD$27.00 y neto de RD$273.00.

## Hallazgos resueltos durante esta entrega

1. Se evitó habilitar cinco códigos dentro de una venta genérica: cada ruta usa su regla y su token de emisión propios.
2. Se corrigió la dirección física de las devoluciones de E41. No se reutiliza un reintegro de venta para aumentar una compra.
3. Se excluyeron del balance de ventas las notas cuyo original es una compra, gasto o pago exterior.
4. La retención de ITBIS de una nota E41 sigue el impuesto efectivamente acreditado, para no introducir otro redondeo independiente.
5. La reducción de ISR se distribuye desde la base histórica y el último ajuste conserva el residuo de centavos.
6. Se separó el bruto de las retenciones y del neto en detalle, PDF y reportes.
7. El ejemplo inicial E47 enviaba solamente su QR a una segunda página. Se ajustó el espacio de los documentos especializados sin modificar el estilo de los documentos anteriores; los cinco ejemplos finales mantienen QR y totales en una página.

## Límites y precauciones

- No es homologación fiscal, certificación, auditoría de seguridad ni prueba de carga.
- La identificación es una validación estructural, no una consulta de inscripción, estado o elegibilidad en DGII.
- Las declaraciones del operador no comprueban contratos, residencia, soporte de exportación ni autorización de exención.
- Los escenarios excluidos y la limitación a DOP/contado en autogenerados se detallan en `COMPROBANTES_ESPECIALES.md`.
- No se genera ni valida un XML completo con XSD, firma o respuesta oficial. El PDF y el QR son internos.
- Las pruebas HTTP usan la aplicación real hospedada por TestServer y SQL Server, no un proveedor en memoria. La comprobación JavaScript usa controles simulados: no es E2E en navegador.
- Se intentó revisar en Chromium, pero no había un motor ejecutable disponible y la descarga de su dependencia fue bloqueada. No se alteraron permisos ni se sorteó ese bloqueo. Queda pendiente la comprobación del formulario completo en un navegador de Windows.
- Se conservaron el framework y las dependencias del proyecto. Los avisos de modelado EF sobre valores predeterminados de enums ya presentes no se convirtieron en un cambio ajeno a este módulo. Revisar soporte y mantenimiento antes de un uso real.
- Los rangos de QA son ficticios. Instalar código no autoriza secuencias ante DGII.
- La migración Down elimina los nuevos campos y la tabla adicional. No usarla sobre registros nuevos como si fuera una reversión inocua.

## Referencias y webgrafía

- Alcance, reglas y fuentes tributarias: `COMPROBANTES_ESPECIALES.md`.
- DGII, documentación técnica de e-CF: https://dgii.gov.do/cicloContribuyente/facturacion/comprobantesFiscalesElectronicosE-CF/Paginas/documentacionSobreE-CF.aspx
- Microsoft, pruebas de integración ASP.NET Core: https://learn.microsoft.com/en-us/aspnet/core/test/integration-tests?view=aspnetcore-8.0
- Microsoft, aplicación de migraciones EF Core: https://learn.microsoft.com/en-us/ef/core/managing-schemas/migrations/applying
