# Core/: servicios compartidos (sin interfaz)

Todo está en el namespace `ImplantPlan`. Las mallas son `TriMesh { List<Vector3> V; List<int> T }` en mm. **Ninguna operación modifica la malla de entrada**: devuelven una nueva.

## MeshOps (Core/MeshOps.cs; clase parcial, el resto está en StlReader.cs)
| Función | Qué hace |
|---|---|
| `Merge(a, b)` / `Merge(lista)` | Unión simple (junta las mallas, sin booleana). |
| `Boolean(a, b, BoolOp, voxelMm)`, `Union`, `Intersect`, `Subtract` | Booleanas por vóxeles con campo de distancia (exacto cerca de la superficie). Mallas **cerradas**. Pierde detalle más fino que el vóxel (por defecto 0,25 mm; si la malla es muy grande el vóxel se engrosa solo hasta 30 M de vóxeles). Con las pruebas internas el error de volumen fue < 0,5 % en cubos. |
| `Offset(m, mm, voxelMm)` | Offset robusto (positivo engrosa, negativo adelgaza), sin autointersecciones. |
| `OffsetNormals(m, mm)` | Offset rápido por normales (distancias chicas, puede autointersecarse en cóncavo). |
| `SmoothLaplacian`, `SmoothTaubin` | Suavizado; Taubin conserva el volumen. `pinBoundary` fija el borde abierto. |
| `Weld`, `Compact`, `Transform`, `Translate`, `FlipNormals`, `VertexNormals`, `Bounds`, `Clone` | Utilidades. |
| `Analyze(m)` | `MeshStats`: triángulos, aristas abiertas, aristas no-manifold, área, volumen, `Watertight`. |

## UndoRedo (Core/UndoRedo.cs)
- `UndoRedoStack<T>`: pila genérica por fotos del estado (`Push(nombre, estadoAntes)` antes de operar; `TryUndo/TryRedo(estadoActual, out ...)`). Límite de pasos y de memoria.
- `MeshHistory`: historial de una malla (`Apply(nombre, op)`, `ApplyAsync`, `Undo`, `Redo`, `Current`, evento `Changed`). Es independiente del deshacer de implantes de `MainWindow` (no se tocó).

## BsProject (Core/BsProject.cs)
`BsProjectFile.Save(path, BsProject, mallasPorId)` / `Load(path)`. Formato: zip con `plan.json` (`FormatVersion`, `Module`, `Volume`, `Plan`, `Meshes`) y `meshes/*.stl`. Guarda en un temporal y reemplaza al final. Rechaza versiones futuras. La integración con la ventana está en `MainWindow.Bsproj.cs`. Para un módulo nuevo: poner su plan en `BsProject.Plan` (JSON) y sus mallas en `Meshes`, con un `Role` propio.

## ErrorLog (Core/ErrorLog.cs)
`ErrorLog.Add(ex, "origen")` desde cualquier hilo. Agrupa repetidos, escribe `registro/errores-AAAAMMDD.log`. `App.xaml.cs` engancha las excepciones de la interfaz, de otros hilos y de tareas. El panel está en `ErrorLogPanel.cs`.

## Modules (Core/Modules.cs)
Lista de módulos (`Id`, `Name`, `Available`, `Summary`, `Planned`). Para activar uno: poner `Available = true` y mostrar/ocultar sus pestañas, barras y menús en `ApplyModuleChrome()` (`MainWindow.Core.cs`).

## MeshOps: edición de mallas (etapa 1; Core/MeshFill.cs, MeshCut.cs, MeshDecimate.cs, MeshHollow.cs)
| Función | Qué hace |
|---|---|
| `BoundaryLoops(m)`, `LoopPerimeter` | Bordes abiertos como listas ordenadas de vértices. |
| `FillHoles(m, maxPerimetroMm, refinar, suavizado)` | Cierra agujeros: triangulación de área mínima (≤ 90 vértices) o recorte de orejas; con `refinar` subdivide y suaviza el parche (estilo Liepa). |
| `RemoveSmallComponents`, `KeepLargestComponent` | Islas. |
| `OrientConsistently(m, out caras)` | Normales coherentes y hacia afuera. |
| `Repair(m, maxHoleMm, suavizado, out RepairReport)` | Reparar en un paso. |
| `ClipPlane(m, punto, normal, tapar)` | Recorte con plano (+ tapa). |
| `ClipPolygon(m, curva, dirección, conservarDentro)` | Recorte con curva proyectada. |
| `CloseBase(m, abajo, distancia)` | Cierra la base (extiende paredes o corta). |
| `RemoveRegionAndFill(m, centro, radio, suavizado)` | Quitar brackets / attachments. |
| `Decimate(m, triángulos)` | Reducción por error cuádrico. |
| `Hollow(m, pared, vóxel, drenajes, Ø, abajo, InfillKind, celda, grosor)` | Vaciado con drenajes y relleno (panal / triángulos / retícula). |

