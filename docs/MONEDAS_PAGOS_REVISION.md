# Monedas, pagos y revisión documental

Actualización funcional del 29/11/2026 sobre `develop`, commit `27477c07db1c68b8096b86b282c7df173a22e687`.
El proyecto continúa siendo un prototipo académico: sin XML fiscal, firma, transmisión ni aceptación ante DGII.

## 1. Moneda original y conversión manual

Los formularios E31, E32, E41, E43, E44, E45, E46 y E47 admiten DOP, USD y EUR.
Para DOP la tasa es exactamente 1. Para USD/EUR, el usuario introduce cuántos pesos dominicanos equivalen a una unidad de la moneda.
Se admiten tasas positivas, hasta 1,000,000 DOP, con hasta 6 decimales. No se consulta una API ni se precarga una tasa actual como si fuera histórica.

**La moneda seleccionada es la unidad de los precios/costos numéricos de esta emisión.**
En ventas, se toma el valor numérico del catálogo, sin aceptar un precio manipulado desde el navegador, y se interpreta en esa moneda.
En compras/gastos/exterior se introduce el costo real en esa moneda. El catálogo no cambia ni se revalúa.
Para moneda extranjera es obligatorio confirmar esta interpretación y el origen manual de la tasa.
No se debe seleccionar USD esperando que el sistema divida automáticamente un precio de catálogo expresado en DOP.

Ejemplos de conversión sin impuestos:

| Importe original | Tasa introducida | Equivalente |
| --- | --- | --- |
| 100 USD | 59 DOP por USD | 5,900 DOP |
| 100 USD | 60 DOP por USD | 6,000 DOP |
| 100 EUR | 65.25 DOP por EUR | 6,525 DOP |

El servidor calcula primero los importes de origen. Conserva moneda, tasa, subtotal, impuesto, total y no facturable originales;
en las líneas extranjeras también conserva precio/costo unitario, subtotal e ITBIS de origen.
Después convierte precios a 4 decimales e importes a 2, con redondeo AwayFromZero por línea/componente.
Los campos fiscales y reportes generales siguen expresados en DOP. La suma del detalle coincide con sus totales fiscales.
Puede existir un centavo de diferencia frente a multiplicar únicamente el total original: el PDF informa ese ajuste cuando ocurre.
Se rechazan conversiones que excedan la precisión admitida o produzcan un total fiscal cero.

El PDF y el detalle muestran la moneda original, tasa manual, total original y equivalente DOP. Las filas fiscales están en DOP.
El Excel conserva sus seis hojas y agrega al final de Documentos las columnas Moneda original, Tasa manual DOP y Total moneda original;
las columnas principales no mezclan monedas y los valores permanecen numéricos.

Cambiar una tasa en un formulario nuevo no modifica documentos emitidos.
Las notas heredan la moneda y tasa del documento original, ignorando cambios enviados desde el navegador.
Sus cálculos fiscales existentes continúan en DOP. En notas de débito, el monto adicional que pide el formulario sigue siendo DOP;
se muestra su equivalente en la moneda histórica del original. No se habilita una tasa independiente para la nota.
Las notas de crédito distribuyen los centavos de moneda original acumulativamente para no perder el residuo final.

**Alcance tributario:** una tasa manual no es una tasa oficial. La aplicación no certifica que la elegida sea adecuada para una declaración.
La documentación DGII consultada refiere al Banco Central y a la fecha de emisión; la elección arbitraria del operador no sustituye ese criterio.

## 2. Compras y exterior a crédito

E41/E47 admiten Contado o Crédito. Crédito exige vencimiento igual o posterior a la emisión.
La emisión corresponde a la compra/prestación, no se desplaza a un pago posterior.
El comprobante conserva las retenciones previstas con el criterio aplicado al emitir; cada pago registra por separado la práctica de esas retenciones.
El módulo es una conciliación interna, no prepara ni transmite 606/609 ni recalcula automáticamente criterios tributarios que requieran una revisión particular.
Si una operación ordinaria afectada cruza el cambio de reglas del 01/07/2026 entre emisión y pago, se bloquea el pago para conciliación fiscal,
en lugar de practicar automáticamente una tasa histórica. Ese cruce no se presenta como un caso tributario universalmente resuelto.

En **Pagos y reembolsos**, abrir la cuenta del comprobante y registrar:

1. Fecha del pago, entre la emisión y el día comercial actual, no anterior al último pago activo.
2. Importe **bruto aplicado al saldo, en DOP**, con 2 decimales. No es el efectivo neto.
3. Referencia de recibo, transferencia u otro soporte del pago.

El servidor distribuye las retenciones previstas proporcionalmente; el último abono absorbe el residuo de centavos.
Bruto aplicado = neto entregado + ITBIS practicado + ISR practicado.
No acepta importes nulos, negativos, con exceso de precisión o superiores al saldo.
Cada formulario está ligado al usuario y al documento; reenviar el mismo pago no lo duplica.
Los pagos simultáneos bloquean la misma cuenta y no pueden sobrepasar el saldo.
No consumen otra secuencia ni crean movimientos de inventario.

Una operación nueva al contado E41/E47 registra automáticamente un pago inicial dentro de la misma transacción de emisión.
Los documentos anteriores a la actualización no reciben pagos inventados por la migración: se identifican como históricos sin conciliación de apertura.
Solo deben registrarse pagos respaldados por hechos y soportes comprobables.

Los pagos se aplican en DOP contra el valor histórico. No se implementan revaluación cambiaria, ganancias/pérdidas por diferencias de cambio,
pagos cruzados entre divisas, conciliación bancaria ni integración con bancos.

## 3. E43 y reembolsos al personal

