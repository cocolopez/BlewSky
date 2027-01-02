# Revisión del código (145 archivos, unas 25.000 líneas)

## Barrido automático de todo el código
- Lectura de números sin tener en cuenta la coma decimal: sin casos.
- Manejadores asíncronos sin protección: ahora los errores no previstos se avisan en pantalla.

## Revisado a mano (parcial)
- Flujo de implantes, cambio de paciente, guardado automático, impresión e informes.

## Pendiente de revisar a mano
- [x] Tanda 1: férulas y setup (cálculos largos, cancelación, arrastre y cambio de caso). Sin revisar en detalle: dibujo de las vistas. Detalle menor pendiente: el campo de centro de resistencia no se actualiza al deshacer.
- [x] Tanda 2: segmentación y análisis (se quitó una detección automática duplicada). Sin revisar en detalle: pinceles, curvas de margen y fórmulas del análisis.
- [x] Tanda 3: guías (se bloquea la exportación si los implantes cambiaron). Sin revisar en detalle: dibujo de vistas y panorámica.
- [x] Tanda 4: resultados desactualizados en coronas, prótesis, cubeta y cefalometría; lectura repetida de brackets. Sin revisar en detalle: fórmulas de cada cálculo contra casos reales.
- [x] Tanda 5: lectores de mallas probados con archivos dañados. Sin probar: lectura DICOM y cálculo de mallas con escaneos reales.
