# Blewsky

Programa para Windows (C# / WPF, .NET 8) de planificación 3D de implantes dentales. **Software libre (licencia MIT) y gratuito.**

> ⚠️ **No es un dispositivo médico certificado. Uso bajo responsabilidad del profesional.**
> Está en desarrollo y no fue validado clínicamente. Toda planificación, medida, trazado del nervio y guía debe ser revisada por el profesional antes de usarse en un paciente (ver `docs/VALIDACION.md`). El programa se ofrece sin garantía de ningún tipo.

## Licencia
MIT (archivo `LICENSE`). Las licencias de los componentes que usa están en `THIRD-PARTY-NOTICES.md`. Dentro del programa: Ayuda → *Licencia y avisos de terceros*. Blewsky no incluye archivos, modelos ni catálogos oficiales de ningún fabricante.

## Compilar
**En GitHub Actions (lo más simple)**
1. Subí el contenido del zip a un repositorio y hacé push a `main`.
2. En la pestaña **Actions** corre "Build ImplantPlan (Windows)".
3. Bajá el artefacto `Blewsky-instalador` (instalador) o `Blewsky-portable` (zip sin instalar). No necesita instalar .NET.

**En tu PC (Windows 10/11, .NET 8 SDK)**
```
dotnet build ImplantPlan.csproj -c Release
dotnet run --project ImplantPlan.csproj
```
Para generar la versión autónoma: `dotnet publish ImplantPlan.csproj -c Release -r win-x64 --self-contained true -o publish`. (WPF solo compila en Windows.)

## Publicar una versión (Release)
Con el workflow de `.github/workflows/build.yml`: creá una etiqueta que empiece con `v` (por ejemplo `v0.3.0`) y subila (`git tag v0.3.0 && git push origin v0.3.0`), o corré el workflow a mano indicando la etiqueta. Se publica un Release en GitHub con el instalador, el zip portable y un archivo `SHA256SUMS.txt`. Los `0.x` salen marcados como *pre-release*.

## Bibliotecas propias (implantes, manguitos, brackets, dientes)
Los catálogos son JSON y las formas 3D son STL, en milímetros. Hoy el programa lee `implantes.json`, `manguitos.json` y `modelos\*.stl` de la carpeta de datos del usuario (Ayuda → *Abrir carpeta de datos del usuario*). La carpeta `Libraries/` trae catálogos genéricos de ejemplo y el formato documentado, incluido el previsto para brackets y dientes (módulos futuros). Ver **`Libraries/README.md`**. Subí solo material propio o con autorización: no incluyas archivos de fabricantes.

## Cómo contribuir
Ver `CONTRIBUTING.md`. Resumen: abrí un *issue* antes de un cambio grande, código y textos en español, código nuevo en archivos nuevos cuando se pueda, y nunca subas material con derechos de terceros (STL de fabricantes, catálogos escaneados, logos).

## Nombre y marcas
Ver `docs/NOMBRE-Y-MARCAS.md` (revisión de parecidos con otros productos y propuestas de nombre).

## Qué incluye (v0.1)
- Carga de carpetas DICOM (CBCT/TC, sin comprimir o comprimido JPEG/JPEG2000/RLE), con reorientación automática al sistema del paciente (cortes axiales, coronales, sagitales, oblicuos o con gantry inclinado) y caso de demostración.
- Cortes axial, coronal y sagital, con ventana/nivel, zoom y desplazamiento.
- Marcado del arco dentario → panorámica y cortes transversales.
- Colocación de implantes (modelo del catálogo, diámetro, longitud, inclinación en dos planos, mover con mouse/teclado).
- Catálogo de implantes editable (`%AppData%\ImplantPlan\implantes.json`): marca, modelo, diámetros, longitudes, forma cilíndrica/cónica y diámetro del manguito.
- Trazado del conducto dentario inferior, con control de distancia de seguridad (nervio e implantes entre sí).
- Vista 3D del hueso (umbral ajustable), implantes y nervio.
- Guía quirúrgica con manguitos y perforaciones coaxiales → exportación STL.
- Escaneo intraoral: importar STL, alinearlo con el CBCT (puntos en común + refinamiento ICP) y diseñar la guía sobre él, con holgura de ajuste configurable.
- Alineación del escaneo: el ICP ignora zonas metálicas del CBCT (umbral en HU), contorno del escaneo sobre los cortes, mapa de error en 3D (verde = calza, rojo = lejos) y ajuste fino con botones (mover/girar por eje).
- Guía: biblioteca de manguitos editable (`%AppData%\ImplantPlan\manguitos.json`), ventanas de inspección (clic en la guía 3D), texto grabado y análisis de retención (socavado en rojo sobre el escaneo, con búsqueda de la mejor dirección de inserción).
- Trazado: panorámica con espesor ajustable (1–30 mm) y modo promedio o MIP; los puntos del nervio se ordenan a lo largo del arco y, al clicar en la panorámica, conservan el desplazamiento vestíbulo-lingual del trazado; deshacer/rehacer general (Ctrl+Z / Ctrl+Y, menú Edición) para implantes, nervio, arco y ventanas.
- Informe PDF (Archivo → Exportar informe): datos del caso, tabla de implantes con distancias al nervio y entre implantes (en rojo los que hay que revisar), captura de las vistas y dos cortes por el eje de cada implante con el nervio y la zona de seguridad.
- Pestaña "Volumen 3D": render de volumen por trazado de rayos (hueso sombreado, piel + hueso, MIP), con rotación con el mouse, zoom y umbral ajustable.
- Nervio semiautomático: con 2 o más puntos marcados, busca el conducto en cada corte transversal (zona menos densa rodeada de hueso más denso) y elige el recorrido más continuo; avisa de los cortes donde el conducto casi no se ve. Es una ayuda, no reemplaza la revisión.
- Diente virtual: corona paramétrica (mesiodistal, vestíbulo-lingual, altura) sobre cada implante, visible en 3D y exportable a STL, para planificar con la prótesis en mente. No incluye escaneo de la encía ni diseño de pilar a medida.
- Escaneos: además de STL se importan PLY (ASCII o binario little-endian) y OBJ, en milímetros.
- Guía sobre escaneo: opción "Bloquear socavados" (según la dirección de inserción elegida o la mejor calculada) para que la guía pueda retirarse sin trabarse.
- Informe PDF: datos del paciente y del profesional (Archivo → Datos del paciente...), logo opcional, parámetros de la guía, retención, observaciones y línea de firma en la última página.
- Regla, guardado/apertura de planes (.iplan), exportación del hueso en STL y captura PNG.

## Forma 3D real de un implante (opcional)
Copiá el STL del fabricante a `%AppData%\ImplantPlan\modelos\` y en `implantes.json` poné `"MeshFile": "nombre.stl"` en ese modelo (o una ruta completa). El programa detecta solo el eje y la plataforma y lo escala al diámetro y longitud elegidos; si no encuentra el archivo, dibuja el cilindro o cono de siempre. Solo afecta la vista 3D.

## Limitaciones conocidas
- El catálogo trae ~25 sistemas de marcas conocidas (Straumann, Nobel Biocare, Neodent, Osstem, Megagen, Zimmer Biomet, Dentsply, MIS, etc.) con diámetros y longitudes orientativos, más modelos genéricos y una plantilla. Son medidas aproximadas: confirmalas con el catálogo vigente de cada fabricante y editá `implantes.json` si difieren.
- La guía es una aproximación por voxels (0,25–0,4 mm). Con escaneo alineado copia dientes y mucosa; sin escaneo se apoya en la superficie del CBCT (menos precisa). El análisis de retención es geométrico (no reemplaza la prueba en boca ni en modelo).
- La alineación del escaneo depende de los puntos que marques; verificala siempre con el mapa de error y el contorno en los cortes. El plan (.iplan) guarda la ruta del STL y su transformación: si el archivo se movió, hay que reimportarlo.
- **Software en desarrollo, no validado clínicamente ni certificado como producto médico.**


## Instalador y versión portable
Al compilar en GitHub Actions se generan dos artefactos:
- **Blewsky-instalador**: `Blewsky-Setup-<versión>.exe` (Inno Setup, en español). Instala por usuario o para todos (pregunta al iniciar), con acceso directo opcional en el escritorio y desinstalador. Los datos del usuario (`%AppData%\ImplantPlan`: catálogo, manguitos, modelos STL) no se borran al desinstalar.
- **Blewsky-portable**: `Blewsky-portable-<versión>.zip`. Se descomprime y se ejecuta `Blewsky.exe`, sin instalar. Mientras exista `portable.flag` junto al ejecutable, los datos se guardan en la carpeta `datos` de esa misma carpeta.
El instalador no está firmado digitalmente: Windows SmartScreen puede mostrar una advertencia la primera vez.

## Interfaz
Tema oscuro (`Theme.xaml`), barra de iconos con herramientas, vistas MPR apiladas a la izquierda, vista grande (3D / Panorámica / Transversal / Volumen 3D) y panel derecho con **Asistente** (consejo, pasos y progreso que se calculan según lo que ya cargaste) y **Opciones**.

### Asistente y diálogos
- **Bienvenida** al abrir (tipo de importación y tipo de caso; se puede desactivar). Menú Herramientas > Asistente de bienvenida.
- **Agregar implante**: marca, tipo, tabla de medidas (Etiqueta / Ø apical / Ø oclusal / Longitud), vista previa 3D, manguito (tubo guía) y arcada.
- Barra de pasos Anterior / Siguiente / Hacer este paso; los pasos cambian según el tipo de caso.
- Barras verticales de Corte (altura axial) y Densidad (umbral del volumen 3D); cubo de orientación en el 3D.

### Fase 2: flujo de la guía
- **Agujero mentoniano (semiautomático):** herramienta Mentoniano; se hace clic cerca y el punto se ajusta a la cavidad mejor rodeada de hueso (umbral = "Umbral hueso" de Opciones). Es una ayuda: verificarlo siempre. Se puede usar como primer punto del nervio.
- **Curva de la guía:** se dibuja el contorno en la vista axial (clic en el primer punto para cerrar; arrastrar puntos; clic en un lado para sumar uno; "Automática" la arma alrededor de los implantes). Al generar la guía se recorta a ese contorno (los implantes tienen que quedar dentro).
- **TC del modelo con marcadores:** se carga la TC del modelo/prótesis, se buscan los marcadores muy densos en las dos tomografías, se emparejan por distancias y se alinea (Horn). La superficie de la TC del modelo pasa a ser el "escaneo" de la guía.
- **Guardar caso:** plan, guía STL, dientes virtuales STL, informe PDF y pedido de piezas (texto) en una subcarpeta con el nombre del paciente. El plan guarda también mentonianos y curva.

### Fase 3: dientes y color por densidad
- **Segmentar dientes (aproximado):** separa las estructuras más densas dentro de una banda alrededor del arco (umbral automático Otsu o manual), divide las piezas que se tocan y genera una malla por pieza (colores distintos, numeradas de lado a lado). Con TC de dientes y hueso de densidad parecida suele verse sobre todo la corona. Se puede exportar a STL y medir la distancia entre cada implante y la pieza más cercana (referencia habitual: 1,5 mm).
- **Volumen 3D > "Color por densidad":** hueso esponjoso cálido, cortical marfil, esmalte blanco y metal celeste.
- No incluye render por GPU ni modelos de IA: ver notas de la entrega.

### Fase 4 (lo que se pudo hacer desde el código)
- **Importar modelo de implante (STL del fabricante):** Herramientas > Importar modelo de implante. Copia el STL a la carpeta de modelos, lo agrega al catálogo (implantes.json) y queda disponible en Agregar implante.
- **Pedir modelos a un fabricante:** Herramientas > Pedir modelos a un fabricante (texto listo para copiar).
- **docs/VALIDACION.md:** guía para documentar pruebas propias de exactitud. No reemplaza la certificación.

### Corte rotativo (0° a 360°)
Pestaña **Rotativo** junto a Coronal y Sagital (o Herramientas > Corte rotativo). Es un plano vertical que pasa por la cruz y gira alrededor del eje vertical: deslizador, botones de 1° y 15°, y la rueda del mouse (5° por paso). Sobre la vista axial se dibuja la traza del plano (con un punto en el lado hacia el que se mira). 0° = derecha-izquierda del paciente, 90° = adelante-atrás, 180° y 270° = los mismos planos vistos desde el otro lado. Los implantes, el nervio y la regla se dibujan igual que en los otros cortes y se puede hacer clic para mover la cruz.

### Maximizar una vista
Doble clic sobre un corte (con la herramienta Navegar) o sobre el 3D, o la tecla **M** con el mouse encima, la agranda a toda el área de vistas. Para volver: doble clic, **Esc** o el botón "Restaurar". Con otras herramientas el doble clic no maximiza (evita poner dos puntos o dos implantes): usá la tecla M.

## Abrir carpeta del proyecto

**Archivo → Abrir carpeta del proyecto** acepta la carpeta raíz. Explora todas las subcarpetas y carga lo que encuentre:

- **CBCT**: la serie DICOM con más cortes.
- **Panorámica y lateral de cráneo** (DICOM 2D o JPG/PNG/BMP/TIF): se abren en un visor con zoom, desplazamiento y nivel/ancho.
- **STL/PLY/OBJ**: el escaneo se deja listo para alinear; el resto (guías, coronas, trabajos hechos) se muestra en el 3D con casillas en la pestaña *Proyecto*.
- **Planes .iplan**: se listan y se abren con un clic.

La clasificación usa los nombres de archivo y carpeta (pano, ceph/lateral, guía, corona, escaneo…).

## Ortodoncia (etapa 5)
Con los escaneos de las dos arcadas en oclusión: segmentación y numeración FDI, análisis (Bolton, espacio, resalte, sobremordida, líneas medias), **setup** (mover cada diente en sus ejes locales, simetría, colisiones, barra de espacio), **IPR**, **attachments** y cortes para elásticos, **plan de etapas** con velocidades máximas y animación, y **salida**: modelos STL por etapa (base plana, etiqueta, hueco, línea de recorte) y retenedores. Ver `docs/ORTODONCIA.md`.

## Segmentación de dientes
En un escaneo intraoral: semillas + curvatura (sin IA) para separar coronas y encía, pincel, dividir / fusionar, margen gingival dibujado, medidas por diente (mesiodistal, vestibulolingual, altura), numeración FDI sugerida, hueso del CBCT como referencia, exportación de cada diente a STL y guardado en el proyecto. Base para ortodoncia e IBT. Ver `docs/SEGMENTACION.md`.

## Férulas oclusales y placas (módulo Férulas)
A partir de mallas de las arcadas (sin CBCT): dirección de inserción con mapa de socavados en colores y blockout automático, límite dibujado sobre la malla, cáscara con espesor mínimo y holgura, borde recto o festoneado, superficie oclusal plana / con rampas caninas / con indentaciones del antagonista, dimensión vertical y mapa de contactos, y exportación a STL. Ver `docs/FERULAS.md`. Hoy están activos los módulos Implantes, Férulas y Herramientas.

## Planificación avanzada
Avisos de planificación en tiempo real (implante–implante, nervio, pared ósea vestibular / lingual, seno y fosa nasal) con las distancias configurables; trazado asistido de seno maxilar y fosa nasal con 3 puntos; tipos de guía (dento, muco y osteosoportada); plano de reducción ósea que se refleja en la guía; guía apilable con niveles y pines; secuencia de fresado por implante en el informe PDF con kit de fresas propio; e importación de bibliotecas desde una carpeta. Ver `docs/PLANIFICACION.md`.

## Editar malla (módulo Herramientas)
Ventana para reparar escaneos y modificar cualquier malla STL: rellenar agujeros, quitar islas, suavizar, recortar con plano o con una curva dibujada, cerrar la base, quitar brackets y attachments, reducir triángulos, vaciar (con drenajes y relleno interno panal / triángulos / retícula), unir mallas (simple o booleana por vóxeles) y exportar STL, con deshacer / rehacer y control de si la malla es hermética. Se abre desde *Herramientas → Editar malla...*. Ver `docs/EDICION-MALLAS.md`.

## Módulos (selector en la barra superior)
Debajo del menú hay una fila con los módulos: **Implantes, Ortodoncia, IBT, Férulas, Prótesis removible, Coronas y Herramientas** (también en el menú *Módulo*). Cada módulo muestra sus propias pestañas, barras y menús. Hoy están activos **Implantes**, **Ortodoncia**, **Férulas** y **Herramientas** (edición de mallas); los demás muestran una pantalla de "Próximamente" con lo que van a incluir. La lista de módulos está en `Core/Modules.cs`.

## Proyecto completo (.bsproj)
**Archivo → Guardar proyecto completo (.bsproj)** guarda en un solo archivo el módulo activo, la referencia al DICOM (la carpeta y el tamaño de vóxel; el DICOM **no** se copia), el plan (el mismo contenido que un `.iplan`: implantes, nervio, arco, paciente, ventanas, curva, transformación del escaneo) y las mallas (escaneo original, guía y modelos del proyecto, en STL binario). Es un zip: se puede abrir con cualquier programa de zip (`plan.json` + carpeta `meshes/`). **Archivo → Abrir proyecto (.bsproj)** lo restaura; si la carpeta del DICOM cambió de lugar, pregunta dónde está. El hueso 3D no se guarda: se vuelve a generar del CBCT. Los `.bsproj` que estén dentro de una carpeta de proyecto aparecen en la pestaña *Proyecto*.

## Registro de errores
Si el programa tiene una excepción que no estaba prevista, ya no se cierra: el error se anota y aparece **⚠ N errores** en la barra de estado. Un clic abre el panel inferior con la lista y el detalle (también en *Ayuda → Registro de errores*), con botones para copiar todo, limpiar y abrir la carpeta donde se guarda un archivo por día (`registro\errores-AAAAMMDD.log` dentro de la carpeta de datos; se borran los de más de 30 días).

## Código compartido (carpeta Core/)
Servicios sin interfaz, que van a usar los módulos nuevos (ver `docs/CORE.md`): `MeshOps` (unión simple, booleanas por vóxeles, offset, suavizado Laplaciano/Taubin, soldar vértices, estadísticas y control de malla hermética), `UndoRedo` (pila genérica y `MeshHistory` para editar mallas), `BsProject` (formato .bsproj), `ErrorLog` y `Modules`.

## Aspecto de la interfaz (estilo "Apple")
La ventana principal usa el aspecto de la versión *bs-apple*: barra de título propia con los botones **rojo / amarillo / verde** (cerrar, minimizar, maximizar), esquinas redondeadas, tarjetas y pestañas tipo píldora, sliders estilo iOS, menús desplegables de vidrio con sombra, botón principal azul (`AccentBtn`) y barra de estado discreta. Los diálogos usan la fuente *Segoe UI Variable* y la barra de título nativa pintada con los colores del programa (`DwmHelper.cs`). El instalador también se actualizó (textos, colores de títulos, imágenes y aviso en RTF).
Los módulos (Implantes, Ortodoncia, ...) usan las mismas pestañas de píldora (`ModuleTab` en `Theme.xaml`). Detalle de los cambios en `docs/INTERFAZ.md`.

## Novedades 0.3.0
- Implantes: paso a paso, avisos de nervio, ángulo y hueso, medida sugerida, scan bodies, pines y acceso endodóntico.
- Nuevos módulos: cementado indirecto, prótesis removible, coronas y puentes, vía aérea y cefalometría.
- Pacientes, guardado automático, impresión e informe del caso.

Son funciones sin validación clínica. Guía de pruebas: `docs/LISTA-DE-PRUEBAS.md`.