`LongKeyComparer` (en MeshOps.cs) es obligatorio para cualquier `Dictionary<long,…>` / `HashSet<long>` con claves de aristas: el hash por defecto de `long` colisiona y vuelve todo lentísimo.
La ventana está en `MeshEditWindow.cs` y se conecta en `MainWindow.MeshEdit.cs`.

## Etapa 2 (Core/Safety.cs, Cavity.cs, GuideTypes.cs, DrillKit.cs, StackedGuide.cs, BoneReduction.cs, LibraryImport.cs, PlanningSettings.cs)
| Clase | Qué hace |
|---|---|
| `SafetyChecker.Check(...)` | Avisos implante–implante / nervio / pared ósea / cavidad. `SafetySettings` guarda las distancias (rojo / amarillo). `MeasureBoneWall` mide el espesor de hueso alrededor del eje. |
| `CavityTracer.Grow(vol, puntos, nombre, airHu, radio, protecciónFuga)` → `CavityMask` | Trazado de seno / fosa nasal por crecimiento de región; `Contains`, `DistanceTo`, `ClearanceTo(implante)`, `FloorAt(x,y)`, `ToMesh`, `FloorMesh`. |
| `GuideParams.For(GuideType)`, `ReductionPlane` | Valores de partida por tipo de guía y plano de reducción ósea. `GuideBuilder.Build` y `GuideFromScan.Build` aceptan cobertura / holgura / plano (parámetros nuevos opcionales: sin ellos se comportan como antes). |
| `DrillPlanner.Build(kit, ...)`, `DrillKitCatalog` | Secuencia de fresado desde un kit JSON. |
| `StackedGuide.Build(...)` | Base con collares y pines + niveles encastrables. Usa `MeshOps.BooleanMany` (unión y resta de varias mallas cerradas por vóxeles) y `MeshPrims.Cylinder`. |
| `BoneReduction` | Recorta el hueso por el plano, muestreo con lo reducido como aire y plantilla de verificación en arco. |
| `LibraryImporter.Import(carpeta, datos)` | Suma catálogos JSON y STL a los del usuario sin pisar nada. |
| `PlanningSettings` | Distancias, kit y densidad que se recuerdan (`planificacion.json`). |
La integración con la ventana está en `MainWindow.Safety.cs`, `MainWindow.Guides2.cs`, `MainWindow.Drilling.cs` y `FormDialog.cs`.

## Etapa 3 (Core/Splint.cs)
| Función | Qué hace |
|---|---|
| `HeightMap.Build(malla, direcciónDeRetiro, celda, margen)` | Mapa de alturas visto desde el lado de retiro. |
| `UndercutMap(malla, dirección)` | Por vértice, cuánto queda escondido bajo la superficie visible (mm). |
| `SuggestInsertion(malla)` | Dirección con menos superficie mirando hacia atrás (aproximada). |
| `DistanceMap(a, b, máx)` | Distancia de cada vértice de A a la superficie de B (mapa de contactos). |
| `OpenAboutHinge(malla, traslación, pivote, eje, grados)` | Apertura simple: traslación + giro sobre un eje de bisagra. |
| `BuildSplint(arcada, curvaDelLímite, antagonista, SplintParams)` | Genera la férula: blockout, holgura, espesor, borde recto o festoneado, plano / rampas / indentaciones. |
La ventana está en `SplintWindow.cs` y se conecta en `MainWindow.Splint.cs`.

## Mejoras de la etapa 3
- `RepairNonManifold(malla)` (Core/MeshFill.cs): quita los triángulos de aristas no-manifold y vuelve a cerrar los huecos; solo se queda con el resultado si mejora. Se aplica a la férula y al vaciado por vóxeles.
- `BuildSplint` informa en `SplintResult` el ajuste real (`MinClearance`, `TrappedVertices`, `RemovalTrapped`, `FitSummary`) y `BuildSplintMulti(..., IList<TriMesh> antagonistas, ...)` barre varias posiciones de la arcada opuesta.
- `Articulator` (Core/Articulator.cs): `MandibleMotion` (protrusiva, lateralidades con Bennett, apertura) y `SweepAntagonist`.
- La distancia exacta de los vóxeles cercanos a la superficie (`RefineBand`) ahora se calcula en paralelo por capas: acelera booleanas, offset, vaciado y férulas.

