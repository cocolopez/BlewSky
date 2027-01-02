# Estado del proyecto Blewsky (para retomar en otro chat)

Programa de planificación dental 3D para Windows: C# / WPF / .NET 8, compilación en GitHub Actions. El plan de etapas está en `Plan_etapas_Blewsky.txt` (se sube aparte). Este archivo resume lo hecho, cómo está organizado el código y lo que falta.

## Cómo se trabajó (importante para seguir)
- En el entorno de trabajo (Linux) **no se puede compilar WPF**: solo se compila y se prueba con pruebas automáticas la parte de cálculo (`Core/` y algunos archivos de modelos), con un proyecto de pruebas aparte. Las ventanas WPF (construidas en código) se revisaron solo por sintaxis, nombres duplicados y que cada `Click=` del XAML tenga su método. **Nunca se compilaron ni se probaron a mano: es el mayor riesgo.** Si el build de GitHub falla, hay que pasar el log para corregirlo.
- Las pruebas de `Core/` son 12 grupos: `""`, `prof`, `s2`, `s2b`, `s3`, `s3b`, `s4`, `s4b`, `s5a`, `s5b`, `s5c`, `s5d`; todas pasan. Se probó solo con mallas sintéticas (ninguna con escaneos o tomografías reales).
- Cada etapa entrega el proyecto completo como `bs.zip`. Al descomprimir se salta la carpeta `.github`, así que **hay que reemplazar a mano `.github/workflows/build.yml` en el repositorio** (la versión nueva publica releases con tag `v*`).
- Todo está en español (interfaz, documentos y comentarios).

## Hecho
| Etapa | Qué incluye | Documento |
|---|---|---|
| 0 | Barra de módulos, carpeta `Core/`, deshacer/rehacer, proyecto `.bsproj`, panel de errores | `docs/CORE.md` |
| 0b | Licencia MIT, avisos de terceros, aviso médico, catálogos genéricos, workflow de releases | `LICENSE`, `THIRD-PARTY-NOTICES.md`, `docs/NOMBRE-Y-MARCAS.md` |
| 1 | Edición de mallas: reparar, rellenar, cortar, reducir, vaciar con relleno interno | `docs/EDICION-MALLAS.md` |
| 2 | Seguridad de implantes, cavidades (seno, fosas), guías por tipo, guía apilada, kits de fresado, reducción ósea | `docs/PLANIFICACION.md` |
| 3 | Férulas oclusales y placas (socavados, blockout, cáscara, oclusión, articulador paramétrico, verificación del ajuste) | `docs/FERULAS.md` |
| 4 | Segmentación de dientes del escaneo: semillas automáticas o manuales, pincel, dividir, fusionar, margen gingival, medidas, FDI con ausencias, exportación | `docs/SEGMENTACION.md` |
| 5a | Análisis ortodóncico: Bolton, espacio, resalte, sobremordida, líneas medias, anchos | `docs/ORTODONCIA.md` |
| 5b | Setup: mover dientes en ejes locales, simetría, colisiones, barra de espacio, IPR, attachments, botones, cortes para elásticos | `docs/ORTODONCIA.md` |
| 5c | Etapas: límites por etapa, 4 estrategias, posiciones intermedias, animación, tablas CSV | `docs/ORTODONCIA.md` |
| 5d | Modelos STL por etapa (base plana, etiqueta, hueco, línea de recorte) y retenedores removible y fijo | `docs/ORTODONCIA.md` |

## Mapa del código
- `Core/`: todo el cálculo (sin WPF). Mallas (`MeshOps*.cs`, `MeshFill.cs`, `MeshCut.cs`, `MeshDecimate.cs`, `MeshHollow.cs`), planificación (`Safety.cs`, `Cavity.cs`, `DrillKit.cs`), férulas (`Splint.cs`, `Articulator.cs`), segmentación (`ToothSegmentation*.cs`, `SegmentationData.cs`), ortodoncia (`OrthoAnalysis.cs`, `ToothMotion.cs`, `SetupEngine.cs`, `Attachments.cs`, `Staging.cs`, `StageModels.cs`, `StageBuilder.cs`, `OutputSettings.cs`), proyecto (`BsProject.cs`).
- Ventanas (WPF, construidas en código): `MeshEditWindow`, `SplintWindow`, `SegmentationWindow`, `OrthoWindow`, `SetupWindow` (3 archivos parciales). La conexión con la ventana principal está en `MainWindow.*.cs` (por ejemplo `MainWindow.Ortho.cs`, `MainWindow.Segmentation.cs`).
- Guardado: el `.bsproj` es un zip con `plan.json`, mallas STL, segmentaciones (etiquetas por triángulo, comprimidas) y el setup de ortodoncia (campo `Setup`). Los proyectos viejos abren igual.

## Falta
**Etapa 5 (lo que quedó afuera a propósito o por límites):**
- Gizmo 3D completo (ya se puede arrastrar: Shift = mesial/vestibular, Ctrl = rotación).
- Centro de resistencia en la raíz (los giros son alrededor de la corona; no hay raíces en el escaneo).
- Modelos probados con impresión y termoformado reales; la línea de recorte es aproximada.
- Diseñar el alineador mismo (hoy se exportan los modelos para termoformar).

