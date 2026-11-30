# Roadmap técnico

## Etapa 1 Base del proyecto

- Crear repositorio, solución y proyecto MVC.
- Configurar SQL Server, Entity Framework Core e Identity.
- Crear navegación y pantallas iniciales.

## Etapa 2 Seguridad y catálogos

- Completar login, roles y usuario administrador.
- Implementar clientes y productos.
- Agregar validaciones y mensajes de resultado.

## Etapa 3 Facturación e inventario

- Crear factura y detalle.
- Calcular subtotal, ITBIS y total en el servidor.
- Confirmar la venta dentro de una transacción.
- Descontar existencias y registrar movimientos.

## Etapa 4 Documento digital y reportes

- Generar PDF y código QR.
- Consultar facturas por fecha y estado.
- Completar dashboard y reportes básicos.

## Etapa 5 Calidad y entrega

- Agregar pruebas unitarias y de integración.
- Corregir hallazgos de seguridad y experiencia.
- Preparar datos de demostración, manual y despliegue.

## Ampliación de los tipos electrónicos

El catálogo del modelo contiene los diez códigos, pero eso no significa que todos tengan emisión implementada.

- Implementados: E31, E32 y E45; ventas especiales E44/E46 y flujos propios E41/E43/E47, dentro de los escenarios delimitados en `COMPROBANTES_ESPECIALES.md`.
- E34 se crea desde el original. E33 está disponible para los tipos de venta, no como un débito genérico sobre compras/gastos.
- Incorporados en `MONEDAS_PAGOS_REVISION.md`: E41/E47 a crédito con pagos, retenciones practicadas y saldos; reembolsos E43; DOP/USD/EUR con tasa manual; expedientes de revisión documental y tasa ISR particular expresamente aprobada.
- Continúan fuera del alcance: verificación automática de elegibilidad fiscal sin servicio documentado, motor universal de convenios, revaluación cambiaria, otros supuestos de zonas francas y procedimientos aduanales.
- Cada incorporación debe cubrir validación del servidor, secuencias, efecto sobre inventario cuando corresponda, reportes, PDF, idempotencia y pruebas.
- La firma, transmisión, recepción y aceptación ante DGII constituyen un alcance diferente. No están implementadas por habilitar estos tipos en el prototipo.