## Etapa 4 (Core/ToothSegmentation.cs, Core/SegmentationData.cs)
| Clase / función | Qué hace |
|---|---|
| `MeshGraph`, `VertexLocator` | Vecinos y normales de cada vértice; búsqueda del vértice más cercano a un punto. |
| `MeanCurvature` | Curvatura media con signo por vértice (convexo +, cóncavo −). |
| `AutoGumSeeds`, `Segment` | Semillas de encía automáticas y crecimiento competitivo desde semillas (costo mayor al cruzar concavidades). |
| `Brush`, `Merge`, `Split`, `SetMargin` | Corrección manual: pincel, fusionar, dividir y margen gingival dibujado (la curva se pega al surco; rechaza lazos que no cierran el diente). |
| `Measure`, `SuggestFdi` | Eje, anchos y altura por diente; numeración FDI sugerida. |
| `ToTriangleLabels`, `ToVertexLabels`, `EncodeLabels`, `DecodeLabels`, `ToothMesh` | Guardado en el proyecto (por triángulo, comprimido) y exportación de cada diente (con base cerrada opcional). |
| `BsSegmentation` | Formato dentro del `.bsproj` (campo nuevo `Segmentations`; los proyectos viejos abren igual). |
La ventana está en `SegmentationWindow.cs` y se conecta en `MainWindow.Segmentation.cs`.

## Mejoras de la etapa 4 y etapa 5a (Core/ToothSegmentation2.cs, Core/OrthoAnalysis.cs)
| Función | Qué hace |
|---|---|
| `SuggestSeeds(grafo, curvatura, oclusal, SeedParams, SegParams)` | Semillas automáticas: máximos locales de altura + crecimiento de regiones + fusión por profundidad del valle (`MergeDepth`). Es una sugerencia. |
| `CleanLabels(grafo, etiquetas, ...)` | Quita partes sueltas e islas chicas y alisa los bordes por voto de vecinos. |
| `SuggestFdi(dientes, marco, superior, dientesDerecha, out notas)` | Numeración FDI con detección de ausencias por huecos y línea media elegible. |
| `ToothMetrics.Tip` y ancho MD por franja | Punta de la corona; el ancho mesiodistal se mide donde están los contactos. |
| `OrthoAnalyzer.FromSegmentation` / `Analyze` | Dientes medidos → Bolton, espacio sobre la forma de arcada (ajuste de cuarto grado), resalte, sobremordida, líneas medias, anchos transversales y avisos. `OrthoResult.ToText()` arma el informe. |
La ventana está en `OrthoWindow.cs` y se conecta en `MainWindow.Ortho.cs`; el caso se guarda en el `.bsproj` (mallas con rol `ortho` y sus segmentaciones).

## Etapa 5b a 5d (Core/ToothMotion.cs, SetupEngine.cs, Attachments.cs, Staging.cs, StageModels.cs, StageBuilder.cs, OutputSettings.cs)
| Clase | Qué hace |
|---|---|
| `ToothFrame`, `ToothMove`, `ToothMotion` | Ejes locales de un diente (mesial por cuadrante FDI) y movimiento de 6 componentes; `Matrix` lo lleva a una matriz rígida; `Mirrored` y `MirrorFdi` para la simetría. |
| `SetupEngine` | Dientes sólidos y encía a partir de la segmentación; vecinos, `Overlaps` (penetración), IPR plano por contacto (`WithIpr`, `ValidateIpr`) y `SpaceBar`. `MeshOps.PenetrationDepth` mide cuánto se mete un sólido en otro. |
| `AttachmentLibrary` | Formas (rectangular, biselado, optimizado, botón) y colocación sobre la superficie del diente con un rayo. |
| `StagePlanner`, `StagePlan` | Etapas con límites por componente; estrategias lineal, por tipo, alternado y ola; posiciones intermedias; CSV y texto. |
| `GumDeformer`, `Sweep`, `LabelMaker` | Encía que sigue a los dientes; cintas y tubos a lo largo de una trayectoria; texto en relieve con tipografía de puntos. |
| `TrimLine`, `StageBuilder` | Línea de recorte con escotes y modelo de una etapa (unión por vóxeles con campo suavizado, base plana, etiqueta, surco y hueco). |
| `Retainers` | Cáscara removible (reutiliza el generador de férulas) y alambre fijo con parches. |
Ventanas: `SetupWindow*.cs` (tres archivos parciales), conectadas desde `OrthoWindow.cs`. El setup se guarda en el `.bsproj` (campo `Setup`).

