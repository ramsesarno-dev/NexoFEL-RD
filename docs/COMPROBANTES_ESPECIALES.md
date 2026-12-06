# Comprobantes especializados E41, E43, E44, E46 y E47

> Este documento describe el alcance inicial del 23/11/2026. La ampliación posterior de moneda, crédito E41/E47,
> pagos y revisión documental se documenta en `MONEDAS_PAGOS_REVISION.md`, que prevalece sobre los límites
> iniciales de solo DOP/contado y de ausencia de expedientes. Los resultados históricos de la primera entrega no se reescriben.

## Alcance

Ampliación académica sobre el commit base `c8a62eb25b60745c912ceb3b220d3873e48b602c`. Conserva los flujos E31, E32 y E45 y sus notas. Agrega cinco formularios propios, cinco reglas independientes y un motor transaccional compartido. El selector genérico de ventas no se convierte en una vía alternativa para estos documentos.

Son registros internos, no e-CF aceptados por DGII: no se generan XML, firmas, acuses, envíos, 606, 607, 609 o declaraciones. Los PDF y el QR de consulta conservan esa advertencia y requieren sesión.

## Entrada a cada flujo

En **Facturas > Nuevo comprobante**, seleccionar uno de los formularios especializados:

| Tipo | Ruta | Escenario admitido | Inventario de bienes |
| --- | --- | --- | --- |
| E41 | `/Comprobantes/E41` | Compra ordinaria pagada a proveedor no registrado, con emisor persona jurídica privada | Entrada |
| E43 | `/Comprobantes/E43` | Desembolso del personal relacionado con el trabajo | Sin movimiento |
| E44 | `/Comprobantes/E44` | Venta a cliente identificado con soporte de régimen especial que cubra las líneas | Salida |
| E46 | `/Comprobantes/E46` | Exportación ordinaria de bienes fuera de República Dominicana | Salida |
| E47 | `/Comprobantes/E47` | Pago de renta gravada de fuente dominicana a no residente, dentro de los conceptos admitidos | Sin movimiento |

Administrador y Facturador tienen acceso. El visitante sin sesión no puede emitir ni consultar documentos. No se crean usuarios, autorizaciones fiscales o rangos al instalar el módulo.

## Validaciones independientes

### E41: compras

- Nombre e identificación nacional estructuralmente válida del proveedor, sin convertirlo en comprador del catálogo de clientes.
- Declaraciones sobre no inscripción del proveedor, naturaleza del emisor y escenario ordinario. No se consulta el padrón.
- Solo contado en esta entrega: la fecha debe corresponder al pago/desembolso y emisión. No se calcula una retención futura a partir de una factura a crédito.
- Se introduce el costo real por línea. El precio de venta del catálogo no reemplaza ese costo.
- El catálogo conserva la clasificación y el ITBIS aplicable. Se retiene el 100% del ITBIS calculado, si existe.
- Cada bien ordinario o servicio debe tener un concepto de retención compatible con su tipo. No se aceptan porcentajes libres.
- Los servicios no aumentan existencias. Una compra puede incorporar bienes que antes tenían existencia cero.

### E43: gastos menores

- Responsable del personal, motivo de trabajo y declaración obligatoria.
- Desembolso ya realizado, sin cliente comprador ni beneficiario extranjero en ese papel.
- El importe registrado incluye el costo efectivamente desembolsado, sin separar ni adelantar ITBIS. No se convierte el impuesto del catálogo en un crédito fiscal.
- No genera inventario ni retenciones, incluso si se seleccionó un concepto del catálogo clasificado como bien.
- El uso técnico del indicador 4 no certifica que el artículo del catálogo esté exento; en el PDF se explica que es gasto sin transparentar ITBIS.

### E44: regímenes especiales

- Cliente activo con nombre y RNC/cédula estructuralmente válidos.
- Fundamento, referencia del soporte y vigencia a la fecha de emisión, más declaración del operador sobre la cobertura de todas las líneas.
- Son controles documentales internos y conservadores, no una comprobación en línea de exenciones, una certificación ni una lista universal de requisitos para todos los regímenes.
- Las líneas se guardan exentas para esa operación. No se edita la tasa del catálogo.
- Se usa el precio del catálogo como base antes de impuestos; no se confía en precios o tasas enviados por el navegador.

### E46: exportaciones