**Etapas del plan sin empezar:**
- **6** (`docs/IBT.md`): hecha en primera versión; falta probar en Windows.
- **7** (`docs/PROTESIS.md`): completa en lo planificado; falta probar en Windows.
- **7** Prótesis removible.
- **8** Coronas, puentes y CAD.
- **9** Segmentación craneofacial, vía aérea y cefalometría.
- **10** Comunicación, informes y exportación.

**Pendientes del usuario / decisiones:**
- Reemplazar `.github/workflows/build.yml` en GitHub.
- Revisar el nombre "Blewsky" (suena a "Blue Sky"; ver `docs/NOMBRE-Y-MARCAS.md`) y los nombres de marcas del catálogo de implantes.
- Verificar la licencia de `fo-dicom.Codecs` (marcada en `THIRD-PARTY-NOTICES.md`).
- **Probar en Windows** las ventanas nuevas con casos reales; cada documento de `docs/` tiene una lista corta de pruebas sugeridas al final.

## Cómo seguir en otro chat
Subí el `bs.zip` actual y `Plan_etapas_Blewsky.txt` (y este archivo viene dentro del zip). Pedí la etapa siguiente (6) o, si el build falla, pegá el log de GitHub Actions primero.

## Pendientes de etapas anteriores (no pasar de etapa sin anotarlos)
- Etapas 5, 6 y 7: probar en Windows (gizmo, centro de resistencia, eje de retiro, guardado de prótesis).
- Etapa 6: prueba de impresión de la cubeta.
- Etapa 7: articulador real y anatomía de biblioteca comercial (fuera de alcance según el plan).
- Etapa 8 (`docs/CORONAS.md`): probar en Windows.
- Etapa 9 (`docs/CRANEO.md`): probar en Windows con un CBCT real.
- Etapa 10 (`docs/COMUNICACION.md`): textura en PLY, probar en Windows.

## Plan de mejoras
- M1 (estabilidad y pruebas): SALTEADA a pedido; pendiente completa.
- M2: hecho importar CSV de implantes, pieza de prueba de ajuste, registro de verificación de medidas y resumen de contactos en férulas. Pendiente: cargar datos de fabricante verificados (CSV), imprimir y validar guía y férula, . La articulación ya analiza todas las excursiones.
- M3: hecho vista previa en vivo del gizmo, comparación antes/después y diseño directo de alineadores. Corrección de segmentación: limpieza de bordes e islas y atajos. Pendiente: detección automática de dientes más precisa; imprimir un caso completo.
- M4: hecho eje de retiro y retenciones visibles en 3D, y ventanas en la cubeta. Pendiente: biblioteca de brackets con prescripción completa (requiere datos del fabricante), base adaptada al diente, refuerzos e imprimir una cubeta.
- M5: hecho balance con el articulador (rotaciones promedio), puntos arrastrables, línea media y eminencias radiculares. Pendiente: dientes con anatomía detallada (cargar una biblioteca STL propia o con licencia libre) e imprimir una prótesis de prueba.
- Cerrado después: M4 base de resina adaptada y refuerzo; M6 ajuste automático de contactos; M7 puntos arrastrables y SNPg.
- Pendiente de programar: M3 detección automática más precisa; M5 anatomía detallada; M6 margen automático, deformación libre y conectores anatómicos; M7 orientar el volumen, pincel de corrección y más análisis; M8 textura PLY, diseño de informe con vista previa, visor con todos los módulos y manual.
- M6 cerrado en código: margen automático (propuesta), suavizado y deformación local, conectores ovalados. Queda: probar e imprimir.
- M7 cerrado en código: orientación de la lateral, pinceles de corrección, puntos arrastrables y análisis de incisivos. Los pinceles actúan sobre cráneo, maxilar y mandíbula, no sobre la vía aérea. Queda: probar con un CBCT real.
- M8 cerrado en código: textura y color en PLY, vista previa del informe, visor con prótesis, coronas y cráneo, y manual (`docs/MANUAL.md`). Queda: probar en Windows.
- M3: la detección automática es "Sugerir semillas automáticamente", que ya existía. Falta validarla con escaneos reales.
- M5: anatomía genérica con cúspides, surcos, rebordes y mamelones. No reemplaza una biblioteca anatómica.
- M1 (pruebas automáticas en el build) sigue pendiente. El build compila.
- M1: hay pruebas automáticas del cálculo en `tests/`, que corren al publicar en GitHub Actions. Las ventanas nuevas tienen deshacer/rehacer, progreso y cancelar. Pendiente: pruebas manuales de las ventanas en Windows.
- Flujo de implantes: guía paso a paso, avisos de nervio e implantes antes de exportar, guardado automático y recuperación.
- Hecho también: lista de pacientes y valores por defecto (implante, manguito, impresora).
- Hecho: mallas del caso disponibles en prótesis, coronas y comunicación; panel Imprimir; informe del caso en un paso. Pendiente: probar en Windows; la prótesis y la cefalometría guardada ya entran en Imprimir e informe.
- Avisos de seguridad con el CBCT (aire y falta de hueso alrededor del implante). No revisa dientes vecinos. Esc cancela en férulas y setup.
