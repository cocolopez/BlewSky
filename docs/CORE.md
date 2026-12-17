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