- Nombre, identificación extranjera, país distinto de DO, dirección y referencia de exportación.
- Declaración sobre exportación ordinaria de bienes al exterior.
- Rechazo de servicios: este flujo no los transforma en exportaciones de bienes.
- Tasa cero (indicador 3), no exención (indicador 4), y salida de existencias.
- El prototipo es más restrictivo que los casos completos de E46: no resuelve ventas locales de zonas francas, ventas a viajeros, derechos de propiedad sobre intangibles ni procedimientos aduanales.

### E47: pagos al exterior

- Beneficiario, identificación extranjera y país exterior.
- Declaraciones sobre no residencia, renta gravada de fuente dominicana y ausencia de convenio o excepción especial.
- Pago ya realizado. No es un registro de importación de mercancías ni una determinación automática de residencia fiscal.
- Conceptos cerrados: servicios generales gravados admitidos, o licencias de software/publicidad en línea/uso o almacenamiento de datos.
- Los servicios generales no abarcan intereses, convenios ni casos de software cuya clasificación necesite consulta técnica.
- Sin ITBIS ni inventario en este flujo. Se muestran bruto, ISR y neto por separado.

## Retenciones y fechas

La fecha del pago/desembolso se registra como fecha de emisión en los autogenerados admitidos. Las reglas se versionan desde el 01/07/2026 conforme a las publicaciones DGII consultadas el 23/11/2026:

| Flujo y concepto | Hasta 30/06/2026 | Desde 01/07/2026 | Base de cálculo |
| --- | --- | --- | --- |
| E41: bienes ordinarios del escenario privado admitido | Sin ISR | Sin ISR | No se aplica ISR de servicios a un bien |
| E41: servicios profesionales y alquileres | 10% | 15% | Base de la línea |
| E41: servicios técnicos | 10% sobre renta presunta del 20% | 15% sobre renta presunta del 20% | Equivalente a 2% / 3% del bruto base |
| E47: servicios generales gravados admitidos | 27% | 27% | Base de la línea |
| E47: conceptos digitales admitidos | 27% | 15% | Base de la línea |

La selección del concepto sigue siendo responsabilidad del operador. La aplicación valida su compatibilidad y calcula la tasa; no puede comprobar el hecho económico, los contratos o la elegibilidad legal de una operación. No se implementan tratados, intereses, gross-up, retenciones estatales, bienes sujetos a registro ni casos especiales. No se infiere un beneficio fiscal solo por el nombre de un producto.

El monto `Factura.Total` sigue siendo bruto. Las retenciones y el neto están en la instantánea adicional; no se restan del bruto para alterar la facturación. Los reportes separan ventas y compras/gastos/pagos, con un resumen adicional de retenciones ajustadas.

## Reglas comunes y seguridad

- Entre 1 y 100 líneas, cantidades positivas con hasta 2 decimales e importes con hasta 4 decimales unitarios.
- Importes dentro de la precisión persistida; se rechazan totales nulos, negativos o fuera del límite técnico.
- Período admitido desde 01/01/2025 hasta el día comercial dominicano actual. No se habilitan fechas anteriores por asumir tasas históricas no implementadas.
- Catálogos activos, unidad y clasificación consistentes, existencias suficientes en ventas.
- Rango exclusivo del tipo, activo, autorizado para la fecha, vigente y no agotado.
- Transacción serializable y bloqueos de actualización para catálogo/existencias y rango. No hay escrituras parciales si falla el guardado.
- Antifalsificación y token de emisión ligado al usuario y al tipo. Cambiar la ruta o el tipo no reutiliza el formulario.
- Reenvío idéntico: devuelve el documento ya emitido. Reenvío con otros datos: conflicto. Formularios nuevos son operaciones nuevas.
- Los datos de contraparte, soporte, declaración y cálculos se conservan históricamente. Consultar o descargar un PDF no modifica saldos.

## Notas de crédito y débito

Los cinco tipos admiten E34 desde su documento original, con control de cantidades/saldos y conservación de centavos de base, impuesto y retención.