E43 conserva su naturaleza de gasto ya realizado por el personal, no de compra pendiente a crédito.
El registro del E43 no inventa un reembolso de la empresa al empleado.
Su cuenta permite registrar reembolsos parciales o totales, sin retenciones ni inventario.

## 4. Correcciones y notas posteriores

Solo Administrador puede anular un registro de pago, con motivo obligatorio. No se elimina su importe original, usuario ni fecha;
se conserva quién lo anuló, cuándo y por qué. La anulación es corrección del registro interno, no una devolución bancaria o fiscal.

Las notas siguen ajustando el bruto y las retenciones previstas. No reescriben pagos realizados.
Si una nota deja un saldo a favor o reduce retenciones ya practicadas, la cuenta lo identifica como pendiente de conciliación.
Se impiden nuevos pagos cuando sería necesario regularizar retenciones anteriores.
No se simula que un saldo a favor ya fue devuelto ni se emite una devolución bancaria o tributaria automática.

Reportes muestra por separado los pagos activos según **fecha de pago** y el tipo filtrado:
bruto aplicado, neto pagado/reembolsado e ITBIS/ISR practicados. También figuran en Resumen del Excel y PDF de reportes.
Una factura del mes anterior pagada este mes no se convierte en una emisión de este mes.

## 5. Revisión documental sin API

En **Revisiones documentales**, solo Administrador crea y resuelve expedientes para E41/E44/E45/E46/E47.
Se registran tipo, contraparte, identificación, país cuando corresponde, vigencia, fundamento, referencia,
fuente HTTPS opcional y soporte PDF de hasta 5 MB. El archivo se descarga como adjunto bajo autorización; no se publica en wwwroot.
Se conserva SHA256 para identificar la copia revisada. La cabecera PDF y el hash no certifican autenticidad ni firma digital.

El expediente nace Pendiente. Aprobar requiere soporte y una decisión fundamentada; también puede rechazarse.
Una decisión resuelta es inmutable: para cambiar criterio se crea otra revisión.
No existen estados «validado por DGII» ni respuestas oficiales simuladas. Los datos sin expediente siguen siendo declarados, no verificados en línea.

Para adjuntar una revisión o usar un tratamiento particular, su tipo, identificación, país y vigencia deben coincidir con la operación.
El comprobante conserva su referencia y decisión históricas.

En E41/E47, el Administrador puede documentar una tasa ISR particular, entre 0 y 100%, con hasta 2 decimales y fundamento explícito.
El Facturador no envía una tasa libre: selecciona el expediente aprobado y el concepto «Caso documental aprobado» en las líneas correspondientes.
Sin aprobación compatible, la emisión se bloquea. Elegir un país no concede una exención ni aplica un convenio.
Este mecanismo registra una decisión documentada del responsable: no decide por sí mismo residencia, elegibilidad o interpretación legal.
No agrega ISC, tratados completos, exenciones generales de todos los impuestos ni procedimientos aduanales.

## 6. Migración, pruebas e integración

Migración aditiva: `20261129163038_IncorporarMonedaPagosYRevisionFiscal`.
Agrega metadatos de moneda, dos tablas y relaciones. Los documentos anteriores permanecen DOP con tasa 1 e importes originales intactos;
los nuevos campos de origen quedan nulos para no inventar un historial que no existía.
No se cambia la conexión, el framework, los paquetes del proyecto ni los roles. No se recrea la base.
La reversión Down elimina los nuevos datos; no debe usarse después de registrar información como si fuera una recuperación inocua.

Aplicar el parche sobre el commit base, compilar, aplicar las migraciones incluidas y ejecutar `tests/Verificar-Funcionalidad.ps1`.
El procedimiento de Windows y las rutas exactas se detallan en `LEEME_INTEGRACION.md` del paquete.
La batería cubre regresión, moneda, pagos, retenciones, duplicados, concurrencia, permisos, antifalsificación y revisión documental con SQL Server temporal.
No equivale a certificación fiscal ni a E2E JavaScript en un navegador real.

## Fuentes y webgrafía

- DGII. Tipos y estructura de e-CF: https://dgii.gov.do/cicloContribuyente/facturacion/comprobantesFiscalesElectronicosE-CF/Paginas/TipoyEstructurae-CF.aspx
- DGII. E41: emisión por fecha de compra/prestación, contado o crédito: https://ayuda.dgii.gov.do/conversations/discusiones/comprobantes-electronicos-e41/69fb7a22169cf92e2e7ad248
- DGII. E47 a crédito: emisión y pago posteriores: https://ayuda.dgii.gov.do/conversations/discusiones/buenos-dias-cuando-contrato-un-servicio-a-exterior-y-debo-emitir-una-factura-e47-y-decha-factura-es-a-credito-45-dias-debo-emitir-el-e47-con-la-fecha-de-la-contratacion-del-servicio-para-registrar-el-gasto-o-el-e47-debe-emitirse-en-la-fecha-en-que-se-hace-el-pago-y-la-retencion/69c52bee0a82483551a12235
- DGII. Conversión de moneda extranjera y fecha: https://ayuda.dgii.gov.do/conversations/discusiones/ayuda-reporte-606/655d16bc718dd4044a9e3664
- DGII. Verificación de documentos emitidos por DGII: https://ayuda.dgii.gov.do/conversations/informacin-general/ca3500-cmo-puedo-verificar-la-autenticidad-de-documentos-emitidos-por-la-dgii-con-firmas-electrnicas-digitales-o-codificadas/5f3c17688cd858ce879c047d
- Microsoft. Transacciones EF Core: https://learn.microsoft.com/en-us/ef/core/saving/transactions
- Microsoft. Aplicación de migraciones: https://learn.microsoft.com/en-us/ef/core/managing-schemas/migrations/applying