- E41: la reversión física opcional es una **salida al proveedor**, con control de existencia disponible.
- E44/E46: la devolución física opcional es una entrada de los bienes vendidos.
- E43/E47: no se puede crear un movimiento de inventario desde una nota.
- El ISR de las notas conserva el cálculo histórico, no aplica la tasa actual a una compra antigua. El último ajuste absorbe el residuo de centavos.
- Se conserva el tratamiento existente del proyecto para créditos mayores de 30 días: no reducen ITBIS. Este comportamiento no sustituye una evaluación fiscal particular.
- E44/E46 admiten E33 monetaria sin otra salida de bienes.
- E41/E43/E47 no se exponen como facturas de venta para emitir E33. Las correcciones incluidas utilizan E34; no se presenta un flujo de débitos autogenerados no implementado.

## Instalación en una base existente

1. Detener la aplicación y conservar una copia de seguridad comprobable de la base de desarrollo.
2. Trabajar sobre `develop` en el commit base indicado, con el árbol limpio. Si hay cambios propios o una base de código posterior, integrarlos antes; no sobrescribirlos.
3. Aplicar los archivos o el parche de esta entrega, conservando `.sln`, `.csproj`, `appsettings`, User Secrets y credenciales existentes.
4. Restaurar y compilar. No crear otra migración inicial.
5. Aplicar la migración incluida:

```powershell
dotnet restore
dotnet build NexoFELRD.sln --configuration Release
dotnet ef database update --project src/NexoFELRD.Web
```

En la Consola del Administrador de Paquetes de Visual Studio, con `NexoFELRD.Web` como proyecto predeterminado, el último paso equivale a `Update-Database`.

La migración `20261123233148_CompletarComprobantesEspeciales` **agrega** una tabla de instantáneas y cuatro columnas de retención, con cero o nulo para documentos anteriores. No elimina ni recrea tablas existentes en su método Up. No ejecutar su reversión después de registrar información nueva sin una evaluación de recuperación: Down elimina esas nuevas columnas y tabla.

6. Registrar rangos locales simulados para E41/E43/E44/E46/E47 en Secuencias e-NCF. No confundirlos con autorizaciones oficiales.
7. Comprobar un caso por tipo en Windows. La batería automática utiliza bases temporales, no la conexión de desarrollo.
8. Revisar la diferencia y las pruebas antes de crear el commit, hacer push o abrir un PR. Esta entrega no publica ni fusiona cambios en GitHub.

## Fuentes y webgrafía

- DGII. Tipos y estructura de e-CF: https://dgii.gov.do/cicloContribuyente/facturacion/comprobantesFiscalesElectronicosE-CF/Paginas/TipoyEstructurae-CF.aspx
- DGII. Documentación técnica y formato e-CF V1.0, octubre de 2025: https://dgii.gov.do/cicloContribuyente/facturacion/comprobantesFiscalesElectronicosE-CF/Paginas/documentacionSobreE-CF.aspx
- DGII. CA59, retenciones de ISR a personas físicas y cambio desde julio de 2026: https://ayuda.dgii.gov.do/conversations/retenciones-y-retribuciones-complementarias/ca59-qu-porcentaje-del-isr-deben-retener-las-personas-jurdicas-a-las-personas-fsicas-en-la-prestacin-de-servicios/5f3c175f8cd858ce879a130f
- DGII. Retención de pagos al exterior, Ley 30-26: https://ayuda.dgii.gov.do/conversations/discusiones/retencin-isr-pagos-al-exterior-ley-3026/6a4d54ae24898d62399a00c8
- DGII. Retención del ITBIS en compras informales, artículo 7 de la Norma 05-19: https://ayuda.dgii.gov.do/conversations/discusiones/persona-fisica-que-realiza-comprobantes-b11/6595c14e9f7c382844f3cedc
- DGII. CA3470, uso de comprobantes para exportaciones y exclusión de servicios: https://ayuda.dgii.gov.do/conversations/facturacin/ca3470-cundo-se-debe-emitir-el-comprobante-fiscal-para-exportaciones-b16e46/5f3c175d8cd858ce879977e0
- DGII. CA4763, datos y retenciones en autogenerados: https://ayuda.dgii.gov.do/conversations/facturacin-electrnica/ca4763-cmo-se-emite-un-comprobante-fiscal-electrnico-ecf-en-el-facturador-gratuito/62349032a48a5020cd197e23
- DGII. CA5299, notas sobre autogenerados y límites del F606: https://ayuda.dgii.gov.do/conversations/facturacin-electrnica/ca5299-cmo-debo-reportar-las-notas-de-crdito-electrnicas-emitidas-para-anular-o-modificar-un-comprobante-fiscal-electrnico-autogenerado/68d2f942c8792738a62570d1
